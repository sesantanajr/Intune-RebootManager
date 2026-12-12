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
    public IReadOnlySet<DayOfWeek> AllowedDayOfWeeks => ParseDays(AllowedDays) ?? new HashSet<DayOfWeek>();

    public TimeSpan? MaintenanceStart => ParseTime(MaintenanceStartTime);

    public TimeSpan? MaintenanceEnd => ParseTime(MaintenanceEndTime);

    /// <summary>Critical process names, lower case, without .exe.</summary>
    public IReadOnlyList<string> CriticalProcessNames => ParseNames(CriticalProcesses, ProcessNameRegex(), stripExe: true) ?? [];

    public IReadOnlyList<string> AllowedBrandingHostNames => ParseNames(AllowedBrandingHosts, HostRegex(), stripExe: false) ?? [];

    /// <summary>True when the policy writes ActiveHoursStart/End (element policies have no separate enabled flag).</summary>
    public bool ActiveHoursConfigured { get; init; }

    public static PolicySettings Default { get; } = new();

    internal static IReadOnlyList<int>? ParseIntList(string text, int min, int max)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var list = new List<int>();
        foreach (var part in text.Split(',', StringSplitOptions.TrimEntries))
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
        foreach (var part in text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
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
        foreach (var part in text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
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

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9._ \-]{0,99}$")]
    internal static partial Regex ProcessNameRegex();

    [GeneratedRegex(@"^(?=.{1,253}$)[A-Za-z0-9]([A-Za-z0-9\-]{0,62})(\.[A-Za-z0-9]([A-Za-z0-9\-]{0,62}))*$")]
    internal static partial Regex HostRegex();

    [GeneratedRegex(@"^#[0-9A-Fa-f]{6}$")]
    internal static partial Regex ColorRegex();

    [GeneratedRegex(@"^[^@\s<>""]{1,64}@[A-Za-z0-9.\-]{1,189}\.[A-Za-z]{2,}$")]
    internal static partial Regex EmailRegex();

    [GeneratedRegex(@"^[0-9+()\-. ]{3,40}$")]
    internal static partial Regex PhoneRegex();

    [GeneratedRegex(@"^[0-9A-Fa-f]{64}$")]
    internal static partial Regex Sha256Regex();
}
