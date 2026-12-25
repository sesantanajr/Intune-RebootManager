using RebootManager.Core.Engine;
using RebootManager.Core.Policy;
using RebootManager.Core.State;

namespace RebootManager.Core.Tests;

/// <summary>Computers with random policies, users and accidents. Whatever happens, the promises of the product hold. The random numbers
/// come from fixed seeds, so a failure can be repeated. They keep every processor busy, which would hold up tests that measure time.</summary>
[Collection(nameof(SerialTests))]
public sealed class RandomDaysTests
{
    private static readonly int Computers = int.Parse(Environment.GetEnvironmentVariable("RM_RANDOM_COMPUTERS") ?? "400");

    [Fact]
    public void Promises_hold() => Parallel.For(0, Computers, seed => new RandomDays(seed).Run());
}

/// <summary>One computer. It plays the service (evaluate, act, evaluate again), Windows, the user and time itself, and compares every
/// decision of the engine with what the people in front of the computer were promised.</summary>
internal sealed class RandomDays
{
    private const long Second = 1000, Minute = 60 * Second, Hour = 60 * Minute, Day = 24 * Hour;

    private readonly int _seed;
    private readonly Random _random;
    private readonly TestMachine _m;
    private readonly List<string> _trace = [];
    private readonly List<long> _automaticRestarts = [];
    private EngineDecision? _last;

    // True time. The clock of the computer may be wrong.
    private long _total;
    private long _awake;
    private long _uptimeTotal;
    private long _uptimeAwake;
    private long _uptimeTolerance = Minute;
    private (long Total, long Awake, bool ClockWasRight)? _fastStartup; // the last one of this kernel

    private PolicySettings? _nextPolicy;
    private long _settledAt;

    // What people were told, in true time.
    private long? _deadline;
    private bool _deadlineMayMove; // the policy, an update of Windows or the last postponement, not the engine alone
    private bool _automaticCountdown;
    private long? _countdownVisible; // awake time since which the countdown could be seen without a pause
    private long? _countdownInterrupted; // awake time of its first pause
    private long _somebodyCameBack; // awake time
    private bool _countdownAnnounced;
    private EffectiveMode? _mode; // the last one of a policy that was used
    private (long Total, long Awake, UptimeCalculation? Clock)? _firstReminder; // without a clock when another policy used another one
    private (long At, long Awake, long Repeat)? _lastReminder;
    private bool _reminderMayComeEarly;
    private long _reminderDue; // awake time
    private long? _scheduled;
    private long _snoozeEnds;
    private long _graceEnds;
    private long _firstRun;
    private long? _expectedRestart;

    private bool _anotherShutdown; // something else has scheduled a shutdown for a day that never comes
    private bool _irreplaceable; // and Windows accepts no request that takes its place
    private long? _blockedSince; // since when Windows answers every request with that shutdown
    private bool _updatesWait; // what Windows Update said when it answered the last time
    private long _comparedAt;
    private bool _holds; // an exception holds the restart, or a countdown runs at whose end there may be one
    private long _held;

    private Guid? _underWay;
    private bool _automaticUnderWay;
    private int _attempts;
    private int _attemptsAllowed;
    private bool _onlyAttemptMade;

    public RandomDays(int seed)
    {
        _seed = seed;
        _random = new Random(seed);
        var policy = RandomPolicy();
        _m = new TestMachine(policy, TimeSpan.FromMilliseconds(Between(10 * Minute, Math.Max(Hour, policy.MaximumUptimeMs * 5 / 4)))) { Kernel = "first" };
        _uptimeTotal = _uptimeAwake = _m.Biased;
        _attemptsAllowed = 1 + policy.RestartRetryLimit;
        if (Chance(30))
        {
            _m.Zone = TimeZoneInfo.FindSystemTimeZoneById("W. Europe Standard Time");
        }

        _m.Now = _m.Now.AddDays(_random.Next(30)).AddMinutes(_random.Next(1440));
    }

    private bool SomebodyThere => !_m.SessionsKnown || _m.Sessions.Count > 0;

