using System.ComponentModel;
using System.Diagnostics;
using System.Security.Principal;
using System.ServiceProcess;
using RebootManager.Core.Engine;
using RebootManager.Core.Localization;
using RebootManager.Core.Platform;
using RebootManager.Core.Policy;
using RebootManager.Core.State;
using RebootManager.IPC;
using RebootManager.Service;
using RebootManager.Service.Platform;

namespace RebootManager.Core.Tests;

/// <summary>The real worker with its real pipe, log and state files. Only Windows itself is replaced, clock included.</summary>
[Collection(nameof(SerialTests))]
public sealed class WorkerTests
{
    private static readonly Dictionary<string, object?> Enforce = new()
    {
        ["AuditMode"] = 0, ["ManagementMode"] = 2, ["MandatoryRestart"] = 1, ["FirstInstallGraceHours"] = 0, ["MinimumNoticeHours"] = 0,
    };

    [Fact]
    public async Task Answers_an_agent_keeps_its_state_and_stops_cleanly()
    {
        using var pc = new Computer(uptimeHours: 130);
        await using (var service = new Running(pc))
        {
            var s = (await service.AskAsync(IpcCommand.GetStatus)).Status!;

            Assert.Equal("Warning", s.State);
            Assert.Equal(typeof(RebootWorker).Assembly.GetName().Version!.ToString(3), s.ServiceVersion); // the installer waits for it
            Assert.True(s.NotifyThisSession);
            Assert.True(s.CanRestartNow);
            Assert.Equal(1, pc.AgentsStarted);
            Assert.True((await service.AskAsync(IpcCommand.Snooze)).Ok);
        }

        await using var again = new Running(pc);
        var after = (await again.AskAsync(IpcCommand.GetStatus)).Status!;
        Assert.Equal("Snoozed", after.State);
        Assert.Equal(1, after.SnoozesUsed);
    }

    [Fact]
    public async Task Status_carries_what_the_intune_scripts_report()
    {
        using var pc = new Computer(uptimeHours: 130);
        await using var service = new Running(pc);
        var first = (await service.AskAsync(IpcCommand.GetStatus)).Status!;
        Assert.Equal("WarningPeriod", first.Compliance);
        Assert.True(first.PolicyValid);
        Assert.Equal(pc.UtcNow, first.LastEvaluationUtc);

        pc.Policy["MaximumUptimeHours"] = 1; // out of range
        pc.Pass(TimeSpan.FromHours(50));
        Assert.Equal(first.LastEvaluationUtc, (await service.AskAsync(IpcCommand.GetStatus)).Status!.LastEvaluationUtc); // asking is not evaluating
        await service.UsePolicyAsync();

        var later = (await service.AskAsync(IpcCommand.GetStatus)).Status!;
        Assert.Equal("Overdue", later.Compliance);
        Assert.False(later.PolicyValid);
        Assert.Equal(pc.UtcNow, later.LastEvaluationUtc);
    }

    [Fact]
    public async Task Agent_learns_that_other_people_are_signed_in()
    {
        using var pc = new Computer(uptimeHours: 130);
        await using var service = new Running(pc);
        var alone = (await service.AskAsync(IpcCommand.GetStatus)).Status!;
        Assert.False(alone.OtherUsersSignedIn);

        pc.OthersSignedIn = true;
        await service.SettleAsync();

        var status = (await service.AskAsync(IpcCommand.GetStatus)).Status!;
        Assert.True(status.OtherUsersSignedIn);
        Assert.True(status.StatusVersion > alone.StatusVersion); // a waiting agent gets it at once
    }

