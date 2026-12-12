using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using RebootManager.Core.Engine;
using RebootManager.Core.Platform;
using RebootManager.Core.Policy;

namespace RebootManager.Service.Platform;

/// <summary>HKLM\SOFTWARE\Policies\Jornada365\RebootManager (64-bit view). Environment variables are never expanded.</summary>
internal sealed class RegistryPolicySource : IPolicySource
{
    public IReadOnlyDictionary<string, object?> ReadRaw()
    {
        var result = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var key = hklm.OpenSubKey(PolicyCatalog.RegistryKey, writable: false);
        if (key is null)
        {
            return result;
        }

        foreach (var name in key.GetValueNames())
        {
            if (name.Length == 0)
            {
                continue;
            }

            result[name] = key.GetValueKind(name) switch
            {
                RegistryValueKind.DWord => key.GetValue(name) is int i ? i : null,
                RegistryValueKind.QWord => key.GetValue(name) is long l ? l : null,
                RegistryValueKind.String or RegistryValueKind.ExpandString => key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string,
                _ => key.GetValue(name),
            };
        }

        return result;
    }
}

/// <summary>Signals an event when anything under HKLM\SOFTWARE\Policies changes (the product key may not exist yet).</summary>
internal sealed class PolicyChangeWatcher(Action changed, Action<string> log) : IDisposable
{
    private readonly CancellationTokenSource _cts = new();

    public void Start() => _ = Task.Run(Loop);

    private async Task Loop()
    {
        while (!_cts.IsCancellationRequested)
        {
            try
            {
                using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
                using var key = hklm.OpenSubKey(@"SOFTWARE\Policies", writable: false);
                using var evt = new AutoResetEvent(false);
                if (key is null)
                {
                    await Task.Delay(TimeSpan.FromMinutes(5), _cts.Token).ConfigureAwait(false);
                    continue;
                }

                var rc = Native.RegNotifyChangeKeyValue(key.Handle, true, Native.REG_NOTIFY_CHANGE_NAME | Native.REG_NOTIFY_CHANGE_LAST_SET | Native.REG_NOTIFY_THREAD_AGNOSTIC, evt.SafeWaitHandle, true);
                if (rc != 0)
                {
                    log($"RegNotifyChangeKeyValue failed ({rc}); policy changes are picked up at the evaluation interval.");
                    return;
                }

                await Task.Run(() => WaitHandle.WaitAny([evt, _cts.Token.WaitHandle]), _cts.Token).ConfigureAwait(false);
                if (_cts.IsCancellationRequested)
                {
                    return;
                }

                await Task.Delay(TimeSpan.FromSeconds(3), _cts.Token).ConfigureAwait(false); // GP writes many values: debounce
                changed();
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                log("Policy watcher error: " + ex.Message);
                await Task.Delay(TimeSpan.FromMinutes(1)).ConfigureAwait(false);
            }
        }
    }

    public void Dispose()
    {
        _cts.Cancel();
        _cts.Dispose();
    }
}

internal static class SystemClock
{
    public static long BiasedMs => Environment.TickCount64;

    public static long UnbiasedMs => Native.QueryUnbiasedInterruptTime(out var t) ? (long)(t / 10_000) : Environment.TickCount64;

    public static bool ShuttingDown => Native.GetSystemMetrics(Native.SM_SHUTTINGDOWN) != 0;
}

/// <summary>Reads boot-related events from the System log. Event 27 of Microsoft-Windows-Kernel-Boot (boot type 0x1 = Fast Startup,
/// 0x2 = resume from hibernation) is not formally documented by Microsoft and may be absent on some builds; when it is absent a Fast
/// Startup boot is simply not recognized, which is the conservative outcome. User32 1074 identifies the previous shutdown kind and
/// EventLog 6008 an unexpected shutdown.</summary>
internal sealed class BootInspector(Action<string> log)
{
    private static readonly string[] RestartWords = ["restart", "reiniciar", "reinício", "reinicio", "neustart", "redémarrer", "redemarrer", "riavvia", "riavvio", "herstarten"];
    private static readonly string[] PowerOffWords = ["power off", "shutdown", "desligar", "desligamento", "apagar", "ausschalten", "arrêter", "arreter", "spegnimento", "uitschakelen"];

