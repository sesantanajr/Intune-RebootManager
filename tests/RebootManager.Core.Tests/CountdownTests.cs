using RebootManager.Core.Engine;
using RebootManager.Core.Policy;
using RebootManager.Core.State;

namespace RebootManager.Core.Tests;

/// <summary>Nobody may lose work to a restart that was not on the screen, and a restart the user scheduled stays theirs.</summary>
public sealed class CountdownTests
{
    private static readonly TimeSpan Minimum = TimeSpan.FromMilliseconds(RebootEngine.MinimumCountdownMs);

    /// <summary>In the warning phase, in front of the device, with the restart scheduled two hours ahead.</summary>
    private static (TestMachine Machine, DateTime At) Scheduled(Func<PolicySettings, PolicySettings>? change = null)
    {
        var m = TestMachine.WarmedUp(TestMachine.Enforce(change), TimeSpan.FromHours(125));
        m.Kernel = "first";
        m.Eval();
        var at = m.Now.AddHours(2);
        Assert.Equal(ActionCode.Accepted, m.Engine.ScheduleRestart(m.Policy, m.Ctx, at, "alice").Code);
        return (m, at);
    }

    private static TestMachine Counting()
    {
        var m = new TestMachine(TestMachine.Enforce(p => p with { FirstInstallGraceHours = 0 })) { Kernel = "first" };
        m.Eval();
        m.RunUntil(d => d.State == EngineState.FinalWarning, TimeSpan.FromDays(8));
        return m;
    }

    [Fact]
    public void Scheduled_restart_on_time_happens_at_the_chosen_time()
    {
        var (m, at) = Scheduled();

        var d = m.RunUntil(x => x.State == EngineState.FinalWarning, TimeSpan.FromHours(3));

        Assert.Equal(at, d.CountdownEndsUtc!.Value, TimeSpan.FromSeconds(2));
    }

    [Theory]
    [InlineData(NotificationReport.Closed)] // the window that confirmed the time, or that was opened to look at it
    [InlineData(NotificationReport.Ignored)] // the window of somebody else
    public void Reminders_wait_for_the_countdown_of_a_scheduled_restart(NotificationReport report)
    {
        var (m, at) = Scheduled(p => p with { IgnoredNotificationBehavior = IgnoredNotificationBehavior.ConsumeSnooze });
        m.Engine.ReportNotification(m.Policy, m.Ctx, report, "dialog", "alice");

        var d = m.RunUntil(x => x.NotificationDue, TimeSpan.FromHours(3));

        Assert.Equal(EngineState.FinalWarning, d.State);
        Assert.Equal(at, d.CountdownEndsUtc!.Value, TimeSpan.FromSeconds(2));
        Assert.Equal(0, d.SnoozesUsed);
    }

    [Fact]
    public void Reminders_come_back_when_the_scheduled_restart_is_withdrawn()
    {
        var (m, _) = Scheduled();
        m.Advance(TimeSpan.FromMinutes(10));
        Assert.True(m.Engine.CancelSchedule(m.Policy, m.Ctx, "alice").Accepted);

        m.RunUntil(x => x.NotificationDue, TimeSpan.FromMinutes(m.Policy.NotificationRepeatMinutes));
    }

    [Fact]
    public void A_scheduled_restart_has_nothing_to_postpone()
    {
        var (m, at) = Scheduled();
        Assert.False(m.Eval().CanSnooze);

        var r = m.Engine.Snooze(m.Policy, m.Ctx, null, "alice"); // the button of an older toast

        Assert.Equal(ActionCode.NotAllowed, r.Code);
        Assert.Equal(0, r.Decision.SnoozesUsed);
        Assert.Null(r.Decision.SnoozeUntilUtc);
        Assert.Equal(at, r.Decision.ScheduledRestartUtc!.Value, TimeSpan.FromSeconds(2));
    }

    [Fact]
    public void Scheduled_restart_missed_while_asleep_gets_a_whole_countdown()
    {
        var (m, _) = Scheduled();

        m.Advance(TimeSpan.FromHours(9), asleep: true);
        var d = m.Eval();

        Assert.Equal(EngineState.FinalWarning, d.State);
        Assert.Equal(m.Now.AddMinutes(m.Policy.FinalCountdownMinutes), d.CountdownEndsUtc!.Value, TimeSpan.FromSeconds(2));
    }

