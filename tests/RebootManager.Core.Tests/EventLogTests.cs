using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using RebootManager.Core.Engine;
using RebootManager.Core.Policy;

namespace RebootManager.Core.Tests;

/// <summary>What an administrator reads about one computer: every event at its moment, once and in these words, because people search for them
/// and build alerts on them. The lines with an arrow show what the users see from that moment on.</summary>
public sealed class EventLogTests : IDisposable
{
    private readonly CultureInfo _culture = CultureInfo.CurrentCulture;

    /// <summary>A computer whose numbers have a decimal comma.</summary>
    public EventLogTests() => CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("pt-BR");

    public void Dispose() => CultureInfo.CurrentCulture = _culture;

    /// <summary>Plays the service, which evaluates when the engine asks for it, and writes down what happens. The time is the uptime.</summary>
    private sealed class Story(PolicySettings policy, double uptime = 1)
    {
        private readonly StringBuilder _text = new();
        private EngineState? _state;
        private DateTime _changed;
        private readonly TestMachine _m = new(policy, TimeSpan.FromHours(uptime));

        public Story Until(double hours)
        {
            while (true)
            {
                var d = Tell(_m.Eval());
                var rest = TimeSpan.FromHours(hours) - TimeSpan.FromMilliseconds(_m.Biased);
                if (rest <= TimeSpan.Zero)
                {
                    return this;
                }

                _m.Advance(rest < d.NextEvaluation ? rest : d.NextEvaluation);
            }
        }

        public Story Do(Func<RebootEngine, PolicySettings, EvaluationContext, ActionResult> action)
        {
            Tell(action(_m.Engine, _m.Policy, _m.Ctx).Decision);
            return this;
        }

        public Story With(Action<TestMachine> change)
        {
            change(_m);
            return this;
        }

        private EngineDecision Tell(EngineDecision d)
        {
            var up = TimeSpan.FromMilliseconds(_m.Biased);
            var time = $"{(int)up.TotalHours}:{up:mm\\:ss}";
            foreach (var e in d.Events)
            {
                _text.Append($"{time} {e.Id} {e.Level}: {Regex.Replace(e.Message, "[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}", "#").Replace(".0000000Z", "Z")}\n");
            }

            if (_state != d.State || d.NotificationDue)
            {
                _text.Append($"{time} -> {d.State}{(d.DeferralReason is { } why ? $" ({why})" : "")}{(d.NotificationDue ? $", reminder {d.NotificationSeq} ({d.Stage})" : "")}\n");
                _changed = _state == d.State ? _changed : _m.Now;
                _state = d.State;
            }

            Assert.Equal((d.State, _changed), (_m.State.Cycle!.State, _m.State.Cycle.LastTransitionUtc));
            if (d.Restart is not { } r)
            {
                return d;
            }

            _m.Engine.OnRestartRequestResult(_m.Policy, _m.Ctx, r.Id, true, null);
            return Tell(_m.Eval());
        }

        public override string ToString() => _text.ToString().TrimEnd();
    }

    /// <summary>Few evaluations and reminders keep the stories short, and show that nothing depends on the rhythm of the service.</summary>
    private static PolicySettings Enforce(Func<PolicySettings, PolicySettings>? change = null)
    {
        var p = TestMachine.Enforce(x => x with { EvaluationIntervalMinutes = 240, NotificationRepeatMinutes = 1440 });
        return change is null ? p : change(p);
    }

    [Fact]
    public void Audit_mode()
    {
        var s = new Story(PolicySettings.Default).Until(400);

        Assert.Equal("""
            1:00:00 1010 Information: First observation of this device. Kernel boot 2026-03-02T07:00:00Z; cycle # starts at that boot.
            1:00:00 1103 Information: Effective mode: AuditOnly.
            1:00:00 -> AuditOnly
            120:00:00 1200 Information: [Audit] Warning threshold reached at 120.0 h of uptime; no notification is shown in audit mode.
            168:00:00 1500 Warning: [Audit] Deadline reached at 168.0 h of uptime; the device would be restarted in enforcement mode.
            """, s.ToString(), ignoreLineEndingDifferences: true);
    }

