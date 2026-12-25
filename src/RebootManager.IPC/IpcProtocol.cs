using System.Buffers.Binary;
using System.IO.Pipes;

namespace RebootManager.IPC;

/// <summary>Framing: 4-byte little-endian length followed by a UTF-8 JSON document. Messages above <see cref="MaxMessageBytes"/>
/// are rejected before allocation.</summary>
public static class IpcProtocol
{
    public const int Version = 1;
    public const string PipeName = "Jornada365.RebootManager.v1";
    public const int MaxMessageBytes = 64 * 1024;
    public static readonly TimeSpan IoTimeout = TimeSpan.FromSeconds(10);

    public static async Task WriteAsync(Stream stream, byte[] payload, CancellationToken ct)
    {
        if (payload.Length is 0 or > MaxMessageBytes)
        {
            throw new InvalidDataException($"Message size {payload.Length} outside 1-{MaxMessageBytes}.");
        }

        var header = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(header, payload.Length);
        await stream.WriteAsync(header, 0, header.Length, ct).ConfigureAwait(false);
        await stream.WriteAsync(payload, 0, payload.Length, ct).ConfigureAwait(false);
        await stream.FlushAsync(ct).ConfigureAwait(false);
    }

    public static async Task<byte[]?> ReadAsync(Stream stream, CancellationToken ct)
    {
        var header = new byte[4];
        if (!await ReadExactAsync(stream, header, ct).ConfigureAwait(false))
        {
            return null;
        }

        var length = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (length is <= 0 or > MaxMessageBytes)
        {
            throw new InvalidDataException($"Declared message size {length} outside 1-{MaxMessageBytes}.");
        }

        var buffer = new byte[length];
        if (!await ReadExactAsync(stream, buffer, ct).ConfigureAwait(false))
        {
            throw new EndOfStreamException("Connection closed in the middle of a message.");
        }

        return buffer;
    }

    /// <summary>Runs pipe I/O that ends when <paramref name="ct"/> is cancelled. On .NET Framework a pending pipe operation ignores
    /// its cancellation token, so cancellation closes the pipe: that is the only thing that ends it.</summary>
    internal static async Task<T> CloseOnCancelAsync<T>(PipeStream pipe, Func<Task<T>> io, CancellationToken ct)
    {
        using (ct.Register(state => ((PipeStream)state).Dispose(), pipe))
        {
            try
            {
                return await io().ConfigureAwait(false);
            }
            catch (Exception ex) when (ct.IsCancellationRequested && ex is not OperationCanceledException)
            {
                throw new OperationCanceledException("The pipe operation timed out or was cancelled.", ex, ct);
            }
        }
    }

    private static async Task<bool> ReadExactAsync(Stream stream, byte[] buffer, CancellationToken ct)
    {
        var read = 0;
        while (read < buffer.Length)
        {
            var n = await stream.ReadAsync(buffer, read, buffer.Length - read, ct).ConfigureAwait(false);
            if (n == 0)
            {
                return read == 0 ? false : throw new EndOfStreamException("Connection closed in the middle of a message.");
            }

            read += n;
        }

        return true;
    }
}

/// <summary>Validates requests before they reach the engine.</summary>
public static class RequestValidator
{
    public static readonly HashSet<string> Reports = new(StringComparer.Ordinal) { "Shown", "Failed", "Closed", "Ignored" };
    public static readonly HashSet<string> Channels = new(StringComparer.Ordinal) { "toast", "dialog", "tray" };
    public static readonly HashSet<string> LogLevels = new(StringComparer.Ordinal) { "Error", "Warning", "Information", "Verbose" };

    public static string? Validate(IpcRequest r, DateTime utcNow)
    {
        if (r.Version != IpcProtocol.Version)
        {
            return "Unsupported protocol version.";
        }

        if (!Enum.IsDefined(r.Command))
        {
            return "Unknown command.";
        }

        return r.Command switch
        {
            IpcCommand.WaitForUpdate when r.LastSeq is null or < 0 => "LastSeq is required.",
            IpcCommand.Snooze when r.SnoozeMinutes is < 1 or > 10080 => "Snooze minutes outside 1-10080.",
            IpcCommand.ScheduleRestart when r.ScheduleUtc is null || r.ScheduleUtc < utcNow.AddMinutes(-1) || r.ScheduleUtc > utcNow.AddDays(31) => "Schedule time out of range.",
            IpcCommand.ReportNotification when r.Report is null || !Reports.Contains(r.Report) || r.Channel is null || !Channels.Contains(r.Channel) => "Invalid notification report.",
            IpcCommand.ReportSignals when r.Signals is null => "Signals are required.",
            IpcCommand.Log when r.LogMessage is null || r.LogMessage.Length > 2000 || r.LogLevel is null || !LogLevels.Contains(r.LogLevel) => "Invalid log entry.",
            _ => null,
        };
    }
}

/// <summary>Who is calling, established by the server from the pipe handle (never from the message).</summary>
public sealed record ClientIdentity(int ProcessId, int SessionId, string UserSid, string UserName, bool IsSystem, bool IsAdministrator, bool IsInteractive)
{
    /// <summary>Snooze, restart, schedule and notification reports: interactive users in their own (non-zero) session.</summary>
    public bool CanAct => SessionId != 0 && IsInteractive && !string.IsNullOrEmpty(UserSid);

    /// <summary>Reevaluate: LocalSystem (Intune remediation) or an elevated administrator.</summary>
    public bool CanAdminister => IsSystem || IsAdministrator;

    public override string ToString() => $"{UserName} (pid {ProcessId}, session {SessionId})";
}

/// <summary>Sliding one-minute window per client process.</summary>
/// <param name="limitPerMinute">Read again for every request.</param>
/// <param name="clock">A time that only goes forward.</param>
public sealed class RateLimiter(Func<int> limitPerMinute, Func<TimeSpan> clock)
{
    private readonly Dictionary<int, Queue<TimeSpan>> _hits = [];
    private readonly object _gate = new();

    public bool Allow(int processId)
    {
        var now = clock();
        lock (_gate)
        {
            if (!_hits.TryGetValue(processId, out var q))
            {
                if (_hits.Count > 1024)
                {
                    _hits.Clear();
                }

                _hits[processId] = q = new Queue<TimeSpan>();
            }

            while (q.Count > 0 && now - q.Peek() > TimeSpan.FromMinutes(1))
            {
                q.Dequeue();
            }

            if (q.Count >= limitPerMinute())
            {
                return false;
            }

            q.Enqueue(now);
            return true;
        }
    }
}