    [Fact]
    public void Countdown_of_a_scheduled_restart_does_not_wait_for_the_time_after_a_resume()
    {
        var (m, _) = Scheduled(p => p with { PostResumeGraceMinutes = 240 }); // time without an automatic restart: this one was chosen
        m.RunUntil(x => x.State == EngineState.FinalWarning, TimeSpan.FromHours(3));

        m.Advance(TimeSpan.FromHours(1), asleep: true);
        var d = m.Eval();

        Assert.Equal(m.Now + Minimum, d.CountdownEndsUtc!.Value, TimeSpan.FromSeconds(2));
        Assert.True(m.RunUntil(x => x.Restart is not null, TimeSpan.FromHours(1)).Restart!.UserInitiated);
    }

    [Fact]
    public void Scheduled_restart_still_comes_after_a_restart_now_that_did_not_happen()
    {
        var (m, at) = Scheduled();
        m.RunUntil(x => x.State == EngineState.FinalWarning, TimeSpan.FromHours(3));
        m.Advance(TimeSpan.FromMinutes(1));
        Assert.NotNull(m.Engine.RestartNow(m.Policy, m.Ctx, "alice").Decision.Restart);

        var d = m.RunUntil(x => x.State != EngineState.RestartInitiated, TimeSpan.FromMinutes(10)); // an application did not close

        Assert.Equal((EngineState.FinalWarning, true), (d.State, d.CanCancelSchedule));
        Assert.Equal(at, d.CountdownEndsUtc!.Value, TimeSpan.FromSeconds(2));
        Assert.True(m.RunUntil(x => x.Restart is not null, TimeSpan.FromHours(1)).Restart!.UserInitiated);
        Assert.Null(m.State.Cycle!.CountdownEndsElapsedMs);
    }

    /// <summary>A clock that was wrong and is corrected makes the newest sign-in look older than the one before it, or than the boot.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Sign_in_counts_also_after_the_clock_was_set_back(bool signedInBefore)
    {
        var m = Counting();
        if (signedInBefore)
        {
            m.LastLogon = m.Now;
            m.Eval();
        }

        m.Now -= TimeSpan.FromDays(10);
        m.RunUntil(d => d.CountdownEndsUtc - m.Now < Minimum, TimeSpan.FromHours(1));
        m.LastLogon = m.Now;

        Assert.InRange(m.Eval().CountdownEndsUtc!.Value - m.Now, Minimum, TimeSpan.FromHours(1));
    }

    [Fact]
    public void Sign_in_from_before_a_Fast_Startup_boot_is_not_a_new_one()
    {
        var m = new TestMachine(TestMachine.Enforce(p => p with { AcceptHybridShutdown = true, WarningThresholdHours = 1, MaximumUptimeHours = 4 }), TimeSpan.FromHours(1)) { Kernel = "first" };
        m.LastLogon = m.Now.AddMinutes(-5);
        m.Eval();
        m.HybridBoot(TimeSpan.FromHours(12));

        Assert.True(m.Eval().LastValidBootUtc > m.LastLogon);
        m.Advance(TimeSpan.FromHours(3.5));
        Assert.DoesNotContain(m.Eval().Events, e => e.Id == EventIds.LogonGraceApplied);
    }

    [Theory]
    [InlineData(NotificationReport.Closed)]
    [InlineData(NotificationReport.Ignored)]
    public void First_reminder_does_not_wait_because_of_an_older_window(NotificationReport report)
    {
        var m = new TestMachine(TestMachine.Enforce(p => p with { NotificationRepeatMinutes = 240 }), TimeSpan.FromHours(119.5));
        Assert.Equal(EngineState.Monitoring, m.Eval().State);
        m.Engine.ReportNotification(m.Policy, m.Ctx, report, "dialog", "alice");
        m.Advance(TimeSpan.FromMinutes(30));

        Assert.True(m.Eval().NotificationDue);
    }

    [Fact]
    public void Countdown_that_ended_during_sleep_is_shown_again_on_every_resume()
    {
        var m = Counting();
        for (var i = 0; i < RebootEngine.MaxGraceExtensions + 3; i++)
        {
            m.Advance(TimeSpan.FromHours(3), asleep: true);
            var d = m.Eval();

            Assert.Null(d.Restart);
            Assert.True(d.CountdownEndsUtc - m.Now >= Minimum - TimeSpan.FromSeconds(1), $"resume {i}: {d.CountdownEndsUtc - m.Now}");
        }
    }

