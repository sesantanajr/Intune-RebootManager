using System.IO;
using System.Text.Json;
using RebootManager.Core.Engine;
using RebootManager.Core.Policy;
using RebootManager.IPC;
using Tool = RebootManager.Diagnostics.Program;

namespace RebootManager.Core.Tests;

[Collection(nameof(SerialTests))]
public sealed class DiagnosticsTests : IDisposable
{
    private readonly TextWriter _out = Console.Out, _error = Console.Error;
    private readonly StringWriter _text = new(), _problems = new();

    public DiagnosticsTests()
    {
        Console.SetOut(_text);
        Console.SetError(_problems);
        Tool.Send = _ => throw new TimeoutException("The operation has timed out.");
    }

    public void Dispose()
    {
        Console.SetOut(_out);
        Console.SetError(_error);
    }

    [Theory]
    [InlineData("status")]
    [InlineData("reevaluate")]
    public async Task Stopped_service_has_its_own_exit_code_and_no_error_output(string command)
    {
        // Windows PowerShell turns error output of a program into exceptions, and a stopped service is a finding, not a failure.
        Assert.Equal(2, await Tool.Main([command]));
        Assert.Contains("not reachable", _text.ToString());
        Assert.Equal("", _problems.ToString());
    }

    [Fact]
    public async Task Answer_that_is_not_understood_counts_as_unreachable()
    {
        Tool.Send = _ => throw new JsonException("garbage");
        Assert.Equal(2, await Tool.Main(["status"]));
    }

    [Fact]
    public async Task Json_status_is_json_with_and_without_the_service()
    {
        Assert.Equal(2, await Tool.Main(["status", "--json"]));
        using (var offline = JsonDocument.Parse(_text.ToString()))
        {
            Assert.False(offline.RootElement.GetProperty("ServiceReachable").GetBoolean());
        }

        _text.GetStringBuilder().Clear();
        Tool.Send = _ => Task.FromResult(new IpcResponse { Ok = true, Status = new StatusDto { State = "Monitoring", UptimeMs = 5 } });
        Assert.Equal(0, await Tool.Main(["status", "--json"]));
        using var online = JsonDocument.Parse(_text.ToString());
        Assert.Equal("Monitoring", online.RootElement.GetProperty("State").GetString());
    }

    [Fact]
    public async Task Status_tells_which_version_is_running_and_when_it_evaluated()
    {
        var evaluated = new DateTime(2026, 3, 4, 5, 6, 0, DateTimeKind.Utc);
        Tool.Send = _ => Task.FromResult(new IpcResponse { Ok = true, Status = new StatusDto { ServiceVersion = "2.3.4", LastEvaluationUtc = evaluated } });

        Assert.Equal(0, await Tool.Main(["status"]));

        Assert.Matches(@"Service version:\s+2\.3\.4", _text.ToString());
        Assert.Matches($@"Last evaluation:\s+{evaluated.ToLocalTime():yyyy-MM-dd HH:mm}", _text.ToString());
    }

    [Fact]
    public async Task Status_does_not_announce_automatic_restarts_for_an_invalid_policy()
    {
        Tool.Send = _ => Task.FromResult(new IpcResponse { Ok = true, Status = new StatusDto { PolicyValid = false } });

        Assert.Equal(0, await Tool.Main(["status"]));

        Assert.Matches(@"Automatic restart:\s+no \(the policy is invalid\)", _text.ToString());
    }

    [Theory]
    [InlineData("statsu")]
    [InlineData("simulate --profile Nope")]
    [InlineData("simulate --days ten")]
    [InlineData("simulate --user Nobody")]
    [InlineData("simulate --uptime-hours -1")]
    [InlineData("simulate --days")]
    [InlineData("status --jsno")]
    [InlineData("preview --stage Sometimes")]
    [InlineData("validate-policy --file does-not-exist.json")]
    public async Task Mistyped_command_lines_are_errors(string line)
    {
        Assert.Equal(1, await Tool.Main(line.Split(' ')));
        Assert.NotEqual("", _problems.ToString());
    }

    [Theory]
    [InlineData("help")]
    [InlineData("--help")]
    [InlineData("/?")]
    [InlineData("profiles")]
    [InlineData("version")]
    [InlineData("simulate --profile Strict --user Ignore --days 9 --uptime-hours 20")]
    public async Task Offline_commands_succeed(string line) => Assert.Equal(0, await Tool.Main(line.Split(' ')));

    [Fact]
    public void Tool_says_why_there_is_no_automatic_restart()
    {
        var defaults = PolicyLoader.Load(new Dictionary<string, object>()).Settings;
        Assert.Equal(["AuditMode = 1", "ManagementMode = NotifyOnly", "MandatoryRestart = 0"], RebootEngine.AutomaticRestartBlockers(defaults));

        var strict = PolicyLoader.Load(ReferenceProfiles.All["Strict"]).Settings;
        Assert.Empty(RebootEngine.AutomaticRestartBlockers(strict));
        Assert.True(RebootEngine.IsAutomaticRestartMode(RebootEngine.ResolveMode(strict)));
    }

    [Fact]
    public void Blockers_and_mode_always_agree()
    {
        foreach (var enabled in new[] { 0, 1 })
        foreach (var audit in new[] { 0, 1 })
        foreach (var mode in new[] { 0, 1, 2 })
        foreach (var mandatory in new[] { 0, 1 })
        foreach (var strategy in new[] { 0, 1, 2, 3, 4 })
        {
            var p = PolicyLoader.Load(new Dictionary<string, object> { ["Enabled"] = enabled, ["AuditMode"] = audit, ["ManagementMode"] = mode, ["MandatoryRestart"] = mandatory, ["SnoozeStrategy"] = strategy }).Settings;
            Assert.Equal(RebootEngine.IsAutomaticRestartMode(RebootEngine.ResolveMode(p)), RebootEngine.AutomaticRestartBlockers(p).Count == 0);
        }
    }

    [Fact]
    public async Task Policy_check_explains_the_effect()
    {
        var file = Path.GetTempFileName();
        try
        {
            File.WriteAllText(file, """{ "values": { "AuditMode": 0, "ManagementMode": 2, "MandatoryRestart": 0 } }""");
            Assert.Equal(0, await Tool.Main(["validate-policy", "--file", file]));
            Assert.Contains("Automatic restart: no (MandatoryRestart = 0)", _text.ToString());

            _text.GetStringBuilder().Clear();
            File.WriteAllText(file, """{ "values": { "AuditMode": 0, "ManagementMode": 2, "MandatoryRestart": 1, "MaximumUptimeHours": 96, "WarningThresholdHours": 72 } }""");
            Assert.Equal(0, await Tool.Main(["validate-policy", "--file", file]));
            Assert.Contains("Automatic restart: yes, after 96 h without a restart, or earlier after the last snooze; signed-in users see a countdown of 15 min", _text.ToString());

            _text.GetStringBuilder().Clear();
            File.WriteAllText(file, """{ "values": { "AuditMode": 0, "ManagementMode": 2, "MandatoryRestart": 1, "MaximumUptimeHours": 1 } }""");
            Assert.Equal(1, await Tool.Main(["validate-policy", "--file", file]));
            Assert.Contains("Automatic restart: no (the policy is invalid)", _text.ToString());
        }
        finally
        {
            File.Delete(file);
        }
    }
}
