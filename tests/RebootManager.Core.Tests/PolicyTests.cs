using RebootManager.Core.Engine;
using RebootManager.Core.Policy;

namespace RebootManager.Core.Tests;

public class PolicyTests
{
    [Fact]
    public void Missing_registry_key_gives_safe_defaults_in_audit_mode()
    {
        var r = PolicyLoader.Load(new DictionaryPolicySource(new Dictionary<string, object?>()));
        Assert.True(r.IsValid);
        Assert.Empty(r.Configured);
        Assert.Equal(EffectiveMode.AuditOnly, RebootEngine.ResolveMode(r.Settings));
        Assert.Equal(168, r.Settings.MaximumUptimeHours);
        Assert.Equal(120, r.Settings.WarningThresholdHours);
        Assert.Equal([480, 240, 120, 60, 30], r.Settings.SnoozeSequenceMinutes);
        Assert.Equal(5, r.Settings.MaximumSnoozes);
        Assert.Equal(15, r.Settings.FinalCountdownMinutes);
        Assert.Equal(15, r.Settings.EvaluationIntervalMinutes);
        Assert.Equal(30, r.Settings.NotificationRepeatMinutes);
        Assert.Equal(120, r.Settings.MaximumExceptionMinutes);
    }

    [Fact]
    public void Catalog_defaults_match_generated_settings_and_round_trip()
    {
        var values = PolicySettings.Default.ToValues();
        foreach (var def in PolicyCatalog.Values)
        {
            Assert.True(values.ContainsKey(def.ValueName), def.ValueName);
            if (def.Kind == PolicyValueKind.Text)
            {
                Assert.Equal(def.TextDefault, values[def.ValueName]);
            }
            else
            {
                Assert.Equal(def.Default, Convert.ToInt32(values[def.ValueName]));
                Assert.InRange(def.Default, def.Min, def.Max);
            }
        }

        Assert.Equal(PolicyCatalog.Values.Count, values.Count);
        var round = PolicyLoader.Load(TestMachine.Raw(PolicySettings.Default));
        Assert.True(round.IsValid, string.Join("; ", round.Issues));
        Assert.Equal(PolicyLoader.ComputeHash(PolicySettings.Default), round.Hash);
        Assert.Equal(102, PolicyCatalog.PolicyCount);
    }

    [Fact]
    public void Every_value_changes_the_settings_when_configured()
    {
        // Proves that every registry value is mapped to a setting (no decorative policy).
        foreach (var def in PolicyCatalog.Values)
        {
            object value = def.Kind switch
            {
                PolicyValueKind.Text => def.TextDefault == "x" ? "y" : "x",
                _ => def.Default == def.Max ? def.Min : def.Max,
            };
            var r = PolicyLoader.Load(new DictionaryPolicySource(new Dictionary<string, object?> { [def.ValueName] = value }));
            Assert.True(r.IsConfigured(def.ValueName), def.ValueName);
            Assert.NotEqual(PolicyLoader.ComputeHash(PolicySettings.Default), r.Hash);
        }
    }

    [Theory]
    [MemberData(nameof(Profiles))]
    public void Reference_profiles_are_valid(string name)
    {
        var r = PolicyLoader.Load(ReferenceProfiles.All[name]);
        Assert.True(r.IsValid, string.Join("; ", r.Issues));
        Assert.DoesNotContain(r.Issues, i => i.Severity == PolicyIssueSeverity.Error);
    }

    public static IEnumerable<object[]> Profiles() => ReferenceProfiles.All.Keys.Select(k => new object[] { k });

    [Fact]
    public void Type_and_range_errors_are_reported_and_value_ignored()
    {
        var r = PolicyLoader.Load(new DictionaryPolicySource(new Dictionary<string, object?>
        {
            ["MaximumUptimeHours"] = -5,
            ["FinalCountdownMinutes"] = "abc",
            ["SnoozeSequence"] = 42,
            ["CompanyName"] = new string('x', 500),
            ["UnknownValue"] = 1,
            ["MaximumSnoozes"] = "3", // number written as REG_SZ is accepted
            ["EvaluationIntervalMinutes"] = (long)uint.MaxValue + 10, // overflow
        }));
        Assert.False(r.IsValid);
        Assert.Contains(r.Issues, i => i.ValueName == "MaximumUptimeHours" && i.Severity == PolicyIssueSeverity.Error);
        Assert.Contains(r.Issues, i => i.ValueName == "FinalCountdownMinutes");
        Assert.Contains(r.Issues, i => i.ValueName == "SnoozeSequence");
        Assert.Contains(r.Issues, i => i.ValueName == "CompanyName");
        Assert.Contains(r.Issues, i => i.ValueName == "EvaluationIntervalMinutes");
        Assert.Contains(r.Issues, i => i.ValueName == "UnknownValue" && i.Severity == PolicyIssueSeverity.Warning);
        Assert.Equal(168, r.Settings.MaximumUptimeHours);
        Assert.Equal(3, r.Settings.MaximumSnoozes);
    }

    [Theory]
    [InlineData("480,240,240,60", true)]
    [InlineData("30,60,120", true)]
    [InlineData("", true)]
    [InlineData("10,abc", true)]
    [InlineData("0,10", true)]
    [InlineData("99999", true)]
    [InlineData("480,240,120,60,30", false)]
    public void Snooze_sequence_validation(string seq, bool error)
    {
        var p = PolicySettings.Default with { SnoozeSequence = seq };
        Assert.Equal(error, PolicyValidator.Validate(p).Any(i => i.Severity == PolicyIssueSeverity.Error && i.ValueName == "SnoozeSequence"));
    }

