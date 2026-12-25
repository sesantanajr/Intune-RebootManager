using RebootManager.Core.Engine;
using RebootManager.Core.Policy;
using RebootManager.Core.State;

namespace RebootManager.Core.Tests;

public class EngineTests
{
    private static readonly TimeSpan H = TimeSpan.FromHours(1);

    [Fact]
    public void Below_threshold_is_monitoring_without_notification()
    {
        var m = new TestMachine(TestMachine.Enforce(), TimeSpan.FromHours(10));
        var d = m.Eval();
        Assert.Equal(EngineState.Monitoring, d.State);
        Assert.False(d.NotificationDue);
        Assert.Equal(ComplianceStatus.Compliant, d.Compliance);
        Assert.InRange(d.NextEvaluation, TimeSpan.FromSeconds(1), TimeSpan.FromMinutes(15));
    }

    [Fact]
    public void First_warning_at_threshold_offers_first_snooze_of_sequence()
    {
        var m = new TestMachine(TestMachine.Enforce(), TimeSpan.FromHours(120));
        var d = m.Eval();
        Assert.Equal(EngineState.Warning, d.State);
        Assert.True(d.NotificationDue);
        Assert.Equal(Stage.Normal, d.Stage);
        Assert.Equal(5, d.SnoozesRemaining);
        Assert.Equal(480 * 60_000L, d.NextSnoozeMs);
        Assert.True(d.CanSnooze);
        Assert.Equal(ComplianceStatus.WarningPeriod, d.Compliance);
        Assert.Contains(d.Events, e => e.Id == EventIds.WarningThresholdReached);
    }

    [Fact]
    public void Progressive_snoozes_follow_sequence_then_final_countdown_and_restart()
    {
        var m = TestMachine.WarmedUp(TestMachine.Enforce(), TimeSpan.FromHours(119));
        var granted = new List<long>();
        EngineDecision d;
        for (var i = 0; i < 5; i++)
        {
            d = m.RunUntil(x => x.NotificationDue, 24 * H);
            Assert.True(d.CanSnooze);
            var r = m.Engine.Snooze(m.Policy, m.Ctx, null, "alice");
            Assert.True(r.Accepted, r.Message);
            granted.Add((long)(r.Decision.SnoozeUntilUtc!.Value - m.Now).TotalMinutes);
        }

        Assert.Equal([480L, 240, 120, 60, 30], granted);
        d = m.RunUntil(x => x.State == EngineState.FinalWarning, 2 * H);
        Assert.Equal(Stage.FinalCountdown, d.Stage);
        Assert.True(d.NotificationDue);
        Assert.False(d.CanSnooze);
        Assert.Equal(15, (int)Math.Round((d.CountdownEndsUtc!.Value - m.Now).TotalMinutes));
        var snoozeRejected = m.Engine.Snooze(m.Policy, m.Ctx, null, "alice");
        Assert.Equal(ActionCode.CountdownActive, snoozeRejected.Code);

        d = m.RunUntil(x => x.Restart is not null, H);
        Assert.False(d.Restart!.UserInitiated);
        Assert.False(d.Restart.ForceApplications);
        Assert.Equal(EngineState.RestartInitiated, d.State);
        // 120 h + 8+4+2+1+0.5 h of snoozes + 15 min countdown
        Assert.InRange(m.UptimeHours, 135.7, 135.8);
    }

    [Fact]
    public void Absolute_deadline_prevails_when_user_ignores_everything()
    {
        var m = new TestMachine(TestMachine.Enforce(), TimeSpan.FromHours(119));
        var d = m.RunUntil(x => x.Restart is not null, 60 * H, x =>
        {
            if (x.NotificationDue && x.Stage != Stage.FinalCountdown)
            {
                m.Engine.ReportNotification(m.Policy, m.Ctx, NotificationReport.Ignored, "dialog", "alice");
            }
        });
        Assert.InRange(m.UptimeHours, 167.99, 168.01);
        Assert.Equal(0, m.State.Cycle!.SnoozesUsed);
    }

    [Fact]
    public void Snooze_never_extends_past_the_deadline()
    {
        var m = new TestMachine(TestMachine.Enforce(p => p with { MinimumNoticeHours = 0 }), TimeSpan.FromHours(120));
        m.Eval();
        m.Advance(TimeSpan.FromHours(46)); // 166 h
        var d = m.Eval();
        Assert.True(d.CanSnooze);
        var r = m.Engine.Snooze(m.Policy, m.Ctx, null, "alice");
        Assert.True(r.Accepted);
        Assert.True(r.Decision.SnoozeUntilUtc <= r.Decision.DeadlineUtc!.Value.AddMinutes(-15));
        Assert.Equal(105, (int)Math.Round((r.Decision.SnoozeUntilUtc!.Value - m.Now).TotalMinutes));
    }

    [Fact]
    public void Snooze_shorter_than_minimum_is_not_offered()
    {
        var m = new TestMachine(TestMachine.Enforce(p => p with { MinimumNoticeHours = 0 }), TimeSpan.FromHours(120));
        m.Eval();
        m.Advance(TimeSpan.FromHours(47) + TimeSpan.FromMinutes(40)); // 167:40, countdown starts at 167:45
        var d = m.Eval();
        Assert.False(d.CanSnooze);
        Assert.Equal(Stage.Critical, d.Stage);
    }

    [Fact]
    public void Multiple_snooze_clicks_consume_only_one_snooze()
    {
        var m = new TestMachine(TestMachine.Enforce(), TimeSpan.FromHours(121));
        m.Eval();
        var results = Enumerable.Range(0, 5).Select(_ => m.Engine.Snooze(m.Policy, m.Ctx, null, "alice")).ToList();
        Assert.Single(results, r => r.Accepted);
        Assert.All(results.Skip(1), r => Assert.Equal(ActionCode.AlreadySnoozed, r.Code));
        Assert.Equal(1, m.State.Cycle!.SnoozesUsed);
    }

