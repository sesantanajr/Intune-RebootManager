using System.ServiceProcess;
using RebootManager.Core.Platform;

namespace RebootManager.Service;

/// <summary>Connects the worker to the service control manager: start, stop, shutdown, session changes (logon, unlock, console
/// connect) and power events (resume).</summary>
internal sealed class RebootService : ServiceBase
{
    private readonly CancellationTokenSource _stop = new();
    private readonly RebootWorker _worker = new();
    private Task _run = Task.CompletedTask;

    public RebootService()
    {
        ServiceName = ProductPaths.ServiceName;
        AutoLog = false; // the worker writes its own events
        CanShutdown = true;
        CanHandleSessionChangeEvent = true;
        CanHandlePowerEvent = true;
    }

    protected override void OnStart(string[] args) => _run = Task.Run(() => RunAsync(_stop.Token));

    protected override void OnStop()
    {
        _stop.Cancel();
        if (!_run.Wait(TimeSpan.FromSeconds(20)))
        {
            ExitCode = 1053; // ERROR_SERVICE_REQUEST_TIMEOUT
        }
    }

    protected override void OnShutdown() => _worker.OnSystemShutdown();

    protected override void OnSessionChange(SessionChangeDescription change) => _worker.OnSessionChange(change.Reason, change.SessionId);

    protected override bool OnPowerEvent(PowerBroadcastStatus powerStatus)
    {
        _worker.OnPowerEvent(powerStatus);
        return true;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _worker.Dispose();
            _stop.Dispose();
        }

        base.Dispose(disposing);
    }

    private async Task RunAsync(CancellationToken ct)
    {
        try
        {
            await _worker.RunAsync(ct).ConfigureAwait(false);
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            // The worker logged the reason. Ending the process without reporting "stopped" is what makes the service control
            // manager run the recovery actions that the installer configured (restart the service).
            Environment.Exit(1);
        }
    }
}
