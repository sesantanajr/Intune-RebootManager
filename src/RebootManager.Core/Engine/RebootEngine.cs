using RebootManager.Core.Policy;
using RebootManager.Core.State;

namespace RebootManager.Core.Engine;

/// <summary>
/// Deterministic reboot state machine. All inputs come from <see cref="EvaluationContext"/> and the policy; the engine never reads
/// the clock, the registry or the file system and never restarts anything: it returns a <see cref="RestartRequest"/> that the
/// service executes. The caller must serialize calls and persist <see cref="State"/> after each call.
/// </summary>
public sealed class RebootEngine(DeviceState state)
{
    public const long RestartConfirmationTimeoutMs = 10 * 60_000;

    /// <summary>Users who went back to an application that blocked their own restart can ask again sooner.</summary>
    public const long UserRestartConfirmationTimeoutMs = 3 * 60_000;
    public const int MaxAutomaticRestartsPer24Hours = 6;
    public const long EarlyRestartMs = 60 * 60_000;
    public const int MaxGraceExtensions = 3;
    public const long MinimumScheduleLeadMs = 15 * 60_000;
    public const long ExceptionRecheckMs = 5 * 60_000;

    /// <summary>Least time a user gets in front of a visible countdown, whatever happened before.</summary>
    public const long MinimumCountdownMs = 5 * 60_000;

    /// <summary>A countdown is evaluated at least this often, so a longer silence means that nobody was showing it.</summary>
    public const long CountdownHeartbeatMs = 60_000;

    private readonly List<EngineEvent> _actionEvents = [];
    private bool _bootInconclusive;

    private static readonly TimeSpan RestartSuspension = TimeSpan.FromHours(24);

    public DeviceState State { get; } = state ?? throw new ArgumentNullException(nameof(state));

    /// <summary>Combines Enabled, AuditMode, ManagementMode, SnoozeStrategy, MandatoryRestart and RestartBehavior.
    /// Automatic restarts require ManagementMode = Enforce, MandatoryRestart = 1 and AuditMode = 0.</summary>
    public static EffectiveMode ResolveMode(PolicySettings p)
    {
        if (!p.Enabled)
        {
            return EffectiveMode.Disabled;
        }

        if (p.AuditMode || p.ManagementMode == ManagementMode.AuditOnly || p.SnoozeStrategy == SnoozeStrategy.AuditOnly)
        {
            return EffectiveMode.AuditOnly;
        }

        if (p.ManagementMode == ManagementMode.NotifyOnly || !p.MandatoryRestart)
        {
            return EffectiveMode.NotifyOnly;
        }

        return p.RestartBehavior switch
        {
            RestartBehavior.Graceful => EffectiveMode.GracefulRestart,
            RestartBehavior.ForceAppsAfterCountdown => EffectiveMode.ForceRestartAfterCountdown,
            _ => EffectiveMode.MandatoryRestart,
        };
    }

    /// <summary>Policy values that keep automatic restarts off, for people: empty exactly when <see cref="ResolveMode"/> returns an
    /// automatic restart mode.</summary>
    public static IReadOnlyList<string> AutomaticRestartBlockers(PolicySettings p)
    {
        if (!p.Enabled)
        {
            return ["Enabled = 0"];
        }

        var blockers = new List<string>();
        if (p.AuditMode)
        {
            blockers.Add("AuditMode = 1");
        }

        if (p.ManagementMode != ManagementMode.Enforce)
        {
            blockers.Add($"ManagementMode = {p.ManagementMode}");
        }

        if (!p.MandatoryRestart)
        {
            blockers.Add("MandatoryRestart = 0");
        }

        if (p.SnoozeStrategy == SnoozeStrategy.AuditOnly)
        {
            blockers.Add("SnoozeStrategy = AuditOnly");
        }

        return blockers;
    }

    public static bool IsAutomaticRestartMode(EffectiveMode m) =>
        m is EffectiveMode.GracefulRestart or EffectiveMode.MandatoryRestart or EffectiveMode.ForceRestartAfterCountdown;

    public static bool IsInteractiveMode(EffectiveMode m) => m is not (EffectiveMode.Disabled or EffectiveMode.AuditOnly);

    /// <summary>Periodic or event-driven evaluation. May plan a notification and may return a restart request.</summary>
    public EngineDecision Evaluate(PolicySettings p, EvaluationContext ctx) => Core(p, ctx, planNotifications: true);

    /// <summary>Recovers from a missing or corrupted state file without causing an unexpected restart: a new cycle is anchored at the
    /// current kernel boot and the first installation grace period and the minimum notice apply from now.</summary>
    public void RecoverFromCorruption(EvaluationContext ctx, PolicySettings p, string reason)
    {
        var kernelBoot = ctx.UtcNow - TimeSpan.FromMilliseconds(ctx.BiasedMs);
        var c = BootTracker.NewCycle(kernelBoot, kernelBoot, BootKind.StateRecovery, 0, 0, ctx);
        c.FirstRunElapsedMs = c.ElapsedMs(p.UptimeCalculation, ctx.BiasedMs, ctx.UnbiasedMs);
        c.State = EngineState.Recovery;
        State.Cycle = c;
        _actionEvents.Add(new EngineEvent(EventIds.StateRecovered, EventLevel.Warning,
            $"State recovered ({reason}). New cycle {c.CycleId} anchored at kernel boot {kernelBoot:O}; snooze counters restart and the grace period applies."));
    }

