using RebootManager.Core.Engine;
using RebootManager.Core.Policy;

namespace RebootManager.Core.State;

/// <summary>Persistent state of the device (C:\ProgramData\Jornada365\RebootManager\State\state.json). One counter per device.
/// Every DateTime is UTC. Cycle timers are stored as milliseconds of the cycle clock (monotonic), so wall clock changes,
/// time zone changes and daylight saving time never move a deadline.</summary>
public sealed class DeviceState
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;
    public DateTime? FirstSeenUtc { get; set; }
    public string? ProductVersion { get; set; }
    public CycleState? Cycle { get; set; }
    public string? PolicyHash { get; set; }
    public DateTime? PolicyChangedUtc { get; set; }
    public Dictionary<string, int>? LastKnownGoodNumbers { get; set; }
    public Dictionary<string, string>? LastKnownGoodTexts { get; set; }
    public List<RestartRecord> RestartHistory { get; set; } = [];
    public DateTime? RestartBlockedUntilUtc { get; set; }
    public long NotificationSeq { get; set; }
    public Stage? NotificationStage { get; set; }
    public EffectiveMode? LastMode { get; set; }

    /// <summary>Stores the configured (validated) raw values of a valid policy, not the defaults, so that
    /// "not configured" keeps its meaning when the last known good policy is used.</summary>
    public void SaveLastKnownGood(IReadOnlyDictionary<string, object> configured)
    {
        LastKnownGoodNumbers = [];
        LastKnownGoodTexts = [];
        foreach (var (k, v) in configured)
        {
            if (v is string s)
            {
                LastKnownGoodTexts[k] = s;
            }
            else
            {
                LastKnownGoodNumbers[k] = Convert.ToInt32(v, System.Globalization.CultureInfo.InvariantCulture);
            }
        }
    }

    public PolicySettings? LoadLastKnownGood()
    {
        if (LastKnownGoodNumbers is null || LastKnownGoodTexts is null)
        {
            return null;
        }

        var raw = new Dictionary<string, object>();
        foreach (var (k, v) in LastKnownGoodNumbers)
        {
            raw[k] = v;
        }

        foreach (var (k, v) in LastKnownGoodTexts)
        {
            raw[k] = v;
        }

        var result = PolicyLoader.Load(raw);
        return result.IsValid ? result.Settings : null;
    }
}

public sealed class RestartRecord
{
    public Guid Id { get; set; }
    public DateTime RequestedUtc { get; set; }
    public long ElapsedAtRequestMs { get; set; }
    public bool UserInitiated { get; set; }
}

/// <summary>One reboot cycle: from a valid boot to the next one.</summary>
public sealed class CycleState
{
    public Guid CycleId { get; set; } = Guid.NewGuid();
    public DateTime KernelBootUtc { get; set; }

    /// <summary>Identity of the kernel in which the cycle was last evaluated. Null in states written by version 1.0.</summary>
    public string? KernelSessionId { get; set; }

    public DateTime ValidBootUtc { get; set; }
    public BootKind ValidBootKind { get; set; }

    public long AnchorBiasedMs { get; set; }
    public long AnchorUnbiasedMs { get; set; }
    public long AccumulatedBiasedMs { get; set; }
    public long AccumulatedUnbiasedMs { get; set; }
    public long LastSeenBiasedMs { get; set; }
    public long LastSeenUnbiasedMs { get; set; }
    public DateTime LastSeenUtc { get; set; }

    /// <summary>What the times of this cycle count. Null in states written by version 1.0.</summary>
    public UptimeCalculation? Clock { get; set; }

    /// <summary>Cycle time of the first run or of a state recovery (first installation grace period).</summary>
    public long? FirstRunElapsedMs { get; set; }

    public DateTime? FirstNotificationUtc { get; set; }
    public long? FirstNotificationElapsedMs { get; set; }

    /// <summary>The first notification happened when the deadline was already (almost) expired.</summary>
    public bool Overdue { get; set; }

    public int SnoozesUsed { get; set; }
    public long? SnoozeUntilElapsedMs { get; set; }

    /// <summary>Always counted with sleep, unlike the other times: it is a time of day.</summary>
    public long? ScheduledRestartElapsedMs { get; set; }

    public long? NextNotificationElapsedMs { get; set; }
    public long? LastNotificationElapsedMs { get; set; }
    public long? CountdownStartedElapsedMs { get; set; }
    public long? CountdownEndsElapsedMs { get; set; }
    public bool CountdownUserScheduled { get; set; }

    /// <summary>The agents were asked to show the countdown that runs.</summary>
    public bool CountdownAnnounced { get; set; }

    /// <summary>The countdown already went on once because a restart of the user did not happen.</summary>
    public bool CountdownProlonged { get; set; }

    /// <summary>Time without sleep when the countdown was shown again for the first time.</summary>
    public long? CountdownInterruptedAwakeMs { get; set; }