    [Fact]
    public void Valid_restart_starts_a_new_cycle_and_clears_counters()
    {
        var m = new TestMachine(TestMachine.Enforce(), TimeSpan.FromHours(121));
        m.Eval();
        m.Engine.Snooze(m.Policy, m.Ctx, null, "alice");
        var old = m.State.Cycle!.CycleId;
        var r = m.Engine.RestartNow(m.Policy, m.Ctx, "alice");
        Assert.True(r.Accepted);
        Assert.True(r.Decision.Restart!.UserInitiated);
        m.Reboot(ShutdownKind.Restart, TimeSpan.FromMinutes(2));
        var d = m.Eval();
        Assert.NotEqual(old, d.CycleId);
        Assert.Equal(EngineState.Monitoring, d.State);
        Assert.Equal(0, d.SnoozesUsed);
        Assert.Contains(d.Events, e => e.Id == EventIds.RestartConfirmed);
        Assert.Contains(d.Events, e => e.Id == EventIds.BootValidated);
        Assert.True(d.ElapsedMs < 60_000);
    }

    [Fact]
    public void Full_shutdown_counts_by_default_and_not_when_disabled()
    {
        var m = new TestMachine(TestMachine.Enforce(), TimeSpan.FromHours(100));
        m.Eval();
        m.Reboot(ShutdownKind.PowerOff, TimeSpan.FromHours(10));
        Assert.True(m.Eval().ElapsedMs < 60_000);

        var strict = new TestMachine(TestMachine.Enforce(p => p with { AcceptFullShutdown = false }), TimeSpan.FromHours(100));
        strict.Eval();
        strict.Reboot(ShutdownKind.PowerOff, TimeSpan.FromHours(10));
        var d = strict.Eval();
        Assert.Contains(d.Events, e => e.Id == EventIds.BootNotAccepted);
        Assert.InRange(d.ElapsedMs / 3_600_000.0, 109.9, 110.1);
    }

    [Fact]
    public void Unknown_shutdown_cause_is_accepted_to_avoid_undue_restart()
    {
        var m = new TestMachine(TestMachine.Enforce(p => p with { AcceptFullShutdown = false }), TimeSpan.FromHours(100));
        m.Eval();
        m.Reboot(ShutdownKind.Unknown, TimeSpan.FromMinutes(3));
        var d = m.Eval();
        Assert.Equal(BootKind.ColdBootUnknownCause.ToString(), d.LastValidBootKind);
        Assert.True(d.ElapsedMs < 60_000);
    }

    [Fact]
    public void Fast_startup_does_not_reset_by_default_but_does_when_accepted()
    {
        var m = new TestMachine(TestMachine.Enforce(), TimeSpan.FromHours(100));
        var cycle = m.Eval().CycleId;
        m.HybridBoot(TimeSpan.FromHours(12));
        var d = m.Eval();
        Assert.Equal(cycle, d.CycleId);
        Assert.InRange(d.ElapsedMs / 3_600_000.0, 111.9, 112.1); // includes the time "shut down"

        foreach (var accept in new Func<PolicySettings, PolicySettings>[]
                 {
                     p => p with { AcceptHybridShutdown = true },
                     p => p with { BootValidationMode = BootValidationMode.RestartOrShutdown },
                 })
        {
            var a = new TestMachine(TestMachine.Enforce(accept), TimeSpan.FromHours(100));
            var c0 = a.Eval().CycleId;
            a.HybridBoot(TimeSpan.FromHours(12));
            var d2 = a.Eval();
            Assert.NotEqual(c0, d2.CycleId);
            Assert.Equal(BootKind.HybridBoot.ToString(), d2.LastValidBootKind);
            Assert.True(d2.ElapsedMs < 60_000);
        }
    }

    [Fact]
    public void Sleep_and_hibernation_never_reset_and_count_according_to_policy()
    {
        var m = new TestMachine(TestMachine.Enforce(), TimeSpan.FromHours(50));
        var cycle = m.Eval().CycleId;
        m.Advance(TimeSpan.FromHours(10), asleep: true);
        var d = m.Eval();
        Assert.Equal(cycle, d.CycleId);
        Assert.Contains(d.Events, e => e.Id == EventIds.ResumeDetected);
        Assert.InRange(d.ElapsedMs / 3_600_000.0, 59.9, 60.1);

        var active = new TestMachine(TestMachine.Enforce(p => p with { UptimeCalculation = UptimeCalculation.ExcludeSleep }), TimeSpan.FromHours(50));
        active.Eval();
        active.Advance(TimeSpan.FromHours(10), asleep: true);
        Assert.InRange(active.Eval().ElapsedMs / 3_600_000.0, 49.9, 50.1);
    }

