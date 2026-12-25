using System.ComponentModel;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;

namespace RebootManager.IPC;

/// <summary>Named pipe server hosted by the service. The ACL grants read/write to SYSTEM, Administrators and Authenticated Users,
/// and does not let clients create instances. Remote clients are refused twice: by the pipe itself and by a deny rule for the
/// NETWORK group. The first instance is created exclusively and one instance always stays open, so no other process can own the
/// name while the service runs. The caller identity comes from the pipe handle and from impersonation at identification level,
/// never from the message content.</summary>
public sealed class PipeServer(Func<IpcRequest, ClientIdentity, CancellationToken, Task<IpcResponse>> handler, RateLimiter limiter, Action<string, bool> log)
{
    private readonly Dictionary<int, int> _perSession = [];

    public string PipeName { get; init; } = IpcProtocol.PipeName;

    /// <summary>Connections one Windows session can keep open. An agent needs two (long poll and action).</summary>
    public int MaxPerSession { get; init; } = 16;

    public TimeSpan IoTimeout { get; init; } = IpcProtocol.IoTimeout;

    public TimeSpan RetryDelay { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>Account that owns the pipe (LocalSystem in production).</summary>
    public SecurityIdentifier ServerSid { get; init; } = new(WellKnownSidType.LocalSystemSid, null);

    /// <summary>Accepts connections until <paramref name="ct"/> is cancelled. Nothing else ends it: losing this loop would leave
    /// every agent without a service.</summary>
    public async Task RunAsync(CancellationToken ct)
    {
        NamedPipeServerStream? listening = null;
        try
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    listening ??= Create(first: true);
                    try
                    {
                        // A token of its own: .NET Framework leaves the callback of a wait that failed in the token, and it would run when the service stops.
                        using var wait = CancellationTokenSource.CreateLinkedTokenSource(ct);
                        await listening.WaitForConnectionAsync(wait.Token).ConfigureAwait(false);
                    }
                    catch (IOException) when (!ct.IsCancellationRequested && NativeMethods.DisconnectNamedPipe(listening.SafePipeHandle))
                    {
                        continue; // The client was gone before it was accepted. The same instance waits for the next one: without it the name would be free.
                    }

                    var connected = listening;
                    listening = null;
                    try
                    {
                        // Created before the connected instance can be closed: the name is never free.
                        listening = Create(first: false);
                    }
                    finally
                    {
                        _ = Task.Run(() => ServeAsync(connected, ct), CancellationToken.None);
                    }
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    listening?.Dispose();
                    listening = null;
                    log($"Pipe instance could not be created or connected ({ex.GetType().Name}: {ex.Message}); another process may own the name. Retrying in {RetryDelay.TotalSeconds:0.#} s.", true);
                    await Task.Delay(RetryDelay, ct).ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
        }
        finally
        {
            listening?.Dispose();
        }
    }

    private NamedPipeServerStream Create(bool first)
    {
        var security = new PipeSecurity();
        const PipeAccessRights ClientRights = PipeAccessRights.ReadWrite & ~PipeAccessRights.CreateNewInstance;
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.AddAccessRule(new PipeAccessRule(ServerSid, PipeAccessRights.FullControl, AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), ClientRights, AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null), ClientRights, AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));

        var descriptor = GCHandle.Alloc(security.GetSecurityDescriptorBinaryForm(), GCHandleType.Pinned);
        try
        {
            var attributes = new NativeMethods.SecurityAttributes
            {
                Length = Marshal.SizeOf<NativeMethods.SecurityAttributes>(),
                SecurityDescriptor = descriptor.AddrOfPinnedObject(),
            };
            var handle = NativeMethods.CreateNamedPipe(
                @"\\.\pipe\" + PipeName,
                NativeMethods.PipeAccessDuplex | NativeMethods.FileFlagOverlapped | (first ? NativeMethods.FileFlagFirstPipeInstance : 0),
                NativeMethods.PipeRejectRemoteClients, // byte type, byte read mode, blocking
                NativeMethods.PipeUnlimitedInstances,
                IpcProtocol.MaxMessageBytes,
                IpcProtocol.MaxMessageBytes,
                0,
                ref attributes);
            if (handle.IsInvalid)
            {
                var error = Marshal.GetLastWin32Error();
                handle.Dispose();
                throw new Win32Exception(error);
            }

            return new NamedPipeServerStream(PipeDirection.InOut, isAsync: true, isConnected: false, handle);
        }
        finally
        {
            descriptor.Free();
        }
    }

    private async Task ServeAsync(NamedPipeServerStream pipe, CancellationToken ct)
    {
        using (pipe)
        {
            if (!NativeMethods.GetNamedPipeClientSessionId(pipe.SafePipeHandle, out var session))
            {
                return; // the client is already gone
            }

            var id = (int)session;
            if (!Enter(id))
            {
                log($"IPC connection refused: too many connections from session {id}.", true);
                return;
            }

            try
            {
                await HandleAsync(pipe, id, ct).ConfigureAwait(false);
            }
            finally
            {
                Leave(id);
            }
        }
    }

    private bool Enter(int session)
    {
        lock (_perSession)
        {
            _perSession.TryGetValue(session, out var count);
            if (count >= MaxPerSession)
            {
                return false;
            }

            _perSession[session] = count + 1;
            return true;
        }
    }

    private void Leave(int session)
    {
        lock (_perSession)
        {
            if (--_perSession[session] == 0)
            {
                _perSession.Remove(session);
            }
        }
    }

    private async Task HandleAsync(NamedPipeServerStream pipe, int session, CancellationToken ct)
    {
        ClientIdentity? who = null;
        var requestId = Guid.Empty;
        try
        {
            using var readTimeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            readTimeout.CancelAfter(IoTimeout);
            var bytes = await IpcProtocol.CloseOnCancelAsync(pipe, () => IpcProtocol.ReadAsync(pipe, readTimeout.Token), readTimeout.Token).ConfigureAwait(false);
            if (bytes is null)
            {
                return;
            }

            // ImpersonateNamedPipeClient fails until the server has read data from the pipe: identify after the read.
            who = Identify(pipe, session);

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
            writeTimeout.CancelAfter(IoTimeout);
            await IpcProtocol.CloseOnCancelAsync(
                pipe,
                async () =>
                {
                    await IpcProtocol.WriteAsync(pipe, IpcJson.Serialize(response), writeTimeout.Token).ConfigureAwait(false);
                    return true;
                },
                writeTimeout.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (PipeClient.IsConnectionFailure(ex))
        {
            log($"IPC connection from {who?.ToString() ?? "unknown client"} closed ({requestId}): {ex.GetType().Name} {ex.Message}", false);
        }
        catch (Exception ex)
        {
            // Unexpected: keep the service alive, but make it visible (the client only sees a closed pipe).
            log($"IPC connection from {who?.ToString() ?? "unknown client"} failed ({requestId}): {ex.GetType().Name} {ex.Message}", true);
        }
    }

    private static ClientIdentity Identify(NamedPipeServerStream pipe, int session)
    {
        NativeMethods.GetNamedPipeClientProcessId(pipe.SafePipeHandle, out var pid);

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
        return new ClientIdentity((int)pid, session, sid, name, system, admin, interactive);
    }
}