    [Fact]
    public void Reminders_without_a_restart()
    {
        var s = new Story(Enforce(p => p with { ManagementMode = ManagementMode.NotifyOnly })).Until(200);

        Assert.Equal("""
            1:00:00 1010 Information: First observation of this device. Kernel boot 2026-03-02T07:00:00Z; cycle # starts at that boot.
            1:00:00 1103 Information: Effective mode: NotifyOnly.
            1:00:00 -> Monitoring
            120:00:00 1200 Information: Warning phase started at 120.0 h of uptime.
            120:00:00 -> Warning, reminder 1 (Normal)
            144:00:00 -> Warning, reminder 2 (Warning)
            167:45:00 1500 Warning: Deadline reached at 167.8 h of uptime (mode NotifyOnly).
            168:00:00 -> Warning, reminder 3 (Critical)
            192:00:00 -> Warning, reminder 4 (Critical)
            """, s.ToString(), ignoreLineEndingDifferences: true);
    }

    [Fact]
    public void Nobody_answers_and_an_application_blocks_the_restart()
    {
        var s = new Story(Enforce(p => p with { RestartRetryLimit = 1 }))
            .Until(168.7)
            .With(m => m.Advance(TimeSpan.FromMinutes(20))) // the service was not running
            .Until(200);

        Assert.Equal("""
            1:00:00 1010 Information: First observation of this device. Kernel boot 2026-03-02T07:00:00Z; cycle # starts at that boot.
            1:00:00 1103 Information: Effective mode: MandatoryRestart.
            1:00:00 -> Monitoring
            120:00:00 1200 Information: Warning phase started at 120.0 h of uptime.
            120:00:00 -> Warning, reminder 1 (Normal)
            144:00:00 -> Warning, reminder 2 (Warning)
            167:45:00 1500 Warning: Deadline reached at 167.8 h of uptime (mode MandatoryRestart).
            167:45:00 1501 Warning: Final countdown started (15 min).
            167:45:00 -> FinalWarning, reminder 3 (FinalCountdown)
            168:00:00 1600 Warning: Restart requested: Maximum uptime deadline. Id #; force applications: False; install updates: False; attempt 1.
            168:00:00 -> RestartInitiated
            168:00:00 1600 Information: Restart # accepted by Windows.
            168:10:01 1602 Error: Restart did not happen: the device did not restart within 10 minutes (an application may have blocked it); new countdown after 30 min (attempt 2 of 2).
            168:10:01 -> RestartPending, reminder 4 (Critical)
            168:40:01 1501 Warning: Final countdown started (15 min).
            168:40:01 -> FinalWarning, reminder 5 (FinalCountdown)
            169:02:00 1501 Information: Final countdown shown again for 5 min: it could not be seen while the device was asleep, signed out or without the service.
            169:07:00 1600 Warning: Restart requested: Maximum uptime deadline. Id #; force applications: False; install updates: False; attempt 2.
            169:07:00 -> RestartInitiated
            169:07:00 1600 Information: Restart # accepted by Windows.
            169:17:01 1602 Error: Restart did not happen: the device did not restart within 10 minutes (an application may have blocked it); automatic restarts suspended for this cycle after 2 attempt(s); critical reminders continue.
            169:17:01 -> RestartPending, reminder 6 (Critical)
            193:17:01 -> RestartPending, reminder 7 (Critical)
            """, s.ToString(), ignoreLineEndingDifferences: true);
    }