    public BootObservation Observe(DateTime kernelBootUtc)
    {
        try
        {
            return new BootObservation
            {
                Available = true,
                PreviousShutdown = PreviousShutdown(kernelBootUtc),
                LastHybridBootUtc = LastKernelBoot(kernelBootUtc, 1),
                LastHibernateResumeUtc = LastKernelBoot(kernelBootUtc, 2),
            };
        }
        catch (Exception ex) when (ex is EventLogException or UnauthorizedAccessException or InvalidOperationException)
        {
            log("Boot events could not be read: " + ex.Message);
            return new BootObservation { Available = Environment.TickCount64 > 0, PreviousShutdown = ShutdownKind.Unknown };
        }
    }

    private static ShutdownKind PreviousShutdown(DateTime kernelBootUtc)
    {
        var from = kernelBootUtc.AddDays(-30).ToString("o", CultureInfo.InvariantCulture);
        var bootIso = kernelBootUtc.AddMinutes(-1).ToString("o", CultureInfo.InvariantCulture);
        var unexpected = Query($"*[System[Provider[@Name='EventLog'] and (EventID=6008) and TimeCreated[@SystemTime>='{bootIso}']]]", 1);
        if (unexpected.Count > 0)
        {
            return ShutdownKind.Unexpected;
        }

        var until = kernelBootUtc.AddMinutes(1).ToString("o", CultureInfo.InvariantCulture);
        var initiated = Query($"*[System[Provider[@Name='User32'] and (EventID=1074) and TimeCreated[@SystemTime>='{from}' and @SystemTime<='{until}']]]", 1);
        if (initiated.Count == 0)
        {
            return ShutdownKind.Unknown;
        }

        using var e = initiated[0];
        var type = e.Properties.Count > 4 ? (e.Properties[4].Value as string ?? "").ToLowerInvariant() : "";
        if (RestartWords.Any(type.Contains))
        {
            return ShutdownKind.Restart;
        }

        return PowerOffWords.Any(type.Contains) ? ShutdownKind.PowerOff : ShutdownKind.Unknown;
    }

    private static DateTime? LastKernelBoot(DateTime kernelBootUtc, int bootType)
    {
        var since = kernelBootUtc.AddMinutes(2).ToString("o", CultureInfo.InvariantCulture);
        var events = Query($"*[System[Provider[@Name='Microsoft-Windows-Kernel-Boot'] and (EventID=27) and TimeCreated[@SystemTime>='{since}']]]", 20);
        DateTime? latest = null;
        foreach (var e in events)
        {
            using (e)
            {
                if (e.Properties.Count > 0 && Convert.ToInt32(e.Properties[0].Value, CultureInfo.InvariantCulture) == bootType && e.TimeCreated is DateTime t)
                {
                    var utc = t.ToUniversalTime();
                    if (latest is null || utc > latest)
                    {
                        latest = utc;
                    }
                }
            }
        }

        return latest;
    }

    private static List<EventRecord> Query(string xpath, int max)
    {
        var list = new List<EventRecord>();
        var query = new EventLogQuery("System", PathType.LogName, xpath) { ReverseDirection = true };
        using var reader = new EventLogReader(query);
        for (var i = 0; i < max; i++)
        {
            var r = reader.ReadEvent();
            if (r is null)
            {
                break;
            }

            list.Add(r);
        }

        return list;
    }
}

/// <summary>Interactive sessions through the documented WTS API.</summary>
internal static class WtsSessions
{
    public static IReadOnlyList<SessionInfo> Enumerate()
    {
        var list = new List<SessionInfo>();
        if (!Native.WTSEnumerateSessionsW(IntPtr.Zero, 0, 1, out var buffer, out var count))
        {
            return list;
        }

        try
        {
            var console = (int)Native.WTSGetActiveConsoleSessionId();
            var size = Marshal.SizeOf<Native.WTS_SESSION_INFO>();
            for (var i = 0; i < count; i++)
            {
                var info = Marshal.PtrToStructure<Native.WTS_SESSION_INFO>(buffer + (i * size));
                if (info.SessionId == 0 || info.State is not (Native.WTS_CONNECTSTATE_CLASS.WTSActive or Native.WTS_CONNECTSTATE_CLASS.WTSDisconnected or Native.WTS_CONNECTSTATE_CLASS.WTSConnected))
                {
                    continue;
                }

                var user = QueryString(info.SessionId, Native.WTS_INFO_CLASS.WTSUserName);
                if (string.IsNullOrEmpty(user))
                {
                    continue;
                }

                var domain = QueryString(info.SessionId, Native.WTS_INFO_CLASS.WTSDomainName);
                var protocol = QueryShort(info.SessionId, Native.WTS_INFO_CLASS.WTSClientProtocolType);
                list.Add(new SessionInfo(info.SessionId, string.IsNullOrEmpty(domain) ? user : domain + "\\" + user, info.SessionId == console,
                    protocol == 2, IsLocked(info.SessionId), info.State == Native.WTS_CONNECTSTATE_CLASS.WTSActive));
            }
        }
        finally
        {
            Native.WTSFreeMemory(buffer);
        }

        return list;
    }

