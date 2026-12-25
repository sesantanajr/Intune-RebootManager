using RebootManager.Core.Engine;
using RebootManager.Core.Policy;
using RebootManager.Core.State;

namespace RebootManager.Core.Tests;

/// <summary>The rules that say whether a moment suits a restart, at their exact limits.</summary>
public class RuleTests
{
    private static readonly DateTime Monday = new(2026, 3, 2);

    [Theory]
    [InlineData(8, 18, "07:59:59", false)]
    [InlineData(8, 18, "08:00:00", true)]
    [InlineData(8, 18, "17:59:59", true)]
    [InlineData(8, 18, "18:00:00", false)]
    [InlineData(22, 6, "21:59:59", false)] // a night shift
    [InlineData(22, 6, "22:00:00", true)]
    [InlineData(22, 6, "05:59:59", true)]
    [InlineData(22, 6, "06:00:00", false)]
    public void Active_hours(int start, int end, string time, bool active)
    {
        var p = PolicySettings.Default with { ActiveHoursConfigured = true, ActiveHoursStart = start, ActiveHoursEnd = end };

        Assert.Equal(active ? "ActiveHours" : null, MaintenanceCalendar.BlockReason(p, Monday + TimeSpan.Parse(time)));
    }

    [Theory]
    [InlineData("Mon,Wed", "08:00", "12:00", DayOfWeek.Monday, "07:59:59", false)]
    [InlineData("Mon,Wed", "08:00", "12:00", DayOfWeek.Monday, "08:00:00", true)]
    [InlineData("Mon,Wed", "08:00", "12:00", DayOfWeek.Monday, "11:59:59", true)]
    [InlineData("Mon,Wed", "08:00", "12:00", DayOfWeek.Monday, "12:00:00", false)]
    [InlineData("Mon,Wed", "08:00", "12:00", DayOfWeek.Tuesday, "09:00:00", false)]
    [InlineData("Mon,Wed", "08:00", "12:00", DayOfWeek.Wednesday, "09:00:00", true)]
    [InlineData("Fri", "22:00", "02:00", DayOfWeek.Friday, "21:59:59", false)]
    [InlineData("Fri", "22:00", "02:00", DayOfWeek.Friday, "22:00:00", true)]
    [InlineData("Fri", "22:00", "02:00", DayOfWeek.Saturday, "01:59:59", true)]
    [InlineData("Fri", "22:00", "02:00", DayOfWeek.Saturday, "02:00:00", false)]
    [InlineData("Fri", "22:00", "02:00", DayOfWeek.Friday, "01:00:00", false)] // this night belongs to Thursday
    [InlineData("Fri", "22", "02:00", DayOfWeek.Monday, "12:00:00", true)] // a window that nobody can read blocks nothing
    [InlineData("", "22:00", "02:00", DayOfWeek.Monday, "12:00:00", true)]
    public void Maintenance_window(string days, string start, string end, DayOfWeek day, string time, bool open)
    {
        var p = PolicySettings.Default with { MaintenanceWindowEnabled = true, AllowedDays = days, MaintenanceStartTime = start, MaintenanceEndTime = end };

        Assert.Equal(open ? null : "MaintenanceWindow", MaintenanceCalendar.BlockReason(p, Monday.AddDays(day - DayOfWeek.Monday) + TimeSpan.Parse(time)));
    }

    [Theory]
    [InlineData(DayOfWeek.Friday, "23:59:00", 0)]
    [InlineData(DayOfWeek.Saturday, "12:00:00", 36)]
    [InlineData(DayOfWeek.Sunday, "12:00:00", 12)]
    public void Weekend_without_reminders_ends_on_monday_at_midnight(DayOfWeek day, string time, int hours)
    {
        var p = PolicySettings.Default with { WeekendBehavior = WeekendBehavior.PauseReminders };
        var now = DateTime.SpecifyKind(Monday.AddDays(((int)day + 6) % 7) + TimeSpan.Parse(time), DateTimeKind.Utc);

        Assert.Equal(hours > 0 ? "Weekend" : null, MaintenanceCalendar.BlockReason(p, now));
        Assert.Equal(now.AddHours(hours), MaintenanceCalendar.NextReminder(p, now, TimeZoneInfo.Utc));
        Assert.Equal(now.AddHours(hours), MaintenanceCalendar.NextAllowed(p, now));
    }