    public long ExceptionConsumedMs { get; set; }
    public long? ExceptionActiveSinceElapsedMs { get; set; }
    public List<string> ExceptionReasons { get; set; } = [];

    public long? GraceFloorElapsedMs { get; set; }
    public int GraceExtensions { get; set; }
    /// <summary>When the last extension was counted.</summary>
    public long? LastGraceElapsedMs { get; set; }
    public DateTime? LastLogonHandledUtc { get; set; }
    public DateTime? LastHybridHandledUtc { get; set; }
    public DateTime? LastHibernateHandledUtc { get; set; }

    public long? PendingDetectedElapsedMs { get; set; }

    public Guid? RestartRequestId { get; set; }
    public bool RestartRequestUserInitiated { get; set; }
    public DateTime? RestartRequestedUtc { get; set; }
    public long? RestartRequestedElapsedMs { get; set; }
    public int RestartAttempts { get; set; }
    public long? RetryNotBeforeElapsedMs { get; set; }
    public bool AutomaticRestartSuspended { get; set; }

    /// <summary>Windows refused the last request before the suspension: no application was asked.</summary>
    public bool SuspendedByRefusal { get; set; }

    /// <summary>Since when Windows refuses every automatic request because something else has scheduled a shutdown. Counted with sleep.</summary>
    public long? ShutdownScheduledSinceMs { get; set; }

    public bool AuditWarningLogged { get; set; }
    public bool AuditDeadlineLogged { get; set; }
    public bool DeadlineLogged { get; set; }

    public EngineState State { get; set; } = EngineState.Monitoring;
    public DateTime LastTransitionUtc { get; set; }

    public long ElapsedMs(UptimeCalculation calc, long biasedNow, long unbiasedNow) => calc == UptimeCalculation.ExcludeSleep
        ? AccumulatedUnbiasedMs + Math.Max(0, unbiasedNow - AnchorUnbiasedMs)
        : AccumulatedBiasedMs + Math.Max(0, biasedNow - AnchorBiasedMs);

    /// <summary>A snooze waits while a restart is scheduled or its countdown runs, and goes on when the user cancels that restart.</summary>
    public bool SnoozeRunning(long elapsed) => elapsed < SnoozeUntilElapsedMs && ScheduledRestartElapsedMs is null && CountdownEndsElapsedMs is null;

    /// <summary>Forgets a running countdown and a restart request that no longer apply.</summary>
    public void ClearRestart()
    {
        ClearCountdown();
        ClearRequest();
    }

    public void ClearCountdown()
    {
        CountdownStartedElapsedMs = null;
        CountdownEndsElapsedMs = null;
        CountdownUserScheduled = false;
        CountdownAnnounced = false;
        CountdownProlonged = false;
        CountdownInterruptedAwakeMs = null;
    }

    public void ClearRequest()
    {
        RestartRequestId = null;
        RestartRequestUserInitiated = false;
        RestartRequestedUtc = null;
        RestartRequestedElapsedMs = null;
    }

    public void ForgetAttempts()
    {
        RestartAttempts = 0;
        RetryNotBeforeElapsedMs = null;
        AutomaticRestartSuspended = false;
        SuspendedByRefusal = false;
        ShutdownScheduledSinceMs = null;
    }

    /// <summary>The reminders start over, as before the first one. The uptime, what is known about the device, the time that somebody
    /// has after coming back, and a restart that is under way or that the user scheduled stay.</summary>
    public void StartOver()
    {
        FirstNotificationUtc = null;
        FirstNotificationElapsedMs = null;
        Overdue = false;
        SnoozesUsed = 0;
        SnoozeUntilElapsedMs = null;
        NextNotificationElapsedMs = null;
        LastNotificationElapsedMs = null;
        ExceptionConsumedMs = 0;
        ExceptionActiveSinceElapsedMs = null;
        ExceptionReasons = [];
        GraceExtensions = 0;
        LastGraceElapsedMs = null;
        AuditWarningLogged = false;
        AuditDeadlineLogged = false;
        DeadlineLogged = false;
        if (!CountdownUserScheduled)
        {
            ClearCountdown();
        }

        ForgetAttempts();
    }

    /// <summary>Keeps every running time where it is for people when the policy starts to count the uptime in another way.</summary>
    /// <param name="ms">New reading of the cycle clock minus the old one.</param>
    public void MoveTimers(long ms)
    {
        FirstRunElapsedMs += ms;
        FirstNotificationElapsedMs += ms;
        SnoozeUntilElapsedMs += ms;
        NextNotificationElapsedMs += ms;
        LastNotificationElapsedMs += ms;
        CountdownStartedElapsedMs += ms;
        CountdownEndsElapsedMs += ms;
        ExceptionActiveSinceElapsedMs += ms;
        GraceFloorElapsedMs += ms;
        LastGraceElapsedMs += ms;
        PendingDetectedElapsedMs += ms;
        RestartRequestedElapsedMs += ms;
        RetryNotBeforeElapsedMs += ms;
    }
}