    private static string QueryString(int session, Native.WTS_INFO_CLASS cls)
    {
        if (!Native.WTSQuerySessionInformationW(IntPtr.Zero, session, cls, out var buf, out _))
        {
            return "";
        }

        try
        {
            return Marshal.PtrToStringUni(buf) ?? "";
        }
        finally
        {
            Native.WTSFreeMemory(buf);
        }
    }

    private static short QueryShort(int session, Native.WTS_INFO_CLASS cls)
    {
        if (!Native.WTSQuerySessionInformationW(IntPtr.Zero, session, cls, out var buf, out var bytes))
        {
            return 0;
        }

        try
        {
            return bytes >= 2 ? Marshal.ReadInt16(buf) : (short)0;
        }
        finally
        {
            Native.WTSFreeMemory(buf);
        }
    }

    private static bool IsLocked(int session)
    {
        if (!Native.WTSQuerySessionInformationW(IntPtr.Zero, session, Native.WTS_INFO_CLASS.WTSSessionInfoEx, out var buf, out _))
        {
            return false;
        }

        try
        {
            var ex = Marshal.PtrToStructure<Native.WTSINFOEX>(buf);
            return ex.Level == 1 && ex.Data.SessionFlags == Native.WTS_SESSIONSTATE_LOCK;
        }
        finally
        {
            Native.WTSFreeMemory(buf);
        }
    }
}