    [Fact]
    public async Task User_is_told_when_windows_does_not_accept_the_restart()
    {
        using var pc = new Computer(uptimeHours: 130) { Answer = new RestartOutcome(false, WindowsError.AccessDenied, false, "test") };
        await using var service = new Running(pc);
        var known = (await service.AskAsync(IpcCommand.GetStatus)).Status!.StatusVersion;
        var waiting = service.SendAsync(new IpcRequest { Command = IpcCommand.WaitForUpdate, LastSeq = known });

        var r = await service.AskAsync(IpcCommand.RestartNow);

        Assert.False(r.Ok);
        Assert.Equal(IpcResponse.RestartRefused, r.Code);
        Assert.Contains("(5)", r.Message);
        Assert.Equal("Warning", r.Status!.State);
        Assert.Equal("Warning", (await waiting).Status!.State); // "initiated" and back again is what the window takes for a restart that an app stopped
        pc.Answer = new RestartOutcome(true, 0, false, "test");
        Assert.True((await service.AskAsync(IpcCommand.RestartNow)).Ok); // and can try again at once
    }

    [Fact]
    public async Task Restart_is_requested_on_behalf_of_the_user_who_asked()
    {
        using var pc = new Computer(uptimeHours: 130);
        await using var service = new Running(pc);

        Assert.True((await service.AskAsync(IpcCommand.RestartNow)).Ok);

        var (request, session) = Assert.Single(pc.Restarts);
        Assert.True(request.UserInitiated);
        Assert.False(request.ForceApplications);
        Assert.Equal(Computer.Session, session);
    }

    [Fact]
    public async Task Whole_cycle_warns_counts_down_and_restarts_once()
    {
        using var pc = new Computer(uptimeHours: 167.5);
        await using var service = new Running(pc);
        Assert.Equal("Warning", (await service.AskAsync(IpcCommand.GetStatus)).Status!.State);

        for (var minute = 0; minute < 60 && pc.Restarts.Count == 0; minute++)
        {
            pc.Pass(TimeSpan.FromMinutes(1));
            await service.EvaluateAsync();
        }

        var (request, session) = Assert.Single(pc.Restarts);
        Assert.False(request.UserInitiated);
        Assert.Equal(Computer.Session, session);
        Assert.Equal("RestartInitiated", (await service.AskAsync(IpcCommand.GetStatus)).Status!.State);
        Assert.InRange(pc.Uptime.TotalHours, 167.9, 168.1);
    }

    [Fact]
    public async Task Agent_that_windows_ended_for_the_restart_is_not_started_again()
    {
        using var pc = new Computer(uptimeHours: 130);
        await using var service = new Running(pc);
        Assert.True((await service.AskAsync(IpcCommand.RestartNow)).Ok);

        pc.AgentRunning = false;
        pc.Pass(TimeSpan.FromMinutes(2.5)); // longer than the pause between two starts of the agent
        await service.SettleAsync();
        Assert.Equal(1, pc.AgentsStarted);

        pc.Pass(TimeSpan.FromMinutes(5)); // the restart did not take place, so the user needs the reminder again
        await service.SettleAsync();
        Assert.Equal(2, pc.AgentsStarted);
    }

    [Fact]
    public async Task Restart_scheduled_by_the_user_can_be_cancelled()
    {
        using var pc = new Computer(uptimeHours: 130);
        await using var service = new Running(pc);
        var scheduled = await service.SendAsync(new IpcRequest { Command = IpcCommand.ScheduleRestart, ScheduleUtc = pc.UtcNow.AddHours(3) });
        Assert.True(scheduled.Ok, scheduled.Message);
        Assert.True(scheduled.Status!.CanCancelSchedule);

        var r = await service.AskAsync(IpcCommand.CancelSchedule);

        Assert.True(r.Ok, r.Message);
        Assert.Null(r.Status!.ScheduledRestartUtc);
        Assert.False(r.Status.CanCancelSchedule);
    }

    [Fact]
    public async Task Service_plans_its_next_evaluation_again_after_an_action_of_the_user()
    {
        // The countdown for a time that the user chooses can begin before the evaluation that was planned until then.
        using var pc = new Computer(uptimeHours: 130);
        await using var service = new Running(pc);
        await service.SettleAsync();
        await Task.Delay(100);
        var before = service.Evaluations;

        Assert.True((await service.SendAsync(new IpcRequest { Command = IpcCommand.ScheduleRestart, ScheduleUtc = pc.UtcNow.AddMinutes(20) })).Ok);

        Assert.True(SpinWait.SpinUntil(() => service.Evaluations > before, 3_000));
    }

