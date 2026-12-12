using System.Globalization;
using System.Text;
using RebootManager.Core.Engine;

namespace RebootManager.Core.Logging;

/// <summary>Thread-safe log writer in the CMTrace format used by the Intune Management Extension logs, with size-based
/// rotation (the previous file becomes .lo_, as in IME) and age-based retention of rotated files.</summary>
public sealed class CmTraceLog
{
    private readonly object _gate = new();
    private readonly Func<DateTime> _clock;

    public CmTraceLog(string directory, string fileName, string component, Func<DateTime>? utcClock = null)
    {
        Directory = directory;
        FileName = fileName;
        Component = component;
        _clock = utcClock ?? (() => DateTime.UtcNow);
    }

    public string Directory { get; private set; }
    public string FileName { get; }
    public string Component { get; }
    public EventLevel MinimumLevel { get; set; } = EventLevel.Information;
    public long MaxBytes { get; set; } = 5L * 1024 * 1024;
    public int RetentionDays { get; set; } = 30;

    public string FilePath => Path.Combine(Directory, FileName);

    public void Configure(string directory, EventLevel level, int maxSizeMb, int retentionDays)
    {
        lock (_gate)
        {
            Directory = directory;
            MinimumLevel = level;
            MaxBytes = Math.Clamp(maxSizeMb, 1, 100) * 1024L * 1024L;
            RetentionDays = Math.Clamp(retentionDays, 1, 365);
        }
    }

    public void Write(EventLevel level, string message, int eventId = 0, string? correlationId = null)
    {
        if (level > MinimumLevel)
        {
            return;
        }

        var now = _clock();
        var local = now.ToLocalTime();
        var bias = -(int)TimeZoneInfo.Local.GetUtcOffset(local).TotalMinutes;
        var type = level switch { EventLevel.Error => 3, EventLevel.Warning => 2, _ => 1 };
        var text = Sanitize(message);
        if (eventId != 0)
        {
            text = $"[{eventId}] {text}";
        }

        if (!string.IsNullOrEmpty(correlationId))
        {
            text += $" (cid {correlationId})";
        }

        var line = string.Create(CultureInfo.InvariantCulture,
            $"<![LOG[{text}]LOG]!><time=\"{local:HH:mm:ss.fff}{(bias >= 0 ? "+" : "-")}{Math.Abs(bias):000}\" date=\"{local:MM-dd-yyyy}\" component=\"{Component}\" context=\"\" type=\"{type}\" thread=\"{Environment.CurrentManagedThreadId}\" file=\"\">\r\n");
        lock (_gate)
        {
            try
            {
                System.IO.Directory.CreateDirectory(Directory);
                RotateIfNeeded(line.Length);
                File.AppendAllText(FilePath, line, Encoding.UTF8);
            }
            catch (IOException)
            {
                // Logging must never break the service.
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }

    public void Error(string m, int id = 0) => Write(EventLevel.Error, m, id);
    public void Warn(string m, int id = 0) => Write(EventLevel.Warning, m, id);
    public void Info(string m, int id = 0) => Write(EventLevel.Information, m, id);
    public void Verbose(string m, int id = 0) => Write(EventLevel.Verbose, m, id);

    /// <summary>Removes the CMTrace markers and control characters so a message can never forge a log entry.</summary>
    public static string Sanitize(string message)
    {
        var sb = new StringBuilder(Math.Min(message.Length, 4096));
        foreach (var ch in message.AsSpan(0, Math.Min(message.Length, 4096)))
        {
            sb.Append(char.IsControl(ch) ? ' ' : ch);
        }

        return sb.Replace("]LOG]!>", "]LOG]").Replace("<![LOG[", "[LOG[").ToString();
    }

    private void RotateIfNeeded(int incoming)
    {
        var info = new FileInfo(FilePath);
        if (info.Exists && info.Length + incoming > MaxBytes)
        {
            var archive = Path.Combine(Directory, Path.GetFileNameWithoutExtension(FileName) + "-" + _clock().ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture) + ".lo_");
            File.Move(FilePath, archive, overwrite: true);
            CleanupArchives();
        }
    }

    public void CleanupArchives()
    {
        var prefix = Path.GetFileNameWithoutExtension(FileName) + "-";
        var limit = _clock().AddDays(-RetentionDays);
        foreach (var f in new DirectoryInfo(Directory).EnumerateFiles(prefix + "*.lo_"))
        {
            var stamp = f.Name.Length >= prefix.Length + 14 && DateTime.TryParseExact(f.Name.AsSpan(prefix.Length, 14), "yyyyMMddHHmmss", CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var t)
                ? t
                : f.LastWriteTimeUtc;
            if (stamp < limit)
            {
                f.Delete();
            }
        }
    }
}
