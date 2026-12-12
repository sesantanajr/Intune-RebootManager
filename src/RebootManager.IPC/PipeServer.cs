using System.IO.Pipes;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace RebootManager.IPC;

/// <summary>Named pipe server hosted by the service. The ACL grants read/write to SYSTEM, Administrators and Authenticated Users,
/// denies the NETWORK group (no remote clients) and does not let clients create instances. The first instance is created with
/// FirstPipeInstance so another process cannot squat the name. The caller identity comes from the pipe handle and impersonation
/// at identification level, never from the message content.</summary>
[SupportedOSPlatform("windows")]
public sealed class PipeServer(
    Func<IpcRequest, ClientIdentity, CancellationToken, Task<IpcResponse>> handler,
    RateLimiter limiter,
    Action<string, bool> log,
    string pipeName = IpcProtocol.PipeName,
    int maxConcurrent = 64)
{
    private readonly SemaphoreSlim _slots = new(maxConcurrent, maxConcurrent);

    public async Task RunAsync(CancellationToken ct)
    {
        var first = true;
        while (!ct.IsCancellationRequested)
        {
            NamedPipeServerStream pipe;
            try
            {
                pipe = Create(first);
                first = false;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                log($"Pipe instance could not be created ({ex.Message}); another process may own the name. Retrying in 30 s.", true);
                await Task.Delay(TimeSpan.FromSeconds(30), ct).ConfigureAwait(false);
                continue;
            }

            try
            {
                await _slots.WaitAsync(ct).ConfigureAwait(false);
                await pipe.WaitForConnectionAsync(ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                await pipe.DisposeAsync().ConfigureAwait(false);
                break;
            }
            catch (IOException ex)
            {
                _slots.Release();
                await pipe.DisposeAsync().ConfigureAwait(false);
                log($"Pipe connection failed: {ex.Message}", false);
                continue;
            }

            _ = Task.Run(async () =>
            {
                try
                {
                    await HandleAsync(pipe, ct).ConfigureAwait(false);
                }
                finally
                {
                    await pipe.DisposeAsync().ConfigureAwait(false);
                    _slots.Release();
                }
            }, CancellationToken.None);
        }
    }

    private NamedPipeServerStream Create(bool first)
    {
        var security = new PipeSecurity();
        var clientRights = PipeAccessRights.ReadWrite & ~PipeAccessRights.CreateNewInstance;
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), PipeAccessRights.FullControl, AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), clientRights, AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null), clientRights, AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));
        var options = PipeOptions.Asynchronous | (first ? PipeOptions.FirstPipeInstance : PipeOptions.None);
        return NamedPipeServerStreamAcl.Create(pipeName, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances,
            PipeTransmissionMode.Byte, options, IpcProtocol.MaxMessageBytes, IpcProtocol.MaxMessageBytes, security);
    }

    private async Task HandleAsync(NamedPipeServerStream pipe, CancellationToken ct)
    {
        ClientIdentity? who = null;
        var requestId = Guid.Empty;
        try
        {
            using var readTimeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            readTimeout.CancelAfter(IpcProtocol.IoTimeout);
            var bytes = await IpcProtocol.ReadAsync(pipe, readTimeout.Token).ConfigureAwait(false);
            if (bytes is null)
            {
                return;
            }

            // ImpersonateNamedPipeClient fails until the server has read data from the pipe: identify after the read.
            who = Identify(pipe);

            IpcResponse response;
            var request = IpcJson.DeserializeRequest(bytes);
            if (request is null)
            {
                response = IpcResponse.Fail(Guid.Empty, "BadRequest", "Empty request.");
            }
            else if (!limiter.Allow(who.ProcessId))
            {
                response = IpcResponse.Fail(request.RequestId, "RateLimited", "Too many requests.");
                log($"IPC rate limit exceeded by {who}.", true);
            }
            else if (RequestValidator.Validate(request, DateTime.UtcNow) is string error)
            {
                response = IpcResponse.Fail(request.RequestId, "BadRequest", error);
                log($"IPC request rejected from {who}: {error}", true);
            }
            else
            {
                requestId = request.RequestId;
                response = await handler(request, who, ct).ConfigureAwait(false);
            }

            using var writeTimeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            writeTimeout.CancelAfter(IpcProtocol.IoTimeout);
            await IpcProtocol.WriteAsync(pipe, IpcJson.Serialize(response), writeTimeout.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or System.Text.Json.JsonException or OperationCanceledException or UnauthorizedAccessException)
        {
            log($"IPC connection from {who?.ToString() ?? "unknown client"} closed ({requestId}): {ex.GetType().Name} {ex.Message}", false);
        }
        catch (Exception ex)
        {
            // Unexpected: keep the service alive, but make it visible (the client only sees a closed pipe).
            log($"IPC connection from {who?.ToString() ?? "unknown client"} failed ({requestId}): {ex.GetType().Name} {ex.Message}", true);
        }
    }

    private static ClientIdentity Identify(NamedPipeServerStream pipe)
    {
        NativeMethods.GetNamedPipeClientProcessId(pipe.SafePipeHandle, out var pid);
        if (!NativeMethods.GetNamedPipeClientSessionId(pipe.SafePipeHandle, out var session))
        {
            session = 0;
        }

        // Only take the token while impersonating. The client allows Identification level only, so anything that needs the
        // client's rights (LSA name lookup, file or registry access) fails with ERROR_BAD_IMPERSONATION_LEVEL inside RunAsClient.
        WindowsIdentity? captured = null;
        pipe.RunAsClient(() => captured = WindowsIdentity.GetCurrent(TokenAccessLevels.Query));
        using var id = captured ?? throw new UnauthorizedAccessException("Client token not available.");
        var sid = id.User?.Value ?? "";
        string name;
        try
        {
            name = id.Name;
        }
        catch (SystemException)
        {
            name = sid;
        }

        var system = id.IsSystem;
        var admin = new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
        var interactiveSid = new SecurityIdentifier(WellKnownSidType.InteractiveSid, null);
        var interactive = id.Groups?.Any(g => g.Equals(interactiveSid)) == true;
        return new ClientIdentity((int)pid, (int)session, sid, name, system, admin, interactive);
    }
}
