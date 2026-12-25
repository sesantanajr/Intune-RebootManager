using RebootManager.Core.Engine;
using RebootManager.Core.Policy;
using RebootManager.Core.State;

namespace RebootManager.Core.Tests;

/// <summary>Is this the same kernel as the last time? A wrong "yes" repeats a restart, a wrong "no" loses the cycle.</summary>
public sealed class BootIdentityTests
{
    private static TestMachine WithIdentity(TimeSpan uptime) => new(TestMachine.Enforce(), uptime) { Kernel = "first" };

    [Fact]
    public void Quick_restart_shortly_after_the_boot_starts_a_new_cycle()
    {
        var m = WithIdentity(TimeSpan.FromSeconds(60));
        var before = m.Eval().CycleId;

        m.Reboot(ShutdownKind.Restart, TimeSpan.FromSeconds(10)); // up for 30 s, inside the clock tolerance

        Assert.NotEqual(before, m.Eval().CycleId);
    }

    [Fact]
    public void Restart_with_the_clock_moved_back_starts_a_new_cycle()
    {
        var m = WithIdentity(TimeSpan.FromHours(1));
        var before = m.Eval().CycleId;

        m.Reboot(ShutdownKind.Restart, TimeSpan.FromSeconds(30));
        m.Now -= TimeSpan.FromDays(400); // dead clock battery
        m.Biased = m.Unbiased = (long)TimeSpan.FromHours(2).TotalMilliseconds;

        Assert.NotEqual(before, m.Eval().CycleId);
    }

    [Fact]
    public void Clock_moved_forward_in_the_same_kernel_keeps_the_cycle()
    {
        var m = WithIdentity(TimeSpan.FromHours(1));
        var before = m.Eval().CycleId;

        m.Advance(TimeSpan.FromMinutes(1));
        m.Now += TimeSpan.FromDays(1);
        var after = m.Eval();

        Assert.Equal(before, after.CycleId);
        Assert.Contains(after.Events, e => e.Id == EventIds.ClockChanged);
    }

    [Fact]
    public void Identity_recreated_in_the_same_kernel_keeps_the_cycle()
    {
        var m = WithIdentity(TimeSpan.FromHours(30));
        var before = m.Eval().CycleId;

        m.Advance(TimeSpan.FromMinutes(20));
        m.Kernel = "recreated by a reinstallation";

        Assert.Equal(before, m.Eval().CycleId);
        m.Advance(TimeSpan.FromMinutes(20));
        Assert.Equal(before, m.Eval().CycleId);
    }

    [Fact]
    public void Without_identity_any_step_back_of_the_tick_count_is_a_new_kernel()
    {
        var m = new TestMachine(TestMachine.Enforce(), TimeSpan.FromSeconds(100));
        var before = m.Eval().CycleId;

        m.Reboot(ShutdownKind.Restart, TimeSpan.FromSeconds(20)); // up for 30 s

        Assert.NotEqual(before, m.Eval().CycleId);
    }

