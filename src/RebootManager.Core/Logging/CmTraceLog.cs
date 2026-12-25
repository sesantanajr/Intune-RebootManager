using System.Globalization;
using System.Text;
using RebootManager.Core.Engine;

namespace RebootManager.Core.Logging;

/// <summary>Thread-safe log writer in the CMTrace format used by the Intune Management Extension logs, with size-based
/// rotation (the previous file becomes .lo_, as in IME) and age-based retention of rotated files.</summary>
public sealed class CmTraceLog
{
    /// <summary>Lines kept in memory while another program blocks the file; then the oldest ones are given up.</summary>
    internal const int MaxWaitingLines = 1000;

    private readonly object _gate = new();
    private readonly Queue<string> _waiting = new();
    private Timer? _retry;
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

        var line = FormattableString.Invariant(
            $"<![LOG[{text}]LOG]!><time=\"{local:HH:mm:ss.fff}{(bias >= 0 ? "+" : "-")}{Math.Abs(bias):000}\" date=\"{local:MM-dd-yyyy}\" component=\"{Component}\" context=\"\" type=\"{type}\" thread=\"{Environment.CurrentManagedThreadId}\" file=\"\">\r\n");
        lock (_gate)
        {
            _waiting.Enqueue(line);
            if (_waiting.Count > MaxWaitingLines)
            {
                _waiting.Dequeue();
            }

            WriteWaitingLines();
        }
    }

    /// <summary>Logging must never break the service. While another program has the file open for itself, the lines wait.</summary>
    private void WriteWaitingLines()
    {
        if (_waiting.Count == 0)
        {
            return;
        }

        try
        {
            var text = string.Concat(_waiting);
            System.IO.Directory.CreateDirectory(Directory);
            RotateIfNeeded(text.Length);
            using (var writer = new StreamWriter(new FileStream(FilePath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete), Encoding.UTF8))
            {
                writer.Write(text);
            }

            _waiting.Clear();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _retry ??= new Timer(_ =>
            {
                lock (_gate)
                {
                    WriteWaitingLines();
                }
            });
            _retry.Change(TimeSpan.FromSeconds(1), Timeout.InfiniteTimeSpan);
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
        foreach (var ch in message.Length > 4096 ? message[..4096] : message)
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
            var stamp = f.Name.Length >= prefix.Length + 14 && DateTime.TryParseExact(f.Name.Substring(prefix.Length, 14), "yyyyMMddHHmmss", CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var t)
                ? t
                : f.LastWriteTimeUtc;
            if (stamp < limit)
            {
                f.Delete();
            }
        }
    }
}
