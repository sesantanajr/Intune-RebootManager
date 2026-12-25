using RebootManager.Core.Engine;
using RebootManager.Core.Policy;
using RebootManager.Core.State;

namespace RebootManager.Core.Tests;

/// <summary>A restart that is due happens, whatever arrives in between, and a restart that is not due any more does not.</summary>
public sealed class DueRestartTests
{
    private static readonly TimeSpan Minute = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);

    /// <summary>In the final countdown of the deadline (168 h), with alice in front of the computer.</summary>
    private static TestMachine Counting(Func<PolicySettings, PolicySettings>? change = null)
    {
        var p = TestMachine.Enforce(change);
        var m = TestMachine.WarmedUp(p, TimeSpan.FromHours(p.MaximumUptimeHours - 1));
        m.RunUntil(d => d.State == EngineState.FinalWarning, TimeSpan.FromHours(2));
        return m;
    }

    /// <summary>One second after the end of the countdown, before the service evaluates again.</summary>
    private static TestMachine JustEnded(Func<PolicySettings, PolicySettings>? change = null)
    {
        var m = Counting(change);
        var d = m.RunUntil(x => x.CountdownEndsUtc - m.Now <= Minute, TimeSpan.FromHours(1));
        m.Advance(d.CountdownEndsUtc!.Value - m.Now + Second);
        return m;
    }

    private static ActionResult Send(TestMachine m, string message) => message switch
    {
        "Snooze" => m.Engine.Snooze(m.Policy, m.Ctx, null, "alice"),
        "RestartNow" => m.Engine.RestartNow(m.Policy, m.Ctx, "alice"),
        "Schedule" => m.Engine.ScheduleRestart(m.Policy, m.Ctx, m.Now.AddHours(1), "alice"),
        "CancelSchedule" => m.Engine.CancelSchedule(m.Policy, m.Ctx, "alice"),
        _ => m.Engine.ReportNotification(m.Policy, m.Ctx, (NotificationReport)Enum.Parse(typeof(NotificationReport), message), "Dialog", "alice"),
    };

    [Theory]
    [InlineData("Shown")]
    [InlineData("Failed")]
    [InlineData("Closed")]
    [InlineData("Ignored")]
    [InlineData("Snooze")]
    [InlineData("RestartNow")]
    [InlineData("Schedule")]
    [InlineData("CancelSchedule")]
    public void Message_at_the_end_of_the_countdown_does_not_lose_the_restart(string message)
    {
        var m = JustEnded();

        var r = Send(m, message);

        Assert.NotNull(r.Decision.Restart);
        Assert.Equal(m.State.Cycle!.RestartRequestId, r.Decision.Restart!.Id);
        Assert.Equal(EngineState.RestartInitiated, r.Decision.State);
        Assert.Single(r.Decision.Events, e => e.Id == EventIds.RestartRequested);
    }

    [Fact]
    public void Restart_now_at_the_end_of_the_countdown_is_accepted()
    {
        var m = JustEnded();

        Assert.True(m.Engine.RestartNow(m.Policy, m.Ctx, "alice").Accepted);
    }

    [Theory]
    [InlineData("Closed")]
    [InlineData("Snooze")]
    [InlineData("Ignored")]
    public void Message_at_the_time_chosen_by_the_user_does_not_lose_their_restart(string message)
    {
        var m = TestMachine.WarmedUp(TestMachine.Enforce(), TimeSpan.FromHours(130));
        m.Eval();
        Assert.True(m.Engine.ScheduleRestart(m.Policy, m.Ctx, m.Now.AddHours(2), "alice").Accepted);
        var d = m.RunUntil(x => x.State == EngineState.FinalWarning && x.CountdownEndsUtc - m.Now <= Minute, TimeSpan.FromHours(3));
        m.Advance(d.CountdownEndsUtc!.Value - m.Now + Second);

        Assert.True(Send(m, message).Decision.Restart is { UserInitiated: true });
    }

    [Theory]
    [InlineData("Shown", false)]
    [InlineData("Failed", false)]
    [InlineData("Closed", false)]
    [InlineData("Ignored", false)]
    [InlineData("Snooze", false)]
    [InlineData("Schedule", false)]
    [InlineData("Shown", true)]
    [InlineData("Closed", true)]
    public void Countdown_that_begins_while_a_message_arrives_is_shown(string message, bool chosenByUser)
    {
        var m = TestMachine.WarmedUp(TestMachine.Enforce(), TimeSpan.FromHours(chosenByUser ? 130 : 160));
        var begin = m.Eval().DeadlineUtc!.Value - TimeSpan.FromMinutes(m.Policy.FinalCountdownMinutes);
        if (chosenByUser)
        {
            Assert.True(m.Engine.ScheduleRestart(m.Policy, m.Ctx, m.Now.AddHours(2), "alice").Accepted);
            begin = m.Now.AddHours(2) - TimeSpan.FromMinutes(m.Policy.FinalCountdownMinutes);
        }

        m.RunUntil(d => m.Now + d.NextEvaluation >= begin, TimeSpan.FromHours(10));
        Assert.Null(m.State.Cycle!.CountdownEndsElapsedMs);
        m.Advance(begin - m.Now + Second); // the countdown is due, and the service has not evaluated again yet

        Assert.Equal(EngineState.FinalWarning, Send(m, message).Decision.State);
        m.Advance(Second);
        var next = m.Eval();
        m.Advance(Second);

        Assert.True(next.NotificationDue);
        Assert.Equal(Stage.FinalCountdown, next.Stage);
        Assert.False(m.Eval().NotificationDue); // once
    }

    [Fact]
    public void Log_names_the_reminder_that_was_shown_and_not_the_stage_of_this_moment()
    {
        var m = TestMachine.WarmedUp(TestMachine.Enforce(), TimeSpan.FromHours(160));
        var d = m.RunUntil(x => x is { NotificationDue: true, Stage: Stage.Critical }, TimeSpan.FromHours(10));
        m.Advance(d.DeadlineUtc!.Value - m.Now - Minute); // meanwhile the final countdown is due

        var shown = Assert.Single(Send(m, "Shown").Decision.Events, e => e.Id == EventIds.NotificationShown);

        Assert.Contains("(Critical) shown to alice", shown.Message);
    }

    [Theory]
    [InlineData("Closed")]
    [InlineData("Ignored")]
    [InlineData("Snooze")]
    [InlineData("RestartNow")]
    [InlineData("Schedule")]
    public void Message_keeps_the_events_of_the_evaluation_that_it_causes(string message)
    {
        var m = TestMachine.WarmedUp(TestMachine.Enforce(p => p with { IgnoredNotificationBehavior = IgnoredNotificationBehavior.ConsumeSnooze }), TimeSpan.FromHours(119));
        m.Advance(TimeSpan.FromHours(1.1));

        var r = Send(m, message);

        Assert.Single(r.Decision.Events, e => e.Id == EventIds.WarningThresholdReached);
    }

    [Theory]
    [InlineData(336, 240, false)]
    [InlineData(336, 240, true)]
    [InlineData(200, 120, false)]
    [InlineData(200, 120, true)]
    public void Countdown_ends_when_the_policy_gives_more_time(int maximum, int warning, bool byMessage)
    {
        var m = Counting();
        m.Advance(Minute);
        m.Policy = m.Policy with { MaximumUptimeHours = maximum, WarningThresholdHours = warning };

        var d = byMessage ? Send(m, "Closed").Decision : m.Eval();

        Assert.Null(d.CountdownEndsUtc);
        Assert.Equal(warning > 168 ? EngineState.Monitoring : EngineState.Warning, d.State);
        Assert.Contains(d.Events, e => e.Id == EventIds.CountdownCancelled);
        m.RunUntil(x => x.Restart is not null, TimeSpan.FromHours(200));
        Assert.InRange(m.UptimeHours, maximum - 0.1, maximum + 0.1);
    }

    [Fact]
    public void Reminders_start_over_when_the_policy_moves_their_threshold_past_the_uptime()
    {
        var m = TestMachine.WarmedUp(TestMachine.Enforce(p => p with { MaximumSnoozes = 1, SnoozeSequence = "30" }), TimeSpan.FromHours(121));
        m.Eval();
        Assert.True(Send(m, "Snooze").Accepted);
        m.RunUntil(x => x.State == EngineState.FinalWarning, TimeSpan.FromHours(1)); // no snooze left

        m.Policy = m.Policy with { MaximumUptimeHours = 336, WarningThresholdHours = 240 };

        Assert.Equal(EngineState.Monitoring, m.Eval().State);
        var d = m.RunUntil(x => x.NotificationDue, TimeSpan.FromHours(200));
        Assert.InRange(m.UptimeHours, 239.9, 240.1);
        Assert.Contains(d.Events, e => e.Id == EventIds.WarningThresholdReached);
        Assert.True(d.CanSnooze);
    }

    [Fact]
    public void Restart_scheduled_by_the_user_stays_when_the_policy_gives_more_time()
    {
        var m = TestMachine.WarmedUp(TestMachine.Enforce(), TimeSpan.FromHours(130));
        m.Eval();
        var at = m.Now.AddHours(3);
        Assert.True(m.Engine.ScheduleRestart(m.Policy, m.Ctx, at, "alice").Accepted);

        m.Policy = m.Policy with { MaximumUptimeHours = 336, WarningThresholdHours = 240 };

        Assert.Equal(at, m.Eval().ScheduledRestartUtc!.Value, Second);
        Assert.True(m.RunUntil(x => x.Restart is not null, TimeSpan.FromHours(5)).Restart!.UserInitiated);
    }

    [Theory]
    [InlineData(RestartBehavior.Mandatory, 10)]
    [InlineData(RestartBehavior.ForceAppsAfterCountdown, 1)]
    public void Policy_that_allows_more_attempts_ends_the_suspension(RestartBehavior behavior, int limit)
    {
        var m = TestMachine.WarmedUp(TestMachine.Enforce(p => p with { RestartRetryLimit = 1 }), TimeSpan.FromHours(167));
        while (!m.State.Cycle!.AutomaticRestartSuspended)
        {
            var d = m.RunUntil(x => x.Restart is not null, TimeSpan.FromHours(2));
            m.Engine.OnRestartRequestResult(m.Policy, m.Ctx, d.Restart!.Id, true, null); // and an application blocks it
            m.RunUntil(x => x.State != EngineState.RestartInitiated, TimeSpan.FromMinutes(20));
        }

        Assert.Throws<Xunit.Sdk.XunitException>(() => m.RunUntil(x => x.Restart is not null, TimeSpan.FromHours(5)));

        m.Policy = m.Policy with { RestartBehavior = behavior, RestartRetryLimit = limit };

        Assert.Equal(EngineState.FinalWarning, m.Eval().State);
        Assert.Equal(behavior == RestartBehavior.ForceAppsAfterCountdown, m.RunUntil(x => x.Restart is not null, TimeSpan.FromHours(1)).Restart!.ForceApplications);
    }

    [Fact]
    public void Countdown_ends_when_the_policy_gives_more_snoozes()
    {
        var m = TestMachine.WarmedUp(TestMachine.Enforce(p => p with { MaximumSnoozes = 1, SnoozeSequence = "30" }), TimeSpan.FromHours(121));
        m.Eval();
        Assert.True(Send(m, "Snooze").Accepted);
        m.RunUntil(x => x.State == EngineState.FinalWarning, TimeSpan.FromHours(1));

        m.Policy = m.Policy with { MaximumSnoozes = 3 };
        var d = m.Eval();

        Assert.Null(d.CountdownEndsUtc);
        Assert.True(d.CanSnooze);
    }

    [Fact]
    public void Countdown_ends_when_no_update_waits_for_the_restart_any_more()
    {
        var m = TestMachine.WarmedUp(TestMachine.Enforce(p => p with { PendingRestartNotification = PendingRestartNotification.AdvanceCycle, PendingRestartDeadlineHours = 4, MinimumNoticeHours = 0 }), TimeSpan.FromHours(20));
        m.Pending = new PendingRestartInfo(true, ["WindowsUpdateAgent"], []);
        m.RunUntil(x => x.State == EngineState.FinalWarning, TimeSpan.FromHours(10));

        m.Pending = PendingRestartInfo.None;
        m.Advance(Minute);

        Assert.Null(m.Eval().CountdownEndsUtc);
        m.RunUntil(x => x.Restart is not null, TimeSpan.FromHours(200));
        Assert.InRange(m.UptimeHours, 167.9, 168.1);
    }

    [Theory]
    [InlineData(60)]
    [InlineData(5)]
    public void Countdown_keeps_its_end_when_only_its_length_changes(int minutes)
    {
        var m = Counting();
        var ends = m.Eval().CountdownEndsUtc;
        m.Advance(Minute);

        m.Policy = m.Policy with { FinalCountdownMinutes = minutes };

        Assert.Equal(ends, m.Eval().CountdownEndsUtc);
    }

    [Theory]
    [InlineData(UptimeCalculation.IncludeSleep, UptimeCalculation.ExcludeSleep)]
    [InlineData(UptimeCalculation.ExcludeSleep, UptimeCalculation.IncludeSleep)]
    public void Snooze_keeps_its_end_when_the_policy_counts_the_uptime_in_another_way(UptimeCalculation before, UptimeCalculation after)
    {
        var m = new TestMachine(TestMachine.Enforce(p => p with { UptimeCalculation = before }), TimeSpan.FromHours(1));
        m.Eval();
        m.Advance(TimeSpan.FromHours(30), asleep: true);
        m.Eval();
        m.RunUntil(x => x.CanSnooze && m.UptimeHours > 152, TimeSpan.FromHours(150)); // more than 120 h with and without the sleep
        var until = Send(m, "Snooze").Decision.SnoozeUntilUtc;
        Assert.NotNull(until);
        m.Advance(Minute);

        m.Policy = m.Policy with { UptimeCalculation = after };

        Assert.Equal(until, m.Eval().SnoozeUntilUtc);
    }

    [Fact]
    public void Countdown_does_not_jump_when_the_policy_starts_to_count_sleep()
    {
        var m = new TestMachine(TestMachine.Enforce(p => p with { UptimeCalculation = UptimeCalculation.ExcludeSleep, FirstInstallGraceHours = 0 }), TimeSpan.FromHours(1));
        m.Eval();
        m.Advance(TimeSpan.FromHours(60), asleep: true);
        var ends = m.RunUntil(x => x.State == EngineState.FinalWarning, TimeSpan.FromHours(200)).CountdownEndsUtc;
        m.Advance(Minute);

        m.Policy = m.Policy with { UptimeCalculation = UptimeCalculation.IncludeSleep };
        var d = m.Eval();

        Assert.Null(d.Restart);
        Assert.Equal(ends, d.CountdownEndsUtc);
    }

    [Fact]
    public void Countdown_that_ends_while_the_policy_changes_waits_for_the_whole_policy()
    {
        var m = JustEnded();
        m.PolicySettled = false;

        var d = m.Eval();

        Assert.Null(d.Restart);
        Assert.Equal(EngineState.FinalWarning, d.State);
        m.Advance(TimeSpan.FromSeconds(10));
        m.PolicySettled = true;
        Assert.NotNull(m.Eval().Restart);
    }

    [Fact]
    public void Computer_without_a_user_does_not_restart_while_the_policy_changes()
    {
        var m = TestMachine.WarmedUp(TestMachine.Enforce(), TimeSpan.FromHours(169));
        m.Sessions.Clear();
        m.PolicySettled = false;

        Assert.Null(m.Eval().Restart);

        m.PolicySettled = true;
        Assert.NotNull(m.Eval().Restart);
    }

    [Fact]
    public void Time_chosen_by_the_user_does_not_wait_for_the_policy()
    {
        var m = TestMachine.WarmedUp(TestMachine.Enforce(), TimeSpan.FromHours(130));
        m.Eval();
        Assert.True(m.Engine.ScheduleRestart(m.Policy, m.Ctx, m.Now.AddHours(2), "alice").Accepted);
        m.PolicySettled = false;

        Assert.True(m.RunUntil(x => x.Restart is not null, TimeSpan.FromHours(3)).Restart!.UserInitiated);
    }

    [Fact]
    public void Scheduling_during_the_last_snooze_keeps_the_chosen_time()
    {
        var m = TestMachine.WarmedUp(TestMachine.Enforce(p => p with { MaximumSnoozes = 1, SnoozeSequence = "480" }), TimeSpan.FromHours(121));
        m.Eval();
        Assert.True(Send(m, "Snooze").Accepted);
        m.Advance(TimeSpan.FromMinutes(5));
        var at = m.Now.AddHours(6);

        var r = m.Engine.ScheduleRestart(m.Policy, m.Ctx, at, "alice");

        Assert.True(r.Accepted);
        Assert.Null(r.Decision.CountdownEndsUtc);
        Assert.True(m.RunUntil(x => x.Restart is not null, TimeSpan.FromHours(10)).Restart!.UserInitiated);
        Assert.Equal(at, m.Now, TimeSpan.FromSeconds(3));
    }

    [Fact]
    public void Cancelling_a_schedule_after_the_last_snooze_starts_the_countdown()
    {
        var m = TestMachine.WarmedUp(TestMachine.Enforce(p => p with { MaximumSnoozes = 1, SnoozeSequence = "480" }), TimeSpan.FromHours(121));
        m.Eval();
        Assert.True(Send(m, "Snooze").Accepted);
        Assert.True(m.Engine.ScheduleRestart(m.Policy, m.Ctx, m.Now.AddHours(6), "alice").Accepted);

        Assert.Equal(EngineState.FinalWarning, Send(m, "CancelSchedule").Decision.State);
    }

    [Theory]
    [InlineData(RestartBehavior.Mandatory)]
    [InlineData(RestartBehavior.Graceful)]
    [InlineData(RestartBehavior.ForceAppsAfterCountdown)]
    public void Restart_now_does_not_put_off_the_mandatory_restart(RestartBehavior behavior)
    {
        var m = Counting(p => p with { RestartBehavior = behavior });
        var ends = m.Eval().CountdownEndsUtc!.Value;
        var pressed = 0;

        // The user asks for the restart shortly before every end, an application of theirs blocks it, and they cancel.
        var d = m.Eval();
        while (d.Restart is not { UserInitiated: false })
        {
            Assert.True(m.Now < ends + TimeSpan.FromMinutes(15), $"no automatic restart at {m.Now - ends} after the end, pressed {pressed} times");
            if (d.CountdownEndsUtc - m.Now <= TimeSpan.FromSeconds(65))
            {
                d = Send(m, "RestartNow").Decision;
                if (d.Restart is { UserInitiated: true } request)
                {
                    pressed++;
                    m.Engine.OnRestartRequestResult(m.Policy, m.Ctx, request.Id, true, null);
                }
                else if (d.Restart is not null)
                {
                    break;
                }
            }

            m.Advance(TimeSpan.FromSeconds(30));
            d = m.Eval();
        }

        Assert.True(pressed >= 1);
        Assert.Equal(behavior == RestartBehavior.ForceAppsAfterCountdown, d.Restart!.ForceApplications);
    }

    [Fact]
    public void Countdown_goes_on_after_a_restart_now_that_did_not_happen()
    {
        var m = Counting(p => p with { FinalCountdownMinutes = 30 });
        var ends = m.Eval().CountdownEndsUtc!.Value;
        m.Advance(Minute);
        var d = Send(m, "RestartNow").Decision;
        Assert.Equal(EngineState.RestartInitiated, d.State);
        Assert.Null(d.CountdownEndsUtc); // Windows is closing the applications: nothing else is on the screen

        d = m.RunUntil(x => x.State != EngineState.RestartInitiated, TimeSpan.FromMinutes(10));

        Assert.Equal(EngineState.FinalWarning, d.State);
        Assert.Equal(ends, d.CountdownEndsUtc);
    }

    [Fact]
    public void User_gets_five_more_minutes_once_when_their_restart_was_blocked_at_the_end()
    {
        var m = Counting();
        m.RunUntil(x => x.CountdownEndsUtc - m.Now <= Minute, TimeSpan.FromHours(1));
        Assert.True(Send(m, "RestartNow").Decision.Restart!.UserInitiated);

        var d = m.RunUntil(x => x.State != EngineState.RestartInitiated, TimeSpan.FromMinutes(10));

        Assert.Equal(EngineState.FinalWarning, d.State);
        Assert.Equal(m.Now.AddMilliseconds(RebootEngine.MinimumCountdownMs), d.CountdownEndsUtc!.Value, Second);
    }

    [Fact]
    public void Unknown_sessions_count_as_somebody_at_work()
    {
        var m = TestMachine.WarmedUp(TestMachine.Enforce(), TimeSpan.FromHours(167.9));
        m.Sessions.Clear();
        m.SessionsKnown = false;

        var d = m.Eval();

        Assert.Null(d.Restart);
        Assert.Equal(EngineState.FinalWarning, d.State);
    }

    [Fact]
    public void Exception_at_the_end_of_every_countdown_uses_up_the_budget()
    {
        var m = Counting(p => p with { DeadlinePrecedence = DeadlinePrecedence.WindowsAndExceptionsFirst, MaximumExceptionMinutes = 60 });
        var due = m.Eval().CountdownEndsUtc!.Value;

        // A presentation begins in the last second of every countdown and ends as soon as the restart is on hold.
        var d = m.Eval();
        while (d.Restart is null)
        {
            Assert.True(m.Now <= due + TimeSpan.FromMinutes(65), $"still no restart {m.Now - due} after the deadline");
            if (d.State == EngineState.DeferredByException)
            {
                m.Signals = ExceptionSignals.None;
                m.Advance(TimeSpan.FromSeconds(5));
            }
            else
            {
                m.Signals = d.CountdownEndsUtc - m.Now <= Minute ? new ExceptionSignals { PresentationMode = true } : ExceptionSignals.None;
                m.Advance(d.NextEvaluation);
            }

            d = m.Eval();
        }

        Assert.True(m.Now >= due + TimeSpan.FromMinutes(45), $"the budget lasted only until {m.Now - due} after the deadline");
    }

    [Fact]
    public void Time_chosen_by_the_user_does_not_move_with_sleep()
    {
        var m = TestMachine.WarmedUp(TestMachine.Enforce(p => p with { UptimeCalculation = UptimeCalculation.ExcludeSleep }), TimeSpan.FromHours(125));
        m.Eval();
        var at = m.Now.AddHours(20);
        Assert.Equal(at, m.Engine.ScheduleRestart(m.Policy, m.Ctx, at, "alice").Decision.ScheduledRestartUtc!.Value, Second);
        m.Advance(TimeSpan.FromHours(10));
        m.Eval();
        m.Advance(TimeSpan.FromHours(8), asleep: true);

        Assert.Equal(at, m.Eval().ScheduledRestartUtc!.Value, Second);
        Assert.True(m.RunUntil(x => x.Restart is not null, TimeSpan.FromHours(20)).Restart!.UserInitiated);
        Assert.Equal(at, m.Now, TimeSpan.FromSeconds(3));
    }

    [Fact]
    public void Requests_that_windows_refused_do_not_count_as_restarts()
    {
        var m = TestMachine.WarmedUp(TestMachine.Enforce(p => p with { RestartRetryLimit = 10, RestartRetryCooldownMinutes = 5 }), TimeSpan.FromHours(167));
        var refused = 0;
        while (!m.State.Cycle!.AutomaticRestartSuspended)
        {
            var d = m.RunUntil(x => x.Restart is not null, TimeSpan.FromHours(2), x => Assert.DoesNotContain(x.Events, e => e.Id == EventIds.RebootLoopProtection));
            refused++;
            m.Engine.OnRestartRequestResult(m.Policy, m.Ctx, d.Restart!.Id, false, "not ready (21)");
        }

        Assert.Equal(11, refused);
        Assert.Empty(m.State.RestartHistory);
    }

    [Fact]
    public void Another_scheduled_shutdown_is_waited_for_without_using_up_the_attempts()
    {
        var m = Counting(p => p with { RestartRetryLimit = 0 });
        for (var i = 0; i < 5; i++)
        {
            var d = m.RunUntil(x => x.Restart is not null, TimeSpan.FromHours(2));
            m.Engine.OnRestartRequestResult(m.Policy, m.Ctx, d.Restart!.Id, false, "A system shutdown has already been scheduled. (1190)", temporary: true);
            Assert.False(m.State.Cycle!.AutomaticRestartSuspended);
        }

        var failed = m.Eval().Events.Single(e => e.Id == EventIds.RestartFailed);
        Assert.Contains("(1190)", failed.Message);
        Assert.Contains("30 min", failed.Message);
    }
}
