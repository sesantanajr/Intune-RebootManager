using System.IO;
using System.Text.Json;
using RebootManager.Core.Engine;
using RebootManager.Core.Localization;
using RebootManager.IPC;
using RebootManager.UI;

namespace RebootManager.Core.Tests;

public sealed class AgentTests
{
    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(100);

    [Fact]
    public async Task Refused_request_is_not_repeated_without_a_pause()
    {
        var requests = 0;
        var poller = new StatusPoller((r, _, _) => Answer(ref requests, IpcResponse.Fail(r.RequestId, "RateLimited", "Too many requests.")), _ => Task.FromResult(true)) { RetryDelay = Pause };

        await RunForAsync(poller, 5 * Pause.TotalMilliseconds);

        Assert.InRange(requests, 1, 8);
    }

    [Fact]
    public void Only_the_signals_that_the_policy_uses_are_read()
    {
        var reads = new List<string>();
        int Screen()
        {
            reads.Add("screen");
            return 4; // presentation mode
        }

        bool Microphone()
        {
            reads.Add("microphone");
            return true;
        }

        var off = new UiPolicyDto { DeferDuringPresentation = false, DeferDuringFullScreen = false, DeferDuringMeetings = false };

        Assert.Equal(new ClientSignals(), SessionSignals.Read(off, Screen, Microphone));
        Assert.Empty(reads);

        Assert.Equal(new ClientSignals { MeetingLikely = true }, SessionSignals.Read(off with { DeferDuringMeetings = true }, Screen, Microphone));
        Assert.Equal(["microphone"], reads);

        Assert.Equal(new ClientSignals { PresentationMode = true }, SessionSignals.Read(off with { DeferDuringPresentation = true }, Screen, Microphone));
        Assert.Equal(new ClientSignals(), SessionSignals.Read(off with { DeferDuringFullScreen = true }, Screen, Microphone)); // a presentation is not a game
        Assert.Equal(["microphone", "screen", "screen"], reads);
    }

    [Fact]
    public async Task Any_error_only_delays_the_next_request()
    {
        var requests = 0;
        var received = 0;
        var poller = new StatusPoller(
            (r, _, _) => ++requests switch
            {
                1 => throw new JsonException("not JSON"),
                2 => throw new InvalidOperationException("unexpected"),
                3 => throw new IOException("no pipe"),
                _ => Task.FromResult(new IpcResponse { Ok = true, Status = new StatusDto { StatusVersion = requests } }),
            },
            _ => Task.FromResult(++received < 3))
        { RetryDelay = TimeSpan.FromMilliseconds(10) };

        await poller.RunAsync(CancellationToken.None).WaitOrThrow(30_000); // ends because the third status says so

        Assert.Equal(3, received);
    }

    [Fact]
    public async Task First_request_asks_for_the_status_and_the_next_ones_wait_for_changes()
    {
        var seen = new List<(IpcCommand, long?)>();
        var poller = new StatusPoller(
            (r, _, _) =>
            {
                seen.Add((r.Command, r.LastSeq));
                return Task.FromResult(new IpcResponse { Ok = true, Status = new StatusDto { StatusVersion = 40 + seen.Count } });
            },
            _ => Task.FromResult(seen.Count < 3));

        await poller.RunAsync(CancellationToken.None).WaitOrThrow(30_000);

        Assert.Equal([(IpcCommand.GetStatus, null), (IpcCommand.WaitForUpdate, 41), (IpcCommand.WaitForUpdate, 42)], seen);
    }

    [Fact]
    public async Task Agent_ends_when_the_service_does_not_come_back()
    {
        var poller = new StatusPoller((_, _, _) => throw new IOException("no pipe"), _ => Task.FromResult(true)) { RetryDelay = TimeSpan.FromMilliseconds(10), MaxOutage = Pause };

        await poller.RunAsync(CancellationToken.None).WaitOrThrow(30_000);
    }

    [Theory]
    [InlineData("en-US")]
    [InlineData("pt-BR")]
    public void Every_answer_of_the_service_is_explained_in_the_language_of_the_user(string language)
    {
        foreach (var code in Enum.GetNames(typeof(ActionCode)).Where(c => c != nameof(ActionCode.Accepted)).Concat(["RateLimited", "Busy", "Denied"]))
        {
            var text = AgentController.Describe(new IpcResponse { Ok = false, Code = code, Message = "internal English text" }, "Result.Snoozed", language);

            Assert.DoesNotContain("internal English text", text);
            Assert.Equal(UiText.Get("Rejected." + code, language), text);
        }

        Assert.Equal(UiText.Get("Result.Snoozed", language), AgentController.Describe(new IpcResponse { Ok = true }, "Result.Snoozed", language));
        Assert.Contains("Acesso negado (5)", AgentController.Describe(new IpcResponse { Ok = false, Code = IpcResponse.RestartRefused, Message = "Acesso negado (5)" }, "Result.Restarting", language));
    }

