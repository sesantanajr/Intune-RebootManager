using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Microsoft.Win32;
using RebootManager.Core.Engine;
using RebootManager.Core.Platform;
using RebootManager.Core.Policy;
using RebootManager.Core.Simulation;
using RebootManager.IPC;
using RebootManager.Shared;

namespace RebootManager.Diagnostics;

/// <summary>Diagnostics command line. No command can restart the computer: simulations run the engine against a virtual clock, the
/// preview runs the UI with sample data and "reevaluate" only asks the service to evaluate now (administrators only).</summary>
internal static class Program
{
    private const int ServiceNotReachable = 2;
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } };

    internal static Func<IpcRequest, Task<IpcResponse>> Send { get; set; } = request => PipeClient.SendAsync(request, TimeSpan.FromSeconds(10), CancellationToken.None);

    internal static async Task<int> Main(string[] args)
    {
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
        try
        {
            var command = args.Length > 0 ? args[0].ToLowerInvariant() : "help";
            var rest = args.Skip(1).ToArray();
            return command switch
            {
                "status" => await Status(CommandOptions.Parse(rest, flags: ["--json"])),
                "simulate" => Simulate(CommandOptions.Parse(rest, ["--profile", "--user", "--days", "--uptime-hours"], ["--json"])),
                "preview" => Preview(CommandOptions.Parse(rest, ["--stage", "--lang", "--theme", "--screenshot"])),
                "validate-policy" => ValidatePolicy(CommandOptions.Parse(rest, ["--file"])),
                "effective-policy" => EffectivePolicy(CommandOptions.Parse(rest)),
                "reevaluate" => await Reevaluate(CommandOptions.Parse(rest)),
                "profiles" => Profiles(CommandOptions.Parse(rest)),
                "version" or "--version" => Version(),
                "help" or "--help" or "-h" or "-?" or "/?" => Help(),
                _ => throw new ArgumentException($"Unknown command '{args[0]}'. Use 'help' to list the commands."),
            };
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Error: {ex.Message}");
            return 1;
        }
    }

    private static int Help()
    {
        Console.WriteLine($"""
            {ProductPaths.DiagnosticsExeName} - Jornada 365 Reboot Manager diagnostics (never restarts the computer)

            status [--json]                          Cycle status from the service (falls back to the status registry key)
            validate-policy [--file <policy.json>]   Validate the registry policy, or a JSON example (examples/Policies), and tell
                                                     whether it restarts the computer automatically
            effective-policy                         Effective policy values after defaults and normalization (JSON)
            simulate [--profile <name>] [--user AlwaysSnooze|Ignore|RestartAtFirstReminder] [--days <n>] [--uptime-hours <n>] [--json]
                                                     Run the real engine on a virtual clock with a reference profile
            preview [--stage Normal|Warning|Critical|FinalCountdown|Scheduled] [--lang en-US|pt-BR] [--theme Light|Dark] [--screenshot <file.png>]
                                                     Show the reminder window with sample data
            reevaluate                               Ask the service to re-read the policy and evaluate now (administrators)
            profiles                                 List the reference profiles
            version                                  Product version

            Exit codes: 0 success, 1 error, invalid policy or mistyped command, 2 service not reachable.
            """);
        return 0;
    }

    private static async Task<int> Status(CommandOptions options)
    {
        var json = options.Has("--json");
        StatusDto s;
        try
        {
            var response = await Send(new IpcRequest { Command = IpcCommand.GetStatus });
            s = response.Status ?? throw new InvalidDataException($"The service answered without a status: {response.Code} {response.Message}");
        }
        catch (Exception ex) when (PipeClient.IsConnectionFailure(ex))
        {
            // A finding, not a failure of this tool: it goes to the standard output and has its own exit code.
            var published = LastPublishedStatus();
            if (json)
            {
                Console.WriteLine(JsonSerializer.Serialize(new { ServiceReachable = false, Error = ex.Message, LastPublished = published }, Json));
                return ServiceNotReachable;
            }

            Console.WriteLine($"Service not reachable ({ex.Message}). Last published status:");
            foreach (var (name, value) in published)
            {
                Console.WriteLine($"  {name,-22} {value}");
            }

            if (published.Count == 0)
            {
                Console.WriteLine("  (none)");
            }

            return ServiceNotReachable;
        }

        if (json)
        {
            Console.WriteLine(JsonSerializer.Serialize(s with { Ui = new UiPolicyDto() }, Json));
            return 0;
        }

        Console.WriteLine($"Service version:    {s.ServiceVersion}");
        Console.WriteLine($"Last evaluation:    {Local(s.LastEvaluationUtc)}");
        Console.WriteLine($"Policy:             {(s.PolicyValid ? "valid" : "INVALID (see validate-policy)")}");
        Console.WriteLine($"Compliance:         {s.Compliance}");
        Console.WriteLine($"State:              {s.State}");
        Console.WriteLine($"Mode:               {s.Mode}");
        Console.WriteLine($"Automatic restart:  {AutomaticRestart(PolicyLoader.Load(new RegistryPolicySource()).Settings, s.PolicyValid)}");
        Console.WriteLine($"Stage:              {s.Stage}");
        Console.WriteLine($"Cycle:              {s.CycleId}");
        Console.WriteLine($"Uptime (cycle):     {TimeSpan.FromMilliseconds(s.UptimeMs):d\\.hh\\:mm} (d.hh:mm)");
        Console.WriteLine($"Last valid boot:    {s.LastBootUtc.ToLocalTime():yyyy-MM-dd HH:mm}");
        Console.WriteLine($"Deadline:           {Local(s.DeadlineUtc)}");
        Console.WriteLine($"Countdown ends:     {Local(s.CountdownEndsUtc)}");
        Console.WriteLine($"Snoozed until:      {Local(s.SnoozeUntilUtc)}");
        Console.WriteLine($"Scheduled restart:  {Local(s.ScheduledRestartUtc)}");
        Console.WriteLine($"Snoozes used/left:  {s.SnoozesUsed} / {s.SnoozesRemaining?.ToString(CultureInfo.InvariantCulture) ?? "unlimited"}");
        Console.WriteLine($"Pending WU restart: {s.PendingUpdateRestart}");
        Console.WriteLine($"Deferral:           {s.DeferralReason ?? "-"}");
        return 0;
    }

    private static SortedDictionary<string, string> LastPublishedStatus()
    {
        var values = new SortedDictionary<string, string>(StringComparer.Ordinal);
        using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var key = hklm.OpenSubKey(ProductPaths.StatusRegistryKey);
        foreach (var name in key?.GetValueNames() ?? [])
        {
            values[name] = Convert.ToString(key!.GetValue(name), CultureInfo.InvariantCulture) ?? "";
        }

        return values;
    }

    /// <summary>The question that administrators ask most: will this policy restart the computer and, if not, why not.</summary>
    private static string AutomaticRestart(PolicySettings p, bool valid)
    {
        if (!valid)
        {
            return "no (the policy is invalid)";
        }

        var blockers = RebootEngine.AutomaticRestartBlockers(p);
        return blockers.Count == 0
            ? $"yes, after {p.MaximumUptimeHours} h without a restart, or earlier after the last snooze; signed-in users see a countdown of {p.FinalCountdownMinutes} min"
            : $"no ({string.Join(", ", blockers)})";
    }

    private static int ValidatePolicy(CommandOptions options)
    {
        var file = options.Text("--file");
        PolicyLoadResult result;
        if (file is not null)
        {
            result = PolicyLoader.Load(ReadPolicyJson(file));
            Console.WriteLine($"Policy file: {Path.GetFullPath(file)}");
        }
        else
        {
            result = PolicyLoader.Load(new RegistryPolicySource());
            Console.WriteLine($@"Policy: HKLM\{PolicyCatalog.RegistryKey}");
        }

        Console.WriteLine($"Configured values: {result.Configured.Count}");
        Console.WriteLine($"Effective mode:    {RebootEngine.ResolveMode(result.Settings)}");
        Console.WriteLine($"Automatic restart: {AutomaticRestart(result.Settings, result.IsValid)}");
        Console.WriteLine($"Policy hash:       {result.Hash}");
        foreach (var issue in result.Issues)
        {
            Console.WriteLine($"  {issue}");
        }

        Console.WriteLine(result.IsValid ? "Result: VALID" : "Result: INVALID (no automatic restart while invalid; last-known-good is kept)");
        return result.IsValid ? 0 : 1;
    }

    private static int EffectivePolicy(CommandOptions _)
    {
        var result = PolicyLoader.Load(new RegistryPolicySource());
        Console.WriteLine(JsonSerializer.Serialize(result.Settings.ToValues(), Json));
        return result.IsValid ? 0 : 1;
    }

    private static int Simulate(CommandOptions options)
    {
        var profile = options.Choice("--profile", "Balanced", ReferenceProfiles.All.Keys);
        var values = ReferenceProfiles.All[profile];
        var user = (SimulatedUser)Enum.Parse(typeof(SimulatedUser), options.Choice("--user", nameof(SimulatedUser.AlwaysSnooze), Enum.GetNames(typeof(SimulatedUser))));
        var days = options.Number("--days", 10, 1, 60);
        var uptime = options.Number("--uptime-hours", 0, 0, 2000);
        var load = PolicyLoader.Load(values);
        var start = new DateTime(2026, 1, 5, 8, 0, 0, DateTimeKind.Utc);
        var steps = Simulator.Run(load.Settings, user, TimeSpan.FromDays(days), start, TimeSpan.FromHours(uptime) + TimeSpan.FromMinutes(5));
        if (options.Has("--json"))
        {
            Console.WriteLine(JsonSerializer.Serialize(new { profile, user, days, mode = RebootEngine.ResolveMode(load.Settings), steps }, Json));
            return 0;
        }

        Console.WriteLine($"SIMULATION (virtual clock, no real restart) profile={profile} user={user} days={days} mode={RebootEngine.ResolveMode(load.Settings)}");
        Console.WriteLine($"{"Virtual time (UTC)",-18} {"Uptime",-10} {"State",-20} {"Stage",-15} Event");
        foreach (var s in steps)
        {
            Console.WriteLine($"{s.UtcTime:yyyy-MM-dd HH:mm}   {s.Uptime.TotalHours,7:0.0} h {s.State,-20} {s.Stage,-15} {s.What}");
        }

        return 0;
    }

    private static int Preview(CommandOptions options)
    {
        var arguments = new List<string> { "--preview", options.Choice("--stage", "Warning", ["Normal", "Warning", "Critical", "FinalCountdown", "Scheduled"]) };
        if (options.Text("--lang") is not null)
        {
            arguments.AddRange(["--lang", options.Choice("--lang", "", ["en-US", "pt-BR"])]);
        }

        if (options.Text("--theme") is not null)
        {
            arguments.AddRange(["--theme", options.Choice("--theme", "", ["Light", "Dark"])]);
        }

        if (options.Text("--screenshot") is string file)
        {
            arguments.AddRange(["--screenshot", Path.GetFullPath(file)]);
        }

        var ui = Path.Combine(AppContext.BaseDirectory, ProductPaths.AgentExeName);
        if (!File.Exists(ui))
        {
            throw new FileNotFoundException($"{ProductPaths.AgentExeName} not found next to the diagnostics tool.");
        }

        var start = new ProcessStartInfo(ui) { UseShellExecute = false };
        start.Arguments = string.Join(" ", arguments.Select(CommandLine.Quote));

        using var process = Process.Start(start)!;
        process.WaitForExit();
        return process.ExitCode;
    }

    private static async Task<int> Reevaluate(CommandOptions _)
    {
        try
        {
            var response = await Send(new IpcRequest { Command = IpcCommand.Reevaluate });
            Console.WriteLine(response.Ok ? "Re-evaluation requested." : $"Refused: {response.Message}");
            return response.Ok ? 0 : 1;
        }
        catch (Exception ex) when (PipeClient.IsConnectionFailure(ex))
        {
            Console.WriteLine($"Service not reachable ({ex.Message}).");
            return ServiceNotReachable;
        }
    }

    private static int Profiles(CommandOptions _)
    {
        foreach (var (name, values) in ReferenceProfiles.All)
        {
            var settings = PolicyLoader.Load(values).Settings;
            Console.WriteLine($"{name,-18} mode={RebootEngine.ResolveMode(settings),-26} warning={settings.WarningThresholdHours} h  maximum={settings.MaximumUptimeHours} h  snoozes={settings.MaximumSnoozes}");
        }

        return 0;
    }

    private static int Version()
    {
        Console.WriteLine(typeof(Program).Assembly.GetName().Version?.ToString(3));
        return 0;
    }

    /// <summary>Reads an examples/Policies JSON file: { "values": { "Name": number|string, ... } } or a flat object.</summary>
    internal static IReadOnlyDictionary<string, object> ReadPolicyJson(string file)
    {
        var info = new FileInfo(file);
        if (!info.Exists || info.Length > 256 * 1024)
        {
            throw new IOException("Policy file missing or larger than 256 KB.");
        }

        using var doc = JsonDocument.Parse(File.ReadAllText(file));
        var root = doc.RootElement.TryGetProperty("values", out var v) ? v : doc.RootElement;
        var result = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in root.EnumerateObject())
        {
            object? value = p.Value.ValueKind switch
            {
                JsonValueKind.Number when p.Value.TryGetInt32(out var i) => i,
                JsonValueKind.String => p.Value.GetString(),
                JsonValueKind.True => 1,
                JsonValueKind.False => 0,
                _ => null,
            };
            if (value is not null)
            {
                result[p.Name] = value;
            }
        }

        return result;
    }

    private static string Local(DateTime? utc) => utc?.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) ?? "-";
}
