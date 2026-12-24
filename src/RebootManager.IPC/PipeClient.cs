using System.IO.Pipes;
using System.Security.Principal;

namespace RebootManager.IPC;

/// <summary>Client used by the user agent and the diagnostics tool. It refuses to talk to a server that is not running in
/// session 0 (services), which defeats a pipe squatted by a process in a user session.</summary>
public static class PipeClient
{
    public const int ServiceSession = 0;

    public static Task<IpcResponse> SendAsync(IpcRequest request, TimeSpan responseTimeout, CancellationToken ct, string pipeName = IpcProtocol.PipeName) =>
        SendAsync(request, responseTimeout + IpcProtocol.IoTimeout, ct, pipeName, ServiceSession);

    /// <summary>Failures surface as IOException, TimeoutException, OperationCanceledException, UnauthorizedAccessException,
    /// InvalidDataException or JsonException; <see cref="IsConnectionFailure"/> recognizes all of them.</summary>
    internal static async Task<IpcResponse> SendAsync(IpcRequest request, TimeSpan exchangeTimeout, CancellationToken ct, string pipeName, int serverSession)
    {
        using var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous, TokenImpersonationLevel.Identification);
        await ConnectAsync(pipe, ct).ConfigureAwait(false);
        if (!NativeMethods.GetNamedPipeServerSessionId(pipe.SafePipeHandle, out var session) || session != serverSession)
        {
            throw new UnauthorizedAccessException("The pipe server is not running as a service (session 0); connection refused.");
        }

        using var io = CancellationTokenSource.CreateLinkedTokenSource(ct);
        io.CancelAfter(exchangeTimeout);
        var bytes = await IpcProtocol.CloseOnCancelAsync(
            pipe,
            async () =>
            {
                await IpcProtocol.WriteAsync(pipe, IpcJson.Serialize(request), io.Token).ConfigureAwait(false);
                return await IpcProtocol.ReadAsync(pipe, io.Token).ConfigureAwait(false);
            },
            io.Token).ConfigureAwait(false) ?? throw new EndOfStreamException("No response.");
        var response = IpcJson.DeserializeResponse(bytes) ?? throw new InvalidDataException("Empty response.");
        if (response.RequestId != request.RequestId && response.RequestId != Guid.Empty)
        {
            throw new InvalidDataException("Response does not match the request.");
        }

        return response;
    }

    /// <summary>Short attempts with pauses, for up to about 5 seconds. The connect overloads of .NET Framework that take a long or no
    /// timeout keep a processor busy while the pipe does not exist and cannot be cancelled while every instance is in use.</summary>
    private static async Task ConnectAsync(NamedPipeClientStream pipe, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await pipe.ConnectAsync(50, ct).ConfigureAwait(false);
                return;
            }
            catch (TimeoutException) when (attempt < 20)
            {
                await Task.Delay(200, ct).ConfigureAwait(false);
            }
        }
    }

    /// <summary>True for every way in which the service can be unreachable or answer garbage. Callers show "service not available".</summary>
    public static bool IsConnectionFailure(Exception ex) =>
        ex is IOException or TimeoutException or OperationCanceledException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException;
}
