using System.ServiceProcess;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.WindowsServices;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace RebootManager.Service;

/// <summary>Windows service lifetime that forwards session changes (logon, unlock, console connect) and power events (resume) to the
/// worker. The SCM delivers these notifications only to services that declare they handle them.</summary>
internal sealed class SessionAwareServiceLifetime : WindowsServiceLifetime
{
    private readonly RebootWorker _worker;

    public SessionAwareServiceLifetime(
        IHostEnvironment environment,
        IHostApplicationLifetime applicationLifetime,
        ILoggerFactory loggerFactory,
        IOptions<HostOptions> optionsAccessor,
        IOptions<WindowsServiceLifetimeOptions> windowsServiceOptionsAccessor,
        RebootWorker worker)
        : base(environment, applicationLifetime, loggerFactory, optionsAccessor, windowsServiceOptionsAccessor)
    {
        _worker = worker;
        CanHandleSessionChangeEvent = true;
        CanHandlePowerEvent = true;
        CanShutdown = true;
    }

    protected override void OnSessionChange(SessionChangeDescription changeDescription)
    {
        _worker.OnSessionChange(changeDescription.Reason, changeDescription.SessionId);
        base.OnSessionChange(changeDescription);
    }

    protected override bool OnPowerEvent(PowerBroadcastStatus powerStatus)
    {
        _worker.OnPowerEvent(powerStatus);
        return base.OnPowerEvent(powerStatus);
    }

    protected override void OnShutdown()
    {
        _worker.OnSystemShutdown();
        base.OnShutdown();
    }
}