    /// <summary>Forgets the restarts that another version of the program could not make: they neither suspend nor delay those of this
    /// one. The users get the notice of the policy again, because the reminders so far promised a restart that never came.</summary>
    public void ForgetFailedRestarts()
    {
        State.RestartHistory.Clear();
        State.RestartBlockedUntilUtc = null;
        if (State.Cycle is { RestartAttempts: > 0 } or { AutomaticRestartSuspended: true })
        {
            State.Cycle.StartOver();
            _actionEvents.Add(new EngineEvent(EventIds.ApplicationUpdated, EventLevel.Information,
                "The restarts that the previous version could not make are forgotten; the reminders of this cycle start over with the minimum notice of the policy."));
        }
    }

    public ActionResult Snooze(PolicySettings p, EvaluationContext ctx, int? minutes, string actor) =>
        Snooze(Core(p, ctx, planNotifications: false), p, ctx, minutes, actor);

    private ActionResult Snooze(EngineDecision before, PolicySettings p, EvaluationContext ctx, int? minutes, string actor)
    {
        var c = State.Cycle!;
        _actionEvents.Add(new EngineEvent(EventIds.SnoozeRequested, EventLevel.Information, $"Snooze requested by {actor} ({(minutes is null ? "default" : minutes + " min")})."));
        ActionCode? reject = null;
        string message;
        if (!IsInteractiveMode(before.Mode))
        {
            reject = ActionCode.NotAllowed;
            message = "Snooze is not available in the current mode.";
        }
        else if (c.CountdownEndsElapsedMs is not null || c.RestartRequestId is not null)
        {
            reject = ActionCode.CountdownActive;
            message = "The final countdown cannot be snoozed.";
        }
        else if (c.SnoozeUntilElapsedMs is long su && before.ElapsedMs < su)
        {
            reject = ActionCode.AlreadySnoozed;
            message = "A snooze is already running.";
        }
        else if (!before.CanSnooze || before.NextSnoozeMs is not long nominal)
        {
            reject = ActionCode.NoSnoozeLeft;
            message = "No snooze is available.";
        }
        else
        {
            var duration = nominal;
            if (minutes is int m)
            {
                if (!(p.AllowUserSelectedSnooze && before.SnoozeOptionsMinutes.Contains(m)) && m * PolicySettings.MinuteMs != nominal)
                {
                    reject = ActionCode.InvalidDuration;
                    message = $"A snooze of {m} minutes is not allowed.";
                    goto done;
                }

                duration = Math.Min(nominal, m * PolicySettings.MinuteMs);
            }

            c.SnoozesUsed++;
            c.SnoozeUntilElapsedMs = before.ElapsedMs + duration;
            c.NextNotificationElapsedMs = c.SnoozeUntilElapsedMs;
            message = $"Snooze {c.SnoozesUsed} granted for {duration / 60000} min.";
            _actionEvents.Add(new EngineEvent(EventIds.SnoozeGranted, EventLevel.Information, message));
            return Finish(ActionCode.Accepted, message, before, p, ctx);
        }

    done:
        _actionEvents.Add(new EngineEvent(EventIds.SnoozeRejected, EventLevel.Information, $"Snooze rejected: {message}"));
        return Finish(reject!.Value, message, before, p, ctx);
    }

    public ActionResult RestartNow(PolicySettings p, EvaluationContext ctx, string actor)
    {
        var before = Core(p, ctx, planNotifications: false);
        if (before.Restart is not null)
        {
            return new ActionResult(ActionCode.Accepted, "The restart was due at this moment.", before);
        }

        if (!before.CanRestartNow)
        {
            return new ActionResult(ActionCode.NotAllowed, "Restart now is not available in the current mode.", before);
        }

        var request = CreateRequest(p, ctx, State.Cycle!, before.ElapsedMs, userInitiated: true, $"Restart now by {actor}");
        return Finish(ActionCode.Accepted, "Restart requested.", before with { Restart = request }, p, ctx);
    }

    public ActionResult ScheduleRestart(PolicySettings p, EvaluationContext ctx, DateTime atUtc, string actor)
    {
        var before = Core(p, ctx, planNotifications: false);
        var c = State.Cycle!;
        if (!before.CanSchedule)
        {
            return new ActionResult(ActionCode.NotAllowed, "Scheduling is not available.", before);
        }

        var lead = (long)(atUtc.ToUniversalTime() - ctx.UtcNow).TotalMilliseconds;
        if (lead < MinimumScheduleLeadMs || (before.DeadlineUtc is DateTime d && atUtc.ToUniversalTime() > d))
        {
            return new ActionResult(ActionCode.InvalidTime, "The time must be at least 15 minutes from now and not after the deadline.", before);
        }

        c.ScheduledRestartElapsedMs = c.ElapsedMs(UptimeCalculation.IncludeSleep, ctx.BiasedMs, ctx.UnbiasedMs) + lead;
        c.SnoozeUntilElapsedMs = null;
        c.NextNotificationElapsedMs = before.ElapsedMs + Math.Max(0, lead - p.FinalCountdownMs);
        _actionEvents.Add(new EngineEvent(EventIds.RestartScheduledByUser, EventLevel.Information, $"Restart scheduled by {actor} for {atUtc.ToUniversalTime():O}."));
        return Finish(ActionCode.Accepted, "Restart scheduled.", before, p, ctx);
    }

    /// <summary>Withdraws a restart that the user scheduled, also during its countdown. A mandatory countdown is not affected.</summary>
    public ActionResult CancelSchedule(PolicySettings p, EvaluationContext ctx, string actor)
    {
        var before = Core(p, ctx, planNotifications: false);
        if (!before.CanCancelSchedule)
        {
            return new ActionResult(ActionCode.NotAllowed, "There is no scheduled restart to cancel.", before);
        }

        var c = State.Cycle!;
        c.ScheduledRestartElapsedMs = null;
        c.ClearRestart();
        c.NextNotificationElapsedMs = before.ElapsedMs + p.NotificationRepeatMs;
        _actionEvents.Add(new EngineEvent(EventIds.ScheduleCancelled, EventLevel.Information, $"Scheduled restart cancelled by {actor}."));
        return Finish(ActionCode.Accepted, "Scheduled restart cancelled.", before, p, ctx);
    }

