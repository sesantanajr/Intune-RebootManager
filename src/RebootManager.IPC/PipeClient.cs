using System.IO.Pipes;
using System.Runtime.Versioning;
using System.Security.Principal;

namespace RebootManager.IPC;

/// <summary>Client used by the user agent and the diagnostics tool. It refuses to talk to a server that is not running in
/// session 0 (services), which defeats a pipe squatted by a process in a user session.</summary>
[SupportedOSPlatform("windows")]
public static class PipeClient
{
    public static async Task<IpcResponse> SendAsync(IpcRequest request, TimeSpan responseTimeout, CancellationToken ct, string pipeName = IpcProtocol.PipeName)
    {
        using var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous, TokenImpersonationLevel.Identification);
        using var connect = CancellationTokenSource.CreateLinkedTokenSource(ct);
        connect.CancelAfter(TimeSpan.FromSeconds(5));
        await pipe.ConnectAsync(connect.Token).ConfigureAwait(false);
        if (!NativeMethods.GetNamedPipeServerSessionId(pipe.SafePipeHandle, out var session) || session != 0)
        {
            throw new UnauthorizedAccessException("The pipe server is not running as a service (session 0); connection refused.");
        }

        using var io = CancellationTokenSource.CreateLinkedTokenSource(ct);
        io.CancelAfter(responseTimeout + IpcProtocol.IoTimeout);
        await IpcProtocol.WriteAsync(pipe, IpcJson.Serialize(request), io.Token).ConfigureAwait(false);
        var bytes = await IpcProtocol.ReadAsync(pipe, io.Token).ConfigureAwait(false) ?? throw new EndOfStreamException("No response.");
        var response = IpcJson.DeserializeResponse(bytes) ?? throw new InvalidDataException("Empty response.");
        if (response.RequestId != request.RequestId && response.RequestId != Guid.Empty)
        {
            throw new InvalidDataException("Response does not match the request.");
        }

        return response;
    }
}