    [Fact]
    public void State_written_by_version_1_0_keeps_its_cycle_snoozes_and_deadline()
    {
        var dir = Path.Combine(Path.GetTempPath(), "rm-state-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            File.Copy(Fixture("state-1.0.0.json"), Path.Combine(dir, "state.json"));
            var load = new StateStore(dir).Load();
            Assert.False(load.Recovered, load.Problem);
            var m = new TestMachine(TestMachine.Enforce()) { State = load.State!, Kernel = "created by 2.0" };
            m.Engine = new RebootEngine(m.State);
            m.Now = TestMachine.Start.AddHours(121);
            m.Biased = m.Unbiased = (long)TimeSpan.FromHours(121).TotalMilliseconds + 600_000;

            var d = m.Eval();

            Assert.Equal(new Guid("845790f6-a08a-4971-804f-6731dd9dcc68"), d.CycleId);
            Assert.Equal(1, d.SnoozesUsed);
            Assert.Equal(EngineState.Snoozed, d.State);
            Assert.Equal(new DateTime(2026, 3, 9, 7, 50, 0, DateTimeKind.Utc), d.DeadlineUtc!.Value, TimeSpan.FromSeconds(1));
            Assert.Equal("created by 2.0", m.State.Cycle!.KernelSessionId);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    /// <summary>Version 1.0 kept a chosen time on the clock of the uptime, which may not count sleep.</summary>
    [Theory]
    [InlineData(UptimeCalculation.IncludeSleep)]
    [InlineData(UptimeCalculation.ExcludeSleep)]
    public void Time_that_the_user_chose_in_version_1_0_stays(UptimeCalculation calculation)
    {
        var m = new TestMachine(TestMachine.Enforce(p => p with { UptimeCalculation = calculation }), TimeSpan.FromHours(1));
        m.Eval();
        m.Advance(TimeSpan.FromHours(60), asleep: true);
        m.RunUntil(d => d.CanSchedule, TimeSpan.FromHours(150));
        var at = m.Now.AddHours(20);
        Assert.True(m.Engine.ScheduleRestart(m.Policy, m.Ctx, at, "alice").Accepted);
        var c = m.State.Cycle!;
        c.Clock = null;
        c.ScheduledRestartElapsedMs = c.ElapsedMs(calculation, m.Biased, m.Unbiased) + (long)TimeSpan.FromHours(20).TotalMilliseconds;

        for (var i = 0; i < 3; i++)
        {
            m.Advance(TimeSpan.FromMinutes(1));
            Assert.Equal(at, m.Eval().ScheduledRestartUtc!.Value, TimeSpan.FromSeconds(1));
        }
    }

    /// <summary>Version 1.0 also wrote down a first reminder when a weekend without reminders kept it back.</summary>
    [Fact]
    public void Reminder_that_version_1_0_did_not_show_does_not_begin_the_notice()
    {
        var m = TestMachine.WarmedUp(TestMachine.Enforce(p => p with { WeekendBehavior = WeekendBehavior.PauseReminders }), TimeSpan.FromHours(170)); // a Monday
        var c = m.State.Cycle!;
        c.Clock = null;
        c.FirstNotificationElapsedMs = (long)TimeSpan.FromHours(120).TotalMilliseconds;
        c.FirstNotificationUtc = m.Now.AddHours(-50);

        var d = m.Eval();

        Assert.True(d.NotificationDue);
        Assert.Equal(m.Now.AddHours(m.Policy.MinimumNoticeHours), d.DeadlineUtc!.Value, TimeSpan.FromSeconds(1));
    }

    /// <summary>Version 1.0 could not restart a computer with a user signed in (error 1191): it gave up after its last attempt.</summary>
    [Fact]
    public void Computer_that_version_1_0_could_not_restart_starts_over_with_the_notice_of_the_policy()
    {
        var m = TestMachine.WarmedUp(TestMachine.Enforce(), TimeSpan.FromHours(121));
        m.Eval();
        for (var i = 0; i < 5; i++)
        {
            m.RunUntil(x => x.CanSnooze, TimeSpan.FromHours(20));
            Assert.True(m.Engine.Snooze(m.Policy, m.Ctx, null, "alice").Accepted);
        }

        for (var i = 0; i < 4; i++)
        {
            var d = m.RunUntil(x => x.Restart is not null, TimeSpan.FromHours(50));
            m.Engine.OnRestartRequestResult(m.Policy, m.Ctx, d.Restart!.Id, false, "(1191)");
            m.State.RestartHistory.Add(new RestartRecord { Id = d.Restart.Id, RequestedUtc = m.Now, ElapsedAtRequestMs = d.ElapsedMs }); // 1.0 kept it
        }

        m.State.RestartBlockedUntilUtc = m.Now.AddHours(20);
        Assert.True(m.State.Cycle!.AutomaticRestartSuspended);
        var cycle = m.State.Cycle.CycleId;
        m.Advance(TimeSpan.FromHours(40));

        m.Engine.ForgetFailedRestarts();

        Assert.Empty(m.State.RestartHistory);
        Assert.Null(m.State.RestartBlockedUntilUtc);
        var upgrade = m.Now;
        var first = m.Eval();
        Assert.Contains("are forgotten", Assert.Single(first.Events, e => e.Id == EventIds.ApplicationUpdated).Message);
        Assert.Equal(cycle, first.CycleId);
        Assert.True(first.NotificationDue);
        Assert.Equal(upgrade.AddHours(m.Policy.MinimumNoticeHours), first.DeadlineUtc!.Value, TimeSpan.FromSeconds(1));
        m.RunUntil(x => x.Restart is not null, TimeSpan.FromHours(6));
        Assert.Equal(upgrade.AddHours(m.Policy.MinimumNoticeHours), m.Now, TimeSpan.FromSeconds(3));
    }

    /// <summary>The event log says that a Fast Startup belongs to the running kernel. It must not be discovered later, only because the
    /// clock is set back.</summary>
    [Theory]
    [InlineData(true)] // right after the start of the kernel
    [InlineData(false)] // it looks older than the kernel, because the clock was set forward after it
    public void Clock_that_is_set_back_does_not_reveal_an_old_fast_startup(bool rightAfterTheBoot)
    {
        var m = new TestMachine(TestMachine.Enforce(p => p with { AcceptHybridShutdown = rightAfterTheBoot }), TimeSpan.FromSeconds(30)) { Kernel = "first" };
        if (rightAfterTheBoot)
        {
            m.Eval();
            m.HybridBoot(TimeSpan.FromMinutes(1));
        }
        else
        {
            m.Boot = m.Boot with { LastHybridBootUtc = m.Now.AddHours(-2) };
        }

        m.Eval();
        m.Advance(TimeSpan.FromHours(12));
        m.Eval();
        m.Policy = m.Policy with { AcceptHybridShutdown = true };
        m.Now = m.Now.AddDays(-1);

        Assert.InRange(m.Eval().ElapsedMs / 3_600_000.0, 11.9, 12.1);
    }

    [Fact]
    public void Hibernation_before_the_installation_is_not_a_new_resume()
    {
        var m = new TestMachine(TestMachine.Enforce(), TimeSpan.FromHours(20)) { Kernel = "first" };
        m.Boot = new BootObservation { PreviousShutdown = ShutdownKind.Restart, LastHibernateResumeUtc = m.Now.AddHours(-5) };
        m.Eval();
        m.Advance(TimeSpan.FromMinutes(1));

        Assert.Null(Resumed(m));
        m.Boot = m.Boot with { LastHibernateResumeUtc = m.Now };
        Assert.NotNull(Resumed(m));
    }

    private static long? Resumed(TestMachine m)
    {
        m.Eval();
        return m.State.Cycle!.GraceFloorElapsedMs;
    }

    [Fact]
    public void Update_of_the_program_while_an_attempt_is_under_way_forgets_that_attempt_too()
    {
        var m = TestMachine.WarmedUp(TestMachine.Enforce(), TimeSpan.FromHours(168));
        m.RunUntil(x => x.Restart is not null, TimeSpan.FromHours(5)); // an application blocks it, and the setup comes

        m.Engine.ForgetFailedRestarts();

        var d = m.Eval();
        Assert.Equal(EngineState.Warning, d.State);
        Assert.True(d.NotificationDue);
        Assert.Equal(0, m.State.Cycle!.RestartAttempts);
    }

    [Fact]
    public void Update_of_the_program_keeps_the_reminders_of_a_computer_without_failed_restarts()
    {
        var m = TestMachine.WarmedUp(TestMachine.Enforce(), TimeSpan.FromHours(125));
        m.Eval();
        Assert.True(m.Engine.Snooze(m.Policy, m.Ctx, null, "alice").Accepted);
        var before = m.Eval();

        m.Engine.ForgetFailedRestarts();

        var after = m.Eval();
        Assert.Equal((before.SnoozesUsed, before.SnoozeUntilUtc, before.DeadlineUtc), (after.SnoozesUsed, after.SnoozeUntilUtc, after.DeadlineUtc));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Fast_startup_before_the_installation_does_not_shorten_its_grace_period(bool recovered)
    {
        var m = new TestMachine(TestMachine.Enforce(p => p with { AcceptHybridShutdown = true }), TimeSpan.FromHours(400)) { Kernel = "first" };
        m.Boot = new BootObservation { PreviousShutdown = ShutdownKind.Restart, LastHybridBootUtc = m.Now.AddHours(-200) };
        if (recovered)
        {
            m.Engine.RecoverFromCorruption(m.Ctx, m.Policy, "test");
        }

        var start = m.Now;
        Assert.InRange(TimeSpan.FromMilliseconds(m.Eval().ElapsedMs).TotalHours, 199.9, 200.1); // since the accepted boot, in the first reminder
        m.RunUntil(x => x.Restart is not null, TimeSpan.FromHours(48));

        Assert.True(m.Now - start >= TimeSpan.FromHours(m.Policy.FirstInstallGraceHours), $"restart {m.Now - start} after the installation");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Restart_does_not_end_the_grace_period_of_the_installation(bool fastStartup)
    {
        var m = new TestMachine(TestMachine.Enforce(p => p with { MaximumUptimeHours = 24, WarningThresholdHours = 12, FirstInstallGraceHours = 100, AcceptHybridShutdown = true }), TimeSpan.FromHours(1)) { Kernel = "first" };
        var installed = m.Now;
        var first = m.Eval().CycleId;
        m.Advance(TimeSpan.FromHours(10));
        m.Eval();

        if (fastStartup)
        {
            m.HybridBoot(TimeSpan.FromHours(1));
        }
        else
        {
            m.Reboot(ShutdownKind.Restart, TimeSpan.FromHours(1));
        }

        Assert.NotEqual(first, m.Eval().CycleId);
        m.RunUntil(x => x.Restart is not null, TimeSpan.FromHours(200));
        Assert.Equal(installed.AddHours(100), m.Now, TimeSpan.FromMinutes(1));
    }

    [Fact]
    public void Fast_startup_is_recognized_after_the_clock_was_set_back()
    {
        var m = new TestMachine(TestMachine.Enforce(p => p with { AcceptHybridShutdown = true }), TimeSpan.FromHours(1)) { Kernel = "first" };
        m.Eval();
        m.Advance(TimeSpan.FromHours(20));
        m.HybridBoot(TimeSpan.FromHours(1));
        var cycle = m.Eval().CycleId;
        m.Advance(TimeSpan.FromHours(5));
        m.Now = m.Now.AddHours(-10);
        Assert.Equal(cycle, m.Eval().CycleId);

        m.HybridBoot(TimeSpan.FromHours(1));

        Assert.NotEqual(cycle, m.Eval().CycleId);
    }

    [Theory]
    [InlineData(10 * 60)]
    [InlineData(20)]
    public void Update_of_the_program_keeps_the_restart_that_the_user_scheduled(int minutes)
    {
        var m = TestMachine.WarmedUp(TestMachine.Enforce(), TimeSpan.FromHours(168));
        var d = m.RunUntil(x => x.Restart is not null, TimeSpan.FromHours(5));
        m.Engine.OnRestartRequestResult(m.Policy, m.Ctx, d.Restart!.Id, false, "(1191)");
        m.Policy = m.Policy with { MaximumUptimeHours = 200 };
        var at = m.Now.AddMinutes(minutes);
        Assert.True(m.Engine.ScheduleRestart(m.Policy, m.Ctx, at, "alice").Accepted);
        m.Advance(TimeSpan.FromMinutes(10)); // the shorter one is in its countdown
        m.Eval();

        m.Engine.ForgetFailedRestarts();

        d = m.Eval();
        Assert.Equal(at, (d.ScheduledRestartUtc ?? d.CountdownEndsUtc)!.Value, TimeSpan.FromSeconds(1));
        Assert.True(d.CanCancelSchedule);
        Assert.True(m.RunUntil(x => x.Restart is not null, TimeSpan.FromHours(11)).Restart!.UserInitiated);
        Assert.Equal(at, m.Now, TimeSpan.FromSeconds(1));
    }

    /// <summary>Nothing stopped that restart. The computer was shut down instead, and the policy wants a restart.</summary>
    [Fact]
    public void Attempt_that_ends_in_a_shutdown_is_not_a_failed_one()
    {
        var m = TestMachine.WarmedUp(TestMachine.Enforce(p => p with { AcceptFullShutdown = false, RestartRetryLimit = 0 }), TimeSpan.FromHours(167));
        for (var shutdowns = 0; shutdowns < 2; shutdowns++)
        {
            m.RunUntil(d => d.Restart is not null, TimeSpan.FromHours(2));
            Assert.Equal(1, m.State.Cycle!.RestartAttempts);
            m.Reboot(ShutdownKind.PowerOff, TimeSpan.FromMinutes(1));
        }

        m.RunUntil(d => d.Restart is not null, TimeSpan.FromHours(2));
        m.RunUntil(d => d.State == EngineState.RestartPending, TimeSpan.FromMinutes(11)); // an application blocks this one

        Assert.True(m.State.Cycle!.AutomaticRestartSuspended);
    }

    [Fact]
    public void Attempt_that_ends_in_a_shutdown_leaves_the_failed_ones_before_it()
    {
        var m = TestMachine.WarmedUp(TestMachine.Enforce(p => p with { AcceptFullShutdown = false }), TimeSpan.FromHours(167));
        m.RunUntil(d => d.Restart is not null, TimeSpan.FromHours(2));
        m.RunUntil(d => d.State == EngineState.RestartPending, TimeSpan.FromMinutes(11)); // an application blocks this one
        m.RunUntil(d => d.Restart is not null, TimeSpan.FromHours(2));
        Assert.Equal(2, m.State.Cycle!.RestartAttempts);

        m.Reboot(ShutdownKind.PowerOff, TimeSpan.FromMinutes(1));
        m.Eval();

        Assert.Equal(1, m.State.Cycle!.RestartAttempts);
    }

    [Fact]
    public void Boot_that_the_policy_does_not_accept_ends_the_pending_restart_without_confirming_it()
    {
        var m = WithIdentity(TimeSpan.FromHours(1));
        m.Policy = TestMachine.Enforce(p => p with { AcceptFullShutdown = false });
        m.Eval();
        Assert.NotNull(m.Engine.RestartNow(m.Policy, m.Ctx, "alice").Decision.Restart);

        m.Reboot(ShutdownKind.PowerOff, TimeSpan.FromMinutes(5)); // the user turned the device off instead
        var d = m.Eval();

        Assert.DoesNotContain(d.Events, e => e.Id == EventIds.RestartConfirmed);
        Assert.Contains(d.Events, e => e.Id == EventIds.BootNotAccepted);
        Assert.NotEqual(EngineState.RestartInitiated, d.State);
        Assert.True(d.CanRestartNow);
        m.Advance(TimeSpan.FromMinutes(11));
        Assert.DoesNotContain(m.Eval().Events, e => e.Id == EventIds.RestartFailed);
    }

    /// <summary>A time that is forgotten there would jump when the policy counts the uptime in another way.</summary>
    [Fact]
    public void All_times_of_the_cycle_move_with_its_clock()
    {
        var cycle = new CycleState();
        var times = typeof(CycleState).GetProperties().Where(x => x.PropertyType == typeof(long?) && x.Name.EndsWith("ElapsedMs", StringComparison.Ordinal)).ToList();
        times.ForEach(x => x.SetValue(cycle, 1000L));

        cycle.MoveTimers(50);

        Assert.True(times.Count > 10);
        Assert.Equal([nameof(CycleState.ScheduledRestartElapsedMs)], times.Where(x => (long?)x.GetValue(cycle) != 1050).Select(x => x.Name)); // a time of day
    }

    /// <summary>The user turned the computer off before the time of the restart, and the policy does not accept that as a restart.</summary>
    [Theory]
    [InlineData(UptimeCalculation.IncludeSleep, 20, 5)]
    [InlineData(UptimeCalculation.IncludeSleep, 60, 5)]
    [InlineData(UptimeCalculation.ExcludeSleep, 20, 5)]
    [InlineData(UptimeCalculation.ExcludeSleep, 20, 60)]
    public void Boot_that_the_policy_does_not_accept_keeps_the_restart_that_the_user_scheduled(UptimeCalculation calculation, int minutes, int off)
    {
        var m = TestMachine.WarmedUp(TestMachine.Enforce(p => p with { AcceptFullShutdown = false, UptimeCalculation = calculation }), TimeSpan.FromHours(125));
        m.Kernel = "first";
        m.Eval();
        var at = m.Now.AddMinutes(minutes);
        Assert.True(m.Engine.ScheduleRestart(m.Policy, m.Ctx, at, "alice").Accepted);
        m.Advance(TimeSpan.FromMinutes(8)); // the countdown of the shorter time runs
        m.Eval();
        m.Reboot(ShutdownKind.PowerOff, TimeSpan.FromMinutes(off));

        var d = m.Eval();

        Assert.Contains(d.Events, e => e.Id == EventIds.BootNotAccepted);
        Assert.True(d.CanCancelSchedule);
        var due = at > m.Now.AddMinutes(5) ? at : m.Now.AddMinutes(m.Policy.FinalCountdownMinutes); // a time that is over gets a whole countdown
        Assert.True(m.RunUntil(x => x.Restart is not null, TimeSpan.FromHours(2)).Restart!.UserInitiated);
        Assert.Equal(due, m.Now, TimeSpan.FromSeconds(2));
    }

    [Fact]
    public void Unreadable_boot_information_is_reported_when_it_changes_and_not_at_every_evaluation()
    {
        var m = WithIdentity(TimeSpan.FromHours(1));
        m.Eval();
        m.Boot = new BootObservation { Available = false };

        var reports = 0;
        for (var i = 0; i < 5; i++)
        {
            m.Advance(TimeSpan.FromMinutes(1));
            reports += m.Eval().Events.Count(e => e.Id == EventIds.BootInconclusive);
        }

        Assert.Equal(1, reports);
        m.Boot = new BootObservation();
        m.Eval();
        m.Boot = new BootObservation { Available = false };
        Assert.Contains(m.Eval().Events, e => e.Id == EventIds.BootInconclusive);
    }

    [Fact]
    public void Unreadable_boot_information_cancels_the_countdown_and_says_why()
    {
        var m = new TestMachine(TestMachine.Enforce(p => p with { FirstInstallGraceHours = 0 })) { Kernel = "first" };
        m.Eval();
        var d = m.RunUntil(x => x.State == EngineState.FinalWarning, TimeSpan.FromDays(8));

        m.Boot = new BootObservation { Available = false };
        m.Advance(TimeSpan.FromSeconds(30));
        d = m.Eval();

        Assert.Null(d.CountdownEndsUtc);
        Assert.Contains("boot information", Assert.Single(d.Events, e => e.Id == EventIds.CountdownCancelled).Message);
        Assert.Equal("BootInformationUnavailable", d.DeferralReason);
    }

    internal static string Fixture(string name, [System.Runtime.CompilerServices.CallerFilePath] string source = "") =>
        Path.Combine(Path.GetDirectoryName(source)!, "Fixtures", name);
}