    public ActionResult ReportNotification(PolicySettings p, EvaluationContext ctx, NotificationReport report, string channel, string actor)
    {
        var before = Core(p, ctx, planNotifications: false);
        var c = State.Cycle!;
        switch (report)
        {
            case NotificationReport.Shown:
                _actionEvents.Add(new EngineEvent(EventIds.NotificationShown, EventLevel.Information, $"Notification {before.NotificationSeq} ({before.Stage}) shown to {actor} via {channel}."));
                break;
            case NotificationReport.Failed:
                _actionEvents.Add(new EngineEvent(EventIds.NotificationFailed, EventLevel.Warning, $"Notification via {channel} failed for {actor}."));
                break;
            case NotificationReport.Closed:
                c.NextNotificationElapsedMs = before.ElapsedMs + p.NotificationRepeatMs;
                _actionEvents.Add(new EngineEvent(EventIds.NotificationClosed, EventLevel.Information, $"Reminder closed by {actor} without a choice; next reminder in {p.NotificationRepeatMinutes} min. No snooze consumed."));
                break;
            case NotificationReport.Ignored:
                _actionEvents.Add(new EngineEvent(EventIds.NotificationIgnored, EventLevel.Information, $"Reminder ignored by {actor} ({p.IgnoredNotificationBehavior})."));
                if (p.IgnoredNotificationBehavior == IgnoredNotificationBehavior.ConsumeSnooze && before.CanSnooze)
                {
                    return Snooze(before, p, ctx, null, actor + " (ignored notification)");
                }

                c.NextNotificationElapsedMs = before.ElapsedMs + p.NotificationRepeatMs;
                break;
        }

        return Finish(ActionCode.Accepted, report.ToString(), before, p, ctx);
    }

    /// <summary>Evaluates again after an action. What the first evaluation found is part of the answer: a restart that became due at that
    /// moment is already on its way in the state, and its events were not logged yet.</summary>
    private ActionResult Finish(ActionCode code, string message, EngineDecision before, PolicySettings p, EvaluationContext ctx)
    {
        var after = Core(p, ctx, planNotifications: false);
        return new ActionResult(code, message, after with { Restart = after.Restart ?? before.Restart, Events = [.. before.Events, .. after.Events] });
    }

    /// <summary>Takes back an automatic restart that the service did not pass on to Windows, as if it had never been due.</summary>
    public void WithdrawRestart(Guid requestId, string reason)
    {
        var c = State.Cycle;
        if (c?.RestartRequestId != requestId)
        {
            return;
        }

        c.ClearRequest();
        c.RestartAttempts = Math.Max(0, c.RestartAttempts - 1);
        State.RestartHistory.RemoveAll(r => r.Id == requestId);
        _actionEvents.Add(new EngineEvent(EventIds.CountdownCancelled, EventLevel.Warning, $"Restart {requestId} not requested: {reason}."));
    }

    /// <summary>Result of the restart API call. Failure is handled as a restart that did not happen.</summary>
    /// <param name="p">Policy in use.</param>
    /// <param name="ctx">Inputs of the evaluation that made the request.</param>
    /// <param name="requestId">The request.</param>
    /// <param name="success">Windows accepted it.</param>
    /// <param name="error">Why Windows did not accept it.</param>
    /// <param name="temporary">Another shutdown was scheduled before: Windows refuses every request until it is over.</param>
    public void OnRestartRequestResult(PolicySettings p, EvaluationContext ctx, Guid requestId, bool success, string? error, bool temporary = false)
    {
        var c = State.Cycle;
        if (c?.RestartRequestId != requestId)
        {
            return;
        }

        if (success)
        {
            _actionEvents.Add(new EngineEvent(EventIds.RestartRequested, EventLevel.Information, $"Restart {requestId} accepted by Windows."));
            return;
        }

        var elapsed = c.ElapsedMs(p.UptimeCalculation, ctx.BiasedMs, ctx.UnbiasedMs);
        HandleRestartFailure(p, c, elapsed, ResolveMode(p), $"Windows did not accept the request: {error}", refused: true, temporary);
    }

    private EngineDecision Core(PolicySettings p, EvaluationContext ctx, bool planNotifications)
    {
        var ev = new List<EngineEvent>(_actionEvents);
        _actionEvents.Clear();
        var boot = BootTracker.Update(State, ctx, p, ev);
        var c = State.Cycle!;
        var mode = ResolveMode(p);
        if (State.LastMode != mode)
        {
            ev.Add(new EngineEvent(EventIds.ModeChanged, EventLevel.Information, $"Effective mode: {mode}."));
            State.LastMode = mode;
            c.ForgetAttempts(); // the ones that failed say nothing about another restart behavior
        }
        else if (c.AutomaticRestartSuspended && c.RestartAttempts < AllowedAttempts(p, mode, refused: false))
        {
            c.AutomaticRestartSuspended = false; // the policy allows more attempts now
        }

        if (boot.Inconclusive != _bootInconclusive)
        {
            _bootInconclusive = boot.Inconclusive;
            ev.Add(boot.Inconclusive
                ? new EngineEvent(EventIds.BootInconclusive, EventLevel.Warning, "Boot information could not be read; automatic restarts are suspended until it is available.")
                : new EngineEvent(EventIds.BootInconclusive, EventLevel.Information, "Boot information is available again."));
        }

        var elapsed = c.ElapsedMs(p.UptimeCalculation, ctx.BiasedMs, ctx.UnbiasedMs);
        if (c.Clock is { } clock && clock != p.UptimeCalculation)
        {
            c.MoveTimers(elapsed - c.ElapsedMs(clock, ctx.BiasedMs, ctx.UnbiasedMs));
        }

        c.Clock = p.UptimeCalculation;
        var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(ctx.UtcNow, DateTimeKind.Utc), ctx.TimeZone);
        var pending = p.DetectPendingRestart && ctx.Pending.Required;
        if (pending)
        {
            c.PendingDetectedElapsedMs ??= elapsed;
        }
        else
        {
            c.PendingDetectedElapsedMs = null;
        }

