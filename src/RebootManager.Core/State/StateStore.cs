using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace RebootManager.Core.State;

public sealed record StateLoadResult(DeviceState? State, bool Recovered, string? Problem);

/// <summary>Atomic, checksummed persistence of <see cref="DeviceState"/>. Writes go to a temporary file in the same folder, are
/// flushed to disk and then replace the previous file, which is kept as state.json.bak. A file whose checksum does not match is
/// treated as corrupted and the backup is used. The folder ACL (SYSTEM and Administrators only) is set by Install.ps1; links and
/// reparse points are refused because the service runs as LocalSystem.</summary>
public sealed class StateStore(string directory)
{
    public const string FileName = "state.json";

    public static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public string PrimaryPath => Path.Combine(directory, FileName);

    public string BackupPath => PrimaryPath + ".bak";

    public StateLoadResult Load()
    {
        EnsureSafeDirectory(create: false);
        if (!File.Exists(PrimaryPath) && !File.Exists(BackupPath))
        {
            return new StateLoadResult(null, false, null);
        }

        var primary = TryRead(PrimaryPath, out var problem);
        if (primary is not null)
        {
            return new StateLoadResult(primary, false, null);
        }

        var backup = TryRead(BackupPath, out var backupProblem);
        if (backup is not null)
        {
            return new StateLoadResult(backup, true, $"Primary state unreadable ({problem}); backup used.");
        }

        return new StateLoadResult(null, true, $"State unreadable (primary: {problem}; backup: {backupProblem}).");
    }

    public void Save(DeviceState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        EnsureSafeDirectory(create: true);
        state.SchemaVersion = DeviceState.CurrentSchemaVersion;
        var payload = JsonSerializer.SerializeToElement(state, Json);
        var payloadText = Canonical(payload);
        var envelope = new Envelope(DeviceState.CurrentSchemaVersion, Hash(payloadText), payload);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(envelope, Json);

        var tmp = Path.Combine(directory, $"{FileName}.{Environment.ProcessId}.{Guid.NewGuid():N}.tmp");
        using (var fs = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
        {
            fs.Write(bytes, 0, bytes.Length);
            fs.Flush(flushToDisk: true);
        }

        if (File.Exists(PrimaryPath))
        {
            RefuseLink(PrimaryPath);
            File.Replace(tmp, PrimaryPath, BackupPath, ignoreMetadataErrors: true);
        }
        else
        {
            File.Move(tmp, PrimaryPath);
        }
    }

    /// <summary>Deletes the state (Reset-State.ps1 and uninstall). The next evaluation starts a new cycle with grace periods.</summary>
    public void Delete()
    {
        foreach (var f in new[] { PrimaryPath, BackupPath })
        {
            if (File.Exists(f))
            {
                File.Delete(f);
            }
        }
    }

    private static DeviceState? TryRead(string path, out string? problem)
    {
        problem = null;
        try
        {
            if (!File.Exists(path))
            {
                problem = "missing";
                return null;
            }

            RefuseLink(path);
            var info = new FileInfo(path);
            if (info.Length > 4 * 1024 * 1024)
            {
                problem = "too large";
                return null;
            }

            var envelope = JsonSerializer.Deserialize<Envelope>(File.ReadAllBytes(path), Json);
            if (envelope is null || envelope.Payload.ValueKind != JsonValueKind.Object)
            {
                problem = "empty";
                return null;
            }

            if (envelope.SchemaVersion > DeviceState.CurrentSchemaVersion)
            {
                problem = $"schema {envelope.SchemaVersion} is newer than {DeviceState.CurrentSchemaVersion}";
                return null;
            }

            if (!string.Equals(envelope.Sha256, Hash(Canonical(envelope.Payload)), StringComparison.OrdinalIgnoreCase))
            {
                problem = "checksum mismatch";
                return null;
            }

            return envelope.Payload.Deserialize<DeviceState>(Json) ?? throw new JsonException("null state");
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException or InvalidOperationException)
        {
            problem = ex.GetType().Name + ": " + ex.Message;
            return null;
        }
    }

    private void EnsureSafeDirectory(bool create)
    {
        var info = new DirectoryInfo(directory);
        if (!info.Exists)
        {
            if (!create)
            {
                return;
            }

            info.Create();
            info.Refresh();
        }

        if (info.Attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            throw new IOException($"State directory {directory} is a link or reparse point and is refused.");
        }
    }

    private static void RefuseLink(string path)
    {
        if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
        {
            throw new IOException($"{path} is a link or reparse point and is refused.");
        }
    }

    private static string Canonical(JsonElement e) => JsonSerializer.Serialize(e);

    private static string Hash(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    private sealed record Envelope(int SchemaVersion, string Sha256, JsonElement Payload);
}