    [Fact]
    public async Task Changed_policy_is_used_when_it_has_stopped_changing()
    {
        using var pc = new Computer(uptimeHours: 130);
        await using var service = new Running(pc);

        pc.Policy["ApplicationDisplayName"] = "Contoso";
        await service.SettleAsync();
        pc.Pass(TimeSpan.FromSeconds(6));
        pc.Policy["ApplicationDisplayName"] = "Contoso Restart";
        await service.SettleAsync();
        pc.Pass(TimeSpan.FromSeconds(6));
        await service.SettleAsync();
        Assert.Equal("Reboot Manager", (await service.AskAsync(IpcCommand.GetStatus)).Status!.Ui.ApplicationDisplayName);

        pc.Pass(TimeSpan.FromSeconds(4)); // ten since the last change
        await service.SettleAsync();

        Assert.Equal("Contoso Restart", (await service.AskAsync(IpcCommand.GetStatus)).Status!.Ui.ApplicationDisplayName);
        Assert.Equal(["Reboot Manager", "Contoso Restart"], pc.ToastNames);
    }

    [Fact]
    public async Task Policy_that_windows_writes_again_value_by_value_does_not_touch_the_countdown()
    {
        using var pc = new Computer(uptimeHours: 167.8);
        await using var service = new Running(pc);
        var before = (await service.AskAsync(IpcCommand.GetStatus)).Status!;
        Assert.Equal("FinalWarning", before.State);
        var values = pc.Policy.ToList();

        pc.Policy.Clear(); // how Group Policy begins
        await service.SettleAsync();
        foreach (var value in values)
        {
            pc.Pass(TimeSpan.FromSeconds(1));
            pc.Policy[value.Key] = value.Value;
            await service.SettleAsync();
        }

        var after = (await service.AskAsync(IpcCommand.GetStatus)).Status!;
        Assert.Equal("FinalWarning", after.State);
        Assert.Equal(before.CountdownEndsUtc!.Value, after.CountdownEndsUtc!.Value, TimeSpan.FromSeconds(1));
        Assert.DoesNotContain(pc.Events, e => e.Id == EventIds.CountdownCancelled);
    }

    [Fact]
    public async Task Policy_that_changes_in_the_last_seconds_still_stops_the_restart()
    {
        using var pc = new Computer(uptimeHours: 167.8);
        await using var service = new Running(pc);
        await service.ToEndOfCountdownAsync();

        pc.Policy["AuditMode"] = 1;
        await service.SettleAsync();
        Assert.Empty(pc.Restarts);
        await service.UsePolicyAsync();

        Assert.Equal("AuditOnly", (await service.AskAsync(IpcCommand.GetStatus)).Status!.State);
        Assert.Empty(pc.Restarts);
    }

    [Fact]
    public async Task Service_that_starts_while_the_policy_is_being_written_does_not_restart_the_computer()
    {
        using var pc = new Computer(uptimeHours: 200) { SessionList = [] };
        await using (var service = new Running(pc))
        {
            await service.SettleAsync();
            Assert.Empty(pc.Restarts); // nobody is signed in and the restart is due, but the policy could be incomplete

            await service.UsePolicyAsync();
            Assert.Single(pc.Restarts);
        }
    }

