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
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } };

    private static async Task<int> Main(string[] args)
    {
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
        var command = args.Length > 0 ? args[0].ToLowerInvariant() : "help";
        try
        {
            return command switch
            {
                "status" => await Status(Has(args, "--json")),
                "simulate" => Simulate(args),
                "preview" => Preview(args),
                "validate-policy" => ValidatePolicy(args),
                "effective-policy" => EffectivePolicy(),
                "reevaluate" => await Reevaluate(),
                "profiles" => Profiles(),
                "version" => Version(),
                _ => Help(),
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or JsonException or InvalidDataException)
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
            validate-policy [--file <policy.json>]   Validate the registry policy, or a JSON example (examples/Policies)
            effective-policy                         Effective policy values after defaults and normalization (JSON)
            simulate --profile <name> [--user AlwaysSnooze|Ignore|RestartAtFirstReminder] [--days <n>] [--uptime-hours <n>] [--json]
                                                     Run the real engine on a virtual clock with a reference profile
            preview --stage <Normal|Warning|Critical|FinalCountdown> [--lang en-US|pt-BR] [--theme Light|Dark] [--screenshot <file.png>]
                                                     Show the reminder window with sample data
            reevaluate                               Ask the service to re-read the policy and evaluate now (administrators)
            profiles                                 List the reference profiles
            version                                  Product version

            Exit codes: 0 success, 1 error or invalid policy, 2 service not reachable.
            """);
        return 0;
    }

    private static async Task<int> Status(bool json)
    {
        try
        {
            var response = await PipeClient.SendAsync(new IpcRequest { Command = IpcCommand.GetStatus }, TimeSpan.FromSeconds(10), CancellationToken.None);
            if (response.Status is not { } s)
            {
                Console.Error.WriteLine($"The service answered without status: {response.Code} {response.Message}");
                return 1;
            }

            if (json)
            {
                Console.WriteLine(JsonSerializer.Serialize(s with { Ui = new UiPolicyDto() }, Json));
                return 0;
            }

            Console.WriteLine($"State:              {s.State}");
            Console.WriteLine($"Mode:               {s.Mode}");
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
        catch (Exception ex) when (ex is IOException or TimeoutException or OperationCanceledException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"Service not reachable ({ex.Message}). Last published status:");
            using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var key = hklm.OpenSubKey(ProductPaths.StatusRegistryKey);
            if (key is null)
            {
                Console.Error.WriteLine("  (none)");
                return 2;
            }

            foreach (var name in key.GetValueNames().OrderBy(n => n, StringComparer.Ordinal))
            {
                Console.WriteLine($"  {name,-22} {key.GetValue(name)}");
            }

            return 2;
        }
    }

    private static int ValidatePolicy(string[] args)
    {
        var file = Value(args, "--file");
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
        Console.WriteLine($"Policy hash:       {result.Hash}");
        foreach (var issue in result.Issues)
        {
            Console.WriteLine($"  {issue}");
        }

        Console.WriteLine(result.IsValid ? "Result: VALID" : "Result: INVALID (no automatic restart while invalid; last-known-good is kept)");
        return result.IsValid ? 0 : 1;
    }

    private static int EffectivePolicy()
    {
        var result = PolicyLoader.Load(new RegistryPolicySource());
        Console.WriteLine(JsonSerializer.Serialize(result.Settings.ToValues(), Json));
        return result.IsValid ? 0 : 1;
    }

    private static int Simulate(string[] args)
    {
        var profile = Value(args, "--profile") ?? "Balanced";
        if (!ReferenceProfiles.All.TryGetValue(profile, out var values))
        {
            Console.Error.WriteLine($"Unknown profile '{profile}'. Profiles: {string.Join(", ", ReferenceProfiles.All.Keys)}");
            return 1;
        }

        var user = Enum.TryParse<SimulatedUser>(Value(args, "--user"), true, out var u) ? u : SimulatedUser.AlwaysSnooze;
        var days = int.TryParse(Value(args, "--days"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var d) && d is > 0 and <= 60 ? d : 10;
        var uptime = int.TryParse(Value(args, "--uptime-hours"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var h) && h is >= 0 and <= 2000 ? h : 0;
        var load = PolicyLoader.Load(values);
        var start = new DateTime(2026, 1, 5, 8, 0, 0, DateTimeKind.Utc);
        var steps = Simulator.Run(load.Settings, user, TimeSpan.FromDays(days), start, TimeSpan.FromHours(uptime) + TimeSpan.FromMinutes(5));
        if (Has(args, "--json"))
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

    private static int Preview(string[] args)
    {
        var ui = Path.Combine(AppContext.BaseDirectory, ProductPaths.AgentExeName);
        if (!File.Exists(ui))
        {
            Console.Error.WriteLine($"{ProductPaths.AgentExeName} not found next to the diagnostics tool.");
            return 1;
        }

        var start = new ProcessStartInfo(ui) { UseShellExecute = false };
        var arguments = new List<string> { "--preview", Value(args, "--stage") ?? "Warning" };
        foreach (var option in new[] { "--lang", "--theme", "--screenshot" })
        {
            if (Value(args, option) is string v)
            {
                arguments.Add(option);
                arguments.Add(option == "--screenshot" ? Path.GetFullPath(v) : v);
            }
        }

        start.Arguments = string.Join(" ", arguments.Select(CommandLine.Quote));

        using var process = Process.Start(start)!;
        process.WaitForExit();
        return process.ExitCode;
    }

    private static async Task<int> Reevaluate()
    {
        var response = await PipeClient.SendAsync(new IpcRequest { Command = IpcCommand.Reevaluate }, TimeSpan.FromSeconds(10), CancellationToken.None);
        Console.WriteLine(response.Ok ? "Re-evaluation requested." : $"Refused: {response.Message}");
        return response.Ok ? 0 : 1;
    }

    private static int Profiles()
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

    private static bool Has(string[] args, string name) => args.Any(a => string.Equals(a, name, StringComparison.OrdinalIgnoreCase));

    private static string? Value(string[] args, string name)
    {
        var i = Array.FindIndex(args, a => string.Equals(a, name, StringComparison.OrdinalIgnoreCase));
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }
}
