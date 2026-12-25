using RebootManager.Core.Policy;
using RebootManager.Core.State;

namespace RebootManager.Core.Engine;

public sealed record SnoozeInfo(bool Available, long DurationMs, int? Remaining, IReadOnlyList<int> OptionsMinutes)
{
    public static SnoozeInfo None(int? remaining) => new(false, 0, remaining, []);
}

/// <summary>Snooze availability and duration. Snoozes are never infinite: the count is limited (Progressive, Fixed) or
/// every snooze must end before the final countdown of the absolute deadline (all strategies).</summary>
public static class SnoozeCalculator
{
    public static readonly int[] StandardOptions = [15, 30, 60, 120, 240, 480, 1440];

    public static int? Limit(PolicySettings p) => p.SnoozeStrategy == SnoozeStrategy.DeadlineOnly ? null : p.MaximumSnoozes;

    public static SnoozeInfo Compute(PolicySettings p, CycleState c, long elapsed, long deadline)
    {
        var limit = Limit(p);
        int? remaining = limit is null ? null : Math.Max(0, limit.Value - c.SnoozesUsed);
        if (!p.SnoozeEnabled || p.SnoozeStrategy is SnoozeStrategy.NoSnooze or SnoozeStrategy.AuditOnly)
        {
            return SnoozeInfo.None(0);
        }

        if (c.Overdue && p.OverdueBehavior == OverdueBehavior.FinalCountdownAfterGrace)
        {
            return SnoozeInfo.None(0);
        }

        if (remaining == 0)
        {
            return SnoozeInfo.None(0);
        }

        var seq = p.SnoozeSequenceMinutes;
        if (seq.Count == 0)
        {
            return SnoozeInfo.None(0);
        }

        var nominalMin = p.SnoozeStrategy == SnoozeStrategy.Progressive ? seq[Math.Min(c.SnoozesUsed, seq.Count - 1)] : seq[0];
        var latestEnd = deadline - p.FinalCountdownMs;
        var duration = Math.Min(nominalMin * PolicySettings.MinuteMs, latestEnd - elapsed);
        if (duration < p.MinimumSnoozeMs)
        {
            return SnoozeInfo.None(remaining);
        }

        IReadOnlyList<int> options = [];
        if (p.AllowUserSelectedSnooze)
        {
            var maxMin = (int)(duration / PolicySettings.MinuteMs);
            var list = StandardOptions.Where(o => o <= maxMin && o >= p.MinimumSnoozeMinutes).ToList();
            if (!list.Contains(maxMin))
            {
                list.Add(maxMin);
            }

            options = list;
        }

        return new SnoozeInfo(true, duration, remaining, options);
    }
}

/// <summary>Deadline in cycle milliseconds: the moment at which the automatic restart is due (end of the final countdown).</summary>
public static class DeadlineCalculator
{
    public static (long WarnAt, long BaseDeadline) Thresholds(PolicySettings p, CycleState c, bool pendingAdvance)
    {
        var warn = p.WarningThresholdMs;
        var deadline = p.MaximumUptimeMs;
        if (pendingAdvance && c.PendingDetectedElapsedMs is long pd)
        {
            warn = Math.Min(warn, pd);
            deadline = Math.Min(deadline, pd + p.PendingRestartDeadlineMs);
        }

        return (warn, deadline);
    }

    /// <summary>The first reminder comes when the final countdown should already run.</summary>
    public static bool Overdue(PolicySettings p, long baseDeadline, long firstReminder) => firstReminder >= baseDeadline - p.FinalCountdownMs;

    /// <param name="p">Policy in use.</param>
    /// <param name="c">State of the cycle.</param>
    /// <param name="baseDeadline">Deadline of the policy alone.</param>
    /// <param name="firstReminder">When the first reminder is expected, as long as it has not come.</param>
    /// <param name="withGrace">Include what was added after a logon or a resume.</param>
    public static long Compute(PolicySettings p, CycleState c, long baseDeadline, long firstReminder, bool withGrace = true)
    {
        var overdue = c.FirstNotificationElapsedMs is null ? Overdue(p, baseDeadline, firstReminder) : c.Overdue;
        var notice = overdue && p.OverdueBehavior == OverdueBehavior.FinalCountdownAfterGrace ? p.PostLogonGraceMs : p.MinimumNoticeMs;
        var deadline = Math.Max(baseDeadline, (c.FirstNotificationElapsedMs ?? firstReminder) + Math.Max(notice, p.FinalCountdownMs));
        if (c.FirstRunElapsedMs is long fr)
        {
            deadline = Math.Max(deadline, fr + p.FirstInstallGraceMs);
        }

        if (withGrace && c.GraceFloorElapsedMs is long gf)
        {
            deadline = Math.Max(deadline, gf);
        }

        return deadline;
    }
}

/// <summary>Maintenance windows, active hours and weekend pause, evaluated in local time.</summary>
public static class MaintenanceCalendar
{
    public static string? BlockReason(PolicySettings p, DateTime local)
    {
        if (p.WeekendBehavior == WeekendBehavior.PauseReminders && IsWeekend(local))
        {
            return "Weekend";
        }

        if (p.ActiveHoursConfigured && InActiveHours(p, local))
        {
            return "ActiveHours";
        }

        if (p.MaintenanceWindowEnabled && !InMaintenanceWindow(p, local))
        {
            return "MaintenanceWindow";
        }

        return null;
    }

