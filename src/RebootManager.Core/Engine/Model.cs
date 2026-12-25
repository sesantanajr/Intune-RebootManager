namespace RebootManager.Core.Engine;

/// <summary>States of the deterministic state machine.</summary>
public enum EngineState
{
    Disabled,
    Monitoring,
    Warning,
    Snoozed,
    DeferredByException,
    FinalWarning,
    RestartPending,
    RestartInitiated,
    RestartCompleted,
    PolicyError,
    Recovery,
    AuditOnly,
}

/// <summary>Effective behavior after combining Enabled, AuditMode, ManagementMode, MandatoryRestart and RestartBehavior.</summary>
public enum EffectiveMode
{
    Disabled,
    AuditOnly,
    NotifyOnly,
    GracefulRestart,
    MandatoryRestart,
    ForceRestartAfterCountdown,
}

/// <summary>Visual stage of a reminder.</summary>
public enum Stage
{
    None,
    Normal,
    Warning,
    Critical,
    FinalCountdown,
}

public enum ShutdownKind
{
    Unknown,
    Restart,
    PowerOff,
    Unexpected,
}

public enum BootKind
{
    FirstObservation,
    StateRecovery,
    ColdBootAfterRestart,
    ColdBootAfterShutdown,
    ColdBootUnexpected,
    ColdBootUnknownCause,
    HybridBoot,
}

public enum ComplianceStatus
{
    Compliant,
    WarningPeriod,
    Overdue,
    NotEvaluated,
}

public enum NotificationReport
{
    Shown,
    Failed,
    Closed,
    Ignored,
}

/// <summary>Stable event identifiers (Windows Application log, source Jornada365-RebootManager, and log files).</summary>
public static class EventIds
{
    public const int ServiceStarted = 1000;
    public const int ServiceStopped = 1001;
    public const int ServiceError = 1002;
    public const int BootValidated = 1010;
    public const int BootNotAccepted = 1011;
    public const int ClockChanged = 1012;
    public const int ResumeDetected = 1013;
    public const int LogonGraceApplied = 1014;
    public const int PolicyLoaded = 1100;
    public const int PolicyInvalid = 1101;
    public const int PolicyChanged = 1102;
    public const int ModeChanged = 1103;
    public const int WarningThresholdReached = 1200;
    public const int NotificationShown = 1201;
    public const int NotificationFailed = 1202;
    public const int NotificationClosed = 1203;
    public const int NotificationIgnored = 1204;
    public const int SnoozeRequested = 1300;
    public const int SnoozeGranted = 1301;
    public const int SnoozeRejected = 1302;
    public const int RestartScheduledByUser = 1303;
    public const int ScheduleCancelled = 1304;
    public const int ExceptionApplied = 1400;
    public const int ExceptionBudgetExhausted = 1401;
    public const int DeadlineReached = 1500;
    public const int CountdownStarted = 1501;
    public const int CountdownCancelled = 1502;
    public const int RestartRequested = 1600;
    public const int RestartConfirmed = 1601;
    public const int RestartFailed = 1602;
    public const int RebootLoopProtection = 1603;
    public const int RestartSkippedShutdownInProgress = 1604;
    public const int StateRecovered = 1700;
    public const int ApplicationUpdated = 1800;
    public const int BootInconclusive = 1900;
    public const int IpcRejected = 2000;
    public const int AgentLaunched = 2100;
    public const int AgentLaunchFailed = 2101;
    public const int BrandingInvalid = 2200;
}

public enum EventLevel
{
    Error,
    Warning,
    Information,
    Verbose,
}

public sealed record EngineEvent(int Id, EventLevel Level, string Message);

public sealed record SessionInfo(int SessionId, string UserName, bool IsConsole, bool IsRemote, bool IsLocked, bool IsActive);

/// <summary>Conditions that can defer the final countdown. Collected by the service (processes, power, sessions)
/// and by the user agents (presentation, full screen, microphone/camera usage).</summary>
public sealed record ExceptionSignals
{
    public bool PresentationMode { get; init; }
    public bool FullScreen { get; init; }
    public bool MeetingLikely { get; init; }
    public bool OnBattery { get; init; }
    public int? BatteryPercent { get; init; }
    public IReadOnlyCollection<string> RunningProcessNames { get; init; } = [];
    public bool WindowsInstallerBusy { get; init; }
    public static ExceptionSignals None { get; } = new();
}

/// <param name="Required">Updates of Windows wait for a restart.</param>
/// <param name="Sources">Signs that say so.</param>
/// <param name="Heuristics">Signs that prove nothing. They are only logged.</param>
/// <param name="Known">False when Windows did not answer: what was known before still counts.</param>
public sealed record PendingRestartInfo(bool Required, IReadOnlyList<string> Sources, IReadOnlyList<string> Heuristics, bool Known = true)
{
    public static PendingRestartInfo None { get; } = new(false, [], []);
    public static PendingRestartInfo Unknown { get; } = new(false, [], [], Known: false);
}

/// <summary>Boot information gathered by the platform at evaluation time.</summary>
public sealed record BootObservation
{
    /// <summary>False when the platform could not read the boot information: no automatic restart is started.</summary>
    public bool Available { get; init; } = true;

