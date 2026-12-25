using RebootManager.Core.Engine;
using RebootManager.Core.Policy;

namespace RebootManager.Core.Tests;

/// <summary>The deadline that people see is the moment of the automatic restart, whatever brings it about, and it always respects the
/// notice and the grace periods of the policy.</summary>
public sealed class DeadlineTests
{
    private static readonly TimeSpan H = TimeSpan.FromHours(1);
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);

    /// <summary>Postpones every reminder until no snooze is left.</summary>
    private static EngineDecision PostponeAll(TestMachine m)
    {
        var d = m.RunUntil(x => x.NotificationDue, 200 * H);
        while (d.CanSnooze)
        {
            d = m.Engine.Snooze(m.Policy, m.Ctx, null, "alice").Decision;
            if (d.SnoozesRemaining > 0)
            {
                d = m.RunUntil(x => x.NotificationDue, 24 * H);
            }
        }

        return d;
    }

    [Fact]
    public void Last_snooze_moves_the_deadline_on_the_screen_to_the_restart_that_follows_it()
    {
        var m = new TestMachine(TestMachine.Enforce(), H);

        var last = PostponeAll(m);

        Assert.Equal(EngineState.Snoozed, last.State);
        Assert.Equal(last.SnoozeUntilUtc!.Value.AddMinutes(15), last.DeadlineUtc!.Value, Second);
        var d = m.RunUntil(x => x.Restart is not null, H);
        Assert.Equal(last.DeadlineUtc!.Value, m.Now, Second);
        Assert.Equal("All snoozes used", d.Restart!.Reason);
    }

    [Fact]
    public void Used_up_snoozes_do_not_shorten_the_minimum_notice()
    {
        var m = new TestMachine(TestMachine.Enforce(p => p with { SnoozeSequence = "30", MaximumSnoozes = 1, MinimumNoticeHours = 4 }), 100 * H);
        m.RunUntil(x => x.NotificationDue, 30 * H);
        var restart = m.Now + (4 * H);
        var d = PostponeAll(m);
        Assert.Equal(restart, d.DeadlineUtc!.Value, Second);

        d = m.RunUntil(x => x.NotificationDue, H);

        Assert.Equal((EngineState.Warning, Stage.Critical, false), (d.State, d.Stage, d.CanSnooze));
        Assert.Equal(restart, m.RunUntil(x => x.State == EngineState.FinalWarning, 5 * H).CountdownEndsUtc!.Value, Second);
        m.RunUntil(x => x.Restart is not null, H);
        Assert.Equal(restart, m.Now, Second);
    }

    [Fact]
    public void Used_up_snoozes_do_not_shorten_the_grace_period_of_the_first_installation()
    {
        var m = new TestMachine(TestMachine.Enforce(), 130 * H); // the program arrives at a computer that is already late
        var restart = m.Now + (24 * H);

        Assert.Equal(restart, PostponeAll(m).DeadlineUtc!.Value, Second);
        m.RunUntil(x => x.Restart is not null, 48 * H);

        Assert.Equal(restart, m.Now, Second);
    }

    [Fact]
    public void Last_snooze_that_ended_during_sleep_is_followed_by_the_grace_period_after_a_resume()
    {
        var m = new TestMachine(TestMachine.Enforce(p => p with { PostResumeGraceMinutes = 60 }), H) { Kernel = "first" };
        PostponeAll(m);

        m.Advance(8 * H, asleep: true);
        var d = m.Eval();

        Assert.Equal(m.Now + H, d.DeadlineUtc!.Value, Second);
        Assert.Null(d.Restart);
        var resumed = m.Now;
        m.RunUntil(x => x.Restart is not null, 2 * H);
        Assert.Equal(resumed + H, m.Now, Second);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Time_after_a_resume_or_a_sign_in_begins_before_the_first_reminder_too(bool signIn)
    {
        var m = new TestMachine(TestMachine.Enforce(p => p with { MaximumUptimeHours = 4, WarningThresholdHours = 3, MinimumNoticeHours = 0, FirstInstallGraceHours = 0, PostResumeGraceMinutes = 240, PostLogonGraceMinutes = 240 }), 2 * H);
        m.Eval();
        SomebodyIsBack(m, signIn);
        var back = m.Now;

        Assert.Equal(back + (4 * H), m.Eval().DeadlineUtc!.Value, Second);
        m.RunUntil(x => x.Restart is not null, 12 * H);

        Assert.Equal(back + (4 * H), m.Now, Second);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Time_after_a_resume_or_a_sign_in_is_kept_when_the_last_snooze_is_shorter(bool signIn)
    {
        var m = new TestMachine(TestMachine.Enforce(p => p with { SnoozeSequence = "15", MaximumSnoozes = 1, MinimumNoticeHours = 0, PostResumeGraceMinutes = 60, PostLogonGraceMinutes = 60 }), H);
        m.RunUntil(x => x.NotificationDue, 200 * H);
        SomebodyIsBack(m, signIn);
        var back = m.Now;
        m.Eval();

        Assert.Equal(back + H, m.Engine.Snooze(m.Policy, m.Ctx, null, "alice").Decision.DeadlineUtc!.Value, Second);
        m.RunUntil(x => x.Restart is not null, 12 * H);

        Assert.Equal(back + H, m.Now, Second);
    }

    [Fact]
    public void Time_after_a_sign_in_is_kept_when_the_reminders_start_over()
    {
        var m = new TestMachine(TestMachine.Enforce(p => p with { MinimumNoticeHours = 0, FirstInstallGraceHours = 0, PostLogonGraceMinutes = 240 }), TimeSpan.FromHours(166.5));
        m.Eval();
        m.LastLogon = m.Now;
        var back = m.Now;
        Assert.Equal(back + (4 * H), m.Eval().DeadlineUtc!.Value, Second);

        m.Policy = m.Policy with { WarningThresholdHours = 167 };

        Assert.Equal(EngineState.Monitoring, m.Eval().State);
        m.RunUntil(x => x.Restart is not null, 12 * H);
        Assert.Equal(back + (4 * H), m.Now, Second);
    }

    /// <summary>The service hears of it later, for example because it starts after somebody has signed in.</summary>
    [Fact]
    public void Time_after_a_sign_in_begins_at_the_sign_in()
    {
        var m = TestMachine.WarmedUp(TestMachine.Enforce(p => p with { PostLogonGraceMinutes = 60 }), TimeSpan.FromHours(167.5));
        m.Eval();
        m.LastLogon = m.Now.AddMinutes(-20);

        Assert.Equal(m.LastLogon.Value + H, m.Eval().DeadlineUtc!.Value, Second);
        m.RunUntil(x => x.Restart is not null, 3 * H);

        Assert.Equal(m.LastLogon.Value + H, m.Now, Second);
    }

    /// <summary>The first reminder comes when the final countdown should already run: then the policy says how much time is left.</summary>
    [Theory]
    [InlineData(167.7, 4)]
    [InlineData(167.75, 0.5)]
    [InlineData(200, 0.5)]
    public void First_reminder_after_the_begin_of_the_countdown_is_overdue(double uptime, double hours)
    {
        var m = new TestMachine(TestMachine.Enforce(p => p with { OverdueBehavior = OverdueBehavior.FinalCountdownAfterGrace, FirstInstallGraceHours = 0 }), TimeSpan.FromHours(uptime));

        Assert.Equal(m.Now.AddHours(hours), m.Eval().DeadlineUtc!.Value, Second);
    }

    /// <summary>After Fast Startup, which counts as a resume by default, somebody signs in a few seconds later. That is not a second
    /// return, and the grace period of the sign-in is not lost because the resume took the last one.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(20)]
    public void Resume_and_the_sign_in_after_it_are_one_return(int seconds)
    {
        var m = TestMachine.WarmedUp(TestMachine.Enforce(p => p with { PostResumeGraceMinutes = 30, PostLogonGraceMinutes = 60 }), 160 * H);
        m.RunUntil(x => x.State == EngineState.FinalWarning, 10 * H);
        for (var i = 1; i <= RebootEngine.MaxGraceExtensions; i++)
        {
            m.Advance(H, asleep: true);
            if (seconds > 0)
            {
                m.Eval();
                m.Advance(TimeSpan.FromSeconds(seconds));
            }

            m.LastLogon = m.Now;
            Assert.Equal(m.Now + H, m.Eval().DeadlineUtc!.Value, Second);
        }

        m.Advance(2 * H, asleep: true);
        m.LastLogon = m.Now;
        Assert.Equal(m.Now + TimeSpan.FromMinutes(5), m.Eval().DeadlineUtc!.Value, Second); // the countdown is only shown again
    }

    private static void SomebodyIsBack(TestMachine m, bool signIn)
    {
        m.Advance(TimeSpan.FromMinutes(30), asleep: !signIn);
        m.LastLogon = signIn ? m.Now : null;
    }

    [Theory]
    [InlineData(4, 240)]
    [InlineData(0, 15)]
    public void Reminders_that_begin_on_a_weekend_without_reminders_begin_on_Monday_with_the_whole_notice(int notice, int minutes)
    {
        var m = new TestMachine(TestMachine.Enforce(p => p with { WeekendBehavior = WeekendBehavior.PauseReminders, FirstInstallGraceHours = 0, MinimumNoticeHours = notice }), 200 * H);
        m.Now = m.Now.AddDays(5); // a Saturday, and the computer is already late
        var monday = m.Now.Date.AddDays(2);
        var restart = monday.AddMinutes(minutes);

        var d = m.Eval();
        Assert.Equal((EngineState.Monitoring, false, false, restart), (d.State, d.CanSnooze, d.CanSchedule, d.DeadlineUtc!.Value));
        d = m.RunUntil(x => x.NotificationDue, 48 * H);

        Assert.Equal(monday, m.Now, Second);
        Assert.Equal(restart, d.DeadlineUtc!.Value, Second);
        m.RunUntil(x => x.Restart is not null, 5 * H);
        Assert.Equal(restart, m.Now, Second);
    }

    [Fact]
    public void Deadline_on_the_screen_counts_with_a_weekend_without_reminders_before_it_begins()
    {
        // Monday 08:00 + 122 h = Saturday 10:00: the first reminder comes on Monday, and the deadline of the uptime is on Sunday.
        var m = new TestMachine(TestMachine.Enforce(p => p with { WeekendBehavior = WeekendBehavior.PauseReminders, WarningThresholdHours = 122, MaximumUptimeHours = 146 }), TimeSpan.Zero);

        Assert.Equal(m.Now.Date.AddDays(7).AddHours(4), m.Eval().DeadlineUtc!.Value, Second);
    }

    [Fact]
    public void First_reminder_does_not_bring_the_deadline_closer()
    {
        // The countdown is as long as the time after the threshold: every first reminder counts as one after the deadline.
        var m = new TestMachine(TestMachine.Enforce(p => p with
        {
            MaximumUptimeHours = 8, WarningThresholdHours = 6, FinalCountdownMinutes = 120, MinimumNoticeHours = 24, OverdueBehavior = OverdueBehavior.FinalCountdownAfterGrace,
        }), H);
        var deadline = m.Eval().DeadlineUtc!.Value;

        Assert.Equal(deadline, m.RunUntil(x => x.NotificationDue, 24 * H).DeadlineUtc!.Value, Second);
    }

    [Theory]
    [InlineData(15)]
    [InlineData(240)]
    public void Without_anybody_signed_in_the_restart_comes_at_the_deadline(int countdown)
    {
        var m = new TestMachine(TestMachine.Enforce(p => p with { FinalCountdownMinutes = countdown }), H);
        m.Sessions.Clear();

        var d = m.RunUntil(x => x.Restart is not null, 200 * H);

        Assert.InRange(m.UptimeHours, 168, 168.01);
        Assert.False(d.Restart!.UserInitiated);
    }

    [Fact]
    public void Somebody_who_signs_in_shortly_before_the_deadline_gets_a_countdown()
    {
        var m = new TestMachine(TestMachine.Enforce(p => p with { FinalCountdownMinutes = 60 }), H);
        m.Sessions.Clear();
        m.RunUntil(x => x.State == EngineState.RestartPending, 200 * H);
        m.Advance(TimeSpan.FromMinutes(5));
        m.Sessions.Add(new SessionInfo(2, "bob", true, false, false, true));
        m.LastLogon = m.Now;

        var d = m.Eval();

        Assert.True(d.NotificationDue);
        Assert.Equal(m.Now + H, d.CountdownEndsUtc!.Value, Second);
    }

    [Fact]
    public void After_the_last_snooze_a_time_up_to_its_deadline_can_be_chosen()
    {
        var m = new TestMachine(TestMachine.Enforce(), H);
        var d = PostponeAll(m); // 30 min, and then the countdown of 15 min
        var at = d.DeadlineUtc!.Value;
        Assert.True(d.CanSchedule);

        Assert.Equal(ActionCode.InvalidTime, m.Engine.ScheduleRestart(m.Policy, m.Ctx, at.AddMinutes(1), "alice").Code);
        Assert.Equal(at, m.Engine.ScheduleRestart(m.Policy, m.Ctx, at, "alice").Decision.DeadlineUtc);

        Assert.True(m.RunUntil(x => x.Restart is not null, 24 * H).Restart!.UserInitiated);
        Assert.Equal(at, m.Now, Second);
    }

    [Theory]
    [InlineData(5)]
    [InlineData(1)]
    public void Cancelled_schedule_gives_the_snooze_back(int maximum)
    {
        var m = new TestMachine(TestMachine.Enforce(p => p with { MaximumSnoozes = maximum }), H);
        m.RunUntil(x => x.NotificationDue, 200 * H);
        var until = m.Engine.Snooze(m.Policy, m.Ctx, null, "alice").Decision.SnoozeUntilUtc!.Value;
        m.Advance(H);
        var d = m.Engine.ScheduleRestart(m.Policy, m.Ctx, m.Now + (4 * H), "alice").Decision;
        Assert.Equal((EngineState.Warning, null), (d.State, d.SnoozeUntilUtc));
        m.Advance(H);

        d = m.Engine.CancelSchedule(m.Policy, m.Ctx, "alice").Decision;

        Assert.Equal((EngineState.Snoozed, until), (d.State, d.SnoozeUntilUtc!.Value));
        d = m.RunUntil(x => x.NotificationDue, 24 * H);
        Assert.Equal(until, m.Now, Second);
        Assert.Equal(maximum == 1 ? EngineState.FinalWarning : EngineState.Warning, d.State);
    }

    [Fact]
    public void Schedule_that_is_cancelled_during_its_countdown_gives_the_last_snooze_back()
    {
        var m = new TestMachine(TestMachine.Enforce(), H);
        var last = PostponeAll(m); // 30 min
        Assert.True(m.Engine.ScheduleRestart(m.Policy, m.Ctx, m.Now.AddMinutes(20), "alice").Accepted);
        var d = m.RunUntil(x => x.State == EngineState.FinalWarning, H);
        Assert.Equal((last.DeadlineUtc!.Value, null), (d.DeadlineUtc!.Value, d.SnoozeUntilUtc));

        d = m.Engine.CancelSchedule(m.Policy, m.Ctx, "alice").Decision;

        Assert.Equal((EngineState.Snoozed, last.SnoozeUntilUtc, last.DeadlineUtc), (d.State, d.SnoozeUntilUtc, d.DeadlineUtc));
        m.RunUntil(x => x.Restart is not null, H);
        Assert.Equal(last.DeadlineUtc!.Value, m.Now, Second);
    }

    [Fact]
    public void Deadline_stays_in_its_place_after_a_restart_that_failed()
    {
        var m = new TestMachine(TestMachine.Enforce(), H);
        var deadline = PostponeAll(m).DeadlineUtc!.Value;
        var d = m.RunUntil(x => x.Restart is not null, H);
        m.Engine.OnRestartRequestResult(m.Policy, m.Ctx, d.Restart!.Id, false, "refused");

        d = m.Eval();

        Assert.Equal(EngineState.RestartPending, d.State);
        Assert.Equal(deadline, d.DeadlineUtc!.Value, Second);
    }

    [Fact]
    public void Closed_reminder_does_not_prolong_the_snooze_of_another_user()
    {
        var m = new TestMachine(TestMachine.Enforce(p => p with { NotificationRepeatMinutes = 240 }), H);
        m.RunUntil(x => x.NotificationDue, 200 * H);
        var until = m.Engine.Snooze(m.Policy, m.Ctx, null, "alice").Decision.SnoozeUntilUtc!.Value;
        m.Advance(6 * H);

        m.Engine.ReportNotification(m.Policy, m.Ctx, NotificationReport.Closed, "dialog", "bob");

        m.RunUntil(x => x.NotificationDue, 24 * H);
        Assert.Equal(until, m.Now, Second);
    }

    [Fact]
    public void Restart_of_the_user_before_the_first_reminder_does_not_begin_the_reminders()
    {
        var m = new TestMachine(TestMachine.Enforce(p => p with { MaximumUptimeHours = 24, WarningThresholdHours = 22, MinimumNoticeHours = 24 }), 2 * H);
        var deadline = m.Eval().DeadlineUtc;

        var d = m.Engine.RestartNow(m.Policy, m.Ctx, "alice").Decision;

        Assert.NotNull(d.Restart);
        Assert.Equal(deadline, d.DeadlineUtc);
        Assert.DoesNotContain(d.Events, e => e.Id == EventIds.WarningThresholdReached);
    }

    [Fact]
    public void Invalid_policy_offers_no_snooze_before_the_first_reminder()
    {
        var m = new TestMachine(TestMachine.Enforce(), 2 * H) { PolicyValid = false };

        var d = m.Eval();

        Assert.Equal((EngineState.PolicyError, false, false), (d.State, d.CanSnooze, d.CanSchedule));
        Assert.False(m.Engine.Snooze(m.Policy, m.Ctx, null, "alice").Accepted);
    }

    [Fact]
    public void Used_up_snoozes_change_nothing_when_the_policy_only_reminds()
    {
        var m = new TestMachine(TestMachine.Enforce(p => p with { ManagementMode = ManagementMode.NotifyOnly }), H);
        var deadline = m.Eval().DeadlineUtc!.Value;

        Assert.Equal(deadline, PostponeAll(m).DeadlineUtc!.Value, Second);
    }

    [Fact]
    public void Deadline_on_the_screen_is_the_end_of_a_later_countdown_too()
    {
        var m = new TestMachine(TestMachine.Enforce(), H);
        var first = m.RunUntil(x => x.Restart is not null, 200 * H);
        m.Engine.OnRestartRequestResult(m.Policy, m.Ctx, first.Restart!.Id, false, "refused");

        var d = m.RunUntil(x => x.State == EngineState.FinalWarning, 2 * H);

        Assert.Equal(m.Now.AddMinutes(15), d.CountdownEndsUtc!.Value, Second);
        Assert.Equal(d.CountdownEndsUtc, d.DeadlineUtc);
    }

    [Fact]
    public void Used_up_snoozes_wait_for_the_maintenance_window_only_until_the_deadline_of_the_uptime()
    {
        // Monday 08:00 is 120 h; the window opens on Sunday, after the 168 h of Wednesday.
        var m = new TestMachine(TestMachine.Enforce(p => p with { MaintenanceWindowEnabled = true, AllowedDays = "Sun" }), 119 * H) { Kernel = "first" };
        m.State.FirstSeenUtc = m.Now;
        PostponeAll(m);
        m.RunUntil(x => x.State == EngineState.DeferredByException, 24 * H);

        var d = m.RunUntil(x => x.State == EngineState.FinalWarning, 200 * H);

        Assert.InRange(m.UptimeHours, 167.74, 167.76);
        Assert.Equal(m.Now.AddMinutes(15), d.CountdownEndsUtc!.Value, Second);
    }
}
