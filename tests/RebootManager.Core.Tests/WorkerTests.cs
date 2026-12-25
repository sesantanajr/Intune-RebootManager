using System.Diagnostics;
using System.Security.Principal;
using System.ServiceProcess;
using RebootManager.Core.Engine;
using RebootManager.Core.Platform;
using RebootManager.Core.Policy;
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
        await service.EvaluateAsync();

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

        var r = await service.AskAsync(IpcCommand.RestartNow);

        Assert.False(r.Ok);
        Assert.Equal(IpcResponse.RestartRefused, r.Code);
        Assert.Contains("(5)", r.Message);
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
    public async Task New_policy_is_used_at_the_next_evaluation_even_without_a_change_notification()
    {
        using var pc = new Computer(uptimeHours: 130);
        await using var service = new Running(pc);
        Assert.Equal("Reboot Manager", (await service.AskAsync(IpcCommand.GetStatus)).Status!.Ui.ApplicationDisplayName);

        pc.Policy["ApplicationDisplayName"] = "Contoso Restart";
        await service.EvaluateAsync();

        Assert.Equal("Contoso Restart", (await service.AskAsync(IpcCommand.GetStatus)).Status!.Ui.ApplicationDisplayName);
        Assert.Equal(["Reboot Manager", "Contoso Restart"], pc.ToastNames);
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
        await service.EvaluateAsync();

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
        public bool OthersSignedIn { get; set; }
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

        public override IReadOnlyList<SessionInfo> Sessions()
        {
            if (FailuresLeft > 0)
            {
                FailuresLeft--;
                throw new InvalidOperationException("unexpected");
            }

            var alice = new SessionInfo(Session, @"CONTOSO\alice", true, false, false, true);
            return OthersSignedIn ? [alice, new SessionInfo(Session + 1, @"CONTOSO\bob", false, true, false, true)] : [alice];
        }

        public override (bool OnBattery, int? Percent) Power() => (false, null);
        public override PendingRestartInfo PendingRestart(Action<string> log) => PendingRestartInfo.None;
        public override bool WindowsInstallerBusy() => false;
        public override bool IsAgentRunning(int sessionId, string path) => AgentRunning;

        public override int LaunchAgent(int sessionId, string path)
        {
            AgentRunning = true;
            return ++AgentsStarted;
        }

        public override RestartOutcome Restart(RestartRequest request, string message, int? sessionId)
        {
            Restarts.Add((request, sessionId));
            return Answer;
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