    [Theory]
    [InlineData("RebootLoopProtection")]
    [InlineData("SystemShuttingDown")]
    [InlineData("WaitingForUserSession")]
    [InlineData("MaintenanceWindow")]
    [InlineData("ActiveHours")]
    [InlineData("Weekend")]
    [InlineData("BootInformationUnavailable")]
    public void Every_reason_for_a_restart_on_hold_has_a_text(string code)
    {
        Assert.NotEqual(code, UiText.DeferralReason(code, UiText.English));
        Assert.NotEqual(code, UiText.DeferralReason(code, UiText.Portuguese));
    }

    [Theory]
    [InlineData(1, "will restart automatically at")]
    [InlineData(-1, "is overdue for a restart")] // on hold, or waiting for the next attempt
    public void Reminder_does_not_promise_a_restart_in_the_past(int hoursToDeadline, string expected)
    {
        var now = new DateTime(2026, 5, 4, 12, 0, 0, DateTimeKind.Utc);
        var status = new StatusDto { Stage = "Critical", Mode = nameof(EffectiveMode.MandatoryRestart), NowUtc = now, UptimeMs = 170 * 3600_000L, LastBootUtc = now.AddHours(-170), DeadlineUtc = now.AddHours(hoursToDeadline) };

        Assert.Contains(expected, ReminderText.Build(status, now, UiText.English, TimeZoneInfo.Utc).Message);
    }

    [Theory]
    [InlineData(nameof(EffectiveMode.MandatoryRestart), 1, true, true)]
    [InlineData(nameof(EffectiveMode.GracefulRestart), 1, true, true)]
    [InlineData(nameof(EffectiveMode.MandatoryRestart), 2, true, false)]
    [InlineData(nameof(EffectiveMode.MandatoryRestart), 1, false, false)] // it is not offered now
    [InlineData(nameof(EffectiveMode.NotifyOnly), 1, true, false)] // nothing follows it
    public void Reminder_says_before_the_click_that_the_restart_follows_the_last_postponement(string mode, int left, bool offered, bool expected)
    {
        var now = DateTime.UtcNow;
        var status = PreviewMode.SampleStatus(Stage.Warning, now) with { Mode = mode, SnoozesRemaining = left, CanSnooze = offered };
        foreach (var language in new[] { UiText.English, UiText.Portuguese })
        {
            var text = ReminderText.Build(status, now, language, TimeZoneInfo.Utc);
            var toast = ToastService.BuildXml(text, Stage.Warning, null, "Default", "Normal", offered, language, urgentSupported: true);

            Assert.Equal(expected, text.Note.Contains(UiText.Get("Label.LastSnooze", language)));
            Assert.Equal(expected, toast.Contains($"<text>{UiText.Get("Label.LastSnooze", language)}</text>"));
        }
    }

    [Theory]
    [InlineData(30, "30 hours")]
    [InlineData(47, "47 hours")]
    [InlineData(48, "2 days")]
    [InlineData(130, "5 days")]
    public void Uptime_below_two_days_is_told_in_hours(int hours, string expected)
    {
        var now = new DateTime(2026, 5, 4, 12, 0, 0, DateTimeKind.Utc);
        var text = ReminderText.Build(new StatusDto { Stage = "Normal", NowUtc = now, UptimeMs = hours * 3600_000L, LastBootUtc = now.AddHours(-hours) }, now, UiText.English, TimeZoneInfo.Utc);

        Assert.Contains($"running for {expected} without", text.Message);
    }

    [Theory]
    [InlineData(Stage.Normal, "Normal", true, "")]
    [InlineData(Stage.Warning, "High", true, "reminder")]
    [InlineData(Stage.Warning, "Urgent", true, "urgent")]
    [InlineData(Stage.Warning, "Urgent", false, "reminder")]
    [InlineData(Stage.FinalCountdown, "Normal", true, "reminder")]
    public void Toast_priority_decides_the_scenario(Stage stage, string priority, bool urgentSupported, string expected)
    {
        var xml = System.Xml.Linq.XDocument.Parse(ToastXml(stage, priority, urgentSupported));

        Assert.Equal(expected, xml.Root!.Attribute("scenario")?.Value ?? "");
        Assert.Contains("A & B <1>", xml.Root.Value);
    }

    [Theory]
    [InlineData(Stage.Warning, "Default", "ms-winsoundevent:Notification.Default", false)]
    [InlineData(Stage.Warning, "Alarm", "ms-winsoundevent:Notification.Reminder", false)]
    [InlineData(Stage.FinalCountdown, "Alarm", "ms-winsoundevent:Notification.Looping.Alarm", true)]
    [InlineData(Stage.FinalCountdown, "Silent", null, false)]
    public void Toast_sound_is_the_one_the_policy_describes(Stage stage, string sound, string? source, bool loop)
    {
        var audio = System.Xml.Linq.XDocument.Parse(ToastXml(stage, "Normal", true, sound)).Root!.Element("audio")!;

        Assert.Equal(source, audio.Attribute("src")?.Value);
        Assert.Equal(source is null, audio.Attribute("silent")?.Value == "true");
        Assert.Equal(loop, audio.Attribute("loop")?.Value == "true");
    }

