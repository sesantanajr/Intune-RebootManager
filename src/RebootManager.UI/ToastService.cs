using System.IO;
using System.Security;
using System.Text;
using Microsoft.Win32;
using RebootManager.Core.Engine;
using RebootManager.Core.Platform;
using Windows.Data.Xml.Dom;
using Windows.UI.Notifications;

namespace RebootManager.UI;

internal enum ToastOutcome
{
    Shown,
    Disabled,
    Failed,
}

/// <summary>Windows toast notifications for an unpackaged app. The AppUserModelID is registered by the service through a Start menu
/// shortcut and, per user, under HKCU\Software\Classes\AppUserModelId (display name and icon). Toast images must be local files.
/// Windows does not report Focus assist / Do not disturb to apps: in that case the toast goes to the notification center silently.</summary>
internal sealed class ToastService(Action<string, string> log, string appId = ProductPaths.AppUserModelId)
{
    private const string Group = "j365rm";

    /// <summary>Windows 11 build with the "urgent" scenario; older versions ignore the attribute, and the toast would lose "reminder".</summary>
    private static readonly bool UrgentSupported = Environment.OSVersion.Version.Build >= 22546;

    private ToastNotifier? _notifier;
    private ToastNotification? _current;

    public event Action<string>? Activated;

    public event Action<bool>? Dismissed;

    /// <summary>Windows reported, after accepting it, that the toast was not shown.</summary>
    public event Action? Failed;

    /// <summary>Sends the toast to the notification center only.</summary>
    public bool Quiet { get; init; }