        var (warnAt, baseDeadline) = DeadlineCalculator.Thresholds(p, c, pending && p.PendingRestartNotification == PendingRestartNotification.AdvanceCycle);
        var compliance = elapsed < p.WarningThresholdMs ? ComplianceStatus.Compliant : elapsed < p.MaximumUptimeMs ? ComplianceStatus.WarningPeriod : ComplianceStatus.Overdue;

        if (c.RestartRequestId is not null && c.RestartRequestedElapsedMs is long req && elapsed - req > ConfirmationTimeout(c))
        {
            HandleRestartFailure(p, c, elapsed, mode, $"the device did not restart within {ConfirmationTimeout(c) / 60000} minutes (an application may have blocked it)");
            ev.AddRange(_actionEvents);
            _actionEvents.Clear();
        }

        var b = new Builder(this, p, ctx, c, mode, elapsed, warnAt, compliance, pending, ev);

        if (mode == EffectiveMode.Disabled)
        {
            CancelCountdown(c, ev, "the solution is disabled by policy");
            c.ScheduledRestartElapsedMs = null;
            return b.Done(EngineState.Disabled, Stage.None, null);
        }

        if (mode == EffectiveMode.AuditOnly)
        {
            CancelCountdown(c, ev, "audit mode is active");
            c.ScheduledRestartElapsedMs = null;
            var projected = DeadlineCalculator.Compute(p, c, baseDeadline, warnAt);
            if (elapsed >= warnAt && !c.AuditWarningLogged)
            {
                c.AuditWarningLogged = true;
                ev.Add(new EngineEvent(EventIds.WarningThresholdReached, EventLevel.Information, $"[Audit] Warning threshold reached at {elapsed / 3_600_000.0:F1} h of uptime; no notification is shown in audit mode."));
            }

            if (elapsed >= projected && !c.AuditDeadlineLogged)
            {
                c.AuditDeadlineLogged = true;
                ev.Add(new EngineEvent(EventIds.DeadlineReached, EventLevel.Warning, $"[Audit] Deadline reached at {elapsed / 3_600_000.0:F1} h of uptime; the device would be restarted in enforcement mode."));
            }

            return b.Done(EngineState.AuditOnly, Stage.None, projected);
        }

        if (elapsed < warnAt && c.FirstNotificationElapsedMs is not null && c.ScheduledRestartElapsedMs is null && !c.CountdownUserScheduled && c.RestartRequestId is null)
        {
            // The policy gives more time, or no update waits for a restart any more: the reminders start over at the new threshold.
            CancelCountdown(c, ev, "the restart is not due any more");
            c.StartOver();
        }

        var canAuto = IsAutomaticRestartMode(mode) && ctx.PolicyValid && !boot.Inconclusive;
        var inWarning = elapsed >= warnAt || c.CountdownEndsElapsedMs is not null || c.ScheduledRestartElapsedMs is not null || c.RestartRequestId is not null;
        if (!inWarning)
        {
            return b.Done(ctx.PolicyValid ? EngineState.Monitoring : EngineState.PolicyError, Stage.None, DeadlineCalculator.Compute(p, c, baseDeadline, warnAt));
        }

        if (c.FirstNotificationElapsedMs is null)
        {
            c.FirstNotificationElapsedMs = elapsed;
            c.FirstNotificationUtc = ctx.UtcNow;
            c.Overdue = elapsed >= baseDeadline - p.FinalCountdownMs;
            ev.Add(new EngineEvent(EventIds.WarningThresholdReached, EventLevel.Information,
                $"Warning phase started at {elapsed / 3_600_000.0:F1} h of uptime{(c.Overdue ? " (deadline already expired: overdue handling applies)" : "")}{(pending ? "; Windows Update restart pending" : "")}."));
        }

        var limit = SnoozeCalculator.Limit(p);
        var snoozeStrategy = p.SnoozeEnabled && p.SnoozeStrategy is SnoozeStrategy.Progressive or SnoozeStrategy.Fixed or SnoozeStrategy.DeadlineOnly;
        var exhausted = snoozeStrategy && limit is int lim && c.SnoozesUsed >= lim && c.SnoozesUsed > 0;
        if (c.CountdownEndsElapsedMs is long end && !c.CountdownUserScheduled && !exhausted && end < DeadlineCalculator.Compute(p, c, baseDeadline, warnAt, withGrace: false))
        {
            CancelCountdown(c, ev, "the restart is not due any more"); // a countdown for the deadline never ends before it
        }

        var deadline = DeadlineCalculator.Compute(p, c, baseDeadline, warnAt);
        var interrupted = boot.Resumed || boot.SinceLastSeenMs > 2 * CountdownHeartbeatMs;
        if (boot.Resumed)
        {
            ApplyGrace(p, c, deadline, elapsed + p.PostResumeGraceMs, "resume", ev);
        }

