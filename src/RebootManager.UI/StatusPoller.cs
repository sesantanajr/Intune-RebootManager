using RebootManager.IPC;

namespace RebootManager.UI;

/// <summary>Long-polls the service for status changes. Ends when a status says so, when the service does not come back or on
/// cancellation. Any other problem only delays the next request: an agent that stopped asking would leave the user without
/// reminders until the next sign-in.</summary>
internal sealed class StatusPoller(Func<IpcRequest, TimeSpan, CancellationToken, Task<IpcResponse>> send, Func<StatusDto, Task<bool>> onStatus)
{
    private static readonly TimeSpan ResponseTimeout = TimeSpan.FromSeconds(35);

    public TimeSpan RetryDelay { get; init; } = TimeSpan.FromSeconds(15);

    public TimeSpan MaxOutage { get; init; } = TimeSpan.FromMinutes(10);

    /// <summary>Told about errors that are not a normal loss of connection.</summary>
    public Action<Exception>? Unexpected { get; init; }

    public async Task RunAsync(CancellationToken ct)
    {
        long? version = null;
        DateTime? failingSince = null;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var request = version is null
                    ? new IpcRequest { Command = IpcCommand.GetStatus }
                    : new IpcRequest { Command = IpcCommand.WaitForUpdate, LastSeq = version };
                var response = await send(request, ResponseTimeout, ct).ConfigureAwait(false);
                failingSince = null;
                if (response.Status is { } status)
                {
                    version = status.StatusVersion;
                    if (!await onStatus(status).ConfigureAwait(false))
                    {
                        return;
                    }

                    continue;
                }
            }
            catch (Exception) when (ct.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                // Counted from the first failure, so a computer that slept for hours still waits for the service.
                failingSince ??= DateTime.UtcNow;
                if (DateTime.UtcNow - failingSince > MaxOutage)
                {
                    return;
                }

                if (!PipeClient.IsConnectionFailure(ex))
                {
                    Unexpected?.Invoke(ex);
                }
            }

            version = null;
            try
            {
                await Task.Delay(RetryDelay, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }
}