    [Theory]
    [InlineData("OnFailureOrDisabled", "ToastWithDialogFallback", true, true, true)]
    [InlineData("OnFailure", "ToastWithDialogFallback", true, true, false)]
    [InlineData("OnFailure", "ToastOnly", true, true, false)]
    [InlineData("None", "ToastWithDialogFallback", true, false, false)]
    [InlineData("OnFailureOrDisabled", "ToastWithDialogFallback", false, false, false)]
    [InlineData("OnFailureOrDisabled", "DialogOnly", true, false, false)]
    public void Window_replaces_a_missing_toast_only_as_the_policy_says(string fallback, string mode, bool dialogEnabled, bool onFailure, bool onDisabled)
    {
        var ui = new UiPolicyDto { ToastFallback = fallback, NotificationMode = mode, DialogEnabled = dialogEnabled };
        Assert.Equal(onFailure, AgentController.WindowReplacesToast(ui, ToastOutcome.Failed));
        Assert.Equal(onDisabled, AgentController.WindowReplacesToast(ui, ToastOutcome.Disabled));
        Assert.False(AgentController.WindowReplacesToast(ui, ToastOutcome.Shown));
    }

    [Theory]
    [InlineData("nothing happened", false)]
    [InlineData("time went by", false)]
    [InlineData("the reminder is repeated", false)]
    [InlineData("postponed", true)]
    [InlineData("scheduled", true)]
    [InlineData("the final countdown started", true)]
    [InlineData("restarted", true)]
    [InlineData("reminders were turned off", true)]
    public void Toast_does_not_stay_on_the_screen_when_it_is_no_longer_true(string change, bool outdated)
    {
        // Seen on a real desktop: "Postpone 8 hours" next to a window that counted the last four minutes.
        var shown = PreviewMode.SampleStatus(Stage.Warning, DateTime.UtcNow) with { NotifyThisSession = true, SnoozeUntilUtc = null, ScheduledRestartUtc = null };
        var now = change switch
        {
            "time went by" => shown with { UptimeMs = shown.UptimeMs + 3_600_000, StatusVersion = shown.StatusVersion + 60, NowUtc = shown.NowUtc.AddHours(1), Stage = "Critical" },
            "the reminder is repeated" => shown with { NotificationSeq = shown.NotificationSeq + 1 },
            "postponed" => shown with { SnoozesUsed = shown.SnoozesUsed + 1, SnoozeUntilUtc = shown.NowUtc.AddHours(8) },
            "scheduled" => shown with { ScheduledRestartUtc = shown.NowUtc.AddHours(1) },
            "the final countdown started" => shown with { Stage = "FinalCountdown", CountdownEndsUtc = shown.NowUtc.AddMinutes(5) },
            "restarted" => shown with { CycleId = Guid.NewGuid(), Stage = "None" },
            "reminders were turned off" => shown with { NotifyThisSession = false },
            _ => shown with { },
        };
        Assert.Equal(outdated, AgentController.ToastIsOutdated(shown, now));
    }

    [Fact]
    public void Windows_accepts_the_toast()
    {
        // Shown without a popup under an identity of its own, then removed. "Disabled" is a valid answer: the user may have turned toasts off.
        const string app = "Jornada365.RebootManager.Tests";
        var problems = new System.Collections.Concurrent.ConcurrentQueue<string>(); // Windows may report from a thread of its own
        var toasts = new ToastService((_, message) => problems.Enqueue(message), app) { Quiet = true };
        try
        {
            toasts.Register("Reboot Manager tests", null);
            var status = PreviewMode.SampleStatus(Stage.Warning, DateTime.UtcNow);
            var outcome = toasts.Show(ReminderText.Build(status, DateTime.UtcNow, UiText.English, TimeZoneInfo.Local), Stage.Warning, null, "Silent", "Urgent", true, true, UiText.English);
            Assert.True(outcome != ToastOutcome.Failed, string.Join("; ", problems));
        }
        finally
        {
            toasts.ClearAll();
            Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree($@"Software\Classes\AppUserModelId\{app}", throwOnMissingSubKey: false);
        }
    }

    private static string ToastXml(Stage stage, string priority, bool urgentSupported, string sound = "Default")
    {
        var status = PreviewMode.SampleStatus(stage, DateTime.UtcNow);
        status = status with { Ui = status.Ui with { CompanyName = "A & B <1>", DepartmentName = "" } };
        return ToastService.BuildXml(ReminderText.Build(status, DateTime.UtcNow, UiText.English, TimeZoneInfo.Utc), stage, null, sound, priority, true, UiText.English, urgentSupported);
    }

    private static Task<IpcResponse> Answer(ref int count, IpcResponse response)
    {
        count++;
        return Task.FromResult(response);
    }

    private static async Task RunForAsync(StatusPoller poller, double ms)
    {
        using var stop = new CancellationTokenSource(TimeSpan.FromMilliseconds(ms));
        await poller.RunAsync(stop.Token).WaitOrThrow(30_000);
    }
}
