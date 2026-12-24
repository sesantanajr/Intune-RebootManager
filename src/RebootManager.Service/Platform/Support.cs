using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using RebootManager.Core.Branding;
using RebootManager.Core.Engine;
using RebootManager.Core.Platform;

namespace RebootManager.Service.Platform;

/// <summary>Writes the main events to the Application log (source registered by Install.ps1).</summary>
internal sealed class EventLogSink
{
    public bool Enabled { get; set; } = true;

    public void Write(EngineEvent e)
    {
        if (!Enabled || e.Level == EventLevel.Verbose)
        {
            return;
        }

        try
        {
            var type = e.Level switch
            {
                EventLevel.Error => EventLogEntryType.Error,
                EventLevel.Warning => EventLogEntryType.Warning,
                _ => EventLogEntryType.Information,
            };
            EventLog.WriteEntry(ProductPaths.EventSource, e.Message, type, e.Id);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or System.Security.SecurityException or ArgumentException)
        {
            // Source missing or log full: the file log keeps the event.
        }
    }
}

/// <summary>Publishes the cycle status for Intune Remediations and Custom Compliance (local only).</summary>
internal static class StatusPublisher
{
    public static void Publish(EngineDecision d, bool policyValid, string policyHash, string version)
    {
        using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var key = hklm.CreateSubKey(ProductPaths.StatusRegistryKey, writable: true);
        key.SetValue("State", d.State.ToString());
        key.SetValue("Mode", d.Mode.ToString());
        key.SetValue("Stage", d.Stage.ToString());
        key.SetValue("Compliance", d.Compliance.ToString());
        key.SetValue("UptimeHours", Math.Round(d.ElapsedMs / 3_600_000.0, 2).ToString(CultureInfo.InvariantCulture));
        key.SetValue("LastValidBootUtc", d.LastValidBootUtc.ToString("o", CultureInfo.InvariantCulture));
        key.SetValue("LastValidBootKind", d.LastValidBootKind);
        key.SetValue("DeadlineUtc", d.DeadlineUtc?.ToString("o", CultureInfo.InvariantCulture) ?? "");
        key.SetValue("SnoozesUsed", d.SnoozesUsed, RegistryValueKind.DWord);
        key.SetValue("SnoozesRemaining", d.SnoozesRemaining?.ToString(CultureInfo.InvariantCulture) ?? "unlimited");
        key.SetValue("PendingUpdateRestart", d.PendingUpdateRestart ? 1 : 0, RegistryValueKind.DWord);
        key.SetValue("PolicyValid", policyValid ? 1 : 0, RegistryValueKind.DWord);
        key.SetValue("PolicyHash", policyHash);
        key.SetValue("CycleId", d.CycleId.ToString());
        key.SetValue("LastEvaluationUtc", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
        key.SetValue("Version", version);
    }

    public static void Remove()
    {
        using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        hklm.DeleteSubKeyTree(ProductPaths.StatusRegistryKey, throwOnMissingSubKey: false);
    }
}

/// <summary>Copies remote branding images: https only, allow-listed hosts (checked again on every redirect), no credentials,
/// bounded size and time. UNC paths are read with the computer account.</summary>
internal sealed class RemoteFetcher : IRemoteResourceFetcher, IDisposable
{
    private readonly HttpClient _http = new(new HttpClientHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        UseDefaultCredentials = false,
    })
    { Timeout = TimeSpan.FromSeconds(15) };

    public async Task<byte[]?> FetchAsync(ResourceLocation location, int maxBytes, IReadOnlyCollection<string> allowedHosts, CancellationToken ct)
    {
        if (location.Kind == ResourceLocationKind.Unc)
        {
            var info = new FileInfo(location.Value);
            return info.Exists && info.Length <= maxBytes ? await Task.Run(() => File.ReadAllBytes(location.Value), ct).ConfigureAwait(false) : null;
        }

        var uri = new Uri(location.Value);
        for (var hop = 0; hop < 4; hop++)
        {
            if (uri.Scheme != Uri.UriSchemeHttps || !allowedHosts.Contains(uri.Host.ToLowerInvariant()) || !string.IsNullOrEmpty(uri.UserInfo))
            {
                return null;
            }

            using var response = await _http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            if ((int)response.StatusCode is 301 or 302 or 303 or 307 or 308)
            {
                if (response.Headers.Location is not Uri next)
                {
                    return null;
                }

                uri = next.IsAbsoluteUri ? next : new Uri(uri, next);
                continue;
            }

            if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength > maxBytes)
            {
                return null;
            }

            // The client timeout ends with the headers: closing the response is what ends a stalled body.
            using var stop = ct.Register(response.Dispose);
            using var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
            using var ms = new MemoryStream();
            var buffer = new byte[81920];
            int n;
            while ((n = await stream.ReadAsync(buffer, 0, buffer.Length, ct).ConfigureAwait(false)) > 0)
            {
                if (ms.Length + n > maxBytes)
                {
                    return null;
                }

                ms.Write(buffer, 0, n);
            }

            return ms.ToArray();
        }