    [Fact]
    public void User_who_answers()
    {
        var s = new Story(Enforce(p => p with { NotificationRepeatMinutes = 720 }))
            .Until(120)
            .Do((e, p, c) => e.ReportNotification(p, c, NotificationReport.Shown, "toast", "alice"))
            .Until(120.5)
            .Do((e, p, c) => e.ReportNotification(p, c, NotificationReport.Closed, "toast", "alice"))
            .Until(132.5)
            .Do((e, p, c) => e.ReportNotification(p, c, NotificationReport.Failed, "toast", "alice"))
            .Until(133)
            .Do((e, p, c) => e.ReportNotification(p, c, NotificationReport.Ignored, "window", "alice"))
            .Until(145)
            .Do((e, p, c) => e.Snooze(p, c, null, "alice"))
            .Do((e, p, c) => e.Snooze(p, c, null, "alice"))
            .Until(153)
            .Do((e, p, c) => e.Snooze(p, c, 60, "alice"))
            .Do((e, p, c) => e.ScheduleRestart(p, c, c.UtcNow.AddHours(3), "alice"))
            .Until(154)
            .Do((e, p, c) => e.CancelSchedule(p, c, "alice"))
            .Do((e, p, c) => e.RestartNow(p, c, "alice"))
            .Until(155)
            .Do((e, p, c) => e.ScheduleRestart(p, c, c.UtcNow.AddHours(1), "alice"))
            .Until(156)
            .With(m => m.Reboot(ShutdownKind.Restart, TimeSpan.FromMinutes(2)))
            .Until(1);

        Assert.Equal("""
            1:00:00 1010 Information: First observation of this device. Kernel boot 2026-03-02T07:00:00Z; cycle # starts at that boot.
            1:00:00 1103 Information: Effective mode: MandatoryRestart.
            1:00:00 -> Monitoring
            120:00:00 1200 Information: Warning phase started at 120.0 h of uptime.
            120:00:00 -> Warning, reminder 1 (Normal)
            120:00:00 1201 Information: Notification 1 (Normal) shown to alice via toast.
            120:30:00 1203 Information: Reminder closed by alice without a choice; next reminder in 720 min. No snooze consumed.
            132:30:00 -> Warning, reminder 2 (Normal)
            132:30:00 1202 Warning: Notification via toast failed for alice.
            133:00:00 1204 Information: Reminder ignored by alice (RemindAgain).
            145:00:00 -> Warning, reminder 3 (Warning)
            145:00:00 1300 Information: Snooze requested by alice (default).
            145:00:00 1301 Information: Snooze 1 granted for 480 min.
            145:00:00 -> Snoozed
            145:00:00 1300 Information: Snooze requested by alice (default).
            145:00:00 1302 Information: Snooze rejected: A snooze is already running.
            153:00:00 -> Warning, reminder 4 (Warning)
            153:00:00 1300 Information: Snooze requested by alice (60 min).
            153:00:00 1302 Information: Snooze rejected: A snooze of 60 minutes is not allowed.
            153:00:00 1303 Information: Restart scheduled by alice for 2026-03-08T19:00:00Z.
            154:00:00 1304 Information: Scheduled restart cancelled by alice.
            154:00:00 1600 Warning: Restart requested: Restart now by alice. Id #; force applications: False; install updates: False.
            154:00:00 -> RestartInitiated
            154:00:00 1600 Information: Restart # accepted by Windows.
            154:03:01 1602 Error: Restart did not happen: the device did not restart within 3 minutes (an application may have blocked it); the user can try again.
            154:03:01 -> Warning, reminder 5 (Warning)
            155:00:00 1303 Information: Restart scheduled by alice for 2026-03-08T19:00:00Z.
            155:45:00 1501 Warning: Final countdown started (15 min) for the restart scheduled by the user.
            155:45:00 -> FinalWarning, reminder 6 (FinalCountdown)
            156:00:00 1600 Warning: Restart requested: Restart scheduled by the user. Id #; force applications: False; install updates: False.
            156:00:00 -> RestartInitiated
            156:00:00 1600 Information: Restart # accepted by Windows.
            0:00:30 1601 Information: Restart request # confirmed: new kernel session started at 2026-03-08T19:01:30Z.
            0:00:30 1010 Information: Valid boot (ColdBootAfterRestart) at 2026-03-08T19:01:30Z. Previous cycle # closed; new cycle #.
            0:00:30 -> Monitoring
            """, s.ToString(), ignoreLineEndingDifferences: true);
    }

