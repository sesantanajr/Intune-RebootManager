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

/// <summary>Reports that something under HKLM\SOFTWARE\Policies has changed (the product key may not exist yet). What is written while a
/// change is handled is reported too.</summary>
internal sealed class PolicyChangeWatcher(Action changed, Action<string> log, Func<RegistryKey?>? open = null, TimeSpan? pause = null) : IDisposable
{
    private readonly CancellationTokenSource _cts = new();

    public void Start() => _ = Task.Run(Loop);

    private async Task Loop()
    {
        var noticed = false;
        while (!_cts.IsCancellationRequested)
        {
            try
            {
                using var key = (open ?? OpenPolicies)();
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

                if (noticed)
                {
                    noticed = false;
                    changed(); // only now: Windows reports what is written from here on
                }

                await Task.Run(() => WaitHandle.WaitAny([evt, _cts.Token.WaitHandle]), _cts.Token).ConfigureAwait(false);
                if (_cts.IsCancellationRequested)
                {
                    return;
                }

                noticed = true;
                await Task.Delay(pause ?? TimeSpan.FromSeconds(3), _cts.Token).ConfigureAwait(false); // Group Policy writes many values at once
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

    private static RegistryKey? OpenPolicies()
    {
        using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        return hklm.OpenSubKey(@"SOFTWARE\Policies", writable: false);
    }
}

internal static class SystemClock
{
    public static long BiasedMs => Environment.TickCount64;

    public static long UnbiasedMs => Native.QueryUnbiasedInterruptTime(out var t) ? (long)(t / 10_000) : Environment.TickCount64;

    public static bool ShuttingDown => Native.GetSystemMetrics(Native.SM_SHUTTINGDOWN) != 0;
}

/// <summary>Identity of the running kernel: a value in a volatile registry key, which Windows discards when the kernel stops. It survives
/// sleep, hibernation and Fast Startup, which keep the kernel, and it does not depend on any clock.</summary>
internal static class KernelSession
{
    private const string SubKey = "KernelSession";
    private const string IdValue = "Id";
    private static string? _id;

    /// <summary>Null when the registry cannot be used: the engine then relies on the clocks.</summary>
    public static string? Id(Action<string> log)
    {
        if (_id is null)
        {
            try
            {
                using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
                _id = ReadOrCreate(hklm, ProductPaths.ProductRegistryKey);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                log("The identity of the kernel session is not available: " + ex.Message);
            }
        }

        return _id;
    }

    internal static string ReadOrCreate(RegistryKey root, string productKey)
    {
        root.CreateSubKey(productKey)!.Dispose(); // the missing parents of a volatile key would be created volatile as well
        using var key = root.CreateSubKey(productKey + "\\" + SubKey, RegistryKeyPermissionCheck.ReadWriteSubTree, RegistryOptions.Volatile)!;
        if (key.GetValue(IdValue) is string existing && Guid.TryParse(existing, out _))
        {
            return existing;
        }

        var id = Guid.NewGuid().ToString();
        key.SetValue(IdValue, id);
        return id;
    }
}

/// <summary>Reads the shutdown and boot events of the System log, from the newest back to the start of the previous kernel, and lets
/// <see cref="BootEvidence"/> interpret them. Kernel-Boot 27 and Kernel-Power 109 are not formally documented by Microsoft: when they are
/// absent, a Fast Startup boot is not recognized and the text of User32 1074 is used, which are the conservative outcomes.</summary>
internal sealed class BootInspector(Action<string> log, string logName = "System")
{
    private const string Query =
        "*[System[(Provider[@Name='Microsoft-Windows-Kernel-General'] and EventID=12)" +
        " or (Provider[@Name='Microsoft-Windows-Kernel-Boot'] and EventID=27)" +
        " or (Provider[@Name='Microsoft-Windows-Kernel-Power'] and (EventID=41 or EventID=109))" +
        " or (Provider[@Name='EventLog'] and EventID=6008)" +
        " or (Provider[@Name='User32'] and EventID=1074)]]";

    public BootObservation Observe(DateTime kernelBootUtc)
    {
        try
        {
            return BootEvidence.Classify(Records(), kernelBootUtc);
        }
        catch (Exception ex) when (ex is EventLogException or UnauthorizedAccessException or InvalidOperationException or IOException)
        {
            log("Boot events could not be read: " + ex.Message);
            return new BootObservation { Available = false };
        }
    }

    private IEnumerable<BootRecord> Records()
    {
        using var reader = new EventLogReader(new EventLogQuery(logName, PathType.LogName, Query) { ReverseDirection = true });
        while (reader.ReadEvent() is { } record)
        {
            using (record)
            {
                var utc = record.TimeCreated?.ToUniversalTime() ?? DateTime.MinValue;
                switch (record.Id)
                {
                    case 12:
                        yield return new BootRecord(BootRecordKind.KernelStart, utc);
                        break;
                    case 27:
                        yield return new BootRecord(BootRecordKind.KernelBootType, utc, Number(record));
                        break;
                    case 41 or 6008:
                        yield return new BootRecord(BootRecordKind.UnexpectedShutdown, utc);
                        break;
                    case 109:
                        yield return new BootRecord(BootRecordKind.ShutdownTransition, utc, Number(record));
                        break;
                    case 1074:
                        yield return new BootRecord(BootRecordKind.ShutdownRequested, utc, 0, record.Properties.Count > 4 ? record.Properties[4].Value as string ?? "" : "");
                        break;
                }
            }
        }
    }

    private static int Number(EventRecord record)
    {
        try
        {
            return record.Properties.Count > 0 ? Convert.ToInt32(record.Properties[0].Value, CultureInfo.InvariantCulture) : -1;
        }
        catch (Exception ex) when (ex is FormatException or InvalidCastException or OverflowException)
        {
            return -1;
        }
    }
}

/// <param name="Sessions">Sessions with a signed-in user.</param>
/// <param name="Complete">False when Windows did not answer every question: somebody else may be signed in.</param>
internal sealed record SessionList(IReadOnlyList<SessionInfo> Sessions, bool Complete);

/// <summary>Interactive sessions through the documented WTS API.</summary>
internal static class WtsSessions
{
    public static SessionList Enumerate()
    {
        var list = new List<SessionInfo>();
        if (!Native.WTSEnumerateSessionsW(IntPtr.Zero, 0, 1, out var buffer, out var count))
        {
            return new SessionList(list, false);
        }

        var complete = true;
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

                var user = UserName(info.SessionId);
                complete &= user is not null;
                if (string.IsNullOrEmpty(user))
                {
                    continue;
                }

                var domain = QueryString(info.SessionId, Native.WTS_INFO_CLASS.WTSDomainName);
                var protocol = QueryShort(info.SessionId, Native.WTS_INFO_CLASS.WTSClientProtocolType);
                list.Add(new SessionInfo(info.SessionId, string.IsNullOrEmpty(domain) ? user! : domain + "\\" + user, info.SessionId == console,
                    protocol == 2, IsLocked(info.SessionId), info.State == Native.WTS_CONNECTSTATE_CLASS.WTSActive));
            }
        }
        finally
        {
            Native.WTSFreeMemory(buffer);
        }

        return new SessionList(list, complete);
    }

    /// <summary>Empty when nobody is signed in to the session, null when Windows does not tell.</summary>
    internal static string? UserName(int session) => QueryString(session, Native.WTS_INFO_CLASS.WTSUserName);

    /// <summary>Message box that Windows shows in the session, without a program of this product. It closes by itself.</summary>
    public static bool ShowMessage(int session, string title, string text, TimeSpan visible) =>
        Native.WTSSendMessageW(IntPtr.Zero, session, title, title.Length * 2, text, text.Length * 2, Native.MB_ICONWARNING | Native.MB_SETFOREGROUND | Native.MB_TOPMOST,
            (int)Math.Max(1, visible.TotalSeconds), out _, wait: false);

    private static string? QueryString(int session, Native.WTS_INFO_CLASS cls)
    {
        if (!Native.WTSQuerySessionInformationW(IntPtr.Zero, session, cls, out var buf, out _))
        {
            return null;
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

/// <summary>Makes the calls of <see cref="RestartPlan"/> with a zero grace period: the countdown already ran in the user interface, so there
/// is no pending shutdown that would need AbortSystemShutdown. The solution never cancels a shutdown started by anything else.</summary>
internal static class RestartExecutor
{
    private const uint Reason = Native.SHTDN_REASON_MAJOR_OTHER | Native.SHTDN_REASON_MINOR_OTHER | Native.SHTDN_REASON_FLAG_PLANNED;

    /// <param name="request">What the engine authorized.</param>
    /// <param name="message">Recorded by Windows in the event log.</param>
    /// <param name="sessionId">Session of the user on whose behalf applications are asked to close, or null when nobody is signed in.</param>
    public static RestartOutcome Restart(RestartRequest request, string message, int? sessionId)
    {
        EnableShutdownPrivilege();
        var user = sessionId is int id ? OpenUserToken(id) : IntPtr.Zero;
        try
        {
            return RestartPlan.Execute(request, user != IntPtr.Zero, step => step.Caller == RestartCaller.Service ? Call(step, message) : CallAs(user, step, message));
        }
        finally
        {
            if (user != IntPtr.Zero)
            {
                Native.CloseHandle(user);
            }
        }
    }

    private static int Call(RestartStep step, string message)
    {
        if (step.Api == RestartApi.InitiateSystemShutdown)
        {
            return Native.InitiateSystemShutdownExW(null, message, 0, step.Force, true, Reason) ? 0 : Marshal.GetLastWin32Error();
        }

        var flags = Native.SHUTDOWN_RESTART;
        flags |= step.Force ? Native.SHUTDOWN_FORCE_OTHERS | Native.SHUTDOWN_FORCE_SELF : 0;
        flags |= step.InstallUpdates ? Native.SHUTDOWN_INSTALL_UPDATES : 0;
        flags |= step.ReopenApps ? Native.SHUTDOWN_RESTARTAPPS : 0;
        flags |= step.ReplaceScheduledShutdown ? Native.SHUTDOWN_GRACE_OVERRIDE : 0;
        return (int)Native.InitiateShutdownW(null, message, 0, flags, Reason);
    }

    private static int CallAs(IntPtr user, RestartStep step, string message)
    {
        if (!Native.ImpersonateLoggedOnUser(user))
        {
            return Marshal.GetLastWin32Error();
        }

        try
        {
            return Call(step, message);
        }
        finally
        {
            if (!Native.RevertToSelf())
            {
                Environment.FailFast("The service could not return to its own identity.");
            }
        }
    }

    /// <summary>Impersonation token of the user with the shutdown privilege enabled, or zero when it cannot be obtained.</summary>
    private static IntPtr OpenUserToken(int sessionId)
    {
        if (!Native.WTSQueryUserToken(sessionId, out var token))
        {
            return IntPtr.Zero;
        }

        try
        {
            if (!Native.DuplicateTokenEx(token, Native.TOKEN_ALL_ACCESS, IntPtr.Zero, 2 /* SecurityImpersonation */, 2 /* TokenImpersonation */, out var copy))
            {
                return IntPtr.Zero;
            }

            EnableShutdownPrivilege(copy); // users who do not hold it are refused with error 5 and the service makes the call
            return copy;
        }
        finally
        {
            Native.CloseHandle(token);
        }
    }

    private static void EnableShutdownPrivilege()
    {
        if (Native.OpenProcessToken(Native.GetCurrentProcess(), Native.TOKEN_ADJUST_PRIVILEGES | Native.TOKEN_QUERY, out var token))
        {
            EnableShutdownPrivilege(token);
            Native.CloseHandle(token);
        }
    }

    private static void EnableShutdownPrivilege(IntPtr token)
    {
        if (Native.LookupPrivilegeValueW(null, "SeShutdownPrivilege", out var luid))
        {
            var tp = new Native.TOKEN_PRIVILEGES { PrivilegeCount = 1, Luid = luid, Attributes = Native.SE_PRIVILEGE_ENABLED };
            Native.AdjustTokenPrivileges(token, false, ref tp, 0, IntPtr.Zero, IntPtr.Zero);
        }
    }
}

/// <summary>Pending restart signals. Reliable: Windows Update Agent ISystemInformation.RebootRequired and the Component Based
/// Servicing RebootPending key. Heuristic only (logged, never decisive): PendingFileRenameOperations.</summary>
internal static class PendingRestartDetector
{
    public static PendingRestartInfo Detect(Action<string> log, Func<bool>? windowsUpdateAgent = null)
    {
        var sources = new List<string>();
        var heuristics = new List<string>();
        var answered = true;
        try
        {
            if ((windowsUpdateAgent ?? WindowsUpdateAgent)())
            {
                sources.Add("WindowsUpdateAgent");
            }
        }
        catch (Exception ex)
        {
            // The agent is a component of Windows that can be damaged in any way. The other signs below do not need it.
            answered = false;
            log("Windows Update Agent query failed: " + ex.GetBaseException().Message);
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

        return new PendingRestartInfo(sources.Count > 0, sources, heuristics, Known: answered || sources.Count > 0);
    }

    private static bool WindowsUpdateAgent()
    {
        var type = Type.GetTypeFromProgID("Microsoft.Update.SystemInfo");
        var obj = type is null ? null : Activator.CreateInstance(type);
        try
        {
            return obj is not null && type!.InvokeMember("RebootRequired", System.Reflection.BindingFlags.GetProperty, null, obj, null) is true;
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

    /// <summary>Windows Installer owns the Global\_MSIExecute mutex while an installation transaction runs. The mutex itself stays
    /// around after the transaction, so its existence alone says nothing.</summary>
    public static bool WindowsInstallerBusy() => IsMutexOwned(@"Global\_MSIExecute");

    internal static bool IsMutexOwned(string name)
    {
        try
        {
            if (!Mutex.TryOpenExisting(name, out var mutex))
            {
                return false;
            }

            using (mutex)
            {
                try
                {
                    if (!mutex.WaitOne(0))
                    {
                        return true;
                    }
                }
                catch (AbandonedMutexException)
                {
                    // The owner ended without releasing it: this thread owns it now.
                }

                mutex.ReleaseMutex();
                return false;
            }
        }
        catch (UnauthorizedAccessException)
        {
            return true;
        }
    }
}
