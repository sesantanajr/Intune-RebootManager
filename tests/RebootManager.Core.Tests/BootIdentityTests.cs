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

        var upgrade = m.Now;
        var first = m.Eval();
        Assert.Equal(cycle, first.CycleId);
        Assert.True(first.NotificationDue);
        Assert.Equal(upgrade.AddHours(m.Policy.MinimumNoticeHours), first.DeadlineUtc!.Value, TimeSpan.FromSeconds(1));
        m.RunUntil(x => x.Restart is not null, TimeSpan.FromHours(6));
        Assert.Equal(upgrade.AddHours(m.Policy.MinimumNoticeHours), m.Now, TimeSpan.FromSeconds(3));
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