    [Fact]
    public void Semantic_errors_and_warnings()
    {
        var bad = PolicySettings.Default with
        {
            WarningThresholdHours = 200,
            MaintenanceWindowEnabled = true,
            AllowedDays = "Mon,Funday",
            MaintenanceStartTime = "25:00",
            CriticalProcesses = @"C:\evil\x.exe",
            AllowedBrandingHosts = "https://x",
            ActiveHoursConfigured = true,
            ActiveHoursStart = 9,
            ActiveHoursEnd = 9,
        };
        var issues = PolicyValidator.Validate(bad);
        foreach (var v in new[] { "WarningThresholdHours", "AllowedDays", "MaintenanceStartTime", "CriticalProcesses", "AllowedBrandingHosts", "ActiveHoursEnd" })
        {
            Assert.Contains(issues, i => i.ValueName == v && i.Severity == PolicyIssueSeverity.Error);
        }

        var warn = PolicySettings.Default with
        {
            PrimaryColor = "blue",
            SupportUrl = "http://intranet",
            SupportEmail = "not-an-email",
            SupportPhone = "call me",
            LogoSha256 = "abc",
            LogoPath = @"..\logo.png",
            MaximumSnoozes = 7,
            InitialMessage = "Hi {Nope}",
        };
        var w = PolicyValidator.Validate(warn);
        Assert.All(w, i => Assert.Equal(PolicyIssueSeverity.Warning, i.Severity));
        foreach (var v in new[] { "PrimaryColor", "SupportUrl", "SupportEmail", "SupportPhone", "LogoSha256", "LogoPath", "MaximumSnoozes", "InitialMessage" })
        {
            Assert.Contains(w, i => i.ValueName == v);
        }
    }

    [Theory]
    [InlineData("ToastWithDialogFallback", true, true, "OnFailureOrDisabled", false)]
    [InlineData("ToastWithDialogFallback", false, true, "OnFailureOrDisabled", false)]
    [InlineData("ToastWithDialogFallback", false, true, "OnFailure", true)] // the toast is off, which is not a failure
    [InlineData("ToastWithDialogFallback", false, false, "OnFailureOrDisabled", true)]
    [InlineData("ToastWithDialogFallback", true, false, "None", false)]
    [InlineData("ToastOnly", false, true, "None", true)]
    [InlineData("ToastAndDialog", false, true, "None", false)]
    [InlineData("ToastAndDialog", false, false, "None", true)]
    [InlineData("DialogOnly", true, false, "OnFailureOrDisabled", true)]
    [InlineData("DialogOnly", false, true, "None", false)]
    public void Policy_that_leaves_no_way_to_show_a_reminder_is_reported(string mode, bool toast, bool dialog, string fallback, bool reported)
    {
        var p = PolicySettings.Default with
        {
            NotificationMode = (NotificationMode)Enum.Parse(typeof(NotificationMode), mode),
            ToastEnabled = toast,
            DialogEnabled = dialog,
            ToastFallback = (ToastFallback)Enum.Parse(typeof(ToastFallback), fallback),
        };
        Assert.Equal(reported, PolicyValidator.Validate(p).Any(i => i.ValueName == "NotificationMode" && i.Severity == PolicyIssueSeverity.Warning));
    }

    [Fact]
    public void Maintenance_window_that_the_deadline_overrides_is_reported()
    {
        static bool Reported(PolicySettings p) => PolicyValidator.Validate(p).Any(i => i.ValueName == "DeadlinePrecedence" && i.Severity == PolicyIssueSeverity.Warning);
        Assert.False(Reported(PolicySettings.Default));
        Assert.True(Reported(PolicySettings.Default with { MaintenanceWindowEnabled = true }));
        Assert.True(Reported(PolicySettings.Default with { ActiveHoursConfigured = true }));
        Assert.False(Reported(PolicySettings.Default with { MaintenanceWindowEnabled = true, DeadlinePrecedence = DeadlinePrecedence.WindowsAndExceptionsFirst }));
    }

    [Fact]
    public void Active_hours_are_only_applied_when_configured()
    {
        Assert.False(PolicyLoader.Load(new Dictionary<string, object>()).Settings.ActiveHoursConfigured);
        var r = PolicyLoader.Load(new Dictionary<string, object> { ["ActiveHoursStart"] = 8, ["ActiveHoursEnd"] = 17 });
        Assert.True(r.Settings.ActiveHoursConfigured);
        Assert.NotEqual(PolicyLoader.ComputeHash(PolicySettings.Default), r.Hash);
    }

    [Fact]
    public void Parsed_lists()
    {
        var p = PolicySettings.Default with { CriticalProcesses = "OBS64.exe, sapgui", AllowedDays = "mon,Fri", AllowedBrandingHosts = "cdn.contoso.com,files01" };
        Assert.Equal(["obs64", "sapgui"], p.CriticalProcessNames);
        Assert.Equal(new HashSet<DayOfWeek> { DayOfWeek.Monday, DayOfWeek.Friday }, p.AllowedDayOfWeeks);
        Assert.Equal(["cdn.contoso.com", "files01"], p.AllowedBrandingHostNames);
        Assert.Equal(TimeSpan.FromHours(22), p.MaintenanceStart);
    }
}
