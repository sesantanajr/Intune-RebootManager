using System.Globalization;
using System.Text.RegularExpressions;

namespace RebootManager.Core.Policy;

/// <summary>Derived, parsed views of the raw policy values. Parsing never throws: invalid input yields an empty or default view
/// and PolicyValidator reports the error.</summary>
public sealed partial record PolicySettings
{
    public const long MinuteMs = 60_000L;
    public const long HourMs = 3_600_000L;

    public long MaximumUptimeMs => MaximumUptimeHours * HourMs;
    public long WarningThresholdMs => WarningThresholdHours * HourMs;
    public long FinalCountdownMs => FinalCountdownMinutes * MinuteMs;
    public long MinimumNoticeMs => MinimumNoticeHours * HourMs;
    public long FirstInstallGraceMs => FirstInstallGraceHours * HourMs;
    public long PostResumeGraceMs => PostResumeGraceMinutes * MinuteMs;
    public long PostLogonGraceMs => PostLogonGraceMinutes * MinuteMs;
    public long NotificationRepeatMs => NotificationRepeatMinutes * MinuteMs;
    public long MinimumSnoozeMs => MinimumSnoozeMinutes * MinuteMs;
    public long MaximumExceptionMs => MaximumExceptionMinutes * MinuteMs;
    public long RestartRetryCooldownMs => RestartRetryCooldownMinutes * MinuteMs;
    public long PendingRestartDeadlineMs => PendingRestartDeadlineHours * HourMs;
    public long WarningStageMs => WarningStageHours * HourMs;
    public long CriticalStageMs => CriticalStageHours * HourMs;
    public long IgnoredNotificationTimeoutMs => IgnoredNotificationTimeoutMinutes * MinuteMs;

    /// <summary>Snooze durations in minutes; empty when the text is invalid.</summary>
    public IReadOnlyList<int> SnoozeSequenceMinutes => ParseIntList(SnoozeSequence, 1, 10080) ?? [];

    /// <summary>Days of the maintenance window; empty when invalid.</summary>
    public HashSet<DayOfWeek> AllowedDayOfWeeks => ParseDays(AllowedDays) ?? [];

    public TimeSpan? MaintenanceStart => ParseTime(MaintenanceStartTime);

    public TimeSpan? MaintenanceEnd => ParseTime(MaintenanceEndTime);

    /// <summary>Critical process names, lower case, without .exe.</summary>
    public IReadOnlyList<string> CriticalProcessNames => ParseNames(CriticalProcesses, ProcessNamePattern, stripExe: true) ?? [];

    public IReadOnlyList<string> AllowedBrandingHostNames => ParseNames(AllowedBrandingHosts, HostPattern, stripExe: false) ?? [];

    /// <summary>True when the policy writes ActiveHoursStart/End (element policies have no separate enabled flag).</summary>
    public bool ActiveHoursConfigured { get; init; }

    /// <summary>False when the combination of channels leaves nothing but the icon in the notification area for a reminder.</summary>
    public bool RemindersHaveAChannel => NotificationMode switch
    {
        NotificationMode.DialogOnly => DialogEnabled,
        NotificationMode.ToastAndDialog => ToastEnabled || DialogEnabled,
        _ => ToastEnabled || (DialogEnabled && ToastFallback == ToastFallback.OnFailureOrDisabled),
    };

    /// <summary>Support contacts as they may be shown: empty when the value is not valid.</summary>
    public string ShownSupportUrl => Uri.TryCreate(SupportUrl, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps && u.UserInfo.Length == 0 ? SupportUrl : "";

    public string ShownSupportEmail => EmailPattern.IsMatch(SupportEmail) ? SupportEmail : "";

    public string ShownSupportPhone => PhonePattern.IsMatch(SupportPhone) ? SupportPhone : "";

    public static PolicySettings Default { get; } = new();

    internal static IReadOnlyList<int>? ParseIntList(string text, int min, int max)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var list = new List<int>();
        foreach (var part in text.SplitTrimmed(removeEmpty: false))
        {
            if (!int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out var n) || n < min || n > max)
            {
                return null;
            }

            list.Add(n);
        }

        return list.Count is > 0 and <= 20 ? list : null;
    }

    internal static HashSet<DayOfWeek>? ParseDays(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var set = new HashSet<DayOfWeek>();
        foreach (var part in text.SplitTrimmed(removeEmpty: true))
        {
            DayOfWeek? d = part.ToLowerInvariant() switch
            {
                "mon" => DayOfWeek.Monday,
                "tue" => DayOfWeek.Tuesday,
                "wed" => DayOfWeek.Wednesday,
                "thu" => DayOfWeek.Thursday,
                "fri" => DayOfWeek.Friday,
                "sat" => DayOfWeek.Saturday,
                "sun" => DayOfWeek.Sunday,
                _ => null,
            };
            if (d is null)
            {
                return null;
            }

            set.Add(d.Value);
        }

        return set.Count > 0 ? set : null;
    }

    internal static TimeSpan? ParseTime(string text) =>
        TimeSpan.TryParseExact(text, @"hh\:mm", CultureInfo.InvariantCulture, out var t) && t < TimeSpan.FromDays(1) ? t : null;

    internal static List<string>? ParseNames(string text, Regex rx, bool stripExe)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return [];
        }

        var list = new List<string>();
        foreach (var part in text.SplitTrimmed(removeEmpty: true))
        {
            if (!rx.IsMatch(part))
            {
                return null;
            }

            var name = part.ToLowerInvariant();
            if (stripExe && name.EndsWith(".exe", StringComparison.Ordinal))
            {
                name = name[..^4];
            }

            list.Add(name);
        }

        return list;
    }

    internal static readonly Regex ProcessNamePattern = new(@"^[A-Za-z0-9][A-Za-z0-9._ \-]{0,99}$", RegexOptions.CultureInvariant);

    internal static readonly Regex HostPattern = new(@"^(?=.{1,253}$)[A-Za-z0-9]([A-Za-z0-9\-]{0,62})(\.[A-Za-z0-9]([A-Za-z0-9\-]{0,62}))*$", RegexOptions.CultureInvariant);

    internal static readonly Regex ColorPattern = new(@"^#[0-9A-Fa-f]{6}$", RegexOptions.CultureInvariant);

    internal static readonly Regex EmailPattern = new(@"^[^@\s<>""]{1,64}@[A-Za-z0-9.\-]{1,189}\.[A-Za-z]{2,}$", RegexOptions.CultureInvariant);

    internal static readonly Regex PhonePattern = new(@"^[0-9+()\-. ]{3,40}$", RegexOptions.CultureInvariant);

    internal static readonly Regex Sha256Pattern = new(@"^[0-9A-Fa-f]{64}$", RegexOptions.CultureInvariant);
}