    [Fact]
    public async Task Message_of_an_agent_at_the_end_of_the_countdown_is_not_a_request_of_that_user()
    {
        // Alice, who closes the window, works over remote desktop. Bob sits in front of the computer.
        using var pc = new Computer(uptimeHours: 167.8)
        {
            Answer = new RestartOutcome(false, WindowsError.AccessDenied, false, "test"),
            SessionList = [new(Computer.Session, @"CONTOSO\alice", false, true, false, true), new(Computer.Session + 1, @"CONTOSO\bob", true, false, false, true)],
        };
        await using var service = new Running(pc);
        await service.ToEndOfCountdownAsync();

        var r = await service.SendAsync(new IpcRequest { Command = IpcCommand.ReportNotification, Report = "Closed", Channel = "dialog" });

        Assert.True(r.Ok, r.Message);
        var (request, session) = Assert.Single(pc.Restarts);
        Assert.False(request.UserInitiated);
        Assert.Equal(Computer.Session + 1, session);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Countdown_that_no_agent_shows_is_announced_by_windows(bool agentAnswers)
    {
        using var pc = new Computer(uptimeHours: 167.6) { LaunchFailure = () => new Win32Exception(1260) }; // blocked by App Control
        pc.Policy["ApplicationDisplayName"] = "Contoso Restart";
        pc.Policy["Language"] = 2; // Portuguese
        pc.Policy["IpcMaxRequestsPerMinute"] = 600; // the minutes of the test are short
        await using var service = new Running(pc);
        DateTime? end = null;
        for (var i = 0; i < 100 && pc.Restarts.Count == 0; i++)
        {
            pc.Pass(TimeSpan.FromSeconds(30));
            if (agentAnswers)
            {
                Assert.True((await service.SendAsync(new IpcRequest { Command = IpcCommand.WaitForUpdate, LastSeq = 0 })).Ok);
            }

            await service.EvaluateAsync();
            end ??= (await service.AskAsync(IpcCommand.GetStatus)).Status!.CountdownEndsUtc;
        }

        Assert.Single(pc.Restarts);
        if (agentAnswers)
        {
            Assert.Empty(pc.Messages);
            return;
        }

        var (session, title, text, visible) = Assert.Single(pc.Messages);
        Assert.Equal(Computer.Session, session);
        Assert.Equal("Contoso Restart", title);
        Assert.Contains("reiniciado automaticamente", text);
        Assert.Contains(UiText.DateTimeShort(end!.Value, UiText.Portuguese, TimeZoneInfo.Local), text);
        Assert.InRange(visible, TimeSpan.FromMinutes(12), TimeSpan.FromMinutes(14)); // until the end of the countdown of 15 min
        Assert.Contains(pc.Events, e => e.Id == EventIds.AgentLaunchFailed);
    }

    [Fact]
    public async Task Computer_that_version_1_0_could_not_restart_gets_its_restart_after_the_notice()
    {
        using var pc = new Computer(uptimeHours: 200);
        pc.Policy["MinimumNoticeHours"] = 1;
        pc.EnsureDataFolders();
        var hour = 3_600_000L;
        var state = new DeviceState { ProductVersion = "1.0.0", PolicyHash = "of version 1.0" };
        state.Cycle = new CycleState
        {
            KernelBootUtc = pc.UtcNow - pc.Uptime, ValidBootUtc = pc.UtcNow - pc.Uptime, FirstRunElapsedMs = hour,
            FirstNotificationElapsedMs = 120 * hour, FirstNotificationUtc = pc.UtcNow.AddHours(-80), RestartAttempts = 4, AutomaticRestartSuspended = true,
        };
        state.RestartHistory.AddRange(Enumerable.Range(0, 4).Select(i => new RestartRecord { Id = Guid.NewGuid(), RequestedUtc = pc.UtcNow.AddHours(-i - 1), ElapsedAtRequestMs = (199 - i) * hour }));
        new StateStore(ProductPaths.StateDir).Save(state);

        await using var service = new Running(pc);
        var start = pc.UtcNow;
        for (var minute = 0; minute < 120 && pc.Restarts.Count == 0; minute++)
        {
            pc.Pass(TimeSpan.FromMinutes(1));
            await service.EvaluateAsync();
        }

        Assert.Single(pc.Restarts);
        Assert.InRange(pc.UtcNow - start, TimeSpan.FromMinutes(59), TimeSpan.FromMinutes(77)); // the notice and the countdown
    }

    [Fact]
    public async Task Shutdown_that_something_else_scheduled_is_waited_for()
    {
        using var pc = new Computer(uptimeHours: 167.9) { Answer = new RestartOutcome(false, WindowsError.ShutdownIsScheduled, false, "test") };
        pc.Policy["RestartRetryLimit"] = 1;
        await using var service = new Running(pc);
        for (var minute = 0; minute < 300; minute++)
        {
            pc.Pass(TimeSpan.FromMinutes(1));
            await service.EvaluateAsync();
        }

        Assert.InRange(pc.Restarts.Count, 5, 7); // every 45 min, although the policy allows two attempts
        Assert.Contains(pc.Events, e => e.Id == EventIds.RestartFailed && e.Message.Contains("(1190)"));

        pc.Answer = new RestartOutcome(true, 0, false, "test");
        var before = pc.Restarts.Count;
        for (var minute = 0; minute < 60 && pc.Restarts.Count == before; minute++)
        {
            pc.Pass(TimeSpan.FromMinutes(1));
            await service.EvaluateAsync();
        }

        Assert.Equal("RestartInitiated", (await service.AskAsync(IpcCommand.GetStatus)).Status!.State);
    }

    [Fact]
    public async Task Computer_does_not_count_as_empty_when_windows_does_not_tell_who_is_signed_in()
    {
        using var pc = new Computer(uptimeHours: 167.5);
        await using var service = new Running(pc);

        pc.SessionList = [];
        pc.SessionsComplete = false;
        pc.Pass(TimeSpan.FromMinutes(16));
        await service.SettleAsync();

        Assert.Empty(pc.Restarts);
        var status = (await service.AskAsync(IpcCommand.GetStatus)).Status!;
        Assert.Equal("FinalWarning", status.State);
        Assert.True(status.NotifyThisSession); // the agent of the user who was there before stays
        Assert.False(status.AgentShouldExit);
    }

    [Fact]
    public async Task Support_contacts_that_are_not_valid_are_not_sent_to_the_agent()
    {
        using var pc = new Computer(uptimeHours: 130);
        pc.Policy["SupportUrl"] = "https://support.contoso.com/restart";
        pc.Policy["SupportEmail"] = "servicedesk@contoso.com";
        pc.Policy["SupportPhone"] = "+1 555 0100";
        await using var service = new Running(pc);
        var ui = (await service.AskAsync(IpcCommand.GetStatus)).Status!.Ui;
        Assert.Equal(("https://support.contoso.com/restart", "servicedesk@contoso.com", "+1 555 0100"), (ui.SupportUrl, ui.SupportEmail, ui.SupportPhone));

        pc.Policy["SupportUrl"] = "http://support.contoso.com";
        pc.Policy["SupportEmail"] = "service desk";
        pc.Policy["SupportPhone"] = "call me";
        await service.UsePolicyAsync();

        ui = (await service.AskAsync(IpcCommand.GetStatus)).Status!.Ui;
        Assert.Equal(("", "", ""), (ui.SupportUrl, ui.SupportEmail, ui.SupportPhone));
    }

    [Fact]
    public async Task Unexpected_error_is_logged_and_the_service_keeps_working()
    {
        using var pc = new Computer(uptimeHours: 130);
        await using var service = new Running(pc);
        pc.FailuresLeft = 2;

        await service.EvaluateAsync();
        await service.EvaluateAsync();
        await service.EvaluateAsync();

        Assert.False(service.Run.IsCompleted);
        Assert.Equal(2, pc.Events.Count(e => e.Id == EventIds.ServiceError));
        Assert.Equal("Warning", (await service.AskAsync(IpcCommand.GetStatus)).Status!.State);
    }

    [Fact]
    public async Task Permanent_error_ends_the_run_so_that_windows_starts_the_service_again()
    {
        using var pc = new Computer(uptimeHours: 130);
        await using var service = new Running(pc);
        pc.FailuresLeft = int.MaxValue;

        for (var i = 0; i < 10 && !service.Run.IsCompleted; i++)
        {
            await service.EvaluateAsync();
        }

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.Run);
        Assert.Equal(5, pc.Events.Count(e => e.Id == EventIds.ServiceError));
    }