    public void Register(string displayName, string? iconFile)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey($@"Software\Classes\AppUserModelId\{appId}");
            key.SetValue("DisplayName", displayName);
            if (!string.IsNullOrEmpty(iconFile) && File.Exists(iconFile))
            {
                key.SetValue("IconUri", iconFile);
            }
            else
            {
                key.DeleteValue("IconUri", throwOnMissingValue: false);
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or SecurityException)
        {
            log("Warning", "Toast registration in HKCU failed: " + ex.Message);
        }
    }

    public ToastOutcome Show(ReminderText t, Stage stage, string? logoFile, string sound, string priority, bool canSnooze, bool replace, string language)
    {
        try
        {
            _notifier ??= ToastNotificationManager.CreateToastNotifier(appId);
            if (IsDisabled(_notifier))
            {
                return ToastOutcome.Disabled;
            }

            var xml = new XmlDocument();
            xml.LoadXml(BuildXml(t, stage, logoFile, sound, priority, canSnooze, language, UrgentSupported));
            var toast = new ToastNotification(xml)
            {
                Tag = replace ? "reminder" : "reminder-" + DateTime.UtcNow.Ticks,
                Group = Group,
                SuppressPopup = Quiet,
                Priority = priority is "High" or "Urgent" || stage >= Stage.Critical ? ToastNotificationPriority.High : ToastNotificationPriority.Default,
                ExpirationTime = DateTimeOffset.Now.AddHours(stage == Stage.FinalCountdown ? 1 : 12),
            };
            toast.Activated += (_, args) => Activated?.Invoke((args as ToastActivatedEventArgs)?.Arguments ?? "");
            toast.Dismissed += (_, args) => Dismissed?.Invoke(args.Reason == ToastDismissalReason.UserCanceled);
            toast.Failed += (_, args) =>
            {
                log("Warning", "Toast failed: " + args.ErrorCode?.Message);
                Failed?.Invoke();
            };
            if (replace)
            {
                ToastNotificationManager.History.Clear(appId);
            }

            _notifier.Show(toast);
            _current = toast; // Without a reference the object may be collected, and its events with it.
            return IsDisabled(_notifier) ? ToastOutcome.Disabled : ToastOutcome.Shown;
        }
        catch (Exception ex)
        {
            // Whatever the reason, the window takes over when the policy allows it.
            _notifier = null;
            log("Warning", $"Toast could not be shown: {ex.GetType().Name} {ex.Message}");
            return ToastOutcome.Failed;
        }
    }

    /// <summary>Before the first toast of a user Windows has no setting for this app and answers "element not found". That is not a
    /// reason to give up: the setting exists once a toast was sent, so it is read again afterwards.</summary>
    private bool IsDisabled(ToastNotifier notifier)
    {
        NotificationSetting setting;
        try
        {
            setting = notifier.Setting;
        }
        catch (Exception)
        {
            return false;
        }

        if (setting == NotificationSetting.Enabled)
        {
            return false;
        }

        log("Warning", $"Toasts are disabled for this app or by the user ({setting}).");
        return true;
    }

    /// <summary>Removes the toasts of this app from the screen and from the notification center.</summary>
    public void ClearAll()
    {
        try
        {
            if (_current is { } toast)
            {
                _current = null;
                _notifier?.Hide(toast);
            }

            ToastNotificationManager.History.Clear(appId);
        }
        catch (Exception ex)
        {
            // Nothing depends on it. Windows answers "element not found" while the user has never received a toast of this app.
            log("Verbose", $"Toasts could not be removed: {ex.GetType().Name} {ex.Message}");
        }
    }

    internal static string BuildXml(ReminderText t, Stage stage, string? logoFile, string sound, string priority, bool canSnooze, string language, bool urgentSupported)
    {
        static string E(string s) => SecurityElement.Escape(s) ?? "";
        var scenario = priority == "Urgent" && urgentSupported ? " scenario=\"urgent\""
            : stage == Stage.FinalCountdown || priority is "High" or "Urgent" ? " scenario=\"reminder\"" : "";
        var sb = new StringBuilder();
        sb.Append("<toast launch=\"action=open\" activationType=\"foreground\" duration=\"long\"").Append(scenario).Append('>');
        sb.Append("<visual><binding template=\"ToastGeneric\">");
        sb.Append("<text>").Append(E(t.ToastTitle)).Append("</text>");
        sb.Append("<text>").Append(E(t.Message)).Append("</text>");
        if (canSnooze && t.LastSnooze.Length > 0)
        {
            sb.Append("<text>").Append(E(t.LastSnooze)).Append("</text>");
        }

        if (t.Company.Length > 0)
        {
            sb.Append("<text placement=\"attribution\">").Append(E(t.Company)).Append("</text>");
        }

        if (!string.IsNullOrEmpty(logoFile) && File.Exists(logoFile))
        {
            sb.Append("<image placement=\"appLogoOverride\" src=\"").Append(E(new Uri(logoFile).AbsoluteUri)).Append("\"/>");
        }

        sb.Append("<progress value=\"").Append((t.Progress / 100).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture))
          .Append("\" valueStringOverride=\"").Append(E(t.Uptime)).Append("\" status=\"").Append(E(t.Deadline)).Append("\"/>");
        sb.Append("</binding></visual><actions>");
        if (canSnooze && stage != Stage.FinalCountdown)
        {
            sb.Append("<action content=\"").Append(E(t.SnoozeLabel)).Append("\" arguments=\"action=snooze\" activationType=\"foreground\"/>");
        }

        sb.Append("<action content=\"").Append(E(Core.Localization.UiText.Get("Button.Open", language))).Append("\" arguments=\"action=open\" activationType=\"foreground\"/>");
        sb.Append("</actions>");
        sb.Append(sound switch
        {
            "Silent" => "<audio silent=\"true\"/>",
            "Alarm" when stage == Stage.FinalCountdown => "<audio src=\"ms-winsoundevent:Notification.Looping.Alarm\" loop=\"true\"/>",
            "Alarm" => "<audio src=\"ms-winsoundevent:Notification.Reminder\"/>",
            _ => "<audio src=\"ms-winsoundevent:Notification.Default\"/>",
        });
        sb.Append("</toast>");
        return sb.ToString();
    }
}
