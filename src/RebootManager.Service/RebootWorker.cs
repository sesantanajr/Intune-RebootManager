using System.Collections.Concurrent;
using System.ComponentModel;
using System.Net.Http;
using System.ServiceProcess;
using System.Text.Json;
using System.Text.Json.Serialization;
using RebootManager.Core.Branding;
using RebootManager.Core.Engine;
using RebootManager.Core.Logging;
using RebootManager.Core.Platform;
using RebootManager.Core.Policy;
using RebootManager.Core.State;
using RebootManager.IPC;
using RebootManager.Service.Platform;
using RebootManager.Shared;

namespace RebootManager.Service;

/// <summary>Owns the cycle state, evaluates the policy on a timer and on system events, keeps one user agent per eligible session,
/// answers the agents over the named pipe and executes restarts the engine authorized. Every engine call runs under one lock.</summary>
internal sealed class RebootWorker : IDisposable
{
    private static readonly string ProductVersion = typeof(RebootWorker).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";
    private static readonly TimeSpan WaitForUpdateTimeout = TimeSpan.FromSeconds(25);
    private static readonly TimeSpan ClientSignalLifetime = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan AgentRelaunchDelay = TimeSpan.FromMinutes(2);
    private static readonly JsonSerializerOptions DiagnosticJson = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly SemaphoreSlim _wake = new(0, int.MaxValue);
    private readonly CmTraceLog _log;
    private readonly CmTraceLog _uiLog;
    private readonly CmTraceLog _policyLog;
    private readonly EventLogSink _eventLog = new();
    private readonly BootInspector _bootInspector;
    private readonly RemoteFetcher _fetcher = new();
    private readonly ConcurrentDictionary<int, (ClientSignals Signals, DateTime Utc)> _clientSignals = new();
    private readonly ConcurrentDictionary<int, DateTime> _launchAttempts = new();
    private readonly string _agentPath = Path.Combine(AppContext.BaseDirectory, ProductPaths.AgentExeName);

    private StateStore _store = null!;
    private RebootEngine _engine = null!;
    private PolicySettings _settings = PolicySettings.Default;
    private bool _policyValid = true;
    private string _policyHash = "";
    private volatile bool _policyDirty = true;
    private volatile bool _brandingDirty = true;
    private UiPolicyDto _ui = new();
    private (string? Logo, string? Banner, string? Icon) _brandingFiles;
    private EngineDecision? _last;
    private string _lastStatusKey = "";
    private long _statusVersion;
    private TaskCompletionSource<bool> _changed = NewSignal();
    private IReadOnlyList<SessionInfo> _sessions = [];
    private DateTime? _lastLogonUtc;
    private Guid? _restartInFlight;
    private (DateTime Utc, DateTime KernelBoot, BootObservation Value)? _bootCache;
    private (DateTime Utc, PendingRestartInfo Value)? _pendingCache;
    private DateTime _lastCleanupUtc = DateTime.MinValue;
    private volatile bool _systemShuttingDown;

    public RebootWorker()
    {
        Directory.CreateDirectory(ProductPaths.LogsDir);
        _log = new CmTraceLog(ProductPaths.LogsDir, ProductPaths.LogFiles.Service, "RebootManager.Service");
        _uiLog = new CmTraceLog(ProductPaths.LogsDir, ProductPaths.LogFiles.UI, "RebootManager.UI");
        _policyLog = new CmTraceLog(ProductPaths.LogsDir, ProductPaths.LogFiles.Policy, "RebootManager.Policy");
        _bootInspector = new BootInspector(m => _log.Warn(m));
    }