    [Fact]
    public async Task Boot_events_are_read_again_only_when_they_can_have_changed()
    {
        using var pc = new Computer(uptimeHours: 130);
        await using var service = new Running(pc);
        for (var i = 0; i < 5; i++)
        {
            pc.Pass(TimeSpan.FromMinutes(5));
            await service.EvaluateAsync(resume: false);
        }

        Assert.Equal(1, pc.BootReads);
        pc.Pass(TimeSpan.FromHours(1), asleep: true);
        await service.EvaluateAsync(resume: false);
        Assert.Equal(2, pc.BootReads);

        pc.Boot = new BootObservation { Available = false };
        pc.Pass(TimeSpan.FromHours(1), asleep: true);
        await service.EvaluateAsync(resume: false);
        pc.Pass(TimeSpan.FromMinutes(5)); // failed: tried again
        await service.EvaluateAsync(resume: false);
        Assert.Equal(4, pc.BootReads);
    }

    private sealed class Computer : ServiceEnvironment, IDisposable
    {
        public static readonly int Session = Process.GetCurrentProcess().SessionId;
        private readonly string _data = Path.Combine(Path.GetTempPath(), "rm-worker-" + Guid.NewGuid().ToString("N"));
        private DateTime _now = DateTime.UtcNow; // the pipe checks the scheduled time against the real clock
        private long _asleepMs;