        return null;
    }

    public void Dispose() => _http.Dispose();
}

/// <summary>Creates the Start menu shortcut that carries the AppUserModelID, the documented way for an unpackaged desktop app to
/// send toast notifications. The shortcut name is the toast sender name (white-label).</summary>
internal static class ToastShortcut
{
    private static readonly Guid AppUserModelIdFormat = new("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3");

    public static string Ensure(string displayName, string exePath, Action<string> log)
    {
        var programs = Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms);
        var safe = string.Concat(displayName.Where(c => !Path.GetInvalidFileNameChars().Contains(c))).Trim();
        if (safe.Length == 0)
        {
            safe = "Reboot Manager";
        }

        var path = Path.Combine(programs, safe + ".lnk");
        try
        {
            using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var key = hklm.CreateSubKey(ProductPaths.ProductRegistryKey, writable: true);
            if (key.GetValue("ShortcutPath") is string previous && !string.Equals(previous, path, StringComparison.OrdinalIgnoreCase) &&
                previous.StartsWith(programs, StringComparison.OrdinalIgnoreCase) && File.Exists(previous))
            {
                File.Delete(previous);
            }

            if (!File.Exists(path))
            {
                Create(path, exePath);
                log($"Toast shortcut created: {path} (AUMID {ProductPaths.AppUserModelId}).");
            }

            key.SetValue("ShortcutPath", path);
        }
        catch (Exception ex) when (ex is COMException or IOException or UnauthorizedAccessException or InvalidCastException)
        {
            log("Toast shortcut could not be created: " + ex.Message);
        }

        return path;
    }

    private static void Create(string path, string exePath)
    {
        var link = (IShellLinkW)new CShellLink();
        try
        {
            link.SetPath(exePath);
            link.SetArguments("--agent");
            link.SetWorkingDirectory(Path.GetDirectoryName(exePath)!);
            link.SetIconLocation(exePath, 0);
            var store = (IPropertyStore)link;
            var key = new PropertyKey { FormatId = AppUserModelIdFormat, PropertyId = 5 };
            var value = new PropVariant { VarType = 31, Pointer = Marshal.StringToCoTaskMemUni(ProductPaths.AppUserModelId) };
            try
            {
                store.SetValue(ref key, ref value);
                store.Commit();
            }
            finally
            {
                Marshal.FreeCoTaskMem(value.Pointer);
            }

            ((IPersistFile)link).Save(path, true);
        }
        finally
        {
            Marshal.FinalReleaseComObject(link);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PropertyKey
    {
        public Guid FormatId;
        public uint PropertyId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PropVariant
    {
        public ushort VarType;
        public ushort Reserved1;
        public ushort Reserved2;
        public ushort Reserved3;
        public IntPtr Pointer;
        public IntPtr Padding;
    }

    [ComImport]
    [Guid("00021401-0000-0000-C000-000000000046")]
    private class CShellLink;

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("000214F9-0000-0000-C000-000000000046")]
    private interface IShellLinkW
    {
        void GetPath(IntPtr file, int max, IntPtr findData, uint flags);
        void GetIDList(out IntPtr idl);
        void SetIDList(IntPtr idl);
        void GetDescription(IntPtr name, int max);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string name);
        void GetWorkingDirectory(IntPtr dir, int max);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string dir);
        void GetArguments(IntPtr args, int max);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string args);
        void GetHotkey(out short hotkey);
        void SetHotkey(short hotkey);
        void GetShowCmd(out int showCmd);
        void SetShowCmd(int showCmd);
        void GetIconLocation(IntPtr path, int max, out int index);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path, int index);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path, uint reserved);
        void Resolve(IntPtr hwnd, uint flags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
    }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99")]
    private interface IPropertyStore
    {
        void GetCount(out uint count);
        void GetAt(uint index, out PropertyKey key);
        void GetValue(ref PropertyKey key, out PropVariant value);
        void SetValue(ref PropertyKey key, ref PropVariant value);
        void Commit();
    }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("0000010b-0000-0000-C000-000000000046")]
    private interface IPersistFile
    {
        void GetClassID(out Guid clsid);
        [PreserveSig]
        int IsDirty();
        void Load([MarshalAs(UnmanagedType.LPWStr)] string file, uint mode);
        void Save([MarshalAs(UnmanagedType.LPWStr)] string file, [MarshalAs(UnmanagedType.Bool)] bool remember);
        void SaveCompleted([MarshalAs(UnmanagedType.LPWStr)] string file);
        void GetCurFile(out IntPtr file);
    }
}
