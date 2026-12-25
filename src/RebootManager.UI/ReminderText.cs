using RebootManager.Core.Engine;
using RebootManager.Core.Localization;
using RebootManager.Core.Templating;
using RebootManager.IPC;

namespace RebootManager.UI;

/// <summary>Everything the reminder shows, computed from the service status. Policy messages override the built-in text; the
/// variables are filled here so countdowns stay current between status updates.</summary>
internal sealed class ReminderText
{
    public required Stage Stage { get; init; }
    public required string Language { get; init; }
    public required string AppName { get; init; }
    public required string Company { get; init; }
    public required string Title { get; init; }
    public required string Message { get; init; }
    public required string Uptime { get; init; }
    public required string Deadline { get; init; }
    public required string Snoozes { get; init; }
    public string? Countdown { get; init; }
    public string? CountdownSpoken { get; init; }
    public required string Note { get; init; }

    /// <summary>Told as long as the last postponement is offered: with the click the restart moves closer.</summary>
    public required string LastSnooze { get; init; }
    public required string Footer { get; init; }
    public required string RestartLabel { get; init; }
    public required string SnoozeLabel { get; init; }
    public required string ScheduleLabel { get; init; }
    public required string SupportLabel { get; init; }
    public required string Contact { get; init; }
    public required string WindowTitle { get; init; }
    public required string ToastTitle { get; init; }
    public double Progress { get; init; }

    public static ReminderText Build(StatusDto s, DateTime nowUtc, string language, TimeZoneInfo zone)
    {
        var ui = s.Ui;
        var stage = Enum.TryParse<Stage>(s.Stage, out var st) ? st : Stage.Normal;
        var automatic = s.Mode is nameof(EffectiveMode.MandatoryRestart) or nameof(EffectiveMode.ForceRestartAfterCountdown) or nameof(EffectiveMode.GracefulRestart);
        var elapsed = TimeSpan.FromMilliseconds(s.UptimeMs) + (nowUtc - s.NowUtc);
        var countdownLeft = s.CountdownEndsUtc is DateTime end ? end - nowUtc : (TimeSpan?)null;
        var overdue = s.DeadlineUtc <= nowUtc; // a restart that is on hold or did not happen has no time that could be promised
        var deadlineText = s.DeadlineUtc is DateTime d ? UiText.DateTimeShort(d, language, zone) : UiText.Get("Label.NoDeadline", language);
        var remaining = s.DeadlineUtc is DateTime d3 ? UiText.Duration(d3 - nowUtc, language) : "";
        var snoozes = s.SnoozesRemaining?.ToString(App.Culture(language)) ?? UiText.Get("Label.Unlimited", language);
        var nextSnooze = s.NextSnoozeMinutes is int m ? UiText.SnoozeOption(m, language) : "";
        var countdown = countdownLeft is TimeSpan left ? UiText.Duration(left, language, countdown: true) : "";

        var vars = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["CompanyName"] = ui.CompanyName,
            ["DepartmentName"] = ui.DepartmentName,
            ["UserName"] = Environment.UserName,
            ["ComputerName"] = Environment.MachineName,
            ["UptimeDays"] = ((int)elapsed.TotalDays).ToString(App.Culture(language)),
            ["UptimeHours"] = ((int)elapsed.TotalHours).ToString(App.Culture(language)),
            ["UptimeMinutes"] = ((int)elapsed.TotalMinutes).ToString(App.Culture(language)),
            ["LastBootDate"] = UiText.DateTimeShort(s.LastBootUtc, language, zone),
            ["Deadline"] = deadlineText,
            ["RemainingTime"] = remaining,
            ["RemainingSnoozes"] = snoozes,
            ["NextSnooze"] = nextSnooze,
            ["Countdown"] = countdown,
            ["SupportEmail"] = ui.SupportEmail,
            ["SupportPhone"] = ui.SupportPhone,
        };

        string Pick(string policy, string builtInKey) =>
            MessageTemplate.Render(string.IsNullOrWhiteSpace(policy) ? UiText.Get(builtInKey, language) : policy, vars);

