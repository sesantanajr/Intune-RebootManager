using System.Runtime.InteropServices;
using Microsoft.Win32;
using RebootManager.IPC;

namespace RebootManager.UI;

/// <summary>Signals read in the user's session and reported to the service as hints, and only those that the policy uses. Nothing here
/// reads window titles, meeting content, audio or video: only the shell notification state and whether a known meeting app is
/// currently using the microphone (the same flag Windows uses for the microphone privacy indicator).</summary>
internal static class SessionSignals
{
    private static readonly string[] MeetingApps = ["teams", "zoom", "webex", "ciscocollabhost", "atmgr", "msteams", "ms-teams"];

    public static ClientSignals Read(UiPolicyDto policy) => Read(policy, QueryNotificationState, MicrophoneInUseByMeetingApp);

    internal static ClientSignals Read(UiPolicyDto policy, Func<int> notificationState, Func<bool> microphoneInUse)
    {
        // QUNS_PRESENTATION_MODE (4) and QUNS_D3D_FULL_SCREEN (3) / QUNS_BUSY (2, a full-screen app).
        var state = policy.DeferDuringPresentation || policy.DeferDuringFullScreen ? notificationState() : 0;
        return new ClientSignals
        {
            PresentationMode = policy.DeferDuringPresentation && state == 4,
            FullScreen = policy.DeferDuringFullScreen && state is 2 or 3,
            MeetingLikely = policy.DeferDuringMeetings && microphoneInUse(),
        };
    }

    private static int QueryNotificationState()
    {
        try
        {
            return SHQueryUserNotificationState(out var s) == 0 ? s : 0;
        }
        catch (EntryPointNotFoundException)
        {
            return 0;
        }
    }

    /// <summary>Heuristic: under the microphone consent store, an app entry with LastUsedTimeStop = 0 is using the microphone now.</summary>
    internal static bool MicrophoneInUseByMeetingApp()
    {
        try
        {
            using var root = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\microphone");
            if (root is null)
            {
                return false;
            }

            if (AnyActive(root, packaged: true))
            {
                return true;
            }

            using var nonPackaged = root.OpenSubKey("NonPackaged");
            return nonPackaged is not null && AnyActive(nonPackaged, packaged: false);
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or System.IO.IOException)
        {
            return false;
        }
    }

    private static bool AnyActive(RegistryKey parent, bool packaged)
    {
        foreach (var name in parent.GetSubKeyNames())
        {
            if (packaged && name == "NonPackaged")
            {
                continue;
            }

            var lower = name.ToLowerInvariant();
            if (!MeetingApps.Any(a => lower.Contains(a)))
            {
                continue;
            }

            using var app = parent.OpenSubKey(name);
            if (app?.GetValue("LastUsedTimeStop") is long stop && stop == 0 && app.GetValue("LastUsedTimeStart") is long start && start > 0)
            {
                return true;
            }
        }

        return false;
    }

    [DllImport("shell32.dll")]
    private static extern int SHQueryUserNotificationState(out int state);
}