    /// <summary>Every interruption gives the user five more minutes, but it must not be possible to put the restart off for good.</summary>
    [Theory]
    [InlineData("nap")]
    [InlineData("sign-in")]
    [InlineData("slow evaluation")]
    public void Computer_that_is_interrupted_all_the_time_restarts_in_the_end(string interruption)
    {
        var m = Counting();
        var ends = m.Eval().CountdownEndsUtc!.Value;
        EngineDecision d;
        do
        {
            Assert.True(m.Now < ends.AddHours(2), $"no restart two hours after the end of the countdown, although it is evaluated all the time ({interruption})");
            switch (interruption)
            {
                case "nap":
                    m.Advance(TimeSpan.FromSeconds(90), asleep: true);
                    break;
                case "sign-in":
                    m.LastLogon = m.Now;
                    break;
                default:
                    m.Advance(TimeSpan.FromSeconds(125));
                    break;
            }

            d = m.Eval();
            for (var i = 0; i < 4 && d.Restart is null && interruption != "slow evaluation"; i++)
            {
                m.Advance(TimeSpan.FromMinutes(1));
                d = m.Eval();
            }
        }
        while (d.Restart is null);
    }

    /// <summary>Modern Standby: the computer runs for a few seconds again and again while nobody looks at it.</summary>
    [Fact]
    public void Night_of_short_awakenings_does_not_use_up_the_countdown()
    {
        var m = Counting();
        for (var i = 0; i < 200; i++)
        {
            m.Advance(TimeSpan.FromMinutes(3), asleep: true);
            Assert.Null(m.Eval().Restart);
            m.Advance(TimeSpan.FromSeconds(5));
        }

        m.Advance(TimeSpan.FromMinutes(3), asleep: true);

        Assert.Equal(m.Now + Minimum, m.Eval().CountdownEndsUtc);
    }

    [Fact]
    public void Somebody_who_comes_back_sees_the_countdown_for_a_minute_in_any_case()
    {
        var m = Counting();
        var awake = TimeSpan.Zero;
        while (awake < TimeSpan.FromMinutes(70))
        {
            m.Advance(TimeSpan.FromMinutes(10), asleep: true);
            m.Eval();
            m.Advance(TimeSpan.FromSeconds(50));
            awake += TimeSpan.FromSeconds(50);
        }

        m.Advance(TimeSpan.FromHours(10), asleep: true);

        Assert.Equal(m.Now + TimeSpan.FromMinutes(1), m.Eval().CountdownEndsUtc);
    }

    [Fact]
    public void Countdown_that_ended_while_the_service_was_stopped_is_shown_again()
    {
        var m = Counting();

        m.Advance(TimeSpan.FromMinutes(m.Policy.FinalCountdownMinutes + 20)); // awake, but nothing evaluated and nothing was shown
        var d = m.Eval();

        Assert.Null(d.Restart);
        Assert.True(d.CountdownEndsUtc - m.Now >= Minimum - TimeSpan.FromSeconds(1));
        m.RunUntil(x => x.Restart is not null, TimeSpan.FromMinutes(6));
    }

    [Fact]
    public void Countdown_is_evaluated_at_least_once_a_minute_and_ends_on_time()
    {
        var m = Counting();
        var ends = m.Eval().CountdownEndsUtc!.Value;

        var d = m.RunUntil(x => x.Restart is not null, TimeSpan.FromHours(1), x => Assert.True(x.NextEvaluation <= TimeSpan.FromMinutes(1), x.NextEvaluation.ToString()));

        Assert.NotNull(d.Restart);
        Assert.Equal(ends, m.Now, TimeSpan.FromSeconds(3));
    }

    [Fact]
    public void User_can_cancel_a_scheduled_restart()
    {
        var (m, _) = Scheduled();
        Assert.True(m.Eval().CanCancelSchedule);

        var r = m.Engine.CancelSchedule(m.Policy, m.Ctx, "alice");

        Assert.Equal(ActionCode.Accepted, r.Code);
        Assert.Null(r.Decision.ScheduledRestartUtc);
        Assert.False(r.Decision.CanCancelSchedule);
        Assert.True(r.Decision.CanSchedule);
        Assert.Contains(r.Decision.Events, e => e.Id == EventIds.ScheduleCancelled && e.Message.Contains("alice"));
        m.Advance(TimeSpan.FromHours(3));
        Assert.Null(m.Eval().CountdownEndsUtc);
    }

    [Fact]
    public void User_can_cancel_the_countdown_of_a_restart_they_scheduled()
    {
        var (m, _) = Scheduled();
        Assert.True(m.RunUntil(d => d.State == EngineState.FinalWarning, TimeSpan.FromHours(3)).CanCancelSchedule);

        var r = m.Engine.CancelSchedule(m.Policy, m.Ctx, "alice");

        Assert.True(r.Accepted);
        Assert.Null(r.Decision.CountdownEndsUtc);
        Assert.Equal(EngineState.Warning, r.Decision.State);
    }

