using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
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
        ["LogLocation"] = (int)LogLocation.ProductFolder,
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

    /// <summary>A wrong value in a policy does not take the reminders away, nor the restart that the user has chosen.</summary>
    [Fact]
    public async Task Reminders_go_on_with_the_last_valid_policy()
    {
        using var pc = new Computer(uptimeHours: 130);
        await using var service = new Running(pc);

        pc.Policy["MaximumUptimeHours"] = 1; // out of range
        await service.UsePolicyAsync();

        var s = (await service.AskAsync(IpcCommand.GetStatus)).Status!;
        Assert.Equal(("PolicyError", false), (s.State, s.PolicyValid));
        Assert.Equal((true, false), (s.NotifyThisSession, s.AgentShouldExit));
        Assert.Contains("reminders go on", Assert.Single(pc.Events, e => e.Id == EventIds.PolicyInvalid).Message);
    }

    /// <summary>The first question of support: the computer is due, why does it not restart?</summary>
    [Fact]
    public async Task Log_says_once_why_the_automatic_restart_waits()
    {
        using var pc = new Computer(uptimeHours: 167.8);
        pc.Policy["DeadlinePrecedence"] = (int)DeadlinePrecedence.WindowsAndExceptionsFirst;
        pc.Policy["MaintenanceWindowEnabled"] = 1;
        pc.Policy["AllowedDays"] = DateTime.Now.AddDays(3).ToString("ddd", CultureInfo.InvariantCulture);
        await using var service = new Running(pc);
        await service.SettleAsync();
        Assert.Equal("DeferredByException", (await service.AskAsync(IpcCommand.GetStatus)).Status!.State);

        Assert.Single(pc.ServiceLog(), line => line.Contains("MaintenanceWindow"));
    }

    [Fact]
    public async Task Log_names_once_the_signs_of_an_update_that_waits_for_a_restart()
    {
        using var pc = new Computer(uptimeHours: 20);
        pc.Pending = new PendingRestartInfo(true, ["ComponentBasedServicing"], ["PendingFileRenameOperations"]);
        await using var service = new Running(pc);
        pc.Pass(TimeSpan.FromMinutes(6));
        await service.SettleAsync();
        Assert.True(pc.PendingReads > 1);

        var line = Assert.Single(pc.ServiceLog(), line => line.Contains("ComponentBasedServicing"));
        Assert.Contains("PendingFileRenameOperations", line);
    }

    [Fact]
    public async Task What_a_new_policy_needs_is_fetched_at_once()
    {
        using var pc = new Computer(uptimeHours: 130);
        pc.Policy["DetectPendingRestart"] = 0;
        await using var service = new Running(pc);
        pc.Policy["DetectPendingRestart"] = 1;
        await service.SettleAsync();
        Assert.Equal(0, pc.PendingReads);

        pc.Pass(TimeSpan.FromSeconds(10));
        await service.EvaluateAsync(); // the policy is complete, and the next evaluation may be hours away

        Assert.True(SpinWait.SpinUntil(() => pc.PendingReads == 1, Running.PatienceMs));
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
        Assert.InRange(pc.Uptime.TotalHours, 167.9, 168.1);
        await service.EvaluateAsync(); // the pass that asked Windows may still be writing down the answer
        Assert.Equal("RestartInitiated", (await service.AskAsync(IpcCommand.GetStatus)).Status!.State);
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

        Assert.True(SpinWait.SpinUntil(() => service.Evaluations > before, Running.PatienceMs));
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
            await service.UsePolicyAsync();
        }

        pc.Pass(TimeSpan.FromHours(1));
        pc.Policy["MaximumUptimeHours"] = 150;
        await using (var service = new Running(pc))
        {
            await service.SettleAsync();
            Assert.Empty(pc.Restarts); // nobody is signed in and the restart is due, but the policy could be incomplete

            await service.UsePolicyAsync();
            Assert.Single(pc.Restarts);
        }
    }

    /// <summary>The company allows 720 h. Whoever writes the policy again begins with the values that allow the restart.</summary>
    [Fact]
    public async Task Half_a_policy_does_not_count_as_complete_when_the_service_starts_twice()
    {
        using var pc = new Computer(uptimeHours: 300) { SessionList = [] };
        pc.Policy["MaximumUptimeHours"] = 720;
        await using (var service = new Running(pc))
        {
            await service.UsePolicyAsync();
        }

        pc.Pass(TimeSpan.FromHours(1)); // the reminders have begun
        pc.Policy.TryRemove("MaximumUptimeHours", out _); // now 168 h are allowed
        for (var start = 0; start < 3; start++)
        {
            pc.Pass(TimeSpan.FromSeconds(2));
            await using var service = new Running(pc);
        }

        Assert.Empty(pc.Restarts);
        await using (var service = new Running(pc))
        {
            await service.UsePolicyAsync(); // nobody writes any more: this is the policy
        }

        Assert.Single(pc.Restarts);
    }

    [Fact]
    public async Task Agent_that_ended_is_started_again_after_the_clock_was_set_back()
    {
        using var pc = new Computer(uptimeHours: 130);
        await using var service = new Running(pc);
        Assert.Equal(1, pc.AgentsStarted);

        pc.MoveClock(TimeSpan.FromHours(-10));
        pc.AgentRunning = false;
        pc.Pass(TimeSpan.FromMinutes(3));
        await service.EvaluateAsync();

        Assert.Equal(2, pc.AgentsStarted);
    }

    /// <summary>What the agent of a session told about it counts for three minutes, whatever happens to the clock.</summary>
    [Theory]
    [InlineData(-10)]
    [InlineData(10)]
    public async Task Presentation_that_an_agent_reported_counts_for_three_minutes(int hours)
    {
        using var pc = new Computer(uptimeHours: 167.74); // the final countdown begins at 167.75 h
        pc.Policy["DeadlinePrecedence"] = 1; // exceptions first
        await using var service = new Running(pc);
        async Task<string> State() => (await service.AskAsync(IpcCommand.GetStatus)).Status!.State;
        Assert.True((await service.SendAsync(new IpcRequest { Command = IpcCommand.ReportSignals, Signals = new ClientSignals { PresentationMode = true } })).Ok);
        pc.Pass(TimeSpan.FromMinutes(1));
        await service.SettleAsync();
        Assert.Equal("DeferredByException", await State());

        pc.MoveClock(TimeSpan.FromHours(hours));
        pc.Pass(TimeSpan.FromMinutes(1));
        await service.SettleAsync();
        Assert.Equal("DeferredByException", await State());

        pc.Pass(TimeSpan.FromMinutes(2));
        await service.SettleAsync();
        Assert.Equal("FinalWarning", await State());
    }

    [Fact]
    public async Task Limit_of_requests_counts_minutes_and_not_the_clock()
    {
        using var pc = new Computer(uptimeHours: 130);
        pc.Policy["IpcMaxRequestsPerMinute"] = 10;
        await using var service = new Running(pc);
        for (var i = 0; i < 10; i++)
        {
            Assert.True((await service.AskAsync(IpcCommand.GetStatus)).Ok);
        }

        pc.MoveClock(TimeSpan.FromHours(3));
        Assert.Equal("RateLimited", (await service.AskAsync(IpcCommand.GetStatus)).Code);

        pc.MoveClock(TimeSpan.FromHours(-6));
        pc.Pass(TimeSpan.FromSeconds(61));
        Assert.True((await service.AskAsync(IpcCommand.GetStatus)).Ok);
    }

    /// <summary>Whoever writes the policy sleeps with the computer: eight hours of sleep do not make half a policy a whole one.</summary>
    [Fact]
    public async Task Sleep_does_not_make_a_policy_complete()
    {
        using var pc = new Computer(uptimeHours: 300) { SessionList = [] };
        pc.Policy["MaximumUptimeHours"] = 720;
        await using var service = new Running(pc);
        await service.UsePolicyAsync();
        pc.Pass(TimeSpan.FromHours(1)); // the reminders have begun

        pc.Policy["MaximumUptimeHours"] = 168;
        await service.SettleAsync();
        pc.Pass(TimeSpan.FromHours(8), asleep: true);
        await service.SettleAsync();
        Assert.True((await service.AskAsync(IpcCommand.GetStatus)).Status!.DeadlineUtc > pc.UtcNow.AddHours(400)); // still the policy of 720 h

        await service.UsePolicyAsync();
        pc.Pass(TimeSpan.FromMinutes(31)); // the grace period after the resume
        await service.SettleAsync();
        Assert.Single(pc.Restarts);
    }

    [Fact]
    public async Task Pending_updates_are_asked_for_again_after_the_clock_was_set_back()
    {
        using var pc = new Computer(uptimeHours: 20);
        await using var service = new Running(pc);
        var asked = pc.PendingReads;

        pc.MoveClock(TimeSpan.FromMinutes(-4));
        pc.Pass(TimeSpan.FromMinutes(6));
        await service.EvaluateAsync();

        Assert.Equal(asked + 1, pc.PendingReads);
    }

    /// <summary>The Windows Update Agent can take minutes. Nobody waits for it: neither the user who clicks nor the restart.</summary>
    [Fact]
    public async Task Question_about_updates_that_takes_long_does_not_stop_the_service()
    {
        using var pc = new Computer(uptimeHours: 167.6);
        await using var service = new Running(pc);
        using var free = new ManualResetEventSlim();
        pc.WhenPendingIsAsked = () => free.Wait(60_000);
        pc.Pass(TimeSpan.FromMinutes(6));
        try
        {
            service.Wake();
            Assert.True(SpinWait.SpinUntil(() => pc.PendingReads > 1, Running.PatienceMs));
            var click = Stopwatch.StartNew();
            Assert.True((await service.SendAsync(new IpcRequest { Command = IpcCommand.ReportNotification, Report = "Closed", Channel = "dialog" })).Ok);
            Assert.InRange(click.Elapsed, TimeSpan.Zero, TimeSpan.FromSeconds(40)); // long before the answer about the updates

            for (var i = 0; i < 60 && pc.Restarts.Count == 0; i++)
            {
                pc.Pass(TimeSpan.FromMinutes(1));
                await service.EvaluateAsync(resume: false);
            }

            Assert.Single(pc.Restarts);
            Assert.Equal(2, pc.PendingReads); // the question that waits is not asked again
        }
        finally
        {
            free.Set();
        }
    }

    [Fact]
    public async Task Answer_about_updates_that_comes_late_is_used_at_once()
    {
        using var pc = new Computer(uptimeHours: 20);
        using var free = new ManualResetEventSlim();
        pc.Pending = new PendingRestartInfo(true, ["WindowsUpdateAgent"], []);
        pc.WhenPendingIsAsked = () => free.Wait(60_000);
        await using var service = new Running(pc);
        Assert.False((await service.AskAsync(IpcCommand.GetStatus)).Status!.PendingUpdateRestart);

        free.Set();

        Assert.True(SpinWait.SpinUntil(() => service.AskAsync(IpcCommand.GetStatus).GetAwaiter().GetResult().Status!.PendingUpdateRestart, Running.PatienceMs));
    }

    [Fact]
    public async Task Policy_that_forbids_the_restart_during_the_question_about_updates_is_obeyed()
    {
        using var pc = new Computer(uptimeHours: 160) { SessionList = [] };
        await using var service = new Running(pc);
        await service.UsePolicyAsync();
        pc.Pass(TimeSpan.FromHours(8.5)); // due, and nobody is signed in
        pc.WhenPendingIsAsked = () => pc.Policy["AuditMode"] = 1;

        await service.EvaluateAsync(resume: false);

        Assert.Empty(pc.Restarts);
    }

    /// <summary>The agent gives up after some seconds and tells the user that the service does not answer. Then nothing may happen later.</summary>
    [Fact]
    public async Task Click_that_cannot_be_carried_out_in_time_is_not_carried_out_later()
    {
        using var pc = new Computer(uptimeHours: 130);
        await using var service = new Running(pc);
        using var free = new ManualResetEventSlim();
        using var busy = new ManualResetEventSlim();
        pc.WhenSessionsAreAsked = () =>
        {
            busy.Set();
            free.Wait(60_000);
        };
        service.Wake();
        Assert.True(busy.Wait(Running.PatienceMs));

        var r = await PipeClient.SendAsync(new IpcRequest { Command = IpcCommand.RestartNow }, TimeSpan.FromMilliseconds(Running.PatienceMs), CancellationToken.None, pc.PipeName, Computer.Session);

        pc.WhenSessionsAreAsked = null;
        free.Set();
        Assert.False(r.Ok);
        Assert.Equal("Busy", r.Code);
        await service.SettleAsync();
        Assert.Empty(pc.Restarts);
    }

    [Fact]
    public async Task Status_while_the_service_starts_does_not_call_a_valid_policy_invalid()
    {
        using var pc = new Computer(uptimeHours: 130);
        using var free = new ManualResetEventSlim();
        using var busy = new ManualResetEventSlim();
        pc.WhenSessionsAreAsked = () =>
        {
            busy.Set();
            free.Wait(60_000);
        };
        using var stop = new CancellationTokenSource();
        using var worker = new RebootWorker(pc);
        var run = Task.Run(() => worker.RunAsync(stop.Token));
        Assert.True(busy.Wait(Running.PatienceMs));
        try
        {
            var status = (await PipeClient.SendAsync(new IpcRequest { Command = IpcCommand.GetStatus }, TimeSpan.FromMilliseconds(Running.PatienceMs), CancellationToken.None, pc.PipeName, Computer.Session)).Status!;
            Assert.Equal(("Starting", true), (status.State, status.PolicyValid));
        }
        finally
        {
            free.Set();
            stop.Cancel();
            await run;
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

    /// <summary>Windows does not name the sessions at all. Somebody may be there, and the message reaches them without a name.</summary>
    [Fact]
    public async Task Countdown_is_announced_on_the_console_when_windows_does_not_tell_who_is_signed_in()
    {
        using var pc = new Computer(uptimeHours: 167.6) { SessionList = [], SessionsComplete = false, ConsoleSession = 7 };
        await using var service = new Running(pc);
        for (var i = 0; i < 60 && pc.Restarts.Count == 0; i++)
        {
            pc.Pass(TimeSpan.FromMinutes(1));
            await service.EvaluateAsync(resume: false);
        }

        Assert.Single(pc.Restarts);
        Assert.Equal(7, Assert.Single(pc.Messages).Session);
    }

    /// <summary>The first countdown ends in a restart that Windows refuses. The next one is announced again.</summary>
    [Fact]
    public async Task Every_countdown_without_an_agent_is_announced_by_windows()
    {
        using var pc = new Computer(uptimeHours: 167.6) { Answer = new RestartOutcome(false, WindowsError.NotReady, false, "test") };
        pc.Policy["RestartRetryLimit"] = 1;
        await using var service = new Running(pc);
        for (var i = 0; i < 120 && pc.Restarts.Count < 2; i++)
        {
            pc.Pass(TimeSpan.FromMinutes(1));
            await service.EvaluateAsync(resume: false);
        }

        Assert.Equal((2, 2), (pc.Restarts.Count, pc.Messages.Count));
    }

    [Fact]
    public async Task Agent_does_not_count_as_silent_while_the_computer_sleeps()
    {
        using var pc = new Computer(uptimeHours: 167.76);
        pc.Policy["IpcMaxRequestsPerMinute"] = 600;
        await using var service = new Running(pc);
        async Task Poll() => Assert.Equal("FinalWarning", (await service.SendAsync(new IpcRequest { Command = IpcCommand.WaitForUpdate, LastSeq = 0 })).Status!.State);
        await Poll();
        pc.Pass(TimeSpan.FromSeconds(50));
        await Poll();

        pc.Pass(TimeSpan.FromMinutes(3), asleep: true);
        await service.EvaluateAsync();

        Assert.Empty(pc.Messages);
        await Poll();
    }

    /// <summary>Somebody signs out and in again: the new session has the same number, and its agent has just begun.</summary>
    [Fact]
    public async Task Silence_of_an_agent_begins_with_the_sign_in()
    {
        using var pc = new Computer(uptimeHours: 167.76);
        await using var service = new Running(pc);
        Assert.True((await service.SendAsync(new IpcRequest { Command = IpcCommand.WaitForUpdate, LastSeq = 0 })).Ok);
        pc.Pass(TimeSpan.FromSeconds(50));
        service.SignOut();
        service.SignIn();
        pc.Pass(TimeSpan.FromSeconds(20));
        await service.SettleAsync();
        Assert.Empty(pc.Messages);

        pc.Pass(TimeSpan.FromSeconds(61));
        await service.SettleAsync();
        Assert.Single(pc.Messages);
    }

    [Fact]
    public async Task Service_that_starts_before_windows_names_the_sessions_restarts_nobody_without_a_countdown()
    {
        using var pc = new Computer(uptimeHours: 160);
        await using (var before = new Running(pc))
        {
            await before.UsePolicyAsync(); // the reminders have begun
        }

        pc.Pass(TimeSpan.FromHours(40));
        pc.SessionList = [];
        pc.SessionsComplete = false;
        await using var service = new Running(pc);
        await service.SettleAsync();
        Assert.Empty(pc.Restarts);

        pc.SessionList = null; // now Windows names the user
        pc.SessionsComplete = true;
        await service.SettleAsync();

        Assert.Empty(pc.Restarts);
        Assert.NotNull((await service.AskAsync(IpcCommand.GetStatus)).Status!.CountdownEndsUtc);
    }

    /// <summary>What the user may do depends on the policy of this moment, not on the one of the last evaluation.</summary>
    [Fact]
    public async Task Click_reads_the_policy_before_it_acts()
    {
        using var pc = new Computer(uptimeHours: 130);
        await using var service = new Running(pc);
        pc.Policy["SnoozeEnabled"] = 0;
        Assert.True((await service.SendAsync(new IpcRequest { Command = IpcCommand.ReportNotification, Report = "Shown", Channel = "dialog" })).Ok); // sees the change
        pc.Pass(TimeSpan.FromSeconds(10));

        Assert.False((await service.AskAsync(IpcCommand.Snooze)).Ok);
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

        await service.EvaluateAsync(); // the pass that asked Windows may still be writing down the answer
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

        // The service goes on in threads of its own while a test changes and reads these.
        public ConcurrentDictionary<string, object?> Policy { get; } = new(Enforce);
        public ConcurrentQueue<(RestartRequest Request, int? Session)> Restarts { get; } = new();
        public ConcurrentQueue<EngineEvent> Events { get; } = new();
        public ConcurrentQueue<string> ToastNames { get; } = new();
        public ConcurrentQueue<(int Session, string Title, string Text, TimeSpan Visible)> Messages { get; } = new();

        public TimeSpan Uptime { get; private set; }
        public BootObservation Boot { get; set; } = new();
        public RestartOutcome Answer { get; set; } = new(true, 0, false, "test");
        public int AgentsStarted { get; private set; }
        public bool AgentRunning { get; set; }
        public Func<Exception>? LaunchFailure { get; set; }
        public bool OthersSignedIn { get; set; }
        public IReadOnlyList<SessionInfo>? SessionList { get; set; }
        public bool SessionsComplete { get; set; } = true;
        public int ConsoleSession { get; set; } = Session;
        public int BootReads { get; private set; }
        public int PendingReads { get; private set; }
        public PendingRestartInfo Pending { get; set; } = PendingRestartInfo.None;
        public Action? WhenPendingIsAsked { get; set; }
        public Action? WhenSessionsAreAsked { get; set; }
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

        public void MoveClock(TimeSpan by) => _now += by;

        public string[] ServiceLog()
        {
            using var file = new FileStream(Path.Combine(ProductPaths.LogsDir, ProductPaths.LogFiles.Service), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return new StreamReader(file).ReadToEnd().Split('\n');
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
            WhenSessionsAreAsked?.Invoke();
            if (FailuresLeft > 0)
            {
                FailuresLeft--;
                throw new InvalidOperationException("unexpected");
            }

            var alice = new SessionInfo(Session, @"CONTOSO\alice", true, false, false, true);
            return new SessionList(SessionList ?? (OthersSignedIn ? [alice, new SessionInfo(Session + 1, @"CONTOSO\bob", false, true, false, true)] : [alice]), SessionsComplete);
        }

        public override int ConsoleSessionId() => ConsoleSession;
        public override (bool OnBattery, int? Percent) Power() => (false, null);

        public override PendingRestartInfo PendingRestart(Action<string> log)
        {
            PendingReads++;
            WhenPendingIsAsked?.Invoke();
            return Pending;
        }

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
            Restarts.Enqueue((request, sessionId));
            return Answer;
        }

        public override bool ShowMessage(int sessionId, string title, string text, TimeSpan visible)
        {
            Messages.Enqueue((sessionId, title, text, visible));
            return true;
        }

        public override void EnsureToastShortcut(string displayName, string agentPath, Action<string> log) => ToastNames.Enqueue(displayName);

        public override void PublishStatus(EngineDecision d, bool policyValid, string policyHash, string version)
        {
        }

        public override void RemoveStatus()
        {
        }

        public override void WriteEvent(EngineEvent e) => Events.Enqueue(e);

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
        /// <summary>How long the tests wait for something that happens at once. Only a very busy computer needs more than a moment.</summary>
        public const int PatienceMs = 30_000;

        private readonly Computer _pc;
        private readonly RebootWorker _worker;
        private readonly CancellationTokenSource _stop = new();

        public Running(Computer pc)
        {
            _pc = pc;
            _worker = new RebootWorker(pc);
            Run = Task.Run(() => _worker.RunAsync(_stop.Token));
            Assert.True(SpinWait.SpinUntil(() => _worker.Evaluations > 0 || Run.IsCompleted, PatienceMs));
        }

        public Task Run { get; }

        public long Evaluations => _worker.Evaluations;

        public void SignOut() => _worker.OnSessionChange(SessionChangeReason.SessionLogoff, Computer.Session);

        public void SignIn() => _worker.OnSessionChange(SessionChangeReason.SessionLogon, Computer.Session);

        /// <summary>Asks for one more pass without waiting for it.</summary>
        public void Wake() => _worker.OnSessionChange(SessionChangeReason.SessionUnlock, Computer.Session);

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

            for (var i = 0; i < PatienceMs / 10 && _worker.Evaluations == before && !Run.IsCompleted; i++)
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

        public Task<IpcResponse> SendAsync(IpcRequest request) => PipeClient.SendAsync(request, TimeSpan.FromMilliseconds(PatienceMs), CancellationToken.None, _pc.PipeName, Computer.Session);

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