    [Theory]
    [InlineData("480", new[] { 15, 30, 60, 120, 240, 480 })]
    [InlineData("45", new[] { 15, 30, 45 })]
    public void Offered_snoozes_end_with_the_longest_one(string sequence, int[] offered)
    {
        var p = PolicySettings.Default with { AllowUserSelectedSnooze = true, SnoozeSequence = sequence };

        Assert.Equal(offered, SnoozeCalculator.Compute(p, new CycleState(), 0, 48 * 3_600_000L).OptionsMinutes);
    }

    [Fact]
    public void Remote_desktop_counts_while_somebody_works_in_it()
    {
        var p = PolicySettings.Default with { DeferDuringRdp = true };
        var remote = new SessionInfo(2, "bob", IsConsole: false, IsRemote: true, IsLocked: false, IsActive: true);

        Assert.Equal(["RemoteDesktop"], Reasons(p, remote));
        Assert.Empty(Reasons(p, remote with { IsActive = false }));
        Assert.Empty(Reasons(p with { DeferDuringRdp = false }, remote));
    }

    [Fact]
    public void One_person_in_two_sessions_is_one_user()
    {
        var p = PolicySettings.Default with { SharedDeviceBehavior = SharedDeviceBehavior.DeferWhileMultipleUsers };
        var alice = new SessionInfo(1, @"CONTOSO\alice", IsConsole: true, IsRemote: false, IsLocked: false, IsActive: true);

        Assert.Equal(["MultipleUsers"], Reasons(p, alice, alice with { SessionId = 2, UserName = @"CONTOSO\bob" }));
        Assert.Empty(Reasons(p, alice, alice with { SessionId = 2, UserName = @"contoso\Alice" }));
        Assert.Empty(Reasons(PolicySettings.Default, alice, alice with { SessionId = 2, UserName = @"CONTOSO\bob" }));
    }

    [Fact]
    public void Critical_application_counts_when_the_policy_says_so()
    {
        var p = PolicySettings.Default with { DeferDuringCriticalApps = true, CriticalProcesses = "sapgui.exe" };
        var running = new ExceptionSignals { RunningProcessNames = ["SAPgui"] };

        Assert.Equal(["CriticalApplication:sapgui"], Reasons(p, running));
        Assert.Empty(Reasons(p with { DeferDuringCriticalApps = false }, running));
    }

    [Theory]
    [InlineData(29, "LowBattery")]
    [InlineData(30, null)]
    [InlineData(null, null)]
    public void Low_battery(int? percent, string? reason)
    {
        var p = PolicySettings.Default with { MinimumBatteryPercent = 30 };

        Assert.Equal(reason, Reasons(p, new ExceptionSignals { OnBattery = true, BatteryPercent = percent }).SingleOrDefault());
        Assert.Empty(Reasons(p, new ExceptionSignals { OnBattery = false, BatteryPercent = percent }));
    }

    [Theory]
    [InlineData(24.1, 0, Stage.Normal)]
    [InlineData(24.0, 0, Stage.Warning)]
    [InlineData(24.1, 1, Stage.Warning)]
    [InlineData(4.1, 0, Stage.Warning)]
    [InlineData(4.0, 0, Stage.Critical)]
    [InlineData(24.1, 5, Stage.Critical)]
    public void Stage_of_a_reminder(double hoursLeft, int snoozesUsed, Stage expected)
    {
        var p = PolicySettings.Default; // warning 24 h and critical 4 h before the deadline, five snoozes
        var left = (long)(hoursLeft * 3_600_000);

        Assert.Equal(expected, StageResolver.Resolve(p, new CycleState { SnoozesUsed = snoozesUsed }, 0, left, snoozesUsed == p.MaximumSnoozes, finalDue: false));
        Assert.Equal(Stage.Critical, StageResolver.Resolve(p, new CycleState { SnoozesUsed = snoozesUsed }, 0, left, false, finalDue: true));
    }

    private static IReadOnlyList<string> Reasons(PolicySettings p, params SessionInfo[] sessions) => Reasons(p, ExceptionSignals.None, sessions);

    private static IReadOnlyList<string> Reasons(PolicySettings p, ExceptionSignals signals, params SessionInfo[] sessions) =>
        ExceptionEvaluator.Active(p, new EvaluationContext { UtcNow = Monday, BiasedMs = 1, UnbiasedMs = 1, Signals = signals, Sessions = sessions });
}