/// <summary>Starts the notification agent in a user session with the user's own (non-elevated) token. The command line is fixed by
/// the service; nothing from a client is ever used to build it.</summary>
internal static class UserProcessLauncher
{
    public static int Launch(int sessionId, string exePath)
    {
        if (!Native.WTSQueryUserToken(sessionId, out var userToken))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), $"WTSQueryUserToken({sessionId})");
        }

        var primary = IntPtr.Zero;
        var env = IntPtr.Zero;
        try
        {
            if (!Native.DuplicateTokenEx(userToken, Native.TOKEN_ALL_ACCESS, IntPtr.Zero, 2 /* SecurityImpersonation */, 1 /* TokenPrimary */, out primary))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "DuplicateTokenEx");
            }

            if (!Native.CreateEnvironmentBlock(out env, primary, false))
            {
                env = IntPtr.Zero;
            }

            var si = new Native.STARTUPINFO { cb = Marshal.SizeOf<Native.STARTUPINFO>(), lpDesktop = @"winsta0\default" };
            var cmd = new System.Text.StringBuilder($"\"{exePath}\" --agent");
            if (!Native.CreateProcessAsUserW(primary, exePath, cmd, IntPtr.Zero, IntPtr.Zero, false,
                    Native.CREATE_UNICODE_ENVIRONMENT | Native.CREATE_NEW_PROCESS_GROUP, env, Path.GetDirectoryName(exePath), ref si, out var pi))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "CreateProcessAsUser");
            }

            Native.CloseHandle(pi.hThread);
            Native.CloseHandle(pi.hProcess);
            return pi.dwProcessId;
        }
        finally
        {
            if (env != IntPtr.Zero)
            {
                Native.DestroyEnvironmentBlock(env);
            }

            if (primary != IntPtr.Zero)
            {
                Native.CloseHandle(primary);
            }

            Native.CloseHandle(userToken);
        }
    }

    public static bool IsAgentRunning(int sessionId, string exePath)
    {
        foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exePath)))
        {
            using (p)
            {
                try
                {
                    if (p.SessionId == sessionId && string.Equals(p.MainModule?.FileName, exePath, StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
                catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
                {
                }
            }
        }

        return false;
    }
}

/// <summary>InitiateShutdownW with a zero grace period: the countdown already ran in the user interface, so there is no pending
/// shutdown that would need AbortSystemShutdown. The solution never cancels a shutdown started by anything else.</summary>
internal static class RestartExecutor
{
    public static (bool Ok, string? Error) Restart(RestartRequest request, string message)
    {
        EnableShutdownPrivilege();
        var flags = Native.SHUTDOWN_RESTART;
        if (request.ForceApplications)
        {
            flags |= Native.SHUTDOWN_FORCE_OTHERS;
        }

        if (request.InstallUpdates)
        {
            flags |= Native.SHUTDOWN_INSTALL_UPDATES;
        }

        var reason = Native.SHTDN_REASON_MAJOR_OTHER | Native.SHTDN_REASON_MINOR_OTHER | Native.SHTDN_REASON_FLAG_PLANNED;
        var rc = Native.InitiateShutdownW(null, message, 0, flags, reason);
        if (rc == 0)
        {
            return (true, null);
        }

        if (request.InstallUpdates && rc == 87)
        {
            // No updates staged for installation: retry without the flag.
            rc = Native.InitiateShutdownW(null, message, 0, flags & ~Native.SHUTDOWN_INSTALL_UPDATES, reason);
            if (rc == 0)
            {
                return (true, null);
            }
        }

        return (false, new Win32Exception((int)rc).Message + $" (0x{rc:X})");
    }

    private static void EnableShutdownPrivilege()
    {
        if (!Native.OpenProcessToken(Native.GetCurrentProcess(), Native.TOKEN_ADJUST_PRIVILEGES | Native.TOKEN_QUERY, out var token))
        {
            return;
        }

        try
        {
            if (Native.LookupPrivilegeValueW(null, "SeShutdownPrivilege", out var luid))
            {
                var tp = new Native.TOKEN_PRIVILEGES { PrivilegeCount = 1, Luid = luid, Attributes = Native.SE_PRIVILEGE_ENABLED };
                Native.AdjustTokenPrivileges(token, false, ref tp, 0, IntPtr.Zero, IntPtr.Zero);
            }
        }
        finally
        {
            Native.CloseHandle(token);
        }
    }
}

/// <summary>Pending restart signals. Reliable: Windows Update Agent ISystemInformation.RebootRequired and the Component Based
/// Servicing RebootPending key. Heuristic only (logged, never decisive): PendingFileRenameOperations.</summary>
internal static class PendingRestartDetector
{
    public static PendingRestartInfo Detect(Action<string> log)
    {
        var sources = new List<string>();
        var heuristics = new List<string>();
        try
        {
            var type = Type.GetTypeFromProgID("Microsoft.Update.SystemInfo");
            if (type is not null)
            {
                var obj = Activator.CreateInstance(type);
                try
                {
                    if (obj is not null && type.InvokeMember("RebootRequired", System.Reflection.BindingFlags.GetProperty, null, obj, null) is true)
                    {
                        sources.Add("WindowsUpdateAgent");
                    }
                }
                finally
                {
                    if (obj is not null && Marshal.IsComObject(obj))
                    {
                        Marshal.FinalReleaseComObject(obj);
                    }
                }
            }
        }
        catch (Exception ex) when (ex is COMException or System.Reflection.TargetInvocationException or UnauthorizedAccessException)
        {
            log("Windows Update Agent query failed: " + ex.Message);
        }

        using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using (var wu = hklm.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired"))
        {
            if (wu is not null)
            {
                sources.Add("WindowsUpdateRebootRequiredKey");
            }
        }

        using (var cbs = hklm.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending"))
        {
            if (cbs is not null)
            {
                sources.Add("ComponentBasedServicing");
            }
        }

        using (var sm = hklm.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager"))
        {
            if (sm?.GetValue("PendingFileRenameOperations") is string[] { Length: > 0 })
            {
                heuristics.Add("PendingFileRenameOperations");
            }
        }

        return new PendingRestartInfo(sources.Count > 0, sources, heuristics);
    }
}

internal static class HostSignals
{
    public static (bool OnBattery, int? Percent) Power()
    {
        if (!Native.GetSystemPowerStatus(out var s))
        {
            return (false, null);
        }

        var onBattery = s.ACLineStatus == 0;
        int? pct = s.BatteryLifePercent is <= 100 ? s.BatteryLifePercent : null;
        return (onBattery, pct);
    }

    public static IReadOnlyCollection<string> ProcessNames()
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in Process.GetProcesses())
        {
            using (p)
            {
                try
                {
                    set.Add(p.ProcessName);
                }
                catch (InvalidOperationException)
                {
                }
            }
        }

        return set;
    }

    /// <summary>Windows Installer holds the Global\_MSIExecute mutex while an installation transaction runs.</summary>
    public static bool WindowsInstallerBusy()
    {
        try
        {
            if (Mutex.TryOpenExisting(@"Global\_MSIExecute", out var m))
            {
                m.Dispose();
                return true;
            }
        }
        catch (UnauthorizedAccessException)
        {
            return true;
        }

        return false;
    }
}