    public static bool IsWeekend(DateTime local) => local.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;

    /// <summary>First moment from this one on at which reminders are shown.</summary>
    public static DateTime NextReminder(PolicySettings p, DateTime utc, TimeZoneInfo zone)
    {
        var local = TimeZoneInfo.ConvertTimeFromUtc(utc, zone);
        if (p.WeekendBehavior != WeekendBehavior.PauseReminders || !IsWeekend(local))
        {
            return utc;
        }

        var monday = DateTime.SpecifyKind(local.Date.AddDays(local.DayOfWeek == DayOfWeek.Saturday ? 2 : 1), DateTimeKind.Unspecified);
        return TimeZoneInfo.ConvertTimeToUtc(zone.IsInvalidTime(monday) ? monday.AddHours(1) : monday, zone);
    }

    public static bool InActiveHours(PolicySettings p, DateTime local)
    {
        int s = p.ActiveHoursStart, e = p.ActiveHoursEnd, h = local.Hour;
        return s < e ? h >= s && h < e : h >= s || h < e;
    }

    public static bool InMaintenanceWindow(PolicySettings p, DateTime local)
    {
        if (p.MaintenanceStart is not TimeSpan start || p.MaintenanceEnd is not TimeSpan end)
        {
            return true; // invalid window is reported by the validator; never block forever
        }

        var days = p.AllowedDayOfWeeks;
        if (days.Count == 0)
        {
            return true;
        }

        var t = local.TimeOfDay;
        if (start < end)
        {
            return days.Contains(local.DayOfWeek) && t >= start && t < end;
        }

        // Window crosses midnight: it belongs to the day on which it starts.
        return (t >= start && days.Contains(local.DayOfWeek)) || (t < end && days.Contains(local.AddDays(-1).DayOfWeek));
    }

    /// <summary>Next local time (5-minute resolution, up to 8 days ahead) at which no calendar rule blocks; null if none.</summary>
    public static DateTime? NextAllowed(PolicySettings p, DateTime local)
    {
        var t = local;
        for (var i = 0; i < 8 * 24 * 12; i++)
        {
            if (BlockReason(p, t) is null)
            {
                return t;
            }

            t = t.AddMinutes(5);
        }

        return null;
    }
}

/// <summary>Exception conditions that defer the final countdown (limited by the exception budget).</summary>
public static class ExceptionEvaluator
{
    public static IReadOnlyList<string> Active(PolicySettings p, EvaluationContext ctx)
    {
        var list = new List<string>();
        var s = ctx.Signals;
        var users = ctx.Sessions.Where(x => !string.IsNullOrEmpty(x.UserName)).ToList();
        if (p.DeferDuringPresentation && s.PresentationMode)
        {
            list.Add("Presentation");
        }

        if (p.DeferDuringFullScreen && s.FullScreen)
        {
            list.Add("FullScreen");
        }

        if (p.DeferDuringMeetings && s.MeetingLikely)
        {
            list.Add("Meeting");
        }

        if (p.DeferDuringRdp && users.Any(u => u.IsRemote && u.IsActive))
        {
            list.Add("RemoteDesktop");
        }

        if (s.OnBattery)
        {
            if (p.DeferOnBattery)
            {
                list.Add("OnBattery");
            }
            else if (p.MinimumBatteryPercent > 0 && s.BatteryPercent is int pct && pct < p.MinimumBatteryPercent)
            {
                list.Add("LowBattery");
            }
        }

        if (p.DeferDuringCriticalApps && p.CriticalProcessNames.Count > 0)
        {
            var running = new HashSet<string>(s.RunningProcessNames.Select(n => n.ToLowerInvariant()));
            var hit = p.CriticalProcessNames.FirstOrDefault(running.Contains);
            if (hit is not null)
            {
                list.Add("CriticalApplication:" + hit);
            }
        }

        if (p.LockedSessionBehavior == LockedSessionBehavior.DeferWhileLocked && users.Count > 0 && users.All(u => u.IsLocked))
        {
            list.Add("SessionLocked");
        }

        if (p.SharedDeviceBehavior == SharedDeviceBehavior.DeferWhileMultipleUsers && users.Select(u => u.UserName).Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1)
        {
            list.Add("MultipleUsers");
        }

        if (s.WindowsInstallerBusy)
        {
            list.Add("WindowsInstaller");
        }

        return list;
    }
}

public static class StageResolver
{
    public static Stage Resolve(PolicySettings p, CycleState c, long elapsed, long deadline, bool snoozesExhausted, bool finalDue)
    {
        var toDeadline = deadline - elapsed;
        if (finalDue || snoozesExhausted || toDeadline <= p.CriticalStageMs)
        {
            return Stage.Critical;
        }

        if (c.SnoozesUsed > 0 || toDeadline <= p.WarningStageMs)
        {
            return Stage.Warning;
        }

        return Stage.Normal;
    }
}