        if (ctx.LastLogonUtc is DateTime logon && logon > (c.LastLogonHandledUtc ?? c.ValidBootUtc))
        {
            c.LastLogonHandledUtc = logon;
            var logonElapsed = elapsed - (long)Math.Max(0, (ctx.UtcNow - logon).TotalMilliseconds);
            ApplyGrace(p, c, deadline, logonElapsed + p.PostLogonGraceMs, "logon", ev);
            interrupted = true;
        }

        if (interrupted)
        {
            EnsureVisibleCountdown(c, elapsed, ev);
        }

        deadline = DeadlineCalculator.Compute(p, c, baseDeadline, warnAt);
        b.Deadline = deadline;

        var snoozeRunning = c.SnoozeUntilElapsedMs is long until && elapsed < until;
        var absoluteDue = elapsed >= deadline - p.FinalCountdownMs;
        var finalDue = absoluteDue || (exhausted && !snoozeRunning && c.ScheduledRestartElapsedMs is null); // a time chosen by the user is never after the deadline
        if (absoluteDue && !c.DeadlineLogged)
        {
            c.DeadlineLogged = true;
            ev.Add(new EngineEvent(EventIds.DeadlineReached, EventLevel.Warning, $"Deadline reached at {elapsed / 3_600_000.0:F1} h of uptime (mode {mode})."));
        }

        b.Exhausted = exhausted;
        b.FinalDue = finalDue;

        if (c.CountdownEndsElapsedMs is not null && !c.CountdownUserScheduled && !canAuto)
        {
            CancelCountdown(c, ev, !ctx.PolicyValid ? "the policy is invalid" : boot.Inconclusive ? "the boot information could not be read" : "the policy no longer allows automatic restarts");
        }

        EngineState st;
        if (c.RestartRequestId is not null)
        {
            st = EngineState.RestartInitiated;
        }
        else if (c.CountdownEndsElapsedMs is long ends)
        {
            if (elapsed < ends)
            {
                st = EngineState.FinalWarning;
            }
            else if (ctx.SystemShuttingDown)
            {
                ev.Add(new EngineEvent(EventIds.RestartSkippedShutdownInProgress, EventLevel.Information, "Countdown ended while Windows is already shutting down; no additional restart is requested."));
                st = EngineState.FinalWarning;
            }
            else if (c.CountdownUserScheduled)
            {
                b.Restart = CreateRequest(p, ctx, c, elapsed, userInitiated: true, "Restart scheduled by the user");
                st = EngineState.RestartInitiated;
            }
            else
            {
                var gate = Gate(p, ctx, c, elapsed, absoluteDue, local, b);
                if (gate is not null)
                {
                    CancelCountdown(c, ev, "deferred: " + gate);
                    b.Deferral = gate;
                    st = EngineState.DeferredByException;
                }
                else
                {
                    b.Restart = CreateRequest(p, ctx, c, elapsed, userInitiated: false, absoluteDue ? "Maximum uptime deadline" : "All snoozes used");
                    st = b.Restart is null ? EngineState.RestartPending : EngineState.RestartInitiated;
                }
            }
        }
        else if (b.ScheduledAt is long sr && elapsed >= sr - p.FinalCountdownMs && !ctx.SystemShuttingDown)
        {
            c.ScheduledRestartElapsedMs = null;
            // A time that passed while the device was asleep or off gets a whole countdown.
            StartCountdown(c, elapsed, sr - elapsed >= MinimumCountdownMs ? sr : elapsed + p.FinalCountdownMs, userScheduled: true, ev);
            st = EngineState.FinalWarning;
        }
        else if (finalDue && canAuto && !c.AutomaticRestartSuspended && !(c.RetryNotBeforeElapsedMs > elapsed))
        {
            var gate = Gate(p, ctx, c, elapsed, absoluteDue, local, b);
            if (gate is not null)
            {
                b.Deferral = gate;
                st = EngineState.DeferredByException;
            }
            else if (!HasUserSession(ctx))
            {
                b.Restart = CreateRequest(p, ctx, c, elapsed, userInitiated: false, "Deadline reached with no user signed in");
                st = b.Restart is null ? EngineState.RestartPending : EngineState.RestartInitiated;
            }
            else
            {
                StartCountdown(c, elapsed, Math.Max(elapsed + p.FinalCountdownMs, c.GraceFloorElapsedMs ?? 0), userScheduled: false, ev);
                st = EngineState.FinalWarning;
            }
        }
        else if (canAuto && finalDue && (c.AutomaticRestartSuspended || c.RetryNotBeforeElapsedMs > elapsed))
        {
            st = EngineState.RestartPending;
        }
        else if (snoozeRunning)
        {
            st = EngineState.Snoozed;
        }
        else
        {
            st = ctx.PolicyValid ? EngineState.Warning : EngineState.PolicyError;
        }

        if (boot.Inconclusive && finalDue && ctx.PolicyValid && IsAutomaticRestartMode(mode))
        {
            b.Deferral ??= "BootInformationUnavailable";
        }

        if (st != EngineState.DeferredByException && c.ExceptionActiveSinceElapsedMs is not null)
        {
            c.ExceptionActiveSinceElapsedMs = null;
        }

        var stage = st == EngineState.FinalWarning ? Stage.FinalCountdown : StageResolver.Resolve(p, c, elapsed, deadline, exhausted, finalDue);
        if (planNotifications)
        {
            PlanNotification(p, c, st, local, elapsed, b);
        }

