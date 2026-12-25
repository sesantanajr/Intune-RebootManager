using System.Collections.Concurrent;
using System.ComponentModel;
using System.Globalization;
using System.Net.Http;
using System.ServiceProcess;
using System.Text.Json;
using System.Text.Json.Serialization;
using RebootManager.Core.Branding;
using RebootManager.Core.Engine;
using RebootManager.Core.Localization;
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
    private static readonly string ProductVersion = typeof(RebootWorker).Assembly.GetName().Version?.ToString(3) ?? "";
    private static readonly TimeSpan WaitForUpdateTimeout = TimeSpan.FromSeconds(25);
    private static readonly TimeSpan ClientSignalLifetime = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan AgentRelaunchDelay = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan BootSettleTime = TimeSpan.FromMinutes(5);

    private static readonly TimeSpan PendingLifetime = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan CleanupInterval = TimeSpan.FromHours(12);

    /// <summary>Group Policy deletes every value and writes it again, Intune sends one after the other: a policy that has just changed may
    /// be half of one. It is used, and restarts the computer, when it has stayed the same for this time.</summary>
    private static readonly TimeSpan PolicySettleTime = TimeSpan.FromSeconds(10);

    /// <summary>How long an evaluation waits for the Windows Update Agent, which can take minutes or never answer.</summary>
    private static readonly TimeSpan PendingPatience = TimeSpan.FromSeconds(5);

    /// <summary>How long a click waits for its turn. The agent waits longer (AgentController.ActAsync): what it calls failed never happens later.</summary>
    private static readonly TimeSpan ActionPatience = TimeSpan.FromSeconds(10);

    /// <summary>An agent asks for the status at least every <see cref="WaitForUpdateTimeout"/>; after this time without a question there is none.</summary>
    private static readonly TimeSpan AgentSilence = TimeSpan.FromSeconds(60);

    /// <summary>One object, because the pipe reads it while the next evaluation replaces it.</summary>
    private sealed record Evaluation(EngineDecision Decision, DateTime Utc);

    /// <summary>Evaluations that may fail in a row before the process ends and the service control manager starts a new one.</summary>
    private const int MaxConsecutiveFailures = 5;
    private static readonly JsonSerializerOptions DiagnosticJson = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly SemaphoreSlim _wake = new(0, int.MaxValue);
    private readonly CmTraceLog _log;
    private readonly CmTraceLog _uiLog;
    private readonly CmTraceLog _policyLog;
    private readonly ServiceEnvironment _env;
    private readonly RemoteFetcher _fetcher = new();
    private readonly ConcurrentDictionary<int, (ClientSignals Signals, TimeSpan At)> _clientSignals = new();
    private readonly ConcurrentDictionary<int, TimeSpan> _launchAttempts = new();
    private readonly ConcurrentDictionary<int, long> _agentContactMs = new();
    private readonly HashSet<int> _announced = [];
    private long _evaluations;
    private readonly string _agentPath = Path.Combine(AppContext.BaseDirectory, ProductPaths.AgentExeName);

    private StateStore _store = null!;
    private RebootEngine _engine = null!;
    private PolicySettings _settings = PolicySettings.Default;
    private bool _policyValid = true;
    private string _policyHash = "";
    private string? _policyFingerprint;
    private (string Fingerprint, long SinceMs)? _newPolicy;
    private string? _toastName;
    private volatile bool _brandingDirty = true;
    private TimeSpan? _brandingRetry;
    private int _brandingFailures;
    private UiPolicyDto _ui = new();
    private (string? Logo, string? Banner, string? Icon) _brandingFiles;
    private Evaluation? _last;
    private string _lastStatusKey = "";
    private long _statusVersion;
    private TaskCompletionSource<bool> _changed = NewSignal();
    private IReadOnlyList<SessionInfo> _sessions = [];
    private long _lastLogonTicks;
    private Guid? _restartInFlight;
    private (BootObservation Value, long ReadMs, long SleptMs)? _boot;
    private volatile bool _bootDirty;
    private volatile bool _pendingDirty;
    private (TimeSpan At, PendingRestartInfo Value)? _pending;
    private Task<PendingRestartInfo>? _pendingQuery;
    private TimeSpan? _lastCleanup;
    private volatile bool _systemShuttingDown;

    public RebootWorker(ServiceEnvironment? environment = null)
    {
        _env = environment ?? new ServiceEnvironment();
        _env.EnsureDataFolders();
        _log = new CmTraceLog(ProductPaths.LogsDir, ProductPaths.LogFiles.Service, "RebootManager.Service");
        _uiLog = new CmTraceLog(ProductPaths.LogsDir, ProductPaths.LogFiles.UI, "RebootManager.UI");
        _policyLog = new CmTraceLog(ProductPaths.LogsDir, ProductPaths.LogFiles.Policy, "RebootManager.Policy");
    }

    /// <summary>Passes of the main loop since the start, failed ones included.</summary>
    internal long Evaluations => Interlocked.Read(ref _evaluations);

    /// <summary>Time since the start of Windows, sleep included. Nobody can set it, unlike the clock.</summary>
    private TimeSpan Running => TimeSpan.FromMilliseconds(_env.BiasedMs);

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

        var limiter = new RateLimiter(() => _settings.IpcMaxRequestsPerMinute, () => Running);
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
        })
        { PipeName = _env.PipeName, ServerSid = _env.PipeOwner };
        var pipeTask = Task.Run(() => server.RunAsync(stoppingToken), CancellationToken.None);
        using var watcher = new PolicyChangeWatcher(Wake, m => _log.Warn(m));
        watcher.Start();

        var failures = 0;
        while (!stoppingToken.IsCancellationRequested)
        {
            TimeSpan next;
            try
            {
                if (_brandingDirty || _brandingRetry <= Running)
                {
                    await RefreshBrandingAsync(stoppingToken).ConfigureAwait(false);
                }

                await RefreshPendingAsync(stoppingToken).ConfigureAwait(false);
                next = await EvaluateAsync(stoppingToken).ConfigureAwait(false);
                failures = 0;
            }
            catch (Exception) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex) when (++failures < MaxConsecutiveFailures)
            {
                // One bad evaluation must not leave the device without the service.
                next = TimeSpan.FromSeconds(30 * failures);
                Log(new EngineEvent(EventIds.ServiceError, EventLevel.Error, $"Evaluation failed ({failures} of {MaxConsecutiveFailures}), next attempt in {next.TotalSeconds:F0} s: {ex}"));
            }
            catch (Exception ex)
            {
                Log(new EngineEvent(EventIds.ServiceError, EventLevel.Error, $"Evaluation failed {failures} times in a row; the service restarts: {ex}"));
                throw;
            }

            Interlocked.Increment(ref _evaluations);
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
            Interlocked.Exchange(ref _lastLogonTicks, _env.UtcNow.Ticks);
        }

        if (reason == SessionChangeReason.SessionLogoff)
        {
            _clientSignals.TryRemove(sessionId, out _);
            _launchAttempts.TryRemove(sessionId, out _);
            _agentContactMs.TryRemove(sessionId, out _);
        }

        _log.Verbose($"Session {sessionId}: {reason}.");
        Wake();
    }

    public void OnPowerEvent(PowerBroadcastStatus status)
    {
        if (status is PowerBroadcastStatus.ResumeAutomatic or PowerBroadcastStatus.ResumeSuspend or PowerBroadcastStatus.PowerStatusChange)
        {
            _bootDirty = true;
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
            _engine.ForgetFailedRestarts();
        }

        state.ProductVersion = ProductVersion;
    }

    private async Task<TimeSpan> EvaluateAsync(CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            return EvaluateLocked();
        }
        finally
        {
            _gate.Release();
        }
    }

    private TimeSpan EvaluateLocked()
    {
        LoadPolicy(); // at every evaluation: a missed change notification only delays a new policy by one interval
        var ctx = BuildContext();
        var decision = _engine.Evaluate(_settings, ctx);
        Apply(decision, ctx);
        if (_lastCleanup is not { } cleanup || Running - cleanup > CleanupInterval)
        {
            _lastCleanup = Running;
            _log.CleanupArchives();
            _uiLog.CleanupArchives();
            _policyLog.CleanupArchives();
        }

        var interval = _newPolicy is null ? TimeSpan.FromMinutes(_settings.EvaluationIntervalMinutes) : PolicySettleTime;
        var next = decision.NextEvaluation > TimeSpan.Zero && decision.NextEvaluation < interval ? decision.NextEvaluation : interval;
        return next < TimeSpan.FromSeconds(5) ? TimeSpan.FromSeconds(5) : next;
    }

    /// <summary>Logs and persists a decision, executes an authorized restart, publishes the result and keeps the agents running.</summary>
    /// <param name="d">Decision of the engine.</param>
    /// <param name="ctx">Inputs of the decision.</param>
    /// <param name="requestedBy">Session of the user who asked for the action, if any.</param>
    /// <returns>Why Windows did not accept an authorized restart, or null.</returns>
    private string? Apply(EngineDecision d, EvaluationContext ctx, int? requestedBy = null)
    {
        foreach (var e in d.Events)
        {
            Log(e);
        }

        SaveState();
        if (d.Restart is not null && ExecuteRestart(d.Restart, ctx, d.Restart.UserInitiated ? requestedBy : null) is string refusal)
        {
            // Published is the situation after the refusal: agents take a restart that began and ended for one that an application blocked.
            Apply(_engine.Evaluate(_settings, ctx), ctx);
            return refusal;
        }

        if (d.DeferralReason is { } wait && wait != _last?.Decision.DeferralReason && !wait.StartsWith("Exception:", StringComparison.Ordinal))
        {
            _log.Info($"The automatic restart waits: {wait}."); // for exceptions the engine has an event
        }

        _last = new Evaluation(d, ctx.UtcNow);
        PublishStatus(d);
        var key = string.Join("|", d.State, d.Mode, d.Stage, d.CycleId, d.NotificationSeq, d.DeadlineUtc, d.SnoozesUsed, d.SnoozeUntilUtc,
            d.CountdownEndsUtc, d.ScheduledRestartUtc, d.CanSnooze, d.CanSchedule, d.CanCancelSchedule, d.CanRestartNow, d.DeferralReason, d.PendingUpdateRestart,
            _policyHash, _ui.LogoFile, _ui.BannerFile, _ui.IconFile, _sessions.Count, d.ElapsedMs / 60_000);
        if (key != _lastStatusKey)
        {
            _lastStatusKey = key;
            Interlocked.Increment(ref _statusVersion);
            Interlocked.Exchange(ref _changed, NewSignal()).TrySetResult(true);
        }

        EnsureAgents(d);
        AnnounceCountdown(d, ctx);
        return null;
    }

    private string? ExecuteRestart(RestartRequest request, EvaluationContext ctx, int? requestedBy)
    {
        if (_restartInFlight == request.Id)
        {
            return null;
        }

        if (_env.ShuttingDown || _systemShuttingDown)
        {
            _log.Info($"Restart {request.Id} not sent: Windows is already shutting down.", EventIds.RestartSkippedShutdownInProgress);
            return null;
        }

        _restartInFlight = request.Id;
        SaveState();
        var session = requestedBy ?? _sessions.OrderByDescending(s => s.IsConsole && s.IsActive).ThenByDescending(s => s.IsActive).FirstOrDefault()?.SessionId;
        var outcome = _env.Restart(request, $"{DisplayName()}: {request.Reason}", session);
        var error = outcome.Accepted ? null : $"{new Win32Exception(outcome.Error).Message} ({outcome.Error})";
        _log.Write(outcome.Accepted ? EventLevel.Information : EventLevel.Error,
            $"Restart {request.Id} ({request.Reason}): {(error is not null ? "not accepted, " + error : outcome.AlreadyUnderWay ? "Windows already has a restart under way" : "sent to Windows")}. Calls: {outcome.Trace}.",
            outcome.Accepted ? EventIds.RestartRequested : EventIds.RestartFailed);
        _engine.OnRestartRequestResult(_settings, ctx, request.Id, outcome.Accepted, error, temporary: outcome.Error == WindowsError.ShutdownIsScheduled);
        if (!outcome.Accepted)
        {
            _restartInFlight = null;
        }

        SaveState();
        Wake();
        return error;
    }

    /// <summary>The boot events only change while Windows starts and when it comes back from hibernation or Fast Startup.</summary>
    private BootObservation ObserveBoot(DateTime now, long biasedMs, long unbiasedMs)
    {
        var slept = biasedMs - unbiasedMs;
        var fresh = _boot is { } b && !_bootDirty && Math.Abs(slept - b.SleptMs) < 5_000 &&
            (biasedMs - b.ReadMs < 60_000 || (b.Value.Available && biasedMs > BootSettleTime.TotalMilliseconds));
        if (!fresh)
        {
            _bootDirty = false;
            _boot = (_env.ObserveBoot(now - TimeSpan.FromMilliseconds(biasedMs), m => _log.Warn(m)), biasedMs, slept);
        }

        return _boot!.Value.Value;
    }

    /// <summary>Asks Windows about updates that wait for a restart. This happens outside of the lock and an evaluation waits only a moment for it:
    /// an answer that comes later brings the next evaluation, and until then the previous one counts.</summary>
    private async Task RefreshPendingAsync(CancellationToken ct)
    {
        if (_pendingQuery is null)
        {
            if (!_settings.DetectPendingRestart || (!_pendingDirty && _pending is { } known && Running - known.At <= PendingLifetime))
            {
                return;
            }

            _pendingDirty = false;
            _pendingQuery = Task.Run(() => _env.PendingRestart(m => _log.Verbose(m)), CancellationToken.None);
            await Task.WhenAny(_pendingQuery, Task.Delay(PendingPatience, ct)).ConfigureAwait(false);
            if (!_pendingQuery.IsCompleted)
            {
                _ = _pendingQuery.ContinueWith(_ => Wake(), TaskScheduler.Default);
            }
        }

        if (_pendingQuery is { IsCompleted: true } query)
        {
            _pendingQuery = null;
            var found = await query.ConfigureAwait(false);
            if (Signs(found) is var signs && signs != Signs(_pending?.Value ?? PendingRestartInfo.None))
            {
                _log.Info($"Signs of an update that waits for a restart: {signs}.");
            }

            _pending = (Running, found);
        }

        static string Signs(PendingRestartInfo p) =>
            (p.Sources.Count > 0 ? string.Join(", ", p.Sources) : p.Known ? "none" : "unknown") +
            (p.Heuristics.Count > 0 ? $" (not counted: {string.Join(", ", p.Heuristics)})" : "");
    }

    private EvaluationContext BuildContext()
    {
        TimeZoneInfo.ClearCachedData();
        var now = _env.UtcNow;
        var biased = _env.BiasedMs;
        var unbiased = _env.UnbiasedMs;
        var list = _env.Sessions();
        // People whom Windows did not name this time are still there until it gives a complete answer.
        var sessions = list.Complete ? list.Sessions : [.. list.Sessions, .. _sessions.Where(s => list.Sessions.All(x => x.SessionId != s.SessionId))];
        _sessions = sessions;
        var (onBattery, percent) = _env.Power();
        var running = Running;
        var live = _clientSignals
            .Where(kv => running - kv.Value.At < ClientSignalLifetime && sessions.Any(s => s.SessionId == kv.Key))
            .Select(kv => kv.Value.Signals)
            .ToList();
        var signals = new ExceptionSignals
        {
            OnBattery = onBattery,
            BatteryPercent = percent,
            PresentationMode = live.Any(s => s.PresentationMode),
            FullScreen = live.Any(s => s.FullScreen),
            MeetingLikely = live.Any(s => s.MeetingLikely),
            RunningProcessNames = _settings.DeferDuringCriticalApps && _settings.CriticalProcessNames.Count > 0 ? _env.ProcessNames() : [],
            WindowsInstallerBusy = _env.WindowsInstallerBusy(),
        };

        var logon = Interlocked.Read(ref _lastLogonTicks);
        return new EvaluationContext
        {
            UtcNow = now,
            BiasedMs = biased,
            UnbiasedMs = unbiased,
            KernelSessionId = _env.KernelSessionId(m => _log.Verbose(m)),
            TimeZone = TimeZoneInfo.Local,
            Boot = ObserveBoot(now, biased, unbiased),
            Sessions = sessions,
            SessionsKnown = list.Complete,
            Signals = signals,
            Pending = _pending?.Value ?? PendingRestartInfo.Unknown,
            SystemShuttingDown = _systemShuttingDown || _env.ShuttingDown,
            LastLogonUtc = logon == 0 ? null : new DateTime(logon, DateTimeKind.Utc),
            PolicyValid = _policyValid,
            PolicySettled = _newPolicy is null,
        };
    }

    // ---------------------------------------------------------------- policy, logs, branding

    /// <summary>Reads the policy. One that has changed replaces the one in use after <see cref="PolicySettleTime"/>; only when the service
    /// starts there is no other to use.</summary>
    private void LoadPolicy()
    {
        var result = PolicyLoader.Load(_env.PolicySource);
        var fingerprint = result.Hash + "\n" + string.Join("\n", result.Issues);
        var state = _engine.State;
        var first = _policyFingerprint is null;
        var now = _env.UnbiasedMs; // whoever writes the policy sleeps with the computer
        if (_newPolicy?.Fingerprint != fingerprint)
        {
            _newPolicy = (first ? state.PolicyHash == result.Hash : _policyFingerprint == fingerprint) ? null : (fingerprint, now);
        }
        else if (now - _newPolicy.Value.SinceMs >= PolicySettleTime.TotalMilliseconds)
        {
            _newPolicy = null;
        }

        if (_newPolicy is null && state.PolicyHash != result.Hash)
        {
            // Not earlier: a service that starts again at once would take half a policy for the one that was in use before.
            state.PolicyHash = result.Hash;
            state.PolicyChangedUtc = _env.UtcNow;
        }

        if (fingerprint == _policyFingerprint || (!first && _newPolicy is not null))
        {
            return;
        }

        _policyFingerprint = fingerprint;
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
            _policyHash = result.Hash;
            _policyLog.Info($"Policy {(first ? "loaded" : "changed")}: {result.Configured.Count} configured values, hash {result.Hash[..Math.Min(16, result.Hash.Length)]}.",
                first ? EventIds.PolicyLoaded : EventIds.PolicyChanged);
            _brandingDirty = true;
            if (!first)
            {
                Wake(); // the next pass begins with what this policy needs: its images and the updates that wait for a restart
            }
        }

        if (!result.IsValid)
        {
            Log(new EngineEvent(EventIds.PolicyInvalid, EventLevel.Error,
                $"Policy is invalid ({result.Issues.Count(i => i.Severity == PolicyIssueSeverity.Error)} errors, see {ProductPaths.LogFiles.Policy}). " +
                (state.LastKnownGoodNumbers is null ? "There was no valid policy before: the defaults (audit) apply." : "The reminders go on with the last valid policy; no automatic restart.")));
        }

        _ui = BuildUi();
        if (_toastName != DisplayName())
        {
            _toastName = DisplayName();
            _env.EnsureToastShortcut(_toastName, _agentPath, m => _log.Info(m));
        }
    }

    private void ConfigureLogs()
    {
        var dir = _settings.LogLocation == LogLocation.IntuneLogsWithFallback && Directory.Exists(ProductPaths.IntuneLogs)
            ? ProductPaths.IntuneLogs
            : ProductPaths.LogsDir;
        var level = _settings.DiagnosticMode ? EventLevel.Verbose : (EventLevel)(int)_settings.LogLevel;
        foreach (var log in new[] { _log, _uiLog, _policyLog })
        {
            log.Configure(dir, level, _settings.MaxLogSizeMB, _settings.LogRetentionDays);
        }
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
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.Warn("Branding could not be refreshed; built-in images are used: " + ex.Message, EventIds.BrandingInvalid);
            assets = [];
        }

        ct.ThrowIfCancellationRequested();
        _brandingFailures = assets.Any(a => a.Retry) ? _brandingFailures + 1 : 0;
        var retry = TimeSpan.FromMinutes(15 * Math.Pow(2, Math.Clamp(_brandingFailures - 1, 0, 4))); // 15 min, doubling up to 4 h
        _brandingRetry = _brandingFailures > 0 ? Running + retry : null;
        foreach (var a in assets.Where(a => a.Error is not null))
        {
            _log.Warn($"Branding {a.Asset}: {a.Error} {(a.CachePath is null ? "The built-in image is used." : "The last downloaded image is used.")}{(a.Retry ? $" Next attempt in {retry.TotalMinutes:F0} min." : "")}", EventIds.BrandingInvalid);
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
            SupportUrl = p.ShownSupportUrl,
            SupportEmail = p.ShownSupportEmail,
            SupportPhone = p.ShownSupportPhone,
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

    /// <summary>Also with an invalid policy: the reminders of the last valid one go on.</summary>
    private static bool AgentNeeded(EngineDecision d) =>
        RebootEngine.IsInteractiveMode(d.Mode) && (d.Stage != Stage.None || d.ScheduledRestartUtc is not null);

    private void EnsureAgents(EngineDecision d)
    {
        // Once Windows has accepted a restart it ends the agents; a new one would be a program started in a session that is closing.
        if (!AgentNeeded(d) || _systemShuttingDown || d.State == EngineState.RestartInitiated)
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
            var now = Running;
            if (_launchAttempts.TryGetValue(s.SessionId, out var last) && now - last < AgentRelaunchDelay)
            {
                continue;
            }

            try
            {
                if (_env.IsAgentRunning(s.SessionId, _agentPath))
                {
                    continue;
                }

                _launchAttempts[s.SessionId] = now;
                var pid = _env.LaunchAgent(s.SessionId, _agentPath);
                _log.Info($"Agent started in session {s.SessionId} ({s.UserName}), pid {pid}.", EventIds.AgentLaunched);
            }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or UnauthorizedAccessException)
            {
                _launchAttempts[s.SessionId] = now;
                _log.Warn($"Agent could not be started in session {s.SessionId}: {ex.Message}", EventIds.AgentLaunchFailed);
            }
        }
    }

    /// <summary>Nobody loses work without a warning: where no agent answers (blocked, damaged or ended), Windows itself tells the user when
    /// the computer restarts. Once per countdown.</summary>
    private void AnnounceCountdown(EngineDecision d, EvaluationContext ctx)
    {
        if (d.State != EngineState.FinalWarning || d.CountdownEndsUtc is not DateTime ends)
        {
            _announced.Clear();
            return;
        }

        var now = _env.UnbiasedMs; // an agent does not ask while the computer sleeps
        var running = d.ElapsedMs - (_engine.State.Cycle?.CountdownStartedElapsedMs ?? d.ElapsedMs);
        var audience = _sessions.Where(s => SessionEligible(s.SessionId)).ToList();
        if (audience.Count == 0 && !ctx.SessionsKnown)
        {
            audience.Add(new SessionInfo(_env.ConsoleSessionId(), "unknown user", true, false, false, true)); // somebody may be there: Windows does not tell
        }

        foreach (var s in audience.Where(s => !_announced.Contains(s.SessionId)))
        {
            var silent = now - _agentContactMs.GetOrAdd(s.SessionId, now);
            if (Math.Min(silent, running) < AgentSilence.TotalMilliseconds)
            {
                continue;
            }

            _announced.Add(s.SessionId);
            var language = UiText.ResolveLanguage(_settings.Language.ToString(), CultureInfo.CurrentUICulture);
            var shown = _env.ShowMessage(s.SessionId, DisplayName(), UiText.Format("Message.Announcement", language, UiText.DateTimeShort(ends, language, ctx.TimeZone)), ends - ctx.UtcNow);
            Log(new EngineEvent(EventIds.AgentLaunchFailed, EventLevel.Warning,
                $"No agent answers in session {s.SessionId} ({s.UserName}) during the final countdown. {(shown ? "Windows shows the time of the restart instead." : "Windows could not show the time of the restart either.")}"));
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
                _agentContactMs[who.SessionId] = _env.UnbiasedMs;
                var signal = Volatile.Read(ref _changed);
                if (Interlocked.Read(ref _statusVersion) <= req.LastSeq)
                {
                    await Task.WhenAny(signal.Task, Task.Delay(WaitForUpdateTimeout, ct)).ConfigureAwait(false);
                    _agentContactMs[who.SessionId] = _env.UnbiasedMs;
                }

                return Ok(req, who);

            case IpcCommand.Reevaluate:
                if (!who.CanAdminister)
                {
                    return Deny(req, who, "Only administrators can request a re-evaluation.");
                }

                _pendingDirty = true;
                _bootDirty = true;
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
                _clientSignals[who.SessionId] = (req.Signals!, Running);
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

        if (!await _gate.WaitAsync(ActionPatience, ct).ConfigureAwait(false))
        {
            _log.Warn($"IPC {req.Command} of {who} not carried out: the service was busy for {ActionPatience.TotalSeconds:F0} s.", EventIds.IpcRejected);
            return IpcResponse.Fail(req.RequestId, "Busy", "The service is busy.");
        }

        try
        {
            LoadPolicy();
            var ctx = BuildContext();
            var actor = who.UserName;
            var result = req.Command switch
            {
                IpcCommand.Snooze => _engine.Snooze(_settings, ctx, req.SnoozeMinutes, actor),
                IpcCommand.RestartNow => _engine.RestartNow(_settings, ctx, actor),
                IpcCommand.ScheduleRestart => _engine.ScheduleRestart(_settings, ctx, req.ScheduleUtc!.Value, actor),
                IpcCommand.CancelSchedule => _engine.CancelSchedule(_settings, ctx, actor),
                IpcCommand.ReportNotification => _engine.ReportNotification(_settings, ctx, Enum.Parse<NotificationReport>(req.Report!), req.Channel!, actor),
                _ => throw new InvalidOperationException("Unexpected command."),
            };
            var refusal = Apply(result.Decision, ctx, who.SessionId);
            Wake(); // the action may have changed when the next evaluation is due
            return refusal is null || req.Command != IpcCommand.RestartNow
                ? new IpcResponse { RequestId = req.RequestId, Ok = result.Accepted, Code = result.Code.ToString(), Message = result.Message, Status = StatusFor(who) }
                : new IpcResponse { RequestId = req.RequestId, Ok = false, Code = IpcResponse.RestartRefused, Message = refusal, Status = StatusFor(who) };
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
        var last = _last;
        var version = Interlocked.Read(ref _statusVersion);
        if (last is null)
        {
            return new StatusDto { ServiceVersion = ProductVersion, State = "Starting", PolicyValid = _policyValid, StatusVersion = version, NowUtc = _env.UtcNow, AgentShouldExit = false, Ui = _ui };
        }

        var d = last.Decision;
        var eligible = SessionEligible(who.SessionId);
        var needed = AgentNeeded(d);
        return new StatusDto
        {
            ServiceVersion = ProductVersion,
            LastEvaluationUtc = last.Utc,
            State = d.State.ToString(),
            Mode = d.Mode.ToString(),
            Stage = d.Stage.ToString(),
            Compliance = d.Compliance.ToString(),
            PolicyValid = _policyValid,
            CycleId = d.CycleId,
            NotificationSeq = d.NotificationSeq,
            StatusVersion = version,
            NotifyThisSession = eligible && needed,
            AgentShouldExit = !eligible || !needed,
            NowUtc = _env.UtcNow,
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
            CanCancelSchedule = d.CanCancelSchedule,
            CanRestartNow = d.CanRestartNow,
            OtherUsersSignedIn = _sessions.Any(s => s.SessionId != who.SessionId),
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
                _env.PublishStatus(d, _policyValid, _policyHash, ProductVersion);
            }
            else
            {
                _env.RemoveStatus();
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
        if (_settings.EventLogEnabled)
        {
            _env.WriteEvent(e);
        }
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
