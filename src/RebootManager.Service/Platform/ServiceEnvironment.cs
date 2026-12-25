using System.Security.Principal;
using RebootManager.Core.Engine;
using RebootManager.Core.Platform;
using RebootManager.Core.Policy;
using RebootManager.IPC;
using RebootManager.Shared;

namespace RebootManager.Service.Platform;

/// <summary>Everything the worker reads from Windows or does to it outside its own data folder. Tests replace it, so the worker runs in
/// them as it does in production and no test can restart a computer.</summary>
internal class ServiceEnvironment
{
    private readonly EventLogSink _eventLog = new();
    private BootInspector? _bootInspector;

    public virtual string PipeName => IpcProtocol.PipeName;

    public virtual SecurityIdentifier PipeOwner { get; } = new(WellKnownSidType.LocalSystemSid, null);

    public virtual IPolicySource PolicySource { get; } = new RegistryPolicySource();

    public virtual DateTime UtcNow => DateTime.UtcNow;

    public virtual long BiasedMs => SystemClock.BiasedMs;

    public virtual long UnbiasedMs => SystemClock.UnbiasedMs;

    public virtual bool ShuttingDown => SystemClock.ShuttingDown;

    public virtual void EnsureDataFolders() => DataFolders.Create(DataFolders.Plan(ProductPaths.DataRoot));

    public virtual string? KernelSessionId(Action<string> log) => KernelSession.Id(log);

    public virtual BootObservation ObserveBoot(DateTime kernelBootUtc, Action<string> log) => (_bootInspector ??= new BootInspector(log)).Observe(kernelBootUtc);

    public virtual SessionList Sessions() => WtsSessions.Enumerate();

    /// <summary>Session of the screen and the keyboard of the computer, whether somebody is signed in or not.</summary>
    public virtual int ConsoleSessionId() => (int)Native.WTSGetActiveConsoleSessionId();

    public virtual (bool OnBattery, int? Percent) Power() => HostSignals.Power();

    public virtual PendingRestartInfo PendingRestart(Action<string> log) => PendingRestartDetector.Detect(log);

    public virtual IReadOnlyCollection<string> ProcessNames() => HostSignals.ProcessNames();

    public virtual bool WindowsInstallerBusy() => HostSignals.WindowsInstallerBusy();

    public virtual bool IsAgentRunning(int sessionId, string path) => UserProcessLauncher.IsAgentRunning(sessionId, path);

    public virtual int LaunchAgent(int sessionId, string path) => UserProcessLauncher.Launch(sessionId, path);

    public virtual bool ShowMessage(int sessionId, string title, string text, TimeSpan visible) => WtsSessions.ShowMessage(sessionId, title, text, visible);

    public virtual RestartOutcome Restart(RestartRequest request, string message, int? sessionId) => RestartExecutor.Restart(request, message, sessionId);

    public virtual void EnsureToastShortcut(string displayName, string agentPath, Action<string> log) => ToastShortcut.Ensure(displayName, agentPath, log);

    public virtual void PublishStatus(EngineDecision d, bool policyValid, string policyHash, string version) => StatusPublisher.Publish(d, policyValid, policyHash, version);

    public virtual void RemoveStatus() => StatusPublisher.Remove();

    public virtual void WriteEvent(EngineEvent e) => _eventLog.Write(e);
}