        return b.Done(st, stage, deadline);
    }

    private void PlanNotification(PolicySettings p, CycleState c, EngineState st, DateTime local, long elapsed, Builder b)
    {
        var eligible = st is EngineState.Warning or EngineState.DeferredByException or EngineState.RestartPending or EngineState.PolicyError or EngineState.FinalWarning;
        if (!eligible)
        {
            return;
        }

        if (st != EngineState.FinalWarning && p.WeekendBehavior == WeekendBehavior.PauseReminders && MaintenanceCalendar.IsWeekend(local))
        {
            return;
        }

        var countdownJustStarted = st == EngineState.FinalWarning && c.CountdownStartedElapsedMs == elapsed;
        if (countdownJustStarted || c.NextNotificationElapsedMs is null || elapsed >= c.NextNotificationElapsedMs)
        {
            State.NotificationSeq++;
            c.LastNotificationElapsedMs = elapsed;
            c.NextNotificationElapsedMs = elapsed + p.NotificationRepeatMs;
            b.NotificationDue = true;
        }
    }

    private string? Gate(PolicySettings p, EvaluationContext ctx, CycleState c, long elapsed, bool absoluteDue, DateTime local, Builder b)
    {
        if (State.RestartBlockedUntilUtc is DateTime blocked)
        {
            // The date comes from the system clock: a clock that was wrong at that moment cannot suspend restarts for longer than a day.
            var latest = ctx.UtcNow + RestartSuspension;
            State.RestartBlockedUntilUtc = blocked > latest ? latest : blocked > ctx.UtcNow ? blocked : null;
            if (State.RestartBlockedUntilUtc is not null)
            {
                return "RebootLoopProtection";
            }
        }

        if (ctx.SystemShuttingDown)
        {
            return "SystemShuttingDown";
        }

        if (!HasUserSession(ctx) && p.NoUserBehavior == NoUserBehavior.WaitForUser)
        {
            return "WaitingForUserSession";
        }

        var deadlineWins = absoluteDue && p.DeadlinePrecedence == DeadlinePrecedence.DeadlineWins;
        if (!deadlineWins)
        {
            var calendar = MaintenanceCalendar.BlockReason(p, local);
            if (calendar is not null)
            {
                if (MaintenanceCalendar.NextAllowed(p, local) is DateTime next)
                {
                    b.CalendarWait = TimeSpan.FromTicks(Math.Max(TimeSpan.TicksPerSecond, (next - local).Ticks));
                }

                return calendar;
            }

            if (p.MaximumExceptionMs > 0)
            {
                var active = ExceptionEvaluator.Active(p, ctx);
                b.ActiveExceptions = active;
                if (active.Count > 0)
                {
                    // At the end of a countdown the exception also costs that countdown, because the user gets another one after it.
                    if ((c.ExceptionActiveSinceElapsedMs ?? c.CountdownStartedElapsedMs) is long since)
                    {
                        c.ExceptionConsumedMs += Math.Max(0, elapsed - since);
                    }

                    c.ExceptionActiveSinceElapsedMs = elapsed;
                    if (c.ExceptionConsumedMs < p.MaximumExceptionMs)
                    {
                        foreach (var a in active.Where(a => !c.ExceptionReasons.Contains(a)))
                        {
                            c.ExceptionReasons.Add(a);
                        }

                        b.Events.Add(new EngineEvent(EventIds.ExceptionApplied, EventLevel.Information,
                            $"Restart deferred by exception ({string.Join(", ", active)}); used {c.ExceptionConsumedMs / 60000} of {p.MaximumExceptionMinutes} min."));
                        return "Exception:" + string.Join(",", active);
                    }

                    b.Events.Add(new EngineEvent(EventIds.ExceptionBudgetExhausted, EventLevel.Warning,
                        $"Exception budget of {p.MaximumExceptionMinutes} min exhausted; exceptions ({string.Join(", ", active)}) are ignored."));
                }
                else
                {
                    c.ExceptionActiveSinceElapsedMs = null;
                }
            }
        }

        return null;
    }

    private static bool HasUserSession(EvaluationContext ctx) => !ctx.SessionsKnown || ctx.Sessions.Any(s => !string.IsNullOrEmpty(s.UserName));

    private RestartRequest? CreateRequest(PolicySettings p, EvaluationContext ctx, CycleState c, long elapsed, bool userInitiated, string reason)
    {
        if (!userInitiated)
        {
            State.RestartHistory.RemoveAll(r => r.RequestedUtc > ctx.UtcNow || ctx.UtcNow - r.RequestedUtc > TimeSpan.FromDays(7));
            var auto = State.RestartHistory.Where(r => !r.UserInitiated).ToList();
            var last24 = auto.Count(r => ctx.UtcNow - r.RequestedUtc < TimeSpan.FromHours(24));
            var lastTwoEarly = auto.Count >= 2 && auto.TakeLast(2).All(r => r.ElapsedAtRequestMs < EarlyRestartMs) && elapsed < EarlyRestartMs;
            if (last24 >= MaxAutomaticRestartsPer24Hours || lastTwoEarly)
            {
                State.RestartBlockedUntilUtc = ctx.UtcNow + RestartSuspension;
                CancelCountdown(c, _actionEvents, "reboot loop protection");
                _actionEvents.Add(new EngineEvent(EventIds.RebootLoopProtection, EventLevel.Error,
                    $"Reboot loop protection: {last24} automatic restarts in 24 h{(lastTwoEarly ? " and repeated restarts shortly after boot" : "")}. Automatic restarts suspended until {State.RestartBlockedUntilUtc:O}."));
                c.NextNotificationElapsedMs = elapsed;
                return null;
            }
        }

        var force = !userInitiated && ResolveMode(p) == EffectiveMode.ForceRestartAfterCountdown;
        var request = new RestartRequest(Guid.NewGuid(), userInitiated, force, p.CoordinateRestartRequests && p.DetectPendingRestart && ctx.Pending.Required, reason, p.ReopenAppsAfterRestart);
        c.RestartRequestId = request.Id;
        c.RestartRequestUserInitiated = userInitiated;
        c.RestartRequestedUtc = ctx.UtcNow;
        c.RestartRequestedElapsedMs = elapsed;
        c.RestartAttempts += userInitiated ? 0 : 1;
        if (!userInitiated || c.CountdownUserScheduled)
        {
            c.ClearCountdown();
        } // else the mandatory countdown goes on: an application that blocks the restart of the user must not put it off
        State.RestartHistory.Add(new RestartRecord { Id = request.Id, RequestedUtc = ctx.UtcNow, ElapsedAtRequestMs = elapsed, UserInitiated = userInitiated });
        if (State.RestartHistory.Count > 50)
        {
            State.RestartHistory.RemoveRange(0, State.RestartHistory.Count - 50);
        }

        _actionEvents.Add(new EngineEvent(EventIds.RestartRequested, EventLevel.Warning,
            $"Restart requested: {reason}. Id {request.Id}; force applications: {force}; install updates: {request.InstallUpdates}; attempt {c.RestartAttempts}."));
        return request;
    }

    private static long ConfirmationTimeout(CycleState c) => c.RestartRequestUserInitiated ? UserRestartConfirmationTimeoutMs : RestartConfirmationTimeoutMs;

    /// <summary>A refused request (Windows did not accept it) never reached the applications, so it does not use up the graceful attempt.</summary>
    private static int AllowedAttempts(PolicySettings p, EffectiveMode mode, bool refused) => mode == EffectiveMode.GracefulRestart && !refused ? 1 : 1 + p.RestartRetryLimit;

    private void HandleRestartFailure(PolicySettings p, CycleState c, long elapsed, EffectiveMode mode, string reason, bool refused = false, bool temporary = false)
    {
        var user = c.RestartRequestUserInitiated;
        State.RestartHistory.RemoveAll(r => r.Id == c.RestartRequestId); // the loop protection counts restarts, not attempts
        c.ClearRequest();
        c.NextNotificationElapsedMs = elapsed;
        var allowed = AllowedAttempts(p, mode, refused);
        string next;
        if (user)
        {
            next = "the user can try again";
            if (!refused && c.CountdownEndsElapsedMs < elapsed + MinimumCountdownMs && !c.CountdownProlonged)
            {
                // Time to save the work in the application that blocked the restart. Only once: whoever presses the button before every
                // end must not be able to put the restart off for good.
                c.CountdownProlonged = true;
                c.CountdownEndsElapsedMs = elapsed + MinimumCountdownMs;
                next = $"the final countdown goes on for {MinimumCountdownMs / 60000} min";
            }
        }
        else if (temporary)
        {
            c.RestartAttempts--;
            c.RetryNotBeforeElapsedMs = elapsed + p.RestartRetryCooldownMs;
            next = $"new countdown after {p.RestartRetryCooldownMinutes} min, not counted as an attempt";
        }
        else if (c.RestartAttempts >= allowed)
        {
            c.AutomaticRestartSuspended = true;
            next = $"automatic restarts suspended for this cycle after {c.RestartAttempts} attempt(s); critical reminders continue";
        }
        else
        {
            c.RetryNotBeforeElapsedMs = elapsed + p.RestartRetryCooldownMs;
            next = $"new countdown after {p.RestartRetryCooldownMinutes} min (attempt {c.RestartAttempts + 1} of {allowed})";
        }

        _actionEvents.Add(new EngineEvent(EventIds.RestartFailed, EventLevel.Error, $"Restart did not happen: {reason}; {next}."));
    }

    private static void StartCountdown(CycleState c, long elapsed, long ends, bool userScheduled, List<EngineEvent> ev)
    {
        c.CountdownStartedElapsedMs = elapsed;
        c.CountdownEndsElapsedMs = ends;
        c.CountdownUserScheduled = userScheduled;
        c.CountdownProlonged = false;
        c.SnoozeUntilElapsedMs = null;
        ev.Add(new EngineEvent(EventIds.CountdownStarted, EventLevel.Warning,
            $"Final countdown started ({(ends - elapsed) / 60000.0:F0} min){(userScheduled ? " for the restart scheduled by the user" : "")}."));
    }

    private static void EnsureVisibleCountdown(CycleState c, long elapsed, List<EngineEvent> ev)
    {
        if (c.CountdownEndsElapsedMs is long ends && ends < elapsed + MinimumCountdownMs)
        {
            c.CountdownEndsElapsedMs = elapsed + MinimumCountdownMs;
            ev.Add(new EngineEvent(EventIds.CountdownStarted, EventLevel.Information,
                $"Final countdown shown again for {MinimumCountdownMs / 60000} min: it could not be seen while the device was asleep, signed out or without the service."));
        }
    }

    private static void CancelCountdown(CycleState c, List<EngineEvent> ev, string reason)
    {
        if (c.CountdownEndsElapsedMs is null)
        {
            return;
        }

        c.ClearCountdown();
        ev.Add(new EngineEvent(EventIds.CountdownCancelled, EventLevel.Information, $"Final countdown cancelled: {reason}."));
    }

    private static void ApplyGrace(PolicySettings p, CycleState c, long deadline, long floor, string what, List<EngineEvent> ev)
    {
        var restartAt = c.CountdownEndsElapsedMs ?? deadline;
        if (restartAt >= floor || c.GraceExtensions >= MaxGraceExtensions)
        {
            return;
        }

        c.GraceExtensions++;
        c.GraceFloorElapsedMs = Math.Max(c.GraceFloorElapsedMs ?? 0, floor);
        if (c.CountdownEndsElapsedMs is long ends && ends < floor)
        {
            c.CountdownEndsElapsedMs = floor;
        }

        ev.Add(new EngineEvent(EventIds.LogonGraceApplied, EventLevel.Information,
            $"Grace period after {what} applied ({(what == "resume" ? p.PostResumeGraceMinutes : p.PostLogonGraceMinutes)} min, extension {c.GraceExtensions} of {MaxGraceExtensions})."));
    }

    /// <summary>Collects the decision fields while the state machine runs.</summary>
    private sealed class Builder(RebootEngine engine, PolicySettings p, EvaluationContext ctx, CycleState c, EffectiveMode mode, long elapsed,
        long warnAt, ComplianceStatus compliance, bool pending, List<EngineEvent> events)
    {
        public List<EngineEvent> Events { get; } = events;
        public long? Deadline { get; set; }
        public bool Exhausted { get; set; }
        public bool FinalDue { get; set; }
        public RestartRequest? Restart { get; set; }
        public string? Deferral { get; set; }
        public IReadOnlyList<string> ActiveExceptions { get; set; } = [];
        public bool NotificationDue { get; set; }
        public TimeSpan? CalendarWait { get; set; }

        /// <summary>The time chosen by the user on the clock of the cycle. It is a time of day: it does not move while the device sleeps,
        /// whatever the policy counts as uptime.</summary>
        public long? ScheduledAt => c.ScheduledRestartElapsedMs - c.ElapsedMs(UptimeCalculation.IncludeSleep, ctx.BiasedMs, ctx.UnbiasedMs) + elapsed;

        public EngineDecision Done(EngineState st, Stage stage, long? deadline)
        {
            Deadline ??= deadline;
            Events.AddRange(engine._actionEvents);
            engine._actionEvents.Clear();
            if (c.State != st)
            {
                c.State = st;
                c.LastTransitionUtc = ctx.UtcNow;
            }

            var interactive = IsInteractiveMode(mode);
            var dl = Deadline ?? p.MaximumUptimeMs;
            var snooze = interactive && Deadline is not null ? SnoozeCalculator.Compute(p, c, elapsed, dl) : SnoozeInfo.None(0);
            var countdown = c.CountdownEndsElapsedMs is not null;
            var busy = countdown || c.RestartRequestId is not null || Restart is not null;
            var snoozeRunning = c.SnoozeUntilElapsedMs is long su && elapsed < su;
            var inPhase = st is not (EngineState.Monitoring or EngineState.Disabled or EngineState.AuditOnly);

            return new EngineDecision
            {
                State = st,
                Mode = mode,
                Stage = stage,
                CycleId = c.CycleId,
                ElapsedMs = elapsed,
                LastValidBootUtc = c.ValidBootUtc,
                LastValidBootKind = c.ValidBootKind.ToString(),
                WarningUtc = ToUtc(warnAt),
                DeadlineUtc = ToUtc(dl),
                SnoozesUsed = c.SnoozesUsed,
                SnoozesRemaining = snooze.Remaining ?? (SnoozeCalculator.Limit(p) is null && p.SnoozeEnabled ? null : 0),
                NextSnoozeMs = snooze.Available ? snooze.DurationMs : null,
                SnoozeOptionsMinutes = snooze.OptionsMinutes,
                CanSnooze = interactive && inPhase && snooze.Available && !busy && !snoozeRunning,
                CanSchedule = interactive && inPhase && p.AllowUserScheduledRestart && !busy && dl - elapsed > MinimumScheduleLeadMs + 60_000,
                CanCancelSchedule = interactive && c.RestartRequestId is null && Restart is null && (c.ScheduledRestartElapsedMs is not null || c.CountdownUserScheduled),
                CanRestartNow = interactive && c.RestartRequestId is null && Restart is null,
                SnoozeUntilUtc = snoozeRunning ? ToUtc(c.SnoozeUntilElapsedMs!.Value) : null,
                CountdownEndsUtc = c.CountdownEndsElapsedMs is long e && st != EngineState.RestartInitiated ? ToUtc(e) : null,
                ScheduledRestartUtc = ScheduledAt is long s ? ToUtc(s) : null,
                NotificationDue = NotificationDue,
                NotificationSeq = engine.State.NotificationSeq,
                Restart = Restart,
                ActiveExceptions = ActiveExceptions,
                DeferralReason = Deferral,
                Compliance = compliance,
                PendingUpdateRestart = pending,
                NextEvaluation = NextEvaluation(dl),
                Events = Events.ToList(),
            };
        }

        private DateTime ToUtc(long cycleMs) => ctx.UtcNow.AddMilliseconds(cycleMs - elapsed);

        private TimeSpan NextEvaluation(long deadline)
        {
            var max = p.EvaluationIntervalMinutes * PolicySettings.MinuteMs;
            var candidates = new List<long?>
            {
                warnAt, deadline - p.FinalCountdownMs, deadline, c.SnoozeUntilElapsedMs, c.NextNotificationElapsedMs, c.CountdownEndsElapsedMs,
                ScheduledAt - p.FinalCountdownMs, c.RetryNotBeforeElapsedMs, c.RestartRequestedElapsedMs + ConfirmationTimeout(c) + 1000,
            };
            var next = max;
            foreach (var t in candidates)
            {
                if (t is long v && v > elapsed)
                {
                    next = Math.Min(next, v - elapsed);
                }
            }

            if (c.CountdownEndsElapsedMs is not null)
            {
                next = Math.Min(next, CountdownHeartbeatMs);
            }

            if (Deferral is not null)
            {
                next = Math.Min(next, CalendarWait is TimeSpan w ? (long)w.TotalMilliseconds : ExceptionRecheckMs);
            }

            return TimeSpan.FromMilliseconds(Math.Clamp(next, 1000, max));
        }
    }
}