        public Computer(double uptimeHours)
        {
            Uptime = TimeSpan.FromHours(uptimeHours);
            ProductPaths.DataRoot = _data;
        }

        public Dictionary<string, object?> Policy { get; } = new(Enforce);
        public TimeSpan Uptime { get; private set; }
        public BootObservation Boot { get; set; } = new();
        public RestartOutcome Answer { get; set; } = new(true, 0, false, "test");
        public List<(RestartRequest Request, int? Session)> Restarts { get; } = [];
        public List<EngineEvent> Events { get; } = [];
        public List<string> ToastNames { get; } = [];
        public int AgentsStarted { get; private set; }
        public bool AgentRunning { get; set; }
        public Func<Exception>? LaunchFailure { get; set; }
        public List<(int Session, string Title, string Text, TimeSpan Visible)> Messages { get; } = [];
        public bool OthersSignedIn { get; set; }
        public IReadOnlyList<SessionInfo>? SessionList { get; set; }
        public bool SessionsComplete { get; set; } = true;
        public int BootReads { get; private set; }
        public int FailuresLeft { get; set; }

        public override string PipeName { get; } = "J365RM.Test." + Guid.NewGuid().ToString("N");
        public override SecurityIdentifier PipeOwner { get; } = WindowsIdentity.GetCurrent().User!;
        public override IPolicySource PolicySource => new DictionaryPolicySource(new Dictionary<string, object?>(Policy));
        public override DateTime UtcNow => _now;
        public override long BiasedMs => (long)Uptime.TotalMilliseconds;
        public override long UnbiasedMs => BiasedMs - _asleepMs;
        public override bool ShuttingDown => false;

        public void Pass(TimeSpan time, bool asleep = false)
        {
            _now += time;
            Uptime += time;
            _asleepMs += asleep ? (long)time.TotalMilliseconds : 0;
        }

        public override void EnsureDataFolders()
        {
            foreach (var dir in new[] { ProductPaths.StateDir, ProductPaths.CacheDir, ProductPaths.AssetsDir, ProductPaths.LogsDir, ProductPaths.DiagnosticsDir })
            {
                Directory.CreateDirectory(dir);
            }
        }

        public override string? KernelSessionId(Action<string> log) => "kernel";

        public override BootObservation ObserveBoot(DateTime kernelBootUtc, Action<string> log)
        {
            BootReads++;
            return Boot;
        }

        public override SessionList Sessions()
        {
            if (FailuresLeft > 0)
            {
                FailuresLeft--;
                throw new InvalidOperationException("unexpected");
            }

            var alice = new SessionInfo(Session, @"CONTOSO\alice", true, false, false, true);
            return new SessionList(SessionList ?? (OthersSignedIn ? [alice, new SessionInfo(Session + 1, @"CONTOSO\bob", false, true, false, true)] : [alice]), SessionsComplete);
        }

