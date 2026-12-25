using System.Text;
using RebootManager.Core.Engine;
using RebootManager.Core.Logging;
using RebootManager.Core.State;

namespace RebootManager.Core.Tests;

public sealed class StateTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "rm-state-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, true);
        }
    }

    private static DeviceState Sample()
    {
        var m = new TestMachine(TestMachine.Enforce(), TimeSpan.FromHours(121));
        m.Eval();
        m.Engine.Snooze(m.Policy, m.Ctx, null, "alice");
        m.State.SaveLastKnownGood(TestMachine.Raw(m.Policy));
        m.State.ProductVersion = "1.0.0";
        return m.State;
    }

    [Fact]
    public void Save_and_load_round_trip_with_backup()
    {
        var store = new StateStore(_dir);
        Assert.Null(store.Load().State);
        var s = Sample();
        store.Save(s);
        store.Save(s);
        Assert.True(File.Exists(store.BackupPath));
        var loaded = store.Load();
        Assert.False(loaded.Recovered);
        Assert.Equal(s.Cycle!.CycleId, loaded.State!.Cycle!.CycleId);
        Assert.Equal(1, loaded.State.Cycle.SnoozesUsed);
        Assert.NotNull(loaded.State.LoadLastKnownGood());
        Assert.Empty(Directory.GetFiles(_dir, "*.tmp"));
    }

    [Fact]
    public void Corrupted_primary_falls_back_to_backup()
    {
        var store = new StateStore(_dir);
        var s = Sample();
        store.Save(s);
        store.Save(s);
        var text = File.ReadAllText(store.PrimaryPath).Replace("\"SnoozesUsed\": 1", "\"SnoozesUsed\": 0", StringComparison.Ordinal);
        File.WriteAllText(store.PrimaryPath, text); // tampered: checksum no longer matches
        var r = store.Load();
        Assert.True(r.Recovered);
        Assert.Equal(1, r.State!.Cycle!.SnoozesUsed);
    }

    [Fact]
    public void Both_files_corrupted_reports_problem_without_throwing()
    {
        var store = new StateStore(_dir);
        Directory.CreateDirectory(_dir);
        File.WriteAllText(store.PrimaryPath, "{ not json");
        File.WriteAllBytes(store.BackupPath, Encoding.UTF8.GetBytes(new string('\0', 100)));
        var r = store.Load();
        Assert.Null(r.State);
        Assert.True(r.Recovered);
        Assert.Contains("unreadable", r.Problem);
    }

    [Fact]
    public void Newer_schema_is_not_loaded()
    {
        var store = new StateStore(_dir);
        store.Save(Sample());
        File.WriteAllText(store.PrimaryPath, File.ReadAllText(store.PrimaryPath).Replace("\"SchemaVersion\": 1,", "\"SchemaVersion\": 99,", StringComparison.Ordinal));
        File.Delete(store.BackupPath);
        Assert.Null(store.Load().State);
    }

    [Fact]
    public void Upgrade_keeps_cycle_and_snoozes()
    {
        var store = new StateStore(_dir);
        var s = Sample();
        store.Save(s);
        var loaded = store.Load().State!;
        loaded.ProductVersion = "1.0.1"; // new binaries read the same state
        store.Save(loaded);
        var again = store.Load().State!;
        Assert.Equal(s.Cycle!.CycleId, again.Cycle!.CycleId);
        Assert.Equal(s.Cycle.SnoozesUsed, again.Cycle.SnoozesUsed);
        Assert.Equal(s.Cycle.FirstNotificationUtc, again.Cycle.FirstNotificationUtc);
    }

    [Fact]
    public void All_persisted_timestamps_are_utc()
    {
        var s = Sample();
        var store = new StateStore(_dir);
        store.Save(s);
        var json = File.ReadAllText(store.PrimaryPath);
        foreach (System.Text.RegularExpressions.Match match in System.Text.RegularExpressions.Regex.Matches(json, "\"(\\d{4}-\\d{2}-\\d{2}T[^\"]+)\""))
        {
            Assert.EndsWith("Z", match.Groups[1].Value);
        }
    }

    [Fact]
    public void CmTrace_log_format_rotation_and_sanitizing()
    {
        var now = new DateTime(2026, 3, 2, 8, 0, 0, DateTimeKind.Utc);
        var log = new CmTraceLog(_dir, "J365-RebootManager-Service.log", "Service", () => now) { MaxBytes = 600, MinimumLevel = EventLevel.Information };
        log.Write(EventLevel.Information, "hello]LOG]!><injected\r\nline", 1000, "abc");
        log.Write(EventLevel.Verbose, "not written");
        var text = File.ReadAllText(log.FilePath);
        Assert.Matches("^<!\\[LOG\\[\\[1000\\] hello\\]LOG\\]<injected  line \\(cid abc\\)\\]LOG\\]!><time=\"[0-9:.+-]+\" date=\"\\d\\d-\\d\\d-\\d{4}\" component=\"Service\" context=\"\" type=\"1\" thread=\"\\d+\" file=\"\">\r\n$", text);
        for (var i = 0; i < 10; i++)
        {
            now = now.AddSeconds(1);
            log.Write(EventLevel.Error, new string('e', 100));
        }

        Assert.NotEmpty(Directory.GetFiles(_dir, "*.lo_"));
        Assert.True(new FileInfo(log.FilePath).Length <= 600);
        now = now.AddDays(40);
        log.CleanupArchives();
        Assert.Empty(Directory.GetFiles(_dir, "*.lo_"));
    }

    [Fact]
    public async Task Log_lines_are_not_lost_while_another_program_reads_the_file()
    {
        // Seen on a real computer: the lines about the final countdown were missing because a tool was reading the log at that moment.
        var log = new CmTraceLog(_dir, "J365-RebootManager-Service.log", "Service");
        log.Info("before");
        using (new FileStream(log.FilePath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            log.Info("first while it was read");
            log.Info("second while it was read");
        }

        // Written soon, also when nothing else happens.
        for (var i = 0; i < 100 && !Messages(log).Contains("second while it was read"); i++)
        {
            await Task.Delay(50);
        }

        log.Info("after");
        Assert.Equal(["before", "first while it was read", "second while it was read", "after"], Messages(log));
    }

    [Fact]
    public void Log_keeps_the_newest_lines_when_the_file_is_blocked_for_long()
    {
        var log = new CmTraceLog(_dir, "J365-RebootManager-Service.log", "Service");
        log.Info("before");
        using (new FileStream(log.FilePath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            for (var i = 1; i <= CmTraceLog.MaxWaitingLines + 5; i++)
            {
                log.Info($"line {i}");
            }
        }

        log.Info("after");
        var messages = Messages(log);
        Assert.Equal(CmTraceLog.MaxWaitingLines + 1, messages.Count); // "before" and the newest ones
        Assert.Equal("line 7", messages[1]);
        Assert.Equal("after", messages[^1]);
    }

    private static List<string> Messages(CmTraceLog log)
    {
        using var reader = new StreamReader(new FileStream(log.FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
        return [.. System.Text.RegularExpressions.Regex.Matches(reader.ReadToEnd(), @"<!\[LOG\[(.*?)\]LOG\]!>").Cast<System.Text.RegularExpressions.Match>().Select(m => m.Groups[1].Value)];
    }
}