    [Fact]
    public void Exceptions_and_interruptions()
    {
        var s = new Story(Enforce(p => p with { MaximumExceptionMinutes = 40, PostLogonGraceMinutes = 40, DeadlinePrecedence = DeadlinePrecedence.WindowsAndExceptionsFirst }))
            .Until(167.7)
            .With(m => m.Signals = new ExceptionSignals { MeetingLikely = true, WindowsInstallerBusy = true })
            .Until(168)
            .With(m => m.Signals = ExceptionSignals.None)
            .Until(168.2)
            .With(m => m.Signals = new ExceptionSignals { PresentationMode = true })
            .Until(168.6)
            .With(m => m.Advance(TimeSpan.FromMinutes(20), asleep: true))
            .Until(169)
            .With(m => m.LastLogon = m.Now)
            .Until(169.2)
            .With(m => m.Boot = m.Boot with { LastHibernateResumeUtc = m.Now })
            .Until(169.5)
            .With(m => m.Policy = m.Policy with { AuditMode = true })
            .Until(170)
            .With(m => m.Policy = m.Policy with { AuditMode = false })
            .Until(173);

        Assert.Equal("""
            1:00:00 1010 Information: First observation of this device. Kernel boot 2026-03-02T07:00:00Z; cycle # starts at that boot.
            1:00:00 1103 Information: Effective mode: MandatoryRestart.
            1:00:00 -> Monitoring
            120:00:00 1200 Information: Warning phase started at 120.0 h of uptime.
            120:00:00 -> Warning, reminder 1 (Normal)
            144:00:00 -> Warning, reminder 2 (Warning)
            167:45:00 1500 Warning: Deadline reached at 167.8 h of uptime (mode MandatoryRestart).
            167:45:00 1400 Information: Restart deferred by exception (Meeting, WindowsInstaller); used 0 of 40 min.
            167:45:00 -> DeferredByException (Exception:Meeting,WindowsInstaller)
            167:50:00 1400 Information: Restart deferred by exception (Meeting, WindowsInstaller); used 5 of 40 min.
            167:55:00 1400 Information: Restart deferred by exception (Meeting, WindowsInstaller); used 10 of 40 min.
            168:00:00 1400 Information: Restart deferred by exception (Meeting, WindowsInstaller); used 15 of 40 min.
            168:00:00 -> DeferredByException (Exception:Meeting,WindowsInstaller), reminder 3 (Critical)
            168:00:00 1501 Warning: Final countdown started (15 min).
            168:00:00 -> FinalWarning, reminder 4 (FinalCountdown)
            168:15:00 1400 Information: Restart deferred by exception (Presentation); used 30 of 40 min.
            168:15:00 1502 Information: Final countdown cancelled: deferred: Exception:Presentation.
            168:15:00 -> DeferredByException (Exception:Presentation)
            168:20:00 1400 Information: Restart deferred by exception (Presentation); used 35 of 40 min.
            168:25:00 1401 Warning: Exception budget of 40 min exhausted; exceptions (Presentation) are ignored.
            168:25:00 1501 Warning: Final countdown started (15 min).
            168:25:00 -> FinalWarning, reminder 5 (FinalCountdown)
            168:56:00 1013 Information: Resume detected: the device was asleep, hibernated or in Fast Startup for 20 min. The cycle continues.
            168:56:00 1014 Information: Grace period after resume applied (30 min, extension 1 of 3).
            169:00:00 1014 Information: Grace period after logon applied (40 min, extension 1 of 3).
            169:12:00 1014 Information: Grace period after resume applied (30 min, extension 2 of 3).
            169:30:00 1103 Information: Effective mode: AuditOnly.
            169:30:00 1502 Information: Final countdown cancelled: audit mode is active.
            169:30:00 1200 Information: [Audit] Warning threshold reached at 169.5 h of uptime; no notification is shown in audit mode.
            169:30:00 -> AuditOnly
            169:42:00 1500 Warning: [Audit] Deadline reached at 169.7 h of uptime; the device would be restarted in enforcement mode.
            170:00:00 1103 Information: Effective mode: MandatoryRestart. The reminders start over with the minimum notice of the policy.
            170:00:00 1200 Information: Warning phase started at 170.0 h of uptime (deadline already expired: overdue handling applies).
            170:00:00 -> Warning, reminder 6 (Critical)
            """, s.ToString(), ignoreLineEndingDifferences: true);
    }