        var (titleKey, messagePolicy, messageKey) = stage switch
        {
            Stage.FinalCountdown => ("Title.FinalCountdown", ui.FinalCountdownMessage, "Message.FinalCountdown"),
            Stage.Critical => ("Title.Critical", ui.CriticalMessage, automatic && !overdue ? "Message.Critical.Automatic" : "Message.Critical.NotifyOnly"),
            Stage.Warning => ("Title.Warning", ui.WarningMessage, "Message.Warning"),
            _ => ("Title.Normal", ui.InitialMessage, elapsed.TotalDays >= 2 ? "Message.Normal" : "Message.Normal.Hours"),
        };

        var appName = string.IsNullOrWhiteSpace(ui.ApplicationDisplayName) ? UiText.Get("AppName", language) : ui.ApplicationDisplayName;
        var notes = new List<string>();
        if (s.ScheduledRestartUtc is DateTime sched)
        {
            notes.Add(UiText.Format("Label.ScheduledFor", language, UiText.DateTimeShort(sched, language, zone)));
        }
        else if (s.SnoozeUntilUtc is DateTime until && until > nowUtc)
        {
            notes.Add(UiText.Format("Label.SnoozedUntil", language, UiText.DateTimeShort(until, language, zone)));
        }

        var lastSnooze = automatic && s.CanSnooze && s.SnoozesRemaining == 1 ? UiText.Get("Label.LastSnooze", language) : "";
        if (lastSnooze.Length > 0)
        {
            notes.Add(lastSnooze);
        }

        if (s.PendingUpdateRestart)
        {
            notes.Add(UiText.Get("Label.PendingUpdates", language));
        }

        if (s.DeferralReason is { Length: > 0 } reason && automatic)
        {
            notes.Add(UiText.Format("Label.Deferred", language, UiText.DeferralReason(reason, language)));
        }

        return new ReminderText
        {
            Stage = stage,
            Language = language,
            AppName = appName,
            Company = string.Join(" · ", new[] { ui.CompanyName, ui.DepartmentName }.Where(x => !string.IsNullOrWhiteSpace(x))),
            Title = string.IsNullOrWhiteSpace(ui.NotificationTitle) ? UiText.Get(titleKey, language) : MessageTemplate.Render(ui.NotificationTitle, vars),
            Message = Pick(messagePolicy, messageKey),
            Uptime = UiText.Duration(elapsed, language),
            Deadline = deadlineText,
            Snoozes = snoozes,
            Countdown = countdownLeft is not null && stage == Stage.FinalCountdown ? countdown : null,
            CountdownSpoken = countdownLeft is TimeSpan l ? UiText.Duration(TimeSpan.FromMinutes(Math.Ceiling(l.TotalMinutes)), language) : null,
            Note = string.Join(Environment.NewLine, notes),
            LastSnooze = lastSnooze,
            Footer = string.IsNullOrWhiteSpace(ui.FooterMessage) ? "" : MessageTemplate.Render(ui.FooterMessage, vars),
            RestartLabel = Label(ui.RestartNowButtonText, "Button.RestartNow", language, vars),
            SnoozeLabel = Label(ui.SnoozeButtonText, s.NextSnoozeMinutes is null ? "Button.Snooze" : "Button.SnoozeFor", language, vars, nextSnooze),
            ScheduleLabel = Label(ui.ScheduleButtonText, "Button.Schedule", language, vars),
            SupportLabel = Label(ui.SupportButtonText, "Button.Support", language, vars),
            Contact = ui.SupportPhone.Length + ui.SupportEmail.Length == 0 ? ""
                : UiText.Format("Label.Contact", language, string.Join(" · ", new[] { ui.SupportPhone, ui.SupportEmail }.Where(x => x.Length > 0))),
            WindowTitle = string.IsNullOrWhiteSpace(ui.WindowTitle) ? appName : MessageTemplate.Render(ui.WindowTitle, vars),
            ToastTitle = string.IsNullOrWhiteSpace(ui.NotificationTitle) ? UiText.Get(titleKey, language) : MessageTemplate.Render(ui.NotificationTitle, vars),
            Progress = s.ProgressPercent,
        };
    }

    private static string Label(string policy, string key, string language, IReadOnlyDictionary<string, string> vars, string? arg = null)
    {
        if (!string.IsNullOrWhiteSpace(policy))
        {
            return MessageTemplate.Render(policy, vars);
        }

        return arg is null ? UiText.Get(key, language) : UiText.Format(key, language, arg);
    }
}