    /// <summary>Kind of the shutdown that preceded the current kernel boot (User32 1074 / Kernel-Power 41 / EventLog 6008).</summary>
    public ShutdownKind PreviousShutdown { get; init; } = ShutdownKind.Unknown;

    /// <summary>Most recent Fast Startup boot of the current kernel session (Kernel-Boot 27, boot type 0x1).</summary>
    public DateTime? LastHybridBootUtc { get; init; }

    /// <summary>Most recent resume from hibernation (Kernel-Boot 27, boot type 0x2).</summary>
    public DateTime? LastHibernateResumeUtc { get; init; }

    public static BootObservation Unknown { get; } = new();
}

/// <summary>Inputs of one evaluation. Every time value comes from here: the engine never reads the system clock.</summary>
public sealed record EvaluationContext
{
    public required DateTime UtcNow { get; init; }

    /// <summary>Milliseconds since kernel start, including sleep and hibernation (GetTickCount64).</summary>
    public required long BiasedMs { get; init; }

    /// <summary>Milliseconds since kernel start excluding sleep and hibernation (QueryUnbiasedInterruptTime).</summary>
    public required long UnbiasedMs { get; init; }

    /// <summary>Identity of the running kernel, kept where it disappears when the kernel stops (volatile registry key).
    /// Null when it is not available: the clocks decide then.</summary>
    public string? KernelSessionId { get; init; }

    public TimeZoneInfo TimeZone { get; init; } = TimeZoneInfo.Utc;
    public BootObservation Boot { get; init; } = BootObservation.Unknown;
    public IReadOnlyList<SessionInfo> Sessions { get; init; } = [];

    /// <summary>False while the policy changes: what is in use may no longer be wanted, so nothing restarts by itself.</summary>
    public bool PolicySettled { get; init; } = true;

    /// <summary>False when Windows did not tell who is signed in: somebody may be working.</summary>
    public bool SessionsKnown { get; init; } = true;
    public ExceptionSignals Signals { get; init; } = ExceptionSignals.None;
    public PendingRestartInfo Pending { get; init; } = PendingRestartInfo.None;
    public bool SystemShuttingDown { get; init; }

    /// <summary>Most recent interactive logon observed by the service.</summary>
    public DateTime? LastLogonUtc { get; init; }

    /// <summary>False when the current policy is invalid; the settings given to the engine are then the last known good ones.</summary>
    public bool PolicyValid { get; init; } = true;
}

/// <param name="Id">Identity of the request in the state and in the logs.</param>
/// <param name="UserInitiated">A user asked for this restart, now or for this time.</param>
/// <param name="ForceApplications">Applications are closed without a question.</param>
/// <param name="InstallUpdates">Windows installs the updates that wait for a restart.</param>
/// <param name="Reason">For the logs of Windows and of the product.</param>
/// <param name="ReopenApps">Windows opens the applications again that support it.</param>
/// <param name="ReplaceScheduledShutdown">The restart takes the place of a shutdown that something else has scheduled.</param>
public sealed record RestartRequest(Guid Id, bool UserInitiated, bool ForceApplications, bool InstallUpdates, string Reason, bool ReopenApps = false, bool ReplaceScheduledShutdown = false);

/// <summary>Result of an evaluation or a user action: what the service must publish, show and do.</summary>
public sealed record EngineDecision
{
    public required EngineState State { get; init; }
    public required EffectiveMode Mode { get; init; }
    public required Stage Stage { get; init; }
    public required Guid CycleId { get; init; }
    public required long ElapsedMs { get; init; }
    public required DateTime LastValidBootUtc { get; init; }
    public required string LastValidBootKind { get; init; }
    public DateTime? WarningUtc { get; init; }
    public DateTime? DeadlineUtc { get; init; }
    public int SnoozesUsed { get; init; }

    /// <summary>Null = no count limit (DeadlineOnly).</summary>
    public int? SnoozesRemaining { get; init; }

    public long? NextSnoozeMs { get; init; }
    public IReadOnlyList<int> SnoozeOptionsMinutes { get; init; } = [];
    public bool CanSnooze { get; init; }
    public bool CanSchedule { get; init; }
    public bool CanCancelSchedule { get; init; }
    public bool CanRestartNow { get; init; }
    public DateTime? SnoozeUntilUtc { get; init; }
    public DateTime? CountdownEndsUtc { get; init; }
    public DateTime? ScheduledRestartUtc { get; init; }
    public bool NotificationDue { get; init; }
    public long NotificationSeq { get; init; }
    public RestartRequest? Restart { get; init; }
    public IReadOnlyList<string> ActiveExceptions { get; init; } = [];
    public string? DeferralReason { get; init; }
    public ComplianceStatus Compliance { get; init; }
    public bool PendingUpdateRestart { get; init; }
    public TimeSpan NextEvaluation { get; init; }
    public IReadOnlyList<EngineEvent> Events { get; init; } = [];
}

public enum ActionCode
{
    Accepted,
    NotAllowed,
    AlreadySnoozed,
    NoSnoozeLeft,
    InvalidDuration,
    InvalidTime,
    CountdownActive,
}

public sealed record ActionResult(ActionCode Code, string Message, EngineDecision Decision)
{
    public bool Accepted => Code == ActionCode.Accepted;
}