    [Fact]
    public void Service_restart_and_reapplied_policy_preserve_counters()
    {
        var dir = Path.Combine(Path.GetTempPath(), "rm-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var m = new TestMachine(TestMachine.Enforce(), TimeSpan.FromHours(121));
            m.Eval();
            m.Engine.Snooze(m.Policy, m.Ctx, null, "alice");
            var cycle = m.State.Cycle!.CycleId;
            m.RestartService(dir);
            m.Policy = PolicyLoader.Load(TestMachine.Raw(m.Policy)).Settings; // same policy applied again
            m.Advance(TimeSpan.FromMinutes(1));
            var d = m.Eval();
            Assert.Equal(cycle, d.CycleId);
            Assert.Equal(1, d.SnoozesUsed);
            Assert.Equal(EngineState.Snoozed, d.State);
            Assert.Equal(PolicyLoader.ComputeHash(TestMachine.Enforce()), PolicyLoader.ComputeHash(m.Policy));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void Lock_logoff_and_user_switch_do_not_reset_the_cycle()
    {
        var m = new TestMachine(TestMachine.Enforce(), TimeSpan.FromHours(121));
        var cycle = m.Eval().CycleId;
        m.Engine.Snooze(m.Policy, m.Ctx, null, "alice");
        m.Sessions[0] = m.Sessions[0] with { IsLocked = true };
        m.Advance(TimeSpan.FromMinutes(30));
        m.Eval();
        m.Sessions.Clear();
        m.Advance(TimeSpan.FromMinutes(30));
        m.Eval();
        m.Sessions.Add(new SessionInfo(2, "bob", true, false, false, true));
        m.LastLogon = m.Now;
        m.Advance(TimeSpan.FromMinutes(1));
        var d = m.Eval();
        Assert.Equal(cycle, d.CycleId);
        Assert.Equal(1, d.SnoozesUsed);
    }

    [Fact]
    public void Wall_clock_and_time_zone_changes_do_not_move_the_deadline()
    {
        var m = new TestMachine(TestMachine.Enforce(), TimeSpan.FromHours(121));
        var d1 = m.Eval();
        var remaining = d1.DeadlineUtc!.Value - m.Now;
        m.Now = m.Now.AddDays(2); // clock jumps forward two days, monotonic counter does not
        m.Zone = TimeZoneInfo.CreateCustomTimeZone("Test+5", TimeSpan.FromHours(5), "Test+5", "Test+5");
        var d2 = m.Eval();
        Assert.Contains(d2.Events, e => e.Id == EventIds.ClockChanged);
        Assert.Equal(d1.CycleId, d2.CycleId);
        Assert.Equal(d1.ElapsedMs, d2.ElapsedMs);
        Assert.Equal(remaining, d2.DeadlineUtc!.Value - m.Now);
        Assert.Null(d2.Restart);
    }

    [Fact]
    public void Service_wakes_up_for_the_next_reminder_and_for_the_end_of_a_snooze()
    {
        var m = TestMachine.WarmedUp(TestMachine.Enforce(p => p with { EvaluationIntervalMinutes = 240, NotificationRepeatMinutes = 60, SnoozeSequence = "30" }), TimeSpan.FromHours(121));

        Assert.Equal(TimeSpan.FromMinutes(60), m.Eval().NextEvaluation);
        Assert.Equal(TimeSpan.FromMinutes(30), m.Engine.Snooze(m.Policy, m.Ctx, null, "alice").Decision.NextEvaluation);
    }

    /// <summary>The next reminder was planned with the pause of the policy that is not used any more.</summary>
    [Fact]
    public void Shorter_pause_between_reminders_is_used_at_once()
    {
        var m = TestMachine.WarmedUp(TestMachine.Enforce(p => p with { NotificationRepeatMinutes = 240 }), TimeSpan.FromHours(119));
        m.RunUntil(x => x.NotificationDue, TimeSpan.FromHours(2));
        m.Policy = m.Policy with { NotificationRepeatMinutes = 15 };
        var since = m.Now;

        m.RunUntil(x => x.NotificationDue, TimeSpan.FromHours(4));

        Assert.InRange(m.Now - since, TimeSpan.FromMinutes(15), TimeSpan.FromMinutes(31));
    }

    [Fact]
    public void Device_off_past_deadline_gets_post_resume_grace_before_restart()
    {
        var m = new TestMachine(TestMachine.Enforce(), TimeSpan.FromHours(121));
        m.Eval();
        m.Advance(TimeSpan.FromHours(60), asleep: true); // asleep over the deadline
        var resumeAt = m.Now;
        var d = m.Eval();
        Assert.Contains(d.Events, e => e.Id == EventIds.ResumeDetected);
        Assert.Null(d.Restart);
        d = m.RunUntil(x => x.Restart is not null, 2 * H);
        Assert.True(m.Now - resumeAt >= TimeSpan.FromMinutes(30), $"restart {m.Now - resumeAt} after resume");
    }

    [Fact]
    public void Logon_after_deadline_never_restarts_immediately()
    {
        var m = new TestMachine(TestMachine.Enforce(p => p with { NoUserBehavior = NoUserBehavior.WaitForUser }), TimeSpan.FromHours(121));
        m.Sessions.Clear();
        m.Eval();
        m.Advance(TimeSpan.FromHours(50));
        Assert.Equal(EngineState.DeferredByException, m.Eval().State);
        m.Sessions.Add(new SessionInfo(1, "alice", true, false, false, true));
        m.LastLogon = m.Now;
        var logon = m.Now;
        var d = m.RunUntil(x => x.Restart is not null, 2 * H);
        Assert.True(m.Now - logon >= TimeSpan.FromMinutes(30));
    }

    [Fact]
    public void No_user_logged_on_restarts_at_deadline_without_countdown()
    {
        var m = new TestMachine(TestMachine.Enforce(), TimeSpan.FromHours(121));
        m.Sessions.Clear();
        var d = m.RunUntil(x => x.Restart is not null, 60 * H);
        Assert.InRange(m.UptimeHours, 168, 168.01);
        Assert.Null(m.State.Cycle!.CountdownStartedElapsedMs);
    }

    [Fact]
    public void Audit_mode_never_notifies_or_restarts()
    {
        var m = new TestMachine(PolicySettings.Default, TimeSpan.FromHours(100));
        Assert.Equal(EffectiveMode.AuditOnly, RebootEngine.ResolveMode(m.Policy));
        var events = new List<int>();
        for (var i = 0; i < 2000; i++)
        {
            var d = m.Eval();
            Assert.Equal(EngineState.AuditOnly, d.State);
            Assert.False(d.NotificationDue);
            Assert.Null(d.Restart);
            events.AddRange(d.Events.Select(e => e.Id));
            m.Advance(d.NextEvaluation);
        }

        Assert.True(m.UptimeHours > 200);
        Assert.Contains(EventIds.DeadlineReached, events);
    }

    [Fact]
    public void Notify_only_never_restarts_and_keeps_critical_reminders()
    {
        var m = new TestMachine(PolicySettings.Default with { AuditMode = false, ManagementMode = ManagementMode.NotifyOnly }, TimeSpan.FromHours(119));
        var notifications = 0;
        EngineDecision d = m.Eval();
        while (m.UptimeHours < 200)
        {
            Assert.Null(d.Restart);
            Assert.NotEqual(EngineState.FinalWarning, d.State);
            if (d.NotificationDue)
            {
                notifications++;
            }

            m.Advance(d.NextEvaluation);
            d = m.Eval();
        }

        Assert.Equal(Stage.Critical, d.Stage);
        Assert.True(notifications > 50);
    }

    [Fact]
    public void Enforce_without_mandatory_restart_is_notify_only()
    {
        var p = PolicySettings.Default with { AuditMode = false, ManagementMode = ManagementMode.Enforce, MandatoryRestart = false };
        Assert.Equal(EffectiveMode.NotifyOnly, RebootEngine.ResolveMode(p));
        Assert.Contains(PolicyValidator.Validate(p), i => i.ValueName == nameof(PolicySettings.MandatoryRestart));
        Assert.Equal(EffectiveMode.ForceRestartAfterCountdown, RebootEngine.ResolveMode(TestMachine.Enforce(x => x with { RestartBehavior = RestartBehavior.ForceAppsAfterCountdown })));
        Assert.Equal(EffectiveMode.Disabled, RebootEngine.ResolveMode(TestMachine.Enforce(x => x with { Enabled = false })));
    }

    [Fact]
    public void Policy_change_and_disable_during_countdown_cancel_it()
    {
        foreach (var change in new Func<PolicySettings, PolicySettings>[]
                 {
                     p => p with { ManagementMode = ManagementMode.NotifyOnly },
                     p => p with { Enabled = false },
                     p => p with { AuditMode = true },
                 })
        {
            var m = TestMachine.WarmedUp(TestMachine.Enforce(), TimeSpan.FromHours(167.8));
            Assert.Equal(EngineState.FinalWarning, m.Eval().State);
            m.Policy = change(m.Policy);
            m.Advance(TimeSpan.FromMinutes(1));
            var d = m.Eval();
            Assert.NotEqual(EngineState.FinalWarning, d.State);
            Assert.Null(d.CountdownEndsUtc);
            m.Advance(TimeSpan.FromHours(2));
            Assert.Null(m.Eval().Restart);
        }
    }

    [Fact]
    public void Invalid_policy_blocks_automatic_restart()
    {
        var m = new TestMachine(TestMachine.Enforce(), TimeSpan.FromHours(170)) { PolicyValid = false };
        var d = m.Eval();
        Assert.Equal(EngineState.PolicyError, d.State);
        for (var i = 0; i < 200; i++)
        {
            m.Advance(d.NextEvaluation);
            d = m.Eval();
            Assert.Null(d.Restart);
        }
    }

    [Fact]
    public void Corrupted_state_recovery_does_not_restart_unexpectedly()
    {
        var m = new TestMachine(TestMachine.Enforce(), TimeSpan.FromHours(400));
        m.Engine.RecoverFromCorruption(m.Ctx, m.Policy, "test");
        var d = m.Eval();
        Assert.Contains(d.Events, e => e.Id == EventIds.StateRecovered);
        Assert.Equal((m.Now.AddHours(-400), nameof(BootKind.StateRecovery)), (d.LastValidBootUtc, d.LastValidBootKind));
        Assert.Null(d.Restart);
        Assert.True(d.DeadlineUtc >= m.Now.AddHours(24).AddMinutes(-1), "first-installation grace applies after recovery");
    }

    [Fact]
    public void First_installation_on_overdue_device_respects_grace_period()
    {
        var m = new TestMachine(TestMachine.Enforce(), TimeSpan.FromDays(30));
        var start = m.Now;
        var d = m.Eval();
        Assert.True(d.NotificationDue);
        Assert.True(d.DeadlineUtc >= start.AddHours(24));
        m.RunUntil(x => x.Restart is not null, 48 * H);
        Assert.True(m.Now - start >= TimeSpan.FromHours(24));
    }

    [Fact]
    public void Overdue_final_countdown_after_grace_offers_no_snooze()
    {
        var m = new TestMachine(TestMachine.Enforce(p => p with { OverdueBehavior = OverdueBehavior.FinalCountdownAfterGrace, FirstInstallGraceHours = 0 }), TimeSpan.FromHours(120));
        m.Eval();
        m.Sessions.Clear();
        m.Advance(TimeSpan.FromHours(100), asleep: true);
        m.State.Cycle!.FirstNotificationElapsedMs = null; // first seen while already overdue
        m.Sessions.Add(new SessionInfo(1, "alice", true, false, false, true));
        var d = m.Eval();
        Assert.True(m.State.Cycle.Overdue);
        Assert.False(d.CanSnooze);
    }

    [Fact]
    public void Locked_session_defers_until_exception_budget_is_exhausted()
    {
        var m = TestMachine.WarmedUp(TestMachine.Enforce(p => p with { MaximumExceptionMinutes = 60, DeadlinePrecedence = DeadlinePrecedence.WindowsAndExceptionsFirst }), TimeSpan.FromHours(167));
        m.Sessions[0] = m.Sessions[0] with { IsLocked = true };
        var deferredSeen = false;
        var d = m.RunUntil(x => x.Restart is not null, 6 * H, x => deferredSeen |= x.State == EngineState.DeferredByException);
        Assert.True(deferredSeen);
        Assert.True(m.State.Cycle!.ExceptionConsumedMs >= 60 * 60_000L);
        Assert.Contains("SessionLocked", m.State.Cycle.ExceptionReasons);
    }

    [Theory]
    [InlineData("Presentation")]
    [InlineData("Meeting")]
    [InlineData("OnBattery")]
    [InlineData("RemoteDesktop")]
    [InlineData("MultipleUsers")]
    [InlineData("CriticalApplication:obs64")]
    [InlineData("WindowsInstaller")]
    public void Exceptions_defer_before_absolute_deadline_and_are_bounded(string kind)
    {
        var p = TestMachine.Enforce(x => x with
        {
            SnoozeSequence = "30",
            MaximumSnoozes = 1,
            MinimumNoticeHours = 0,
            FirstInstallGraceHours = 0,
            DeferOnBattery = true,
            DeferDuringRdp = true,
            DeferDuringCriticalApps = true,
            CriticalProcesses = "obs64.exe",
            SharedDeviceBehavior = SharedDeviceBehavior.DeferWhileMultipleUsers,
            MaximumExceptionMinutes = 30,
        });
        var m = new TestMachine(p, TimeSpan.FromHours(121));
        m.Eval();
        Assert.True(m.Engine.Snooze(m.Policy, m.Ctx, null, "alice").Accepted);
        switch (kind)
        {
            case "Presentation": m.Signals = new ExceptionSignals { PresentationMode = true }; break;
            case "Meeting": m.Signals = new ExceptionSignals { MeetingLikely = true }; break;
            case "OnBattery": m.Signals = new ExceptionSignals { OnBattery = true, BatteryPercent = 80 }; break;
            case "RemoteDesktop": m.Sessions[0] = m.Sessions[0] with { IsRemote = true, IsConsole = false }; break;
            case "MultipleUsers": m.Sessions.Add(new SessionInfo(2, "bob", IsConsole: true, IsRemote: false, IsLocked: false, IsActive: true)); break;
            case "CriticalApplication:obs64": m.Signals = new ExceptionSignals { RunningProcessNames = ["OBS64"] }; break;
            case "WindowsInstaller": m.Signals = new ExceptionSignals { WindowsInstallerBusy = true }; break;
        }

        m.Advance(TimeSpan.FromMinutes(31));
        Assert.Equal(EngineState.DeferredByException, m.Eval().State);
        m.RunUntil(x => x.State == EngineState.FinalWarning, 2 * H);
        Assert.True(m.State.Cycle!.ExceptionConsumedMs >= 30 * 60_000L);
        Assert.Equal([kind], m.State.Cycle.ExceptionReasons);
    }

    [Fact]
    public void Next_look_at_a_restart_that_the_calendar_holds_is_at_the_end_of_that_time()
    {
        var m = TestMachine.WarmedUp(TestMachine.Enforce(p => p with
        {
            DeadlinePrecedence = DeadlinePrecedence.WindowsAndExceptionsFirst,
            EvaluationIntervalMinutes = 240,
            NotificationRepeatMinutes = 1440,
            ActiveHoursConfigured = true,
            ActiveHoursStart = 6,
            ActiveHoursEnd = 9,
        }), TimeSpan.FromHours(168.25));
        Assert.Equal(new TimeSpan(7, 15, 0), m.Now.TimeOfDay);

        var d = m.Eval();

        Assert.Equal("ActiveHours", d.DeferralReason);
        Assert.Equal(TimeSpan.FromMinutes(105), d.NextEvaluation);
    }

    /// <summary>A meeting holds the restart. Then the calendar or a missing user holds it, and afterwards there is a meeting again.</summary>
    [Theory]
    [InlineData("ActiveHours")]
    [InlineData("WaitingForUserSession")]
    public void Budget_of_the_exceptions_counts_only_the_time_that_they_hold(string other)
    {
        var m = TestMachine.WarmedUp(TestMachine.Enforce(p => p with
        {
            DeadlinePrecedence = DeadlinePrecedence.WindowsAndExceptionsFirst,
            MaximumExceptionMinutes = 30,
            ActiveHoursConfigured = other == "ActiveHours",
            ActiveHoursStart = 7,
            ActiveHoursEnd = 18,
            NoUserBehavior = NoUserBehavior.WaitForUser,
        }), TimeSpan.FromHours(167.75));
        m.Signals = new ExceptionSignals { MeetingLikely = true };
        Assert.Equal(new TimeSpan(6, 45, 0), m.Now.TimeOfDay);
        for (var minutes = 0; minutes < 15; minutes += 5)
        {
            Assert.Equal("Exception:Meeting", m.Eval().DeferralReason);
            m.Advance(TimeSpan.FromMinutes(5));
        }

        var alice = m.Sessions.ToList();
        m.Sessions.Clear();
        if (other == "ActiveHours")
        {
            m.Sessions.AddRange(alice);
        }

        Assert.Equal(other, m.Eval().DeferralReason);
        m.Advance(TimeSpan.FromHours(11));
        m.Sessions.Clear();
        m.Sessions.AddRange(alice);

        Assert.Equal("Exception:Meeting", m.Eval().DeferralReason);
        var back = m.Now;
        m.RunUntil(x => x.State == EngineState.FinalWarning, H);
        Assert.Equal(TimeSpan.FromMinutes(20), m.Now - back); // it had held the restart for ten minutes before
    }

    [Fact]
    public void Night_between_two_meetings_does_not_use_up_the_budget_of_the_exceptions()
    {
        var m = TestMachine.WarmedUp(TestMachine.Enforce(p => p with
        {
            DeadlinePrecedence = DeadlinePrecedence.WindowsAndExceptionsFirst,
            MaximumExceptionMinutes = 30,
        }), TimeSpan.FromHours(167.75));
        m.Signals = new ExceptionSignals { MeetingLikely = true };
        for (var minutes = 0; minutes < 15; minutes += 5)
        {
            Assert.Equal("Exception:Meeting", m.Eval().DeferralReason);
            m.Advance(TimeSpan.FromMinutes(5));
        }

        m.Advance(TimeSpan.FromHours(10), asleep: true);
        Assert.Equal(EngineState.Warning, m.Eval().State); // the time after a resume

        Assert.Equal("Exception:Meeting", m.RunUntil(x => x.DeferralReason is not null, H).DeferralReason);
        var back = m.Now;
        m.RunUntil(x => x.State == EngineState.FinalWarning, H);
        Assert.Equal(TimeSpan.FromMinutes(20), m.Now - back);
    }

    [Fact]
    public void Deadline_wins_over_exceptions_at_the_absolute_deadline()
    {
        var m = TestMachine.WarmedUp(TestMachine.Enforce(), TimeSpan.FromHours(167.5));
        m.Signals = new ExceptionSignals { PresentationMode = true };
        var d = m.RunUntil(x => x.Restart is not null, H);
        Assert.InRange(m.UptimeHours, 167.99, 168.01);
    }

    [Fact]
    public void Maintenance_window_defers_restart_to_the_window()
    {
        var p = TestMachine.Enforce(x => x with
        {
            MaintenanceWindowEnabled = true,
            MaintenanceStartTime = "22:00",
            MaintenanceEndTime = "05:00",
            DeadlinePrecedence = DeadlinePrecedence.WindowsAndExceptionsFirst,
        });
        var m = TestMachine.WarmedUp(p, TimeSpan.FromHours(167.9)); // ~Saturday 07:54 UTC
        var d = m.Eval();
        Assert.Equal(EngineState.DeferredByException, d.State);
        Assert.Equal("MaintenanceWindow", d.DeferralReason);
        d = m.RunUntil(x => x.Restart is not null, 24 * H);
        Assert.True(m.Now.TimeOfDay >= TimeSpan.FromHours(22) || m.Now.TimeOfDay < TimeSpan.FromHours(5));
    }

    [Fact]
    public void Restart_failure_retries_with_cooldown_then_suspends()
    {
        var m = TestMachine.WarmedUp(TestMachine.Enforce(p => p with { RestartRetryLimit = 1, RestartRetryCooldownMinutes = 30 }), TimeSpan.FromHours(167.9));
        var d = m.RunUntil(x => x.Restart is not null, H);
        m.Engine.OnRestartRequestResult(m.Policy, m.Ctx, d.Restart!.Id, true, null);
        // Windows accepted, but an application blocked the restart: the device is still up 11 minutes later.
        m.Advance(TimeSpan.FromMinutes(11));
        d = m.Eval();
        Assert.Contains(d.Events, e => e.Id == EventIds.RestartFailed);
        Assert.Equal(EngineState.RestartPending, d.State);
        d = m.RunUntil(x => x.Restart is not null, 2 * H);
        m.Engine.OnRestartRequestResult(m.Policy, m.Ctx, d.Restart!.Id, false, "access denied");
        d = m.Eval();
        Assert.True(m.State.Cycle!.AutomaticRestartSuspended);
        for (var i = 0; i < 50; i++)
        {
            m.Advance(d.NextEvaluation);
            d = m.Eval();
            Assert.Null(d.Restart);
        }

        Assert.True(d.CanRestartNow);
    }

    [Fact]
    public void Graceful_mode_asks_the_applications_a_single_time()
    {
        var m = TestMachine.WarmedUp(TestMachine.Enforce(p => p with { RestartBehavior = RestartBehavior.Graceful }), TimeSpan.FromHours(167.9));
        var d = m.RunUntil(x => x.Restart is not null, H);
        m.Engine.OnRestartRequestResult(m.Policy, m.Ctx, d.Restart!.Id, true, null);
        m.Advance(TimeSpan.FromMinutes(11)); // an application blocked it
        m.Eval();
        Assert.True(m.State.Cycle!.AutomaticRestartSuspended);
    }

    [Fact]
    public void Graceful_restart_that_windows_did_not_accept_is_tried_again()
    {
        var m = TestMachine.WarmedUp(TestMachine.Enforce(p => p with { RestartBehavior = RestartBehavior.Graceful, RestartRetryLimit = 1 }), TimeSpan.FromHours(167.9));
        var d = m.RunUntil(x => x.Restart is not null, H);
        m.Engine.OnRestartRequestResult(m.Policy, m.Ctx, d.Restart!.Id, false, "not ready"); // no application was asked

        Assert.False(m.State.Cycle!.AutomaticRestartSuspended);
        d = m.RunUntil(x => x.Restart is not null, 2 * H);
        m.Engine.OnRestartRequestResult(m.Policy, m.Ctx, d.Restart!.Id, false, "not ready");
        Assert.True(m.State.Cycle!.AutomaticRestartSuspended);
    }

    [Fact]
    public void User_can_try_again_three_minutes_after_an_application_blocked_their_restart()
    {
        var m = TestMachine.WarmedUp(TestMachine.Enforce(), TimeSpan.FromHours(125));
        m.Eval();
        var d = m.Engine.RestartNow(m.Policy, m.Ctx, "alice").Decision;
        m.Engine.OnRestartRequestResult(m.Policy, m.Ctx, d.Restart!.Id, true, null);
        m.Advance(TimeSpan.FromMinutes(1));
        Assert.False(m.Eval().CanRestartNow);

        m.Advance(TimeSpan.FromMinutes(2.1));
        d = m.Eval();

        Assert.Contains("within 3 minutes", Assert.Single(d.Events, e => e.Id == EventIds.RestartFailed).Message);
        Assert.True(d.CanRestartNow);
    }

    [Fact]
    public void Applications_are_reopened_unless_the_policy_disables_it()
    {
        foreach (var reopen in new[] { true, false })
        {
            var m = new TestMachine(TestMachine.Enforce(p => p with { ReopenAppsAfterRestart = reopen }), TimeSpan.FromHours(125));
            m.Eval();
            Assert.Equal(reopen, m.Engine.RestartNow(m.Policy, m.Ctx, "alice").Decision.Restart!.ReopenApps);
        }

        Assert.True(PolicySettings.Default.ReopenAppsAfterRestart);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Reboot_loop_protection_stops_restarts_that_follow_each_other(bool anotherBefore)
    {
        // Windows still reports a waiting update after every restart, and the user postpones the reminder once each time.
        var m = new TestMachine(TestMachine.Enforce(p => p with
        {
            PendingRestartNotification = PendingRestartNotification.AdvanceCycle,
            MinimumNoticeHours = 0,
            FirstInstallGraceHours = 0,
            MaximumSnoozes = 1,
            SnoozeSequence = "15",
            FinalCountdownMinutes = 5,
        }), TimeSpan.FromMinutes(1)) { Pending = new PendingRestartInfo(true, ["WindowsUpdateAgent"], []) };
        if (anotherBefore)
        {
            m.State.RestartHistory.Add(new RestartRecord { Id = Guid.NewGuid(), RequestedUtc = m.Now.AddDays(-3), ElapsedAtRequestMs = 168 * 3_600_000L });
        }

        for (var i = 0; i < 2; i++)
        {
            Assert.NotNull(PostponeOnce().Restart);
            m.Reboot(ShutdownKind.Restart, TimeSpan.FromMinutes(1));
        }

        var d = PostponeOnce();

        Assert.Null(d.Restart);
        Assert.Null(d.CountdownEndsUtc);
        Assert.Contains("repeated restarts shortly after boot", Assert.Single(d.Events, e => e.Id == EventIds.RebootLoopProtection).Message);
        Assert.True(d.NotificationDue);
        Assert.NotNull(m.State.RestartBlockedUntilUtc);
        Assert.Equal("RebootLoopProtection", m.Eval().DeferralReason);

        EngineDecision PostponeOnce()
        {
            m.Eval();
            Assert.True(m.Engine.Snooze(m.Policy, m.Ctx, null, "alice").Accepted);
            return m.RunUntil(x => x.Restart is not null || x.Events.Any(e => e.Id == EventIds.RebootLoopProtection), H);
        }
    }

    [Fact]
    public void Reboot_loop_protection_allows_six_automatic_restarts_in_24_hours()
    {
        // Windows still reports a waiting update after every restart, and the policy gives it one hour.
        var m = new TestMachine(TestMachine.Enforce(p => p with
        {
            PendingRestartNotification = PendingRestartNotification.AdvanceCycle,
            PendingRestartDeadlineHours = 1,
            MinimumNoticeHours = 0,
            FirstInstallGraceHours = 0,
        }), TimeSpan.FromMinutes(1)) { Pending = new PendingRestartInfo(true, ["WindowsUpdateAgent"], []) };
        var restarts = 0;
        while (m.RunUntil(x => x.Restart is not null || x.DeferralReason == "RebootLoopProtection", 2 * H).Restart is not null)
        {
            restarts++;
            m.Reboot(ShutdownKind.Restart, TimeSpan.FromMinutes(1));
        }

        Assert.Equal(6, restarts);
        var stopped = m.Now;
        m.RunUntil(x => x.Restart is not null, 48 * H);
        Assert.InRange((m.Now - stopped).TotalHours, 23.9, 24.5);
    }

    [Fact]
    public void Nothing_is_offered_while_a_restart_is_under_way()
    {
        var m = TestMachine.WarmedUp(TestMachine.Enforce(), TimeSpan.FromHours(125));
        m.Eval();
        Assert.True(m.Engine.ScheduleRestart(m.Policy, m.Ctx, m.Now.AddHours(5), "alice").Decision.CanCancelSchedule);

        m.Engine.RestartNow(m.Policy, m.Ctx, "alice");
        var d = m.Eval();

        Assert.Equal((false, false, false, false), (d.CanRestartNow, d.CanSnooze, d.CanSchedule, d.CanCancelSchedule));
    }

    [Fact]
    public void Only_the_last_fifty_restarts_are_kept()
    {
        var m = new TestMachine(TestMachine.Enforce(), TimeSpan.FromHours(1));
        for (var i = 0; i < 53; i++)
        {
            Assert.True(m.Engine.RestartNow(m.Policy, m.Ctx, "alice").Accepted);
            m.Reboot(ShutdownKind.Restart, TimeSpan.FromMinutes(5));
        }

        Assert.Equal(50, m.State.RestartHistory.Count);
        Assert.InRange((m.Now - m.State.RestartHistory.Last().RequestedUtc).TotalMinutes, 5, 5);
    }

    [Fact]
    public void Concurrent_actions_are_serialized_by_the_caller_and_stay_consistent()
    {
        var m = new TestMachine(TestMachine.Enforce(), TimeSpan.FromHours(121));
        m.Eval();
        var gate = new object();
        var accepted = 0;
        Parallel.For(0, 32, _ =>
        {
            lock (gate)
            {
                if (m.Engine.Snooze(m.Policy, m.Ctx, null, "alice").Accepted)
                {
                    Interlocked.Increment(ref accepted);
                }
            }
        });
        Assert.Equal(1, accepted);
    }

    [Fact]
    public void Pending_update_restart_advances_the_cycle_when_configured()
    {
        var p = TestMachine.Enforce(x => x with { PendingRestartNotification = PendingRestartNotification.AdvanceCycle, PendingRestartDeadlineHours = 72 });
        var m = new TestMachine(p, TimeSpan.FromHours(10)) { Pending = new PendingRestartInfo(true, ["WindowsUpdateAgent"], []) };
        var d = m.Eval();
        Assert.True(d.NotificationDue);
        Assert.True(d.PendingUpdateRestart);
        Assert.InRange((d.DeadlineUtc!.Value - m.Now).TotalHours, 71.9, 72.1);
        var r = m.RunUntil(x => x.Restart is not null, 100 * H, x =>
        {
            if (x.NotificationDue && x.Stage != Stage.FinalCountdown)
            {
                m.Engine.ReportNotification(m.Policy, m.Ctx, NotificationReport.Ignored, "toast", "alice");
            }
        });
        Assert.True(r.Restart!.InstallUpdates);

        var keep = new TestMachine(TestMachine.Enforce(), TimeSpan.FromHours(10)) { Pending = new PendingRestartInfo(true, ["CBS"], []) };
        Assert.Equal(EngineState.Monitoring, keep.Eval().State);
    }

    [Theory]
    [InlineData(ManagementMode.Enforce)]
    [InlineData(ManagementMode.NotifyOnly)]
    public void User_scheduled_restart_starts_countdown_at_chosen_time(ManagementMode mode)
    {
        var m = new TestMachine(TestMachine.Enforce(p => p with { ManagementMode = mode }), TimeSpan.FromHours(121));
        m.Eval();
        var at = m.Now.AddHours(3);
        var r = m.Engine.ScheduleRestart(m.Policy, m.Ctx, at, "alice");
        Assert.True(r.Accepted, r.Message);
        Assert.Equal(ActionCode.InvalidTime, m.Engine.ScheduleRestart(m.Policy, m.Ctx, m.Now.AddMinutes(5), "alice").Code);
        var d = m.RunUntil(x => x.Restart is not null, 4 * H);
        Assert.True(d.Restart!.UserInitiated);
        Assert.InRange((m.Now - at).TotalMinutes, -0.1, 1.1);
    }

    [Fact]
    public void Ignored_notification_can_consume_a_snooze_but_closing_never_does()
    {
        var m = new TestMachine(TestMachine.Enforce(p => p with { IgnoredNotificationBehavior = IgnoredNotificationBehavior.ConsumeSnooze }), TimeSpan.FromHours(121));
        m.Eval();
        m.Engine.ReportNotification(m.Policy, m.Ctx, NotificationReport.Closed, "dialog", "alice");
        Assert.Equal(0, m.State.Cycle!.SnoozesUsed);
        m.Advance(TimeSpan.FromMinutes(30));
        m.Eval();
        m.Engine.ReportNotification(m.Policy, m.Ctx, NotificationReport.Ignored, "dialog", "alice");
        Assert.Equal(1, m.State.Cycle.SnoozesUsed);
    }

    [Fact]
    public void User_selected_snooze_accepts_only_offered_options()
    {
        var m = new TestMachine(TestMachine.Enforce(p => p with { AllowUserSelectedSnooze = true }), TimeSpan.FromHours(121));
        var d = m.Eval();
        Assert.Equal([15, 30, 60, 120, 240, 480], d.SnoozeOptionsMinutes);
        Assert.Equal(ActionCode.InvalidDuration, m.Engine.Snooze(m.Policy, m.Ctx, 7, "alice").Code);
        var r = m.Engine.Snooze(m.Policy, m.Ctx, 60, "alice");
        Assert.True(r.Accepted);
        Assert.Equal(60, (int)(r.Decision.SnoozeUntilUtc!.Value - m.Now).TotalMinutes);
    }

    [Fact]
    public void Without_a_choice_only_the_next_snooze_of_the_policy_is_accepted()
    {
        var m = new TestMachine(TestMachine.Enforce(), TimeSpan.FromHours(121));
        m.Eval();

        Assert.Equal(ActionCode.InvalidDuration, m.Engine.Snooze(m.Policy, m.Ctx, 240, "alice").Code);
        Assert.Equal(ActionCode.Accepted, m.Engine.Snooze(m.Policy, m.Ctx, 480, "alice").Code);
    }

    [Fact]
    public void Snoozes_that_the_policy_takes_away_do_not_bring_the_restart_closer()
    {
        var m = new TestMachine(TestMachine.Enforce(p => p with { SnoozeSequence = "60" }), TimeSpan.FromHours(121));
        var deadline = m.Eval().DeadlineUtc;
        Assert.True(m.Engine.Snooze(m.Policy, m.Ctx, null, "alice").Accepted);

        m.Policy = m.Policy with { SnoozeEnabled = false };
        var d = m.Eval();

        Assert.Equal(deadline, d.DeadlineUtc);
        Assert.False(d.CanSnooze);
    }

    [Fact]
    public void Inconclusive_boot_information_blocks_automatic_restart()
    {
        var m = new TestMachine(TestMachine.Enforce(), TimeSpan.FromHours(170)) { Boot = new BootObservation { Available = false } };
        var d = m.Eval();
        Assert.Contains(d.Events, e => e.Id == EventIds.BootInconclusive);
        for (var i = 0; i < 100; i++)
        {
            m.Advance(d.NextEvaluation);
            d = m.Eval();
            Assert.Null(d.Restart);
        }
    }

    [Fact]
    public void Shutdown_in_progress_suppresses_additional_restart()
    {
        var m = TestMachine.WarmedUp(TestMachine.Enforce(), TimeSpan.FromHours(167.9));
        m.RunUntil(x => x.State == EngineState.FinalWarning, H);
        m.ShuttingDown = true;
        m.Advance(TimeSpan.FromMinutes(20));
        Assert.Null(m.Eval().Restart);
    }

    [Theory]
    [InlineData(SnoozeStrategy.Fixed, new[] { 480, 480, 480 })]
    [InlineData(SnoozeStrategy.DeadlineOnly, new[] { 480, 480, 480, 480 })]
    public void Fixed_and_deadline_only_strategies(SnoozeStrategy strategy, int[] expected)
    {
        var m = new TestMachine(TestMachine.Enforce(p => p with { SnoozeStrategy = strategy, MaximumSnoozes = 3 }), TimeSpan.FromHours(120));
        var got = new List<int>();
        m.Eval();
        for (var i = 0; i < expected.Length; i++)
        {
            var d = m.RunUntil(x => x.NotificationDue, 12 * H);
            var r = m.Engine.Snooze(m.Policy, m.Ctx, null, "alice");
            Assert.True(r.Accepted, r.Message);
            got.Add((int)Math.Round((r.Decision.SnoozeUntilUtc!.Value - m.Now).TotalMinutes));
        }

        Assert.Equal(expected, got);
        if (strategy == SnoozeStrategy.DeadlineOnly)
        {
            Assert.Null(m.Eval().SnoozesRemaining);
        }
    }

    [Fact]
    public void No_snooze_strategy_only_notifies_then_counts_down()
    {
        var m = new TestMachine(TestMachine.Enforce(p => p with { SnoozeStrategy = SnoozeStrategy.NoSnooze }), TimeSpan.FromHours(120));
        var d = m.Eval();
        Assert.False(d.CanSnooze);
        Assert.Equal(Stage.Normal, d.Stage);
        m.RunUntil(x => x.Restart is not null, 50 * H);
        Assert.InRange(m.UptimeHours, 167.99, 168.01);
    }

    [Fact]
    public void Locked_sessions_defer_only_when_the_policy_says_so()
    {
        var locked = new List<SessionInfo> { new(1, "alice", true, false, true, true) };
        var ctx = new EvaluationContext { UtcNow = TestMachine.Start, BiasedMs = 1, UnbiasedMs = 1, Sessions = locked };
        var defer = TestMachine.Enforce(x => x with { LockedSessionBehavior = LockedSessionBehavior.DeferWhileLocked });
        var keep = TestMachine.Enforce(x => x with { LockedSessionBehavior = LockedSessionBehavior.ContinueCountdown });
        Assert.Contains("SessionLocked", ExceptionEvaluator.Active(defer, ctx));
        Assert.DoesNotContain("SessionLocked", ExceptionEvaluator.Active(keep, ctx));

        var oneUnlocked = ctx with { Sessions = [.. locked, new SessionInfo(2, "bob", false, true, false, true)] };
        Assert.DoesNotContain("SessionLocked", ExceptionEvaluator.Active(defer, oneUnlocked));
    }

    [Fact]
    public void Scheduling_is_offered_only_when_allowed_by_policy()
    {
        var allowed = new TestMachine(TestMachine.Enforce(), TimeSpan.FromHours(121));
        Assert.True(allowed.Eval().CanSchedule);

        var denied = new TestMachine(TestMachine.Enforce(x => x with { AllowUserScheduledRestart = false }), TimeSpan.FromHours(121));
        Assert.False(denied.Eval().CanSchedule);
        var r = denied.Engine.ScheduleRestart(denied.Policy, denied.Ctx, denied.Now.AddHours(2), "alice");
        Assert.False(r.Accepted);

        // The time must be 15 minutes away and not after the deadline, so the last minute to choose it ends 16 minutes before.
        var late = TestMachine.WarmedUp(TestMachine.Enforce(x => x with { FinalCountdownMinutes = 5 }), TimeSpan.FromHours(168) - TimeSpan.FromMinutes(17));
        Assert.True(late.Eval().CanSchedule);
        late.Advance(TimeSpan.FromMinutes(1));
        Assert.False(late.Eval().CanSchedule);
    }

    [Fact]
    public void Audit_mode_accepts_no_action()
    {
        var m = new TestMachine(PolicySettings.Default, TimeSpan.FromHours(130));

        Assert.Equal(ActionCode.NotAllowed, m.Engine.Snooze(m.Policy, m.Ctx, null, "alice").Code);
        Assert.Equal(ActionCode.NotAllowed, m.Engine.RestartNow(m.Policy, m.Ctx, "alice").Code);
        Assert.Equal(ActionCode.NotAllowed, m.Engine.ScheduleRestart(m.Policy, m.Ctx, m.Now.AddHours(1), "alice").Code);
        Assert.Equal(ActionCode.NotAllowed, m.Engine.CancelSchedule(m.Policy, m.Ctx, "alice").Code);
    }

    [Fact]
    public void Restart_installs_pending_updates_only_when_coordination_is_enabled()
    {
        var pending = new PendingRestartInfo(true, ["WindowsUpdate"], []);
        var on = new TestMachine(TestMachine.Enforce(), TimeSpan.FromHours(121)) { Pending = pending };
        on.Eval();
        var a = on.Engine.RestartNow(on.Policy, on.Ctx, "alice");
        Assert.True(a.Decision.Restart!.InstallUpdates);

        var off = new TestMachine(TestMachine.Enforce(x => x with { CoordinateRestartRequests = false }), TimeSpan.FromHours(121)) { Pending = pending };
        off.Eval();
        var b = off.Engine.RestartNow(off.Policy, off.Ctx, "alice");
        Assert.False(b.Decision.Restart!.InstallUpdates);
    }
}
