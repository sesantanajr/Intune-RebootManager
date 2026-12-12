namespace RebootManager.Core.Platform;

/// <summary>Well-known locations. Program Files holds binaries (read-only for users); ProgramData holds state, cache, logs and
/// diagnostics with an ACL that only lets SYSTEM and Administrators write (users can read Assets and Cache).</summary>
public static class ProductPaths
{
    public const string ServiceName = "J365RebootManager";
    public const string ServiceDisplayName = "Jornada 365 Reboot Manager";
    public const string EventSource = "Jornada365-RebootManager";
    public const string AppUserModelId = "Jornada365.RebootManager";
    public const string AgentExeName = "RebootManager.UI.exe";
    public const string ServiceExeName = "RebootManager.Service.exe";
    public const string DiagnosticsExeName = "RebootManager.Diagnostics.exe";
    public const string ProductRegistryKey = @"SOFTWARE\Jornada365\RebootManager";
    public const string StatusRegistryKey = @"SOFTWARE\Jornada365\RebootManager\Status";
    public const string IntuneLogs = @"C:\ProgramData\Microsoft\IntuneManagementExtension\Logs";

    public static string DataRoot { get; set; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Jornada365", "RebootManager");

    public static string StateDir => Path.Combine(DataRoot, "State");
    public static string CacheDir => Path.Combine(DataRoot, "Cache");
    public static string AssetsDir => Path.Combine(DataRoot, "Assets");
    public static string LogsDir => Path.Combine(DataRoot, "Logs");
    public static string DiagnosticsDir => Path.Combine(DataRoot, "Diagnostics");

    public static class LogFiles
    {
        public const string Service = "J365-RebootManager-Service.log";
        public const string UI = "J365-RebootManager-UI.log";
        public const string Policy = "J365-RebootManager-Policy.log";
    }
}