        public override (bool OnBattery, int? Percent) Power() => (false, null);
        public override PendingRestartInfo PendingRestart(Action<string> log) => PendingRestartInfo.None;
        public override bool WindowsInstallerBusy() => false;
        public override bool IsAgentRunning(int sessionId, string path) => AgentRunning;

        public override int LaunchAgent(int sessionId, string path)
        {
            if (LaunchFailure is not null)
            {
                throw LaunchFailure();
            }

            AgentRunning = true;
            return ++AgentsStarted;
        }

        public override RestartOutcome Restart(RestartRequest request, string message, int? sessionId)
        {
            Restarts.Add((request, sessionId));
            return Answer;
        }

        public override bool ShowMessage(int sessionId, string title, string text, TimeSpan visible)
        {
            Messages.Add((sessionId, title, text, visible));
            return true;
        }

        public override void EnsureToastShortcut(string displayName, string agentPath, Action<string> log) => ToastNames.Add(displayName);

        public override void PublishStatus(EngineDecision d, bool policyValid, string policyHash, string version)
        {
        }

        public override void RemoveStatus()
        {
        }

        public override void WriteEvent(EngineEvent e)
        {
            lock (Events)
            {
                Events.Add(e);
            }
        }

        public void Dispose()
        {
            if (Directory.Exists(_data))
            {
                Directory.Delete(_data, true);
            }
        }
    }

    private sealed class Running : IAsyncDisposable
    {
        private readonly Computer _pc;
        private readonly RebootWorker _worker;
        private readonly CancellationTokenSource _stop = new();

        public Running(Computer pc)
        {
            _pc = pc;
            _worker = new RebootWorker(pc);
            Run = Task.Run(() => _worker.RunAsync(_stop.Token));
            Assert.True(SpinWait.SpinUntil(() => _worker.Evaluations > 0 || Run.IsCompleted, 10_000));
        }

        public Task Run { get; }

        public long Evaluations => _worker.Evaluations;

        /// <summary>One more pass of the main loop, whether it works or fails.</summary>
        public async Task EvaluateAsync(bool resume = true)
        {
            var before = _worker.Evaluations;
            if (resume)
            {
                _worker.OnPowerEvent(PowerBroadcastStatus.PowerStatusChange);
            }
            else
            {
                _worker.OnSessionChange(SessionChangeReason.SessionUnlock, Computer.Session);
            }

            for (var i = 0; i < 500 && _worker.Evaluations == before && !Run.IsCompleted; i++)
            {
                await Task.Delay(10);
            }

            Assert.True(_worker.Evaluations > before || Run.IsCompleted);
        }

        /// <summary>Two passes, because the first one may have begun before the test changed the computer.</summary>
        public async Task SettleAsync()
        {
            await EvaluateAsync();
            await EvaluateAsync();
        }

        /// <summary>Reads a policy that the test has changed and lets the time pass that shows that it is complete.</summary>
        public async Task UsePolicyAsync()
        {
            await SettleAsync();
            _pc.Pass(TimeSpan.FromSeconds(10));
            await SettleAsync();
        }

        /// <summary>Follows a countdown and stops a moment after its end, before the service has noticed.</summary>
        public async Task ToEndOfCountdownAsync()
        {
            var end = (await AskAsync(IpcCommand.GetStatus)).Status!.CountdownEndsUtc!.Value;
            while (end - _pc.UtcNow > TimeSpan.FromMinutes(1))
            {
                _pc.Pass(TimeSpan.FromMinutes(1));
                await SettleAsync();
            }

            _pc.Pass(end - _pc.UtcNow + TimeSpan.FromSeconds(1));
        }

        public Task<IpcResponse> AskAsync(IpcCommand command) => SendAsync(new IpcRequest { Command = command });

        public Task<IpcResponse> SendAsync(IpcRequest request) => PipeClient.SendAsync(request, TimeSpan.FromSeconds(10), CancellationToken.None, _pc.PipeName, Computer.Session);

        public async ValueTask DisposeAsync()
        {
            _stop.Cancel();
            try
            {
                await Run;
            }
            catch (InvalidOperationException)
            {
            }

            _worker.Dispose();
            _stop.Dispose();
        }
    }
}