    private DateTime Local => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(_m.Now, DateTimeKind.Utc), _m.Zone);

    private long TrueTime(DateTime utc) => _total + (long)(utc - _m.Now).TotalMilliseconds;

    public void Run()
    {
        Evaluate();
        var end = (3 + _random.Next(20)) * Day;
        while (_total < end)
        {
            var next = _total + (_last!.State == EngineState.FinalWarning || Chance(20) ? Between(5 * Second, 12 * Minute) : Between(Minute, 10 * Hour));
            WorkUntil(next);
            Accident();
        }

        ComeToRest();
    }

    // ---------------------------------------------------------------- the service

    private void WorkUntil(long time)
    {
        while (_total < time)
        {
            Pass(Math.Min(time - _total, Pause()));
            Evaluate();
        }
    }

    private long Pause()
    {
        var pause = (long)_last!.NextEvaluation.TotalMilliseconds;
        True(pause is > 0 && pause <= _m.Policy.EvaluationIntervalMinutes * Minute, $"next evaluation in {pause} ms");
        return Math.Max(5 * Second, _m.PolicySettled ? pause : Math.Min(pause, 10 * Second));
    }

    private void Evaluate()
    {
        LookAtPolicy();
        Take(_m.Eval(), "evaluation", planned: true);
    }

    private void LookAtPolicy()
    {
        if (!_m.PolicySettled && _total >= _settledAt)
        {
            TakePolicy();
            _m.PolicySettled = true;
        }
    }

    private void TakePolicy()
    {
        if (_nextPolicy is not null)
        {
            _firstReminder = _firstReminder is { } first && first.Clock != _nextPolicy.UptimeCalculation ? first with { Clock = null } : _firstReminder;
            _reminderDue = Math.Max(_reminderDue, _awake + _nextPolicy.NotificationRepeatMs + (_nextPolicy.EvaluationIntervalMinutes * Minute));
            _m.Policy = _nextPolicy;
            _nextPolicy = null;
            _attemptsAllowed = Math.Max(_attemptsAllowed, 1 + _m.Policy.RestartRetryLimit);
            _deadlineMayMove = _reminderMayComeEarly = true;
        }
    }

    /// <summary>A service that starts has no other policy, so it uses one that has changed at once, but trusts it later.</summary>
    private void StartService(bool stateLost = false)
    {
        _m.LastLogon = null; // it only knows the sign-ins that it has seen
        if (_nextPolicy is not null || !_m.PolicySettled || stateLost)
        {
            TakePolicy();
            _m.PolicySettled = false;
            _settledAt = _total + (10 * Second);
        }
    }

    /// <param name="what">The action.</param>
    /// <param name="action">Does it.</param>
    /// <param name="offered">Whether the reminder offers it.</param>
    /// <param name="restartNow">It is the button that restarts at once.</param>
    private void Say(string what, Func<ActionResult> action, Func<EngineDecision, bool> offered, bool restartNow = false)
    {
        Pass(Second); // nobody is faster
        var current = Chance(50);
        if (current)
        {
            Evaluate();
        }

        var before = _last!;
        var result = action();
        Note($"{what}: {result.Code}");
        True(!current || offered(before) == (result.Code == ActionCode.Accepted), $"the reminder {(offered(before) ? "offers" : "does not offer")} '{what}'");
        Take(result.Decision, what, restartNow: restartNow);
        Evaluate(); // the service wakes up after every action
    }

    /// <summary>What the service does with a decision.</summary>
    private void Take(EngineDecision d, string cause, bool planned = false, bool restartNow = false, bool automaticRefused = false)
    {
        Compare(d, planned, restartNow);
        _last = d;
        if (d.Restart is not { } restart)
        {
            return;
        }

        True(!automaticRefused, "a second automatic request right after a refusal");
        var accepted = Chance(80) && !(_anotherShutdown && (_irreplaceable || !restart.ReplaceScheduledShutdown));
        var blocked = _anotherShutdown && !accepted; // the last call of the plan is always answered with that shutdown
        Note($"restart ({restart.Reason}) after {cause}: {(accepted ? "accepted" : blocked ? "another shutdown is scheduled" : "refused")}");
        _m.Engine.OnRestartRequestResult(_m.Policy, _m.Ctx, restart.Id, accepted, "refused", temporary: blocked);
        _blockedSince = restart.UserInitiated ? _blockedSince : blocked ? _blockedSince ?? _total : null;
        _attempts -= blocked && !restart.UserInitiated && _total - _blockedSince < RebootEngine.ScheduledShutdownPatienceMs ? 1 : 0;
        if (!accepted)
        {
            _underWay = null;
            Take(_m.Eval(), "the refusal", planned: true, automaticRefused: !restart.UserInitiated);
            return;
        }

        _anotherShutdown = false; // it was replaced
        if (Chance(70))
        {
            if (!restart.UserInitiated)
            {
                _automaticRestarts.Add(_total);
                True(_automaticRestarts.Count(t => _total - t < Day) <= RebootEngine.MaxAutomaticRestartsPer24Hours, "too many automatic restarts in a day");
            }

            Pass(Between(5 * Second, 90 * Second));
            Boot(ShutdownKind.Restart);
        }
        else
        {
            Note("an application blocks it");
            _onlyAttemptMade |= !restart.UserInitiated && _last.Mode == EffectiveMode.GracefulRestart;
        }
    }

    // ---------------------------------------------------------------- the promises

    private void Compare(EngineDecision d, bool planned, bool restartNow)
    {
        foreach (var e in d.Events)
        {
            Note($"[{e.Id}] {e.Message}");
        }

        if (d.State != _last?.State || d.NotificationDue)
        {
            Note($"{d.State}{(d.NotificationDue ? ", reminder" : "")}{(d.DeferralReason is null ? "" : ", " + d.DeferralReason)}, deadline {Show(d.DeadlineUtc)}, next evaluation after {d.NextEvaluation}");
        }

        var p = _m.Policy;
        var newCycle = d.CycleId != _last?.CycleId;
        if (newCycle)
        {
            _deadline = _countdownVisible = _countdownInterrupted = _scheduled = _blockedSince = null;
            _underWay = null;
            _automaticCountdown = false;
            _updatesWait = _m.Pending.Required;
        }

        _held = newCycle ? 0 : _holds ? _held + _total - _comparedAt : _held;
        _holds = d.DeferralReason?.StartsWith("Exception:", StringComparison.Ordinal) == true || _m.State.Cycle!.CountdownEndsElapsedMs is not null;
        _comparedAt = _total;
        True(_m.State.Cycle!.ExceptionConsumedMs <= _held + _uptimeTolerance, $"exceptions held the restart for {_held / Minute} min, their budget says {_m.State.Cycle.ExceptionConsumedMs / Minute} min");

        var modeChanged = d.Mode != _mode && (_m.PolicySettled || RebootEngine.IsAutomaticRestartMode(d.Mode));
        var enforcementBegins = modeChanged && _mode is { } before && !RebootEngine.IsAutomaticRestartMode(before) && RebootEngine.IsAutomaticRestartMode(d.Mode);
        var remindersStartOver = newCycle || enforcementBegins || _m.State.Cycle!.FirstNotificationElapsedMs is null;
        if (remindersStartOver)
        {
            _firstReminder = null;
            _lastReminder = null;
        }

        if (remindersStartOver || modeChanged)
        {
            _attempts = 0;
            _onlyAttemptMade = false;
            _attemptsAllowed = 1 + p.RestartRetryLimit;
            _blockedSince = null;
        }

        _mode = modeChanged ? d.Mode : _mode;

        if (d.Events.Any(e => e.Id == EventIds.RestartFailed))
        {
            _underWay = null;
            _reminderMayComeEarly = true;
        }

        _reminderMayComeEarly |= d.Events.Any(e => e.Id == EventIds.RebootLoopProtection);
        var uptime = p.UptimeCalculation == UptimeCalculation.ExcludeSleep ? _uptimeAwake : _uptimeTotal;
        True(Math.Abs(uptime - d.ElapsedMs) < _uptimeTolerance, $"uptime {uptime / Minute} min, the engine says {d.ElapsedMs / Minute} min");

        if (!RebootEngine.IsInteractiveMode(d.Mode))
        {
            True(!d.NotificationDue && d.Restart is null && d.CountdownEndsUtc is null && d.ScheduledRestartUtc is null, $"{d.Mode} does something");
            True(!d.CanSnooze && !d.CanSchedule && !d.CanRestartNow && !d.CanCancelSchedule, $"{d.Mode} offers something");
            _scheduled = _m.PolicySettled ? null : _scheduled;
        }

        if (d.Restart is { } restart)
        {
            CheckRestart(d, restart, restartNow);
        }

        if (d.SnoozesUsed > (newCycle ? 0 : _last!.SnoozesUsed))
        {
            CheckSnooze(d, p);
        }

        CheckCountdown(d, p, planned);
        CheckDeadline(d);
        CheckSchedule(d);
        if (planned)
        {
            CheckReminders(d, p);
        }
    }

    private void CheckRestart(EngineDecision d, RestartRequest restart, bool restartNow)
    {
        var p = _m.Policy;
        True(_underWay is null, "a second request while one is under way");
        _underWay = restart.Id;
        _automaticUnderWay = !restart.UserInitiated;
        if (!restartNow && SomebodyThere)
        {
            True(_countdownVisible is not null && _countdownAnnounced, "a restart without a countdown");
            True(_awake - _countdownVisible!.Value >= RebootEngine.MinimumCountdownMs - Second || _awake - _countdownInterrupted >= RebootEngine.InterruptionPatienceMs,
                $"the countdown was only visible for {(_awake - _countdownVisible.Value) / Second} s");
            True(_awake - _somebodyCameBack >= RebootEngine.CountdownHeartbeatMs - Second, $"somebody came back {(_awake - _somebodyCameBack) / Second} s ago");
        }

        if (restart.UserInitiated)
        {
            True(restart.ReplaceScheduledShutdown, "a user waits for a shutdown that something else scheduled");
        }
        else if (!(Math.Abs(_total - _blockedSince - RebootEngine.ScheduledShutdownPatienceMs ?? Day) < _uptimeTolerance))
        {
            True(restart.ReplaceScheduledShutdown == (_total - _blockedSince >= RebootEngine.ScheduledShutdownPatienceMs), $"another shutdown is in the way since {(_total - _blockedSince) / Minute} min");
        }

        var mode = RebootEngine.ResolveMode(p);
        True(restart.ForceApplications == (!restart.UserInitiated && mode == EffectiveMode.ForceRestartAfterCountdown), "applications are closed although nobody wants that, or the other way round");
        if (restart.UserInitiated)
        {
            True(restartNow || (_scheduled is long at && _total >= at - Second), "a restart that the user did not choose for this time");
            _scheduled = restart.Reason.StartsWith("Restart now", StringComparison.Ordinal) ? _scheduled : null; // a click can come when the countdown ends
            return;
        }

        _attempts++;
        True(_attempts <= _attemptsAllowed && !(_onlyAttemptMade && mode == EffectiveMode.GracefulRestart), $"attempt {_attempts}");
        True(RebootEngine.IsAutomaticRestartMode(mode), "a restart that the policy does not allow");
        True(_m.PolicyValid && _m.PolicySettled && _m.Boot.Available && !_m.ShuttingDown, "a restart without certainty");
        True(SomebodyThere || p.NoUserBehavior == NoUserBehavior.RestartAtDeadline, "the policy waits for a user");

        // Not before the time that people were told, and that one was not too early either.
        True(_deadlineMayMove || !(_deadline > _total + Second), $"a restart {(_deadline - _total) / Second} s before the deadline on the screen");
        True(_total >= _firstRun + p.FirstInstallGraceMs - Second, $"only {(_total - _firstRun) / Minute} min after the first run");
        True(_total >= _graceEnds - Second, $"{(_graceEnds - _total) / Second} s too early after a resume or a sign-in");
        var used = d.SnoozesUsed > 0 && d.SnoozesRemaining == 0;
        var advanced = p.DetectPendingRestart && p.PendingRestartNotification == PendingRestartNotification.AdvanceCycle && _updatesWait;
        True(advanced || d.ElapsedMs >= p.MaximumUptimeMs - Second || (used && _total >= _snoozeEnds - Second), $"a restart after {d.ElapsedMs / Minute} min, before the maximum uptime");
        True(_firstReminder is not null, "a restart without a reminder");
        var first = _firstReminder!.Value;
        if (first.Clock == p.UptimeCalculation)
        {
            var notice = p.UptimeCalculation == UptimeCalculation.ExcludeSleep ? _awake - first.Awake : _total - first.Total;
            var least = _m.State.Cycle!.Overdue && p.OverdueBehavior == OverdueBehavior.FinalCountdownAfterGrace ? p.PostLogonGraceMs : p.MinimumNoticeMs;
            True(notice >= Math.Max(least, p.FinalCountdownMs) - Second, $"only {notice / Minute} min after the first reminder");
        }

        var deadlineWins = p.DeadlinePrecedence == DeadlinePrecedence.DeadlineWins && (advanced || d.ElapsedMs >= p.MaximumUptimeMs - p.FinalCountdownMs);
        True(deadlineWins || MaintenanceCalendar.BlockReason(p, Local) is null, $"a restart in spite of {MaintenanceCalendar.BlockReason(p, Local)}");
        True(deadlineWins || ExceptionEvaluator.Active(p, _m.Ctx).Count == 0 || _m.State.Cycle!.ExceptionConsumedMs >= p.MaximumExceptionMs, "a restart in spite of an exception");
        if (_expectedRestart is long expected)
        {
            True(Math.Abs(_total - expected) <= 10 * Second, $"the restart was announced for another time ({(_total - expected) / Second} s)");
            _expectedRestart = null;
        }
    }

    private void CheckSnooze(EngineDecision d, PolicySettings p)
    {
        True(d.SnoozeUntilUtc is not null, "a postponement without an end");
        _snoozeEnds = TrueTime(d.SnoozeUntilUtc!.Value);
        True(_snoozeEnds - _total >= p.MinimumSnoozeMs - Second, $"a postponement of {(_snoozeEnds - _total) / Second} s");
        True(!RebootEngine.IsAutomaticRestartMode(d.Mode) || _snoozeEnds + p.FinalCountdownMs <= TrueTime(d.DeadlineUtc!.Value) + Second, "a postponement that leaves no time for the countdown");
        True(p.SnoozeStrategy == SnoozeStrategy.DeadlineOnly || d.SnoozesUsed <= p.MaximumSnoozes, $"postponement {d.SnoozesUsed}");
        _reminderMayComeEarly = true;
        _deadlineMayMove |= d.SnoozesRemaining == 0;
    }

    private void CheckCountdown(EngineDecision d, PolicySettings p, bool planned)
    {
        var automatic = d.CountdownEndsUtc is not null && !_m.State.Cycle!.CountdownUserScheduled;
        if (d.State == EngineState.FinalWarning)
        {
            var ends = TrueTime(d.CountdownEndsUtc!.Value);
            if (_countdownVisible is null)
            {
                _countdownVisible = _awake;
                _countdownAnnounced = false;
                True(!automatic || ends >= _total + p.FinalCountdownMs - Second, $"a countdown of {(ends - _total) / Second} s");
            }

            _countdownAnnounced |= d.NotificationDue;
            True(!planned || _countdownAnnounced, "a countdown that is not announced");
            True(automatic || ends >= _scheduled - Second, "the countdown ends before the time that the user chose");
        }
        else if (d.State != EngineState.RestartInitiated)
        {
            _countdownVisible = _countdownInterrupted = null;
        } // else the countdown goes on when an application blocks the restart of the user

        if (_automaticCountdown && automatic)
        {
            True(TrueTime(d.CountdownEndsUtc!.Value) >= _deadline - (2 * Second), "the countdown became shorter");
        }

        _deadlineMayMove |= _automaticCountdown && !automatic; // it was cancelled, or it is over
        _automaticCountdown = automatic || (_automaticCountdown && d.State == EngineState.RestartInitiated); // it goes on behind "Restart now"
        True(d.SnoozeUntilUtc is null || d.CountdownEndsUtc is null, "postponed during a countdown");
    }

    private void CheckDeadline(EngineDecision d)
    {
        var deadline = d.DeadlineUtc is DateTime at ? TrueTime(at) : (long?)null;
        // With this policy a first reminder that comes late gives less notice, and nobody knows before whether it will be late.
        _deadlineMayMove |= _firstReminder is null && _m.Policy.OverdueBehavior == OverdueBehavior.FinalCountdownAfterGrace;
        True(_deadlineMayMove || !(deadline < _deadline - (2 * Second)), $"the deadline on the screen came closer, by {(_deadline - deadline) / Minute} min");
        _deadline = deadline;
        _deadlineMayMove = false;
    }

    private void CheckSchedule(EngineDecision d)
    {
        if (_scheduled is not long at)
        {
            return;
        }

        if (d.Events.Any(e => e.Id == EventIds.ScheduleCancelled && e.Message.Contains("deadline")))
        {
            True(TrueTime(d.DeadlineUtc!.Value) < at, "the chosen time was dropped although it comes before the deadline");
            _scheduled = null;
            _reminderMayComeEarly = true;
            return;
        }

        if (d.ScheduledRestartUtc is DateTime shown)
        {
            True(Math.Abs(TrueTime(shown) - at) < 2 * Second, $"the scheduled restart moved by {(TrueTime(shown) - at) / Second} s");
        }
        else
        {
            // While the countdown of the deadline runs, a later time is of no use. It counts again when that countdown ends.
            var c = _m.State.Cycle!;
            True(c.CountdownUserScheduled || (c.ScheduledRestartElapsedMs is not null && (c.CountdownEndsElapsedMs is not null || !_m.PolicySettled)), "the scheduled restart was forgotten");
            _scheduled = c.CountdownUserScheduled && d.CountdownEndsUtc is DateTime ends ? TrueTime(ends) : _scheduled; // some countdowns stop while the computer sleeps
        }
    }

    private void CheckReminders(EngineDecision d, PolicySettings p)
    {
        var paused = p.WeekendBehavior == WeekendBehavior.PauseReminders && MaintenanceCalendar.IsWeekend(Local);
        if (d.NotificationDue)
        {
            True(d.State == EngineState.FinalWarning || !paused, "a reminder on a weekend without reminders");
            True(d.State == EngineState.FinalWarning || d.ScheduledRestartUtc is null, "a reminder although the user has chosen a time");
            True(d.State == EngineState.FinalWarning || _reminderMayComeEarly || _lastReminder is not { } last || _total >= last.At + last.Repeat - Second || (last.At < _snoozeEnds && _total >= _snoozeEnds - Second), $"the next reminder after {(_total - _lastReminder?.At) / Second} s");
            _firstReminder ??= (_total, _awake, p.UptimeCalculation);
            _lastReminder = (_total, _awake, p.NotificationRepeatMs);
            _reminderMayComeEarly = false;
        }

        var expected = !paused && d.ScheduledRestartUtc is null && d.SnoozeUntilUtc is null && d.Stage != Stage.None &&
            d.State is EngineState.Warning or EngineState.DeferredByException or EngineState.RestartPending or EngineState.PolicyError;
        True(!expected || _awake <= _reminderDue, $"no reminder since {(_awake - _reminderDue) / Second} s");
        if (d.NotificationDue || !expected)
        {
            // At the end of a postponement the reminder comes at once.
            _reminderDue = _awake + (d.SnoozeUntilUtc is DateTime at ? TrueTime(at) - _total + Minute : p.NotificationRepeatMs + (p.EvaluationIntervalMinutes * Minute));
        }
    }

    // ---------------------------------------------------------------- the world

    private void Pass(long ms, bool asleep = false)
    {
        _m.Advance(TimeSpan.FromMilliseconds(ms), asleep);
        if (asleep && _snoozeEnds > _total && _m.Policy.UptimeCalculation == UptimeCalculation.ExcludeSleep)
        {
            _snoozeEnds += ms; // a postponement is counted like the uptime
        }

        _total += ms;
        _uptimeTotal += ms;
        if (!asleep)
        {
            _awake += ms;
            _uptimeAwake += ms;
        }
    }

    private void Accident()
    {
        switch (_random.Next(30))
        {
            case 0 or 1 or 2:
                var choice = Chance(50) ? _random.Next(100) : -1;
                Say("postpone", () => _m.Engine.Snooze(_m.Policy, _m.Ctx, Option(choice), "user"), d => d.CanSnooze);
                break;
            case 3:
                Say("restart now", () => _m.Engine.RestartNow(_m.Policy, _m.Ctx, "user"), d => d.CanRestartNow, restartNow: true);
                break;
            case 4 or 5:
                var lead = Between(10 * Minute, 9 * Hour);
                Say($"schedule in {lead / Minute} min", () =>
                {
                    var answer = _m.Engine.ScheduleRestart(_m.Policy, _m.Ctx, _m.Now.AddMilliseconds(lead), "user");
                    _scheduled = answer.Accepted ? _total + lead : _scheduled;
                    return answer;
                }, d => d.CanSchedule && lead >= RebootEngine.MinimumScheduleLeadMs && _m.Now.AddMilliseconds(lead) <= d.DeadlineUtc);
                break;
            case 6:
                Say("cancel the schedule", () =>
                {
                    var answer = _m.Engine.CancelSchedule(_m.Policy, _m.Ctx, "user");
                    _scheduled = answer.Accepted ? null : _scheduled;
                    _reminderMayComeEarly |= answer.Accepted;
                    return answer;
                }, d => d.CanCancelSchedule);
                break;
            case 7 or 8 or 9:
                var report = (NotificationReport)_random.Next(4);
                Say($"report {report}", () =>
                {
                    var answer = _m.Engine.ReportNotification(_m.Policy, _m.Ctx, report, "dialog", "user");
                    if (report is NotificationReport.Closed or NotificationReport.Ignored && _last!.State != EngineState.Snoozed)
                    {
                        _reminderDue = Math.Max(_reminderDue, _awake + _m.Policy.NotificationRepeatMs + (_m.Policy.EvaluationIntervalMinutes * Minute));
                    }

                    return answer;
                }, _ => true);
                break;
            case 10 or 11 or 12:
                Sleep(Between(3 * Minute, Chance(50) ? 20 * Minute : 15 * Hour));
                break;
            case 13:
                Note("everybody signs out");
                _m.Sessions.Clear();
                break;
            case 14 or 15:
                SignIn();
                break;
            case 16:
                Note("lock or unlock");
                for (var i = 0; i < _m.Sessions.Count; i++)
                {
                    _m.Sessions[i] = _m.Sessions[i] with { IsLocked = !_m.Sessions[i].IsLocked };
                }

                break;
            case 17 or 18:
                _m.Signals = Chance(50) ? ExceptionSignals.None : new ExceptionSignals { MeetingLikely = Chance(50), PresentationMode = Chance(30), OnBattery = Chance(50), BatteryPercent = _random.Next(100) };
                Note($"signals: meeting {_m.Signals.MeetingLikely}, presentation {_m.Signals.PresentationMode}, battery {_m.Signals.OnBattery} {_m.Signals.BatteryPercent}");
                break;
            case 19:
                Note("the policy changes");
                _nextPolicy = RandomPolicy();
                _settledAt = _total + (10 * Second);
                _m.PolicySettled = false;
                break;
            case 20:
                _m.PolicyValid = !_m.PolicyValid;
                Note(_m.PolicyValid ? "the policy is valid again" : "the policy is invalid");
                break;
            case 21:
                Boot((ShutdownKind)_random.Next(4));
                return;
            case 22:
                FastStartup();
                return;
            case 23:
                ServiceIsOff(Between(Second, Chance(50) ? 10 * Minute : 5 * Hour));
                break;
            case 24:
                _updatesWait = !_updatesWait;
                _m.Pending = new PendingRestartInfo(_updatesWait, ["WindowsUpdateAgent"], []);
                _deadlineMayMove = _reminderMayComeEarly = true;
                Note($"Windows Update waits for a restart: {_updatesWait}");
                break;
            case 28:
                Note("Windows Update does not answer");
                _m.Pending = PendingRestartInfo.Unknown;
                break;
            case 29:
                _anotherShutdown = !_anotherShutdown;
                _irreplaceable = Chance(30);
                Note($"another shutdown is scheduled: {_anotherShutdown}{(_irreplaceable ? ", and nothing can take its place" : "")}");
                break;
            case 25:
                switch (_random.Next(3))
                {
                    case 0:
                        _m.Boot = _m.Boot with { Available = !_m.Boot.Available };
                        Note($"boot information: {_m.Boot.Available}");
                        break;
                    case 1:
                        _m.SessionsKnown = !_m.SessionsKnown;
                        Note($"sessions known: {_m.SessionsKnown}");
                        break;
                    default:
                        _m.ShuttingDown = !_m.ShuttingDown;
                        Note($"Windows is shutting down: {_m.ShuttingDown}");
                        break;
                }

                break;
            case 26:
                if (Chance(50))
                {
                    LoseState();
                }

                break;
            default:
                var hours = _random.Next(-30, 31);
                Note($"the clock is set by {hours} h");
                _m.Now = _m.Now.AddHours(hours).AddMinutes(_random.Next(60));
                _fastStartup = _fastStartup is { } boot ? boot with { ClockWasRight = false } : null;
                _deadlineMayMove |= _m.Policy.WeekendBehavior == WeekendBehavior.PauseReminders; // another day, another end of the weekend
                break;
        }

        Evaluate();
    }

    /// <summary>One of the durations that the reminder offers now, or the default.</summary>
    private int? Option(int choice)
    {
        var options = _last!.SnoozeOptionsMinutes;
        return choice >= 0 && options.Count > 0 ? options[choice % options.Count] : null;
    }

    private void Sleep(long ms)
    {
        Note($"sleep for {ms / Minute} min");
        Pass(ms, asleep: true);
        LookAtPolicy();
        SeenAgain(_m.Policy.PostResumeGraceMs);
        Pass(5 * Second);
    }

    private void SignIn()
    {
        Note("somebody signs in");
        var id = _m.Sessions.Count == 0 ? 1 : _m.Sessions.Max(s => s.SessionId) + 1;
        _m.Sessions.Add(new SessionInfo(id, "user" + id, IsConsole: true, IsRemote: false, IsLocked: false, IsActive: true));
        _m.LastLogon = _m.Now;
        LookAtPolicy();
        SeenAgain(_m.Policy.PostLogonGraceMs);
    }

    /// <summary>Somebody is back in front of the computer.</summary>
    private void SeenAgain(long grace)
    {
        _somebodyCameBack = _awake;
        if (_countdownVisible is not null)
        {
            _countdownVisible = _awake;
            _countdownInterrupted ??= _awake;
        }

        if (RebootEngine.IsInteractiveMode(RebootEngine.ResolveMode(_m.Policy)) && !(_m.State.Cycle?.GraceExtensions >= RebootEngine.MaxGraceExtensions))
        {
            _graceEnds = Math.Max(_graceEnds, _total + grace);
        }
    }

    private void ServiceIsOff(long ms)
    {
        var update = Chance(30);
        Note($"the service is off for {ms / Second} s{(update ? ", and comes back in another version" : "")}");
        Pass(ms);
        _reminderDue += ms;
        if (_countdownVisible is not null && ms > 2 * RebootEngine.CountdownHeartbeatMs)
        {
            _countdownVisible = _awake;
            _countdownInterrupted ??= _awake;
        }

        var folder = Path.Combine(Path.GetTempPath(), "rm-random-" + Guid.NewGuid().ToString("N"));
        try
        {
            _m.RestartService(folder);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }

        StartService();
        if (update)
        {
            _m.Engine.ForgetFailedRestarts();
            _automaticRestarts.Clear();
            _attempts = 0;
            _onlyAttemptMade = false;
            _blockedSince = _m.State.Cycle?.ShutdownScheduledSinceMs is null ? null : _blockedSince;
            _underWay = null;
            _deadlineMayMove = _reminderMayComeEarly = true;
        }
    }

    private void LoseState()
    {
        Note("the state is lost");
        StartService(stateLost: true);
        _m.State = new DeviceState();
        _m.Engine = new RebootEngine(_m.State);
        _m.Engine.RecoverFromCorruption(_m.Ctx, _m.Policy, "random");
        _uptimeTotal = _m.Biased;
        _uptimeAwake = _m.Unbiased;
        _uptimeTolerance = Minute;
        if (_fastStartup is { } boot && BootTracker.HybridAccepted(_m.Policy))
        {
            // Windows still knows this boot, but only by the clock: nobody knows how long the computer slept since then.
            _uptimeTotal = _total - boot.Total;
            _uptimeAwake = _awake - boot.Awake;
            _uptimeTolerance = boot.ClockWasRight ? Minute + _uptimeTotal - _uptimeAwake : 1000 * Day;
        }

        _firstRun = _total;
        _graceEnds = 0;
        _mode = null;
        _automaticRestarts.Clear();
    }

    private void Boot(ShutdownKind kind)
    {
        var offline = Between(40 * Second, Chance(70) ? 3 * Minute : 12 * Hour);
        Note($"Windows starts again after {kind}, {offline / Second} s offline");
        _m.Reboot(kind, TimeSpan.FromMilliseconds(offline));
        _total += offline;
        _awake += _m.Biased;
        _reminderDue = Math.Max(_reminderDue, _awake); // nobody reminds while Windows starts
        if (_underWay is not null)
        {
            _onlyAttemptMade = false; // that restart did not fail: the computer was shut down instead
            _attempts -= _automaticUnderWay ? 1 : 0;
            _underWay = null;
        }

        _deadlineMayMove |= _automaticCountdown; // perhaps nobody is there any more, and then nobody needs a countdown
        _automaticCountdown = false;
        StartService();
        NewUptime(offline, _m.Biased, kind != ShutdownKind.PowerOff || _m.Policy.AcceptFullShutdown);
        _m.ShuttingDown = false;
        _countdownVisible = null;
        _fastStartup = null;
        EverybodyIsNew();
    }

    private void FastStartup()
    {
        var offline = Between(40 * Second, Chance(70) ? 3 * Minute : 12 * Hour);
        Note($"Fast Startup, {offline / Second} s offline");
        const long since = 20 * Second;
        _m.HybridBoot(TimeSpan.FromMilliseconds(offline));
        _m.Unbiased += since;
        _total += offline;
        _awake += since;
        _reminderDue = Math.Max(_reminderDue, _awake);
        _fastStartup = (_total - since, _awake - since, true);
        _countdownVisible -= offline + since <= 2 * RebootEngine.CountdownHeartbeatMs ? offline : 0; // too short to be noticed
        LookAtPolicy();
        NewUptime(offline, since, BootTracker.HybridAccepted(_m.Policy));
        EverybodyIsNew();
    }

    private void NewUptime(long offline, long since, bool accepted)
    {
        _uptimeTotal = accepted ? since : _uptimeTotal + offline;
        _uptimeAwake = accepted ? since : _uptimeAwake + since;
        // Nobody counts the last seconds before a shutdown, and a Fast Startup right after a boot is not told apart from it.
        _uptimeTolerance = accepted ? 3 * Minute : _uptimeTolerance + (2 * Minute);
        _graceEnds = accepted ? 0 : _graceEnds;
    }

    private void EverybodyIsNew()
    {
        _m.Sessions.Clear();
        if (Chance(80))
        {
            SignIn();
        }

        Evaluate();
    }

    /// <summary>When nothing disturbs any more, a restart that somebody wants does come: at the time on the screen, and not much later
    /// when it has to be tried again.</summary>
    private void ComeToRest()
    {
        _m.Signals = ExceptionSignals.None;
        _anotherShutdown &= !_irreplaceable;
        _m.PolicyValid = _m.SessionsKnown = true;
        _m.ShuttingDown = false;
        _m.Boot = _m.Boot with { Available = true };
        _m.Sessions.Clear();
        SignIn();
        Note("calm");
        Evaluate();
        Pass(15 * Second);
        Evaluate();
        var p = _m.Policy;
        var cycle = _last!.CycleId;
        if (_scheduled is long at)
        {
            var latest = Math.Max(Math.Max(at, _total), _last.CountdownEndsUtc is DateTime ends ? TrueTime(ends) : 0) + p.FinalCountdownMs + Hour;
            while (_scheduled is not null && _last.CycleId == cycle)
            {
                True(_total <= latest, "the restart that the user scheduled does not come");
                WorkUntil(_total + (30 * Minute));
            }
        }

        if (!RebootEngine.IsAutomaticRestartMode(RebootEngine.ResolveMode(p)))
        {
            WorkUntil(_total + (2 * Day));
            return;
        }

        if (_m.Sessions.Count == 0)
        {
            SignIn(); // the restart that the user scheduled has come, and nobody has signed in since then
            Evaluate();
        }

        cycle = _last.CycleId;
        var c = _m.State.Cycle!;
        var calendar = p.WeekendBehavior != WeekendBehavior.Normal || p.ActiveHoursConfigured || p.MaintenanceWindowEnabled;
        var free = !calendar && !c.AutomaticRestartSuspended && c.RetryNotBeforeElapsedMs is null && c.RestartRequestId is null && _m.State.RestartBlockedUntilUtc is null;
        _expectedRestart = free && _deadline > _total + p.FinalCountdownMs ? _deadline : null;
        var attempt = (p.RestartRetryCooldownMinutes * Minute) + p.FinalCountdownMs + Hour + (p.EvaluationIntervalMinutes * Minute) + (calendar ? 8 * Day : 0);
        var end = Math.Max(_total, _deadline!.Value) + Day + ((p.RestartRetryLimit + 2) * attempt) + (_anotherShutdown ? Day + attempt : 0);
        while (_last.CycleId == cycle && !_m.State.Cycle!.AutomaticRestartSuspended)
        {
            True(_total < end, $"no restart, state {_last.State}, {_last.DeferralReason}");
            WorkUntil(_total + Hour);
        }
    }

    private PolicySettings RandomPolicy()
    {
        var maximum = Pick(4, 8, 24, 72, 120, 168);
        var calendar = _random.Next(6);
        var p = PolicySettings.Default with
        {
            AuditMode = Chance(4),
            Enabled = !Chance(3),
            ManagementMode = Chance(90) ? ManagementMode.Enforce : ManagementMode.NotifyOnly,
            MandatoryRestart = Chance(95),
            EvaluationIntervalMinutes = Pick(5, 15, 60, 240),
            MaximumUptimeHours = maximum,
            WarningThresholdHours = _random.Next(1, maximum),
            UptimeCalculation = (UptimeCalculation)_random.Next(2),
            BootValidationMode = (BootValidationMode)_random.Next(3),
            AcceptFullShutdown = Chance(70),
            AcceptHybridShutdown = Chance(30),
            FirstInstallGraceHours = Pick(0, 4, 24, 200),
            MinimumNoticeHours = Pick(0, 1, 4, 24),
            FinalCountdownMinutes = calendar < 3 ? Pick(5, 15, 45) : Pick(5, 15, 60, 240),
            RestartBehavior = (RestartBehavior)_random.Next(3),
            NoUserBehavior = (NoUserBehavior)_random.Next(2),
            OverdueBehavior = (OverdueBehavior)_random.Next(2),
            PostResumeGraceMinutes = Pick(5, 30, 240),
            PostLogonGraceMinutes = Pick(5, 30, 240),
            RestartRetryLimit = Pick(0, 1, 3, 10),
            RestartRetryCooldownMinutes = Pick(5, 30, 240),
            SnoozeEnabled = Chance(90),
            SnoozeStrategy = (SnoozeStrategy)_random.Next(4),
            SnoozeSequence = new[] { "480,240,120,60,30", "60,30,15", "240,10", "30" }[_random.Next(4)],
            MaximumSnoozes = _random.Next(7),
            MinimumSnoozeMinutes = Pick(5, 15, 60),
            AllowUserSelectedSnooze = Chance(50),
            AllowUserScheduledRestart = Chance(80),
            IgnoredNotificationBehavior = (IgnoredNotificationBehavior)_random.Next(2),
            NotificationRepeatMinutes = Pick(15, 30, 240),
            DeadlinePrecedence = (DeadlinePrecedence)_random.Next(2),
            WeekendBehavior = calendar == 0 ? WeekendBehavior.PauseReminders : WeekendBehavior.Normal,
            MaintenanceWindowEnabled = calendar == 1,
            AllowedDays = new[] { "Mon,Tue,Wed,Thu,Fri,Sat,Sun", "Wed", "Sat,Sun" }[_random.Next(3)],
            MaintenanceStartTime = new[] { "22:00", "12:00", "03:30" }[_random.Next(3)],
            MaintenanceEndTime = new[] { "05:30", "14:00", "23:59" }[_random.Next(3)],
            ActiveHoursConfigured = calendar == 2,
            ActiveHoursStart = Pick(7, 20),
            ActiveHoursEnd = Pick(18, 4),
            DeferOnBattery = Chance(30),
            MaximumExceptionMinutes = Pick(0, 30, 120, 1440),
            LockedSessionBehavior = (LockedSessionBehavior)_random.Next(2),
            SharedDeviceBehavior = (SharedDeviceBehavior)_random.Next(3),
            DetectPendingRestart = Chance(80),
            PendingRestartNotification = (PendingRestartNotification)_random.Next(2),
            PendingRestartDeadlineHours = Pick(4, 24, 72),
        };
        Assert.DoesNotContain(PolicyValidator.Validate(p), i => i.Severity == PolicyIssueSeverity.Error);
        return p;
    }

    // ---------------------------------------------------------------- tools

    private bool Chance(int percent) => _random.Next(100) < percent;

    private int Pick(params int[] values) => values[_random.Next(values.Length)];

    private long Between(long low, long high) => low + (long)(_random.NextDouble() * (high - low));

    private string Show(DateTime? utc) => utc is DateTime at ? TimeSpan.FromMilliseconds(TrueTime(at)).ToString("d\\.hh\\:mm\\:ss") : "-";

    private void Note(string what) => _trace.Add($"{TimeSpan.FromMilliseconds(_total):d\\.hh\\:mm\\:ss} {what}");

    private void True(bool condition, string problem)
    {
        if (!condition)
        {
            throw new Xunit.Sdk.XunitException($"Seed {_seed}: {problem}.\n{string.Join("\n", _trace.Skip(_trace.Count - 60))}\n{_m.Policy}");
        }
    }
}