    /// <summary>Runs until <paramref name="stoppingToken"/> is cancelled by the service control manager.</summary>
    public async Task RunAsync(CancellationToken stoppingToken)
    {
        try
        {
            Initialize();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            _log.Error("Initialization failed: " + ex.Message, EventIds.ServiceStopped);
            throw;
        }

        var limiter = new RateLimiter(() => _settings.IpcMaxRequestsPerMinute, () => DateTime.UtcNow);
        var server = new PipeServer(HandleIpcAsync, limiter, (m, warn) =>
        {
            if (warn)
            {
                _log.Warn(m, EventIds.IpcRejected);
            }
            else
            {
                _log.Verbose(m);
            }
        });
        var pipeTask = Task.Run(() => server.RunAsync(stoppingToken), CancellationToken.None);
        using var watcher = new PolicyChangeWatcher(() => { _policyDirty = true; Wake(); }, m => _log.Warn(m));
        watcher.Start();

        while (!stoppingToken.IsCancellationRequested)
        {
            if (_brandingDirty)
            {
                await RefreshBrandingAsync(stoppingToken).ConfigureAwait(false);
            }

            TimeSpan next;
            await _gate.WaitAsync(stoppingToken).ConfigureAwait(false);
            try
            {
                next = EvaluateLocked();
            }
            finally
            {
                _gate.Release();
            }

            try
            {
                await _wake.WaitAsync(next, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }

        await _gate.WaitAsync(CancellationToken.None).ConfigureAwait(false);
        try
        {
            SaveState();
        }
        finally
        {
            _gate.Release();
        }

        Log(new EngineEvent(EventIds.ServiceStopped, EventLevel.Information, $"Service stopped (version {ProductVersion})."));
        try
        {
            await pipeTask.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }
    }

    public void Dispose()
    {
        _fetcher.Dispose();
        _gate.Dispose();
        _wake.Dispose();
    }

    // ---------------------------------------------------------------- system events

    public void OnSessionChange(SessionChangeReason reason, int sessionId)
    {
        if (reason == SessionChangeReason.SessionLogon)
        {
            _lastLogonUtc = DateTime.UtcNow;
        }

        if (reason == SessionChangeReason.SessionLogoff)
        {
            _clientSignals.TryRemove(sessionId, out _);
            _launchAttempts.TryRemove(sessionId, out _);
        }

        _log.Verbose($"Session {sessionId}: {reason}.");
        Wake();
    }

    public void OnPowerEvent(PowerBroadcastStatus status)
    {
        if (status is PowerBroadcastStatus.ResumeAutomatic or PowerBroadcastStatus.ResumeSuspend or PowerBroadcastStatus.PowerStatusChange)
        {
            _bootCache = null;
            _log.Verbose($"Power event: {status}.");
            Wake();
        }
    }

    public void OnSystemShutdown()
    {
        _systemShuttingDown = true;
        if (_gate.Wait(TimeSpan.FromSeconds(5)))
        {
            try
            {
                SaveState();
            }
            finally
            {
                _gate.Release();
            }
        }
    }

    // ---------------------------------------------------------------- evaluation

    private void Initialize()
    {
        foreach (var dir in new[] { ProductPaths.StateDir, ProductPaths.CacheDir, ProductPaths.DiagnosticsDir })
        {
            Directory.CreateDirectory(dir);
        }

        _store = new StateStore(ProductPaths.StateDir);
        var load = _store.Load();
        _engine = new RebootEngine(load.State ?? new DeviceState());
        LoadPolicy();
        Log(new EngineEvent(EventIds.ServiceStarted, EventLevel.Information, $"Service started (version {ProductVersion}, policy {(_policyValid ? "valid" : "invalid")})."));

        if (load.State is null && load.Problem is not null)
        {
            _engine.RecoverFromCorruption(BuildContext(), _settings, load.Problem);
        }
        else if (load.Recovered)
        {
            _log.Warn(load.Problem ?? "State restored from backup.", EventIds.StateRecovered);
        }

        var state = _engine.State;
        if (state.ProductVersion is not null && state.ProductVersion != ProductVersion)
        {
            Log(new EngineEvent(EventIds.ApplicationUpdated, EventLevel.Information, $"Application updated from {state.ProductVersion} to {ProductVersion}; the cycle continues."));
        }

        state.ProductVersion = ProductVersion;
        ToastShortcut.Ensure(DisplayName(), _agentPath, m => _log.Info(m));
    }

    private TimeSpan EvaluateLocked()
    {
        if (_policyDirty)
        {
            LoadPolicy();
        }

        var ctx = BuildContext();
        var decision = _engine.Evaluate(_settings, ctx);
        Apply(decision, ctx);
        if (DateTime.UtcNow - _lastCleanupUtc > TimeSpan.FromHours(12))
        {
            _lastCleanupUtc = DateTime.UtcNow;
            _log.CleanupArchives();
            _uiLog.CleanupArchives();
            _policyLog.CleanupArchives();
        }

        var interval = TimeSpan.FromMinutes(_settings.EvaluationIntervalMinutes);
        var next = decision.NextEvaluation > TimeSpan.Zero && decision.NextEvaluation < interval ? decision.NextEvaluation : interval;
        return next < TimeSpan.FromSeconds(5) ? TimeSpan.FromSeconds(5) : next;
    }

    /// <summary>Logs, persists and publishes a decision, keeps the agents running and executes an authorized restart.</summary>
    private void Apply(EngineDecision d, EvaluationContext ctx)
    {
        foreach (var e in d.Events)
        {
            Log(e);
        }

        SaveState();
        _last = d;
        PublishStatus(d);
        var key = string.Join("|", d.State, d.Mode, d.Stage, d.CycleId, d.NotificationSeq, d.DeadlineUtc, d.SnoozesUsed, d.SnoozeUntilUtc,
            d.CountdownEndsUtc, d.ScheduledRestartUtc, d.CanSnooze, d.CanSchedule, d.CanRestartNow, d.DeferralReason, d.PendingUpdateRestart,
            _policyHash, _ui.LogoFile, _ui.BannerFile, _ui.IconFile, d.ElapsedMs / 60_000);
        if (key != _lastStatusKey)
        {
            _lastStatusKey = key;
            Interlocked.Increment(ref _statusVersion);
            Interlocked.Exchange(ref _changed, NewSignal()).TrySetResult(true);
        }

        EnsureAgents(d);
        if (d.Restart is not null)
        {
            ExecuteRestart(d.Restart, ctx);
        }
    }

    private void ExecuteRestart(RestartRequest request, EvaluationContext ctx)
    {
        if (_restartInFlight == request.Id)
        {
            return;
        }

        if (!request.UserInitiated)
        {
            // Re-read the policy right before acting: a policy removed or switched to audit in the last minutes cancels the restart.
            var fresh = PolicyLoader.Load(new RegistryPolicySource());
            if (!_engine.ConfirmAutomaticRestart(fresh.Settings, fresh.IsValid, request.Id))
            {
                _policyDirty = true;
                SaveState();
                Wake();
                return;
            }
        }

        if (SystemClock.ShuttingDown || _systemShuttingDown)
        {
            _log.Info($"Restart {request.Id} not sent: Windows is already shutting down.", EventIds.RestartSkippedShutdownInProgress);
            return;
        }

        _restartInFlight = request.Id;
        SaveState();
        var message = $"{DisplayName()}: {request.Reason}";
        var (ok, error) = RestartExecutor.Restart(request, message);
        _log.Write(ok ? EventLevel.Information : EventLevel.Error,
            ok ? $"Restart {request.Id} sent to Windows ({request.Reason}; force apps: {request.ForceApplications}; install updates: {request.InstallUpdates})."
               : $"Restart {request.Id} failed: {error}", ok ? EventIds.RestartRequested : EventIds.RestartFailed);
        _engine.OnRestartRequestResult(_settings, ctx, request.Id, ok, error);
        if (!ok)
        {
            _restartInFlight = null;
        }

        SaveState();
        Wake();
    }

    private EvaluationContext BuildContext()
    {
        TimeZoneInfo.ClearCachedData();
        var now = DateTime.UtcNow;
        var biased = SystemClock.BiasedMs;
        var unbiased = SystemClock.UnbiasedMs;
        var kernelBoot = now - TimeSpan.FromMilliseconds(biased);
        if (_bootCache is not { } cache || now - cache.Utc > TimeSpan.FromMinutes(1) || Math.Abs((cache.KernelBoot - kernelBoot).TotalMinutes) > 2)
        {
            _bootCache = cache = (now, kernelBoot, _bootInspector.Observe(kernelBoot));
        }

        var sessions = WtsSessions.Enumerate();
        _sessions = sessions;
        var (onBattery, percent) = HostSignals.Power();
        var live = _clientSignals
            .Where(kv => now - kv.Value.Utc < ClientSignalLifetime && sessions.Any(s => s.SessionId == kv.Key))
            .Select(kv => kv.Value.Signals)
            .ToList();
        var signals = new ExceptionSignals
        {
            OnBattery = onBattery,
            BatteryPercent = percent,
            PresentationMode = live.Any(s => s.PresentationMode),
            FullScreen = live.Any(s => s.FullScreen),
            MeetingLikely = live.Any(s => s.MeetingLikely),
            RunningProcessNames = _settings.DeferDuringCriticalApps && _settings.CriticalProcessNames.Count > 0 ? HostSignals.ProcessNames() : [],
            WindowsInstallerBusy = HostSignals.WindowsInstallerBusy(),
        };

        var pending = PendingRestartInfo.None;
        if (_settings.DetectPendingRestart)
        {
            if (_pendingCache is not { } p || now - p.Utc > TimeSpan.FromMinutes(5))
            {
                _pendingCache = p = (now, PendingRestartDetector.Detect(m => _log.Verbose(m)));
            }

            pending = p.Value;
        }

        return new EvaluationContext
        {
            UtcNow = now,
            BiasedMs = biased,
            UnbiasedMs = unbiased,
            TimeZone = TimeZoneInfo.Local,
            Boot = cache.Value,
            Sessions = sessions,
            Signals = signals,
            Pending = pending,
            SystemShuttingDown = _systemShuttingDown || SystemClock.ShuttingDown,
            LastLogonUtc = _lastLogonUtc,
            PolicyValid = _policyValid,
        };
    }

    // ---------------------------------------------------------------- policy, logs, branding

    private void LoadPolicy()
    {
        _policyDirty = false;
        PolicyLoadResult result;
        try
        {
            result = PolicyLoader.Load(new RegistryPolicySource());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            _log.Error("Policy could not be read: " + ex.Message, EventIds.PolicyInvalid);
            result = PolicyLoader.Load(new Dictionary<string, object>());
            result = new PolicyLoadResult
            {
                Settings = result.Settings,
                Configured = result.Configured,
                Hash = result.Hash,
                Issues = [new PolicyIssue(PolicyIssueSeverity.Error, "(registry)", ex.Message)],
            };
        }

        var state = _engine.State;
        if (result.IsValid)
        {
            _settings = result.Settings;
            _policyValid = true;
            state.SaveLastKnownGood(result.Configured);
        }
        else
        {
            var lkg = state.LoadLastKnownGood();
            _settings = lkg ?? PolicySettings.Default;
            _policyValid = false;
        }

        ConfigureLogs();
        foreach (var issue in result.Issues)
        {
            _policyLog.Write(issue.Severity == PolicyIssueSeverity.Error ? EventLevel.Error : EventLevel.Warning, issue.ToString(), EventIds.PolicyInvalid);
        }

        if (result.Hash != _policyHash)
        {
            var first = _policyHash.Length == 0;
            _policyHash = result.Hash;
            if (state.PolicyHash != result.Hash)
            {
                state.PolicyChangedUtc = DateTime.UtcNow;
                state.PolicyHash = result.Hash;
            }

            _policyLog.Info($"Policy {(first ? "loaded" : "changed")}: {result.Configured.Count} configured values, hash {result.Hash[..Math.Min(16, result.Hash.Length)]}.",
                first ? EventIds.PolicyLoaded : EventIds.PolicyChanged);
            _brandingDirty = true;
        }

        if (!result.IsValid)
        {
            Log(new EngineEvent(EventIds.PolicyInvalid, EventLevel.Error,
                $"Policy is invalid ({result.Issues.Count(i => i.Severity == PolicyIssueSeverity.Error)} errors, see {ProductPaths.LogFiles.Policy}). " +
                (state.LastKnownGoodNumbers is null ? "No last-known-good policy: built-in defaults (audit) apply." : "The last-known-good policy is used for display; no automatic restart.")));
        }

        _ui = BuildUi();
    }

    private void ConfigureLogs()
    {
        var dir = _settings.LogLocation == LogLocation.IntuneLogsWithFallback && Directory.Exists(ProductPaths.IntuneLogs)
            ? ProductPaths.IntuneLogs
            : ProductPaths.LogsDir;
        var level = _settings.DiagnosticMode ? EventLevel.Verbose : (EventLevel)(int)_settings.LogLevel;
        foreach (var log in new[] { _log, _uiLog, _policyLog })
        {
            try
            {
                log.Configure(dir, level, _settings.MaxLogSizeMB, _settings.LogRetentionDays);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                log.Configure(ProductPaths.LogsDir, level, _settings.MaxLogSizeMB, _settings.LogRetentionDays);
            }
        }

        _eventLog.Enabled = _settings.EventLogEnabled;
    }

    private async Task RefreshBrandingAsync(CancellationToken ct)
    {
        _brandingDirty = false;
        PolicySettings settings;
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            settings = _settings;
        }
        finally
        {
            _gate.Release();
        }

        IReadOnlyList<ResolvedAsset> assets;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(60));
            assets = await new BrandingResolver(ProductPaths.CacheDir, _fetcher).ResolveAsync(settings, timeout.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or HttpRequestException or OperationCanceledException)
        {
            if (ct.IsCancellationRequested)
            {
                return;
            }

            _log.Warn("Branding could not be refreshed; built-in images are used: " + ex.Message, EventIds.BrandingInvalid);
            assets = [];
        }

        foreach (var a in assets.Where(a => a.Error is not null))
        {
            _log.Warn($"Branding {a.Asset} ({a.Source}): {a.Error} The built-in image is used.", EventIds.BrandingInvalid);
        }

        string? PathOf(BrandingAsset asset) => assets.FirstOrDefault(a => a.Asset == asset)?.CachePath;
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            _brandingFiles = (PathOf(BrandingAsset.Logo), PathOf(BrandingAsset.Banner), PathOf(BrandingAsset.Icon));
            _ui = BuildUi();
        }
        finally
        {
            _gate.Release();
        }
    }

    private UiPolicyDto BuildUi()
    {
        var p = _settings;
        return new UiPolicyDto
        {
            Language = p.Language.ToString(),
            CompanyName = p.CompanyName,
            DepartmentName = p.DepartmentName,
            ApplicationDisplayName = p.ApplicationDisplayName,
            LogoFile = _brandingFiles.Logo,
            BannerFile = _brandingFiles.Banner,
            IconFile = _brandingFiles.Icon,
            PrimaryColor = p.PrimaryColor,
            SecondaryColor = p.SecondaryColor,
            WarningColor = p.WarningColor,
            CriticalColor = p.CriticalColor,
            ThemeMode = p.ThemeMode.ToString(),
            SupportUrl = p.SupportUrl,
            SupportEmail = p.SupportEmail,
            SupportPhone = p.SupportPhone,
            NotificationTitle = p.NotificationTitle,
            WindowTitle = p.WindowTitle,
            InitialMessage = p.InitialMessage,
            WarningMessage = p.WarningMessage,
            CriticalMessage = p.CriticalMessage,
            FinalCountdownMessage = p.FinalCountdownMessage,
            FooterMessage = p.FooterMessage,
            RestartNowButtonText = p.RestartNowButtonText,
            SnoozeButtonText = p.SnoozeButtonText,
            ScheduleButtonText = p.ScheduleButtonText,
            SupportButtonText = p.SupportButtonText,
            NotificationMode = p.NotificationMode.ToString(),
            ToastEnabled = p.ToastEnabled,
            DialogEnabled = p.DialogEnabled,
            ToastFallback = p.ToastFallback.ToString(),
            DialogPosition = p.DialogPosition.ToString(),
            NotificationSound = p.NotificationSound.ToString(),
            NotificationPriority = p.NotificationPriority.ToString(),
            WindowCloseBehavior = p.WindowCloseBehavior.ToString(),
            FinalCountdownVisibility = p.FinalCountdownVisibility.ToString(),
            ShowCompanyName = p.ShowCompanyName,
            ShowUptime = p.ShowUptime,
            ShowDeadline = p.ShowDeadline,
            ShowRemainingSnoozes = p.ShowRemainingSnoozes,
            ShowSupportLink = p.ShowSupportLink,
            ShowProgressBar = p.ShowProgressBar,
            ConfirmRestartNow = p.ConfirmRestartNow,
            IgnoredNotificationTimeoutMinutes = p.IgnoredNotificationTimeoutMinutes,
            PreventDuplicateNotifications = p.PreventDuplicateNotifications,
            DeferDuringPresentation = p.DeferDuringPresentation,
            DeferDuringFullScreen = p.DeferDuringFullScreen,
            DeferDuringMeetings = p.DeferDuringMeetings,
            UiAutoRestore = p.UiAutoRestore,
            DiagnosticMode = p.DiagnosticMode,
        };
    }

    // ---------------------------------------------------------------- sessions and agents

    private bool SessionEligible(int sessionId)
    {
        var s = _sessions.FirstOrDefault(x => x.SessionId == sessionId);
        if (s is null || string.IsNullOrEmpty(s.UserName))
        {
            return false;
        }

        return _settings.SharedDeviceBehavior != SharedDeviceBehavior.NotifyConsoleOnly || s.IsConsole;
    }

    private static bool AgentNeeded(EngineDecision d) =>
        RebootEngine.IsInteractiveMode(d.Mode) &&
        d.State is not (EngineState.Disabled or EngineState.PolicyError or EngineState.AuditOnly) &&
        (d.Stage != Stage.None || d.ScheduledRestartUtc is not null);

    private void EnsureAgents(EngineDecision d)
    {
        if (!AgentNeeded(d) || _systemShuttingDown)
        {
            return;
        }

        if (!File.Exists(_agentPath))
        {
            _log.Error($"Agent not found: {_agentPath}. Run Repair.ps1.", EventIds.AgentLaunchFailed);
            return;
        }

        foreach (var s in _sessions.Where(s => SessionEligible(s.SessionId)))
        {
            var now = DateTime.UtcNow;
            if (_launchAttempts.TryGetValue(s.SessionId, out var last) && now - last < AgentRelaunchDelay)
            {
                continue;
            }

            try
            {
                if (UserProcessLauncher.IsAgentRunning(s.SessionId, _agentPath))
                {
                    continue;
                }

                _launchAttempts[s.SessionId] = now;
                var pid = UserProcessLauncher.Launch(s.SessionId, _agentPath);
                _log.Info($"Agent started in session {s.SessionId} ({s.UserName}), pid {pid}.", EventIds.AgentLaunched);
            }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or UnauthorizedAccessException)
            {
                _launchAttempts[s.SessionId] = now;
                _log.Warn($"Agent could not be started in session {s.SessionId}: {ex.Message}", EventIds.AgentLaunchFailed);
            }
        }
    }

    // ---------------------------------------------------------------- IPC

    private async Task<IpcResponse> HandleIpcAsync(IpcRequest req, ClientIdentity who, CancellationToken ct)
    {
        switch (req.Command)
        {
            case IpcCommand.GetStatus:
                return Ok(req, who);

            case IpcCommand.WaitForUpdate:
                var signal = Volatile.Read(ref _changed);
                if (Interlocked.Read(ref _statusVersion) <= req.LastSeq)
                {
                    await Task.WhenAny(signal.Task, Task.Delay(WaitForUpdateTimeout, ct)).ConfigureAwait(false);
                }

                return Ok(req, who);

            case IpcCommand.Reevaluate:
                if (!who.CanAdminister)
                {
                    return Deny(req, who, "Only administrators can request a re-evaluation.");
                }

                _policyDirty = true;
                _pendingCache = null;
                _bootCache = null;
                Wake();
                _log.Info($"Re-evaluation requested by {who}.");
                return Ok(req, who);

            case IpcCommand.Log:
                if (!who.CanAct)
                {
                    return Deny(req, who, "Only interactive users can write to the UI log.");
                }

                _uiLog.Write(Enum.Parse<EventLevel>(req.LogLevel!), $"[session {who.SessionId}] {req.LogMessage}");
                return Ok(req, who);

            case IpcCommand.ReportSignals:
                if (!who.CanAct)
                {
                    return Deny(req, who, "Only interactive users can report signals.");
                }

                var previous = _clientSignals.TryGetValue(who.SessionId, out var old) ? old.Signals : null;
                _clientSignals[who.SessionId] = (req.Signals!, DateTime.UtcNow);
                if (previous != req.Signals)
                {
                    Wake();
                }

                return Ok(req, who);
        }

        if (!who.CanAct || !SessionEligible(who.SessionId))
        {
            return Deny(req, who, "This session cannot act on the restart cycle.");
        }

        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var ctx = BuildContext();
            var actor = who.UserName;
            var result = req.Command switch
            {
                IpcCommand.Snooze => _engine.Snooze(_settings, ctx, req.SnoozeMinutes, actor),
                IpcCommand.RestartNow => _engine.RestartNow(_settings, ctx, actor),
                IpcCommand.ScheduleRestart => _engine.ScheduleRestart(_settings, ctx, req.ScheduleUtc!.Value, actor),
                IpcCommand.ReportNotification => _engine.ReportNotification(_settings, ctx, Enum.Parse<NotificationReport>(req.Report!), req.Channel!, actor),
                _ => throw new InvalidOperationException("Unexpected command."),
            };
            Apply(result.Decision, ctx);
            return new IpcResponse { RequestId = req.RequestId, Ok = result.Accepted, Code = result.Code.ToString(), Message = result.Message, Status = StatusFor(who) };
        }
        finally
        {
            _gate.Release();
        }
    }

    private IpcResponse Ok(IpcRequest req, ClientIdentity who) =>
        new() { RequestId = req.RequestId, Ok = true, Code = "Ok", Status = StatusFor(who) };

    private IpcResponse Deny(IpcRequest req, ClientIdentity who, string why)
    {
        _log.Warn($"IPC {req.Command} denied for {who}: {why}", EventIds.IpcRejected);
        return IpcResponse.Fail(req.RequestId, "Denied", why);
    }

    private StatusDto StatusFor(ClientIdentity who)
    {
        var d = _last;
        var version = Interlocked.Read(ref _statusVersion);
        if (d is null)
        {
            return new StatusDto { State = "Starting", StatusVersion = version, NowUtc = DateTime.UtcNow, AgentShouldExit = false, Ui = _ui };
        }

        var eligible = SessionEligible(who.SessionId);
        var needed = AgentNeeded(d);
        return new StatusDto
        {
            State = d.State.ToString(),
            Mode = d.Mode.ToString(),
            Stage = d.Stage.ToString(),
            CycleId = d.CycleId,
            NotificationSeq = d.NotificationSeq,
            StatusVersion = version,
            NotifyThisSession = eligible && needed,
            AgentShouldExit = !eligible || !needed,
            NowUtc = DateTime.UtcNow,
            UptimeMs = d.ElapsedMs,
            LastBootUtc = d.LastValidBootUtc,
            DeadlineUtc = d.DeadlineUtc,
            CountdownEndsUtc = d.CountdownEndsUtc,
            SnoozeUntilUtc = d.SnoozeUntilUtc,
            ScheduledRestartUtc = d.ScheduledRestartUtc,
            SnoozesUsed = d.SnoozesUsed,
            SnoozesRemaining = d.SnoozesRemaining,
            NextSnoozeMinutes = d.NextSnoozeMs is long ms ? (int)(ms / 60_000) : null,
            SnoozeOptionsMinutes = d.SnoozeOptionsMinutes,
            CanSnooze = d.CanSnooze,
            CanSchedule = d.CanSchedule,
            CanRestartNow = d.CanRestartNow,
            PendingUpdateRestart = d.PendingUpdateRestart,
            DeferralReason = d.DeferralReason,
            ProgressPercent = _settings.MaximumUptimeMs > 0 ? Math.Clamp(d.ElapsedMs * 100.0 / _settings.MaximumUptimeMs, 0, 100) : 0,
            Ui = _ui,
        };
    }

    // ---------------------------------------------------------------- helpers

    private void PublishStatus(EngineDecision d)
    {
        try
        {
            if (_settings.ComplianceReporting)
            {
                StatusPublisher.Publish(d, _policyValid, _policyHash, ProductVersion);
            }
            else
            {
                StatusPublisher.Remove();
            }

            if (_settings.DiagnosticMode)
            {
                var path = Path.Combine(ProductPaths.DiagnosticsDir, "last-decision.json");
                File.WriteAllText(path, JsonSerializer.Serialize(d with { Events = [] }, DiagnosticJson));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            _log.Warn("Status could not be published: " + ex.Message);
        }
    }

    private void SaveState()
    {
        try
        {
            _store.Save(_engine.State);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            _log.Error("State could not be saved: " + ex.Message, EventIds.StateRecovered);
        }
    }

    private void Log(EngineEvent e)
    {
        _log.Write(e.Level, e.Message, e.Id);
        _eventLog.Write(e);
    }

    private string DisplayName() =>
        string.IsNullOrWhiteSpace(_settings.ApplicationDisplayName) ? "Reboot Manager" : _settings.ApplicationDisplayName.Trim();

    private void Wake()
    {
        if (_wake.CurrentCount == 0)
        {
            _wake.Release();
        }
    }

    private static TaskCompletionSource<bool> NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
}