    [Fact]
    public void Late_installation_and_a_shutdown_of_something_else()
    {
        var s = new Story(Enforce(), uptime: 400)
            .With(m => m.Pending = new PendingRestartInfo(true, ["WindowsUpdateAgent"], []))
            .Until(423.9)
            .With(m => m.ShuttingDown = true)
            .Until(424.02)
            .With(m => m.ShuttingDown = false)
            .Until(424.8)
            .With(m => m.ShuttingDown = true)
            .Until(425);

        Assert.Equal("""
            400:00:00 1010 Information: First observation of this device. Kernel boot 2026-02-13T16:00:00Z; cycle # starts at that boot.
            400:00:00 1103 Information: Effective mode: MandatoryRestart.
            400:00:00 1200 Information: Warning phase started at 400.0 h of uptime (deadline already expired: overdue handling applies); Windows Update restart pending.
            400:00:00 -> Warning, reminder 1 (Warning)
            423:45:00 1500 Warning: Deadline reached at 423.8 h of uptime (mode MandatoryRestart).
            423:45:00 1501 Warning: Final countdown started (15 min).
            423:45:00 -> FinalWarning, reminder 2 (FinalCountdown)
            424:00:00 1604 Information: Countdown ended while Windows is already shutting down; no additional restart is requested.
            424:01:12 1600 Warning: Restart requested: Maximum uptime deadline. Id #; force applications: False; install updates: True; attempt 1.
            424:01:12 -> RestartInitiated
            424:01:12 1600 Information: Restart # accepted by Windows.
            424:11:13 1602 Error: Restart did not happen: the device did not restart within 10 minutes (an application may have blocked it); new countdown after 30 min (attempt 2 of 4).
            424:11:13 -> RestartPending, reminder 3 (Critical)
            424:41:13 1501 Warning: Final countdown started (15 min).
            424:41:13 -> FinalWarning, reminder 4 (FinalCountdown)
            424:56:13 1604 Information: Countdown ended while Windows is already shutting down; no additional restart is requested.
            """, s.ToString(), ignoreLineEndingDifferences: true);
    }

    [Fact]
    public void Boots_and_clocks()
    {
        var s = new Story(Enforce(p => p with { AcceptFullShutdown = false }))
            .Until(2)
            .With(m => m.Now = m.Now.AddSeconds(100)) // less than the tolerance of the policy
            .Until(4)
            .With(m => m.Now = m.Now.AddMinutes(-90))
            .Until(5)
            .With(m => m.Boot = m.Boot with { Available = false })
            .Until(6)
            .With(m => m.Boot = m.Boot with { Available = true })
            .Until(7)
            .With(m => m.HybridBoot(TimeSpan.FromHours(8)))
            .Until(16)
            .With(m => m.Reboot(ShutdownKind.PowerOff, TimeSpan.FromMinutes(2)))
            .Until(1)
            .With(m => m.Policy = m.Policy with { AcceptHybridShutdown = true, Enabled = false })
            .With(m => m.HybridBoot(TimeSpan.FromHours(8)))
            .Until(20);

        Assert.Equal("""
            1:00:00 1010 Information: First observation of this device. Kernel boot 2026-03-02T07:00:00Z; cycle # starts at that boot.
            1:00:00 1103 Information: Effective mode: MandatoryRestart.
            1:00:00 -> Monitoring
            4:00:00 1012 Warning: System clock changed by -88.3 min. Deadlines use the monotonic clock and are not affected.
            5:00:00 1900 Warning: Boot information could not be read; automatic restarts are suspended until it is available.
            6:00:00 1900 Information: Boot information is available again.
            15:00:00 1011 Information: Fast Startup boot at 2026-03-02T20:31:20Z does not satisfy the policy (hybrid shutdown not accepted). The cycle continues.
            15:00:00 1013 Information: Resume detected: the device was asleep, hibernated or in Fast Startup for 480 min. The cycle continues.
            0:00:30 1011 Warning: Boot at 2026-03-02T21:33:10Z (ColdBootAfterShutdown) does not satisfy the policy (Accept Full Shutdown is disabled). Cycle # continues.
            9:00:00 1010 Information: Fast Startup boot at 2026-03-03T06:32:50Z accepted by policy. Previous cycle # closed; new cycle #.
            9:00:00 1103 Information: Effective mode: Disabled.
            9:00:00 -> Disabled
            """, s.ToString(), ignoreLineEndingDifferences: true);
    }
}