    [Fact]
    public void Cancelling_after_the_deadline_starts_the_mandatory_countdown()
    {
        var (m, _) = Scheduled();
        m.Advance(TimeSpan.FromHours(50), asleep: true); // the deadline passed during sleep
        Assert.True(m.Eval().CanCancelSchedule);

        var d = m.Engine.CancelSchedule(m.Policy, m.Ctx, "alice").Decision;

        Assert.False(d.CanCancelSchedule);
        m.RunUntil(x => x.Restart is { UserInitiated: false }, TimeSpan.FromHours(2));
    }

    /// <summary>The policy brings the deadline forward, before the time that the user chose: that time is of no use any more, and the
    /// user has to know it.</summary>
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void Time_chosen_by_the_user_ends_when_the_deadline_comes_before_it(bool mandatory, bool settled)
    {
        var (m, _) = Scheduled(p => p with { MaximumUptimeHours = 200, MandatoryRestart = mandatory });
        var at = m.Now.AddHours(20);
        Assert.True(m.Engine.ScheduleRestart(m.Policy, m.Ctx, at, "alice").Accepted);
        m.Policy = m.Policy with { MaximumUptimeHours = 130 };
        m.PolicySettled = settled;

        var d = m.Eval();

        var ended = mandatory && settled;
        Assert.Equal((ended ? null : at, !ended, ended), (d.ScheduledRestartUtc, d.CanCancelSchedule, d.NotificationDue));
        Assert.Equal(ended, d.Events.Any(e => e.Id == EventIds.ScheduleCancelled));
        Assert.True(!ended || (d.CanSchedule && d.DeadlineUtc < at));
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void Time_chosen_by_the_user_does_not_end_silently_with_the_audit_mode_or_without_the_product(bool enabled, bool audit)
    {
        var (m, _) = Scheduled();
        m.Policy = m.Policy with { Enabled = enabled, AuditMode = audit };

        var d = m.Eval();

        Assert.Null(d.ScheduledRestartUtc);
        Assert.Single(d.Events, e => e.Id == EventIds.ScheduleCancelled);
        Assert.DoesNotContain(m.Eval().Events, e => e.Id == EventIds.ScheduleCancelled);
    }

    [Fact]
    public void Time_chosen_by_the_user_stays_when_the_mandatory_countdown_would_end_later()
    {
        var (m, _) = Scheduled(p => p with { MaximumUptimeHours = 200 });
        m.Engine.CancelSchedule(m.Policy, m.Ctx, "alice");
        m.RunUntil(_ => m.UptimeHours > 140, TimeSpan.FromHours(20));
        var at = m.Now.AddHours(2);
        Assert.True(m.Engine.ScheduleRestart(m.Policy, m.Ctx, at, "alice").Accepted);

        m.Policy = m.Policy with { MaximumUptimeHours = 130, FinalCountdownMinutes = 240 }; // the deadline is over

        var d = m.Eval();
        Assert.Equal((EngineState.FinalWarning, true), (d.State, d.CanCancelSchedule));
        Assert.Equal(at, d.CountdownEndsUtc!.Value, TimeSpan.FromSeconds(1));
    }

    [Fact]
    public void Mandatory_countdown_cannot_be_cancelled()
    {
        var m = Counting();
        Assert.False(m.Eval().CanCancelSchedule);

        var r = m.Engine.CancelSchedule(m.Policy, m.Ctx, "alice");

        Assert.Equal(ActionCode.NotAllowed, r.Code);
        Assert.NotNull(r.Decision.CountdownEndsUtc);
        Assert.DoesNotContain(r.Decision.Events, e => e.Id == EventIds.ScheduleCancelled);
    }

    [Fact]
    public void Suspension_dated_in_the_future_by_a_wrong_clock_ends_within_a_day()
    {
        var m = Counting();
        m.State.RestartBlockedUntilUtc = m.Now.AddYears(3);
        Assert.Equal("RebootLoopProtection", m.RunUntil(d => d.DeferralReason is not null, TimeSpan.FromHours(1)).DeferralReason);

        m.RunUntil(d => d.Restart is not null, TimeSpan.FromHours(26));

        Assert.Null(m.State.RestartBlockedUntilUtc);
    }

    [Fact]
    public void Restarts_dated_in_the_future_do_not_count_for_loop_protection()
    {
        var m = Counting();
        for (var i = 0; i < RebootEngine.MaxAutomaticRestartsPer24Hours; i++)
        {
            m.State.RestartHistory.Add(new RestartRecord { Id = Guid.NewGuid(), RequestedUtc = m.Now.AddYears(1), ElapsedAtRequestMs = 1_000_000_000 });
        }

        Assert.NotNull(m.RunUntil(d => d.Restart is not null, TimeSpan.FromHours(1)).Restart);
    }
}
