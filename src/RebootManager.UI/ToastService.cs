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
internal sealed class ToastService(Action<string, string> log)
{
    private const string Group = "j365rm";
    private ToastNotifier? _notifier;

    public event Action<string>? Activated;

    public event Action<bool>? Dismissed;

    public void Register(string displayName, string? iconFile)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey($@"Software\Classes\AppUserModelId\{ProductPaths.AppUserModelId}");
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
            _notifier ??= ToastNotificationManager.CreateToastNotifier(ProductPaths.AppUserModelId);
            if (_notifier.Setting != NotificationSetting.Enabled)
            {
                log("Warning", $"Toasts are disabled for this app or by the user ({_notifier.Setting}).");
                return ToastOutcome.Disabled;
            }

            var xml = new XmlDocument();
            xml.LoadXml(BuildXml(t, stage, logoFile, sound, priority, canSnooze, language));
            var toast = new ToastNotification(xml)
            {
                Tag = replace ? "reminder" : "reminder-" + DateTime.UtcNow.Ticks,
                Group = Group,
                Priority = priority is "High" or "Urgent" || stage >= Stage.Critical ? ToastNotificationPriority.High : ToastNotificationPriority.Default,
                ExpirationTime = DateTimeOffset.Now.AddHours(stage == Stage.FinalCountdown ? 1 : 12),
            };
            toast.Activated += (_, args) => Activated?.Invoke((args as ToastActivatedEventArgs)?.Arguments ?? "");
            toast.Dismissed += (_, args) => Dismissed?.Invoke(args.Reason == ToastDismissalReason.UserCanceled);
            toast.Failed += (_, args) => log("Warning", "Toast failed: " + args.ErrorCode?.Message);
            if (replace)
            {
                ToastNotificationManager.History.Clear(ProductPaths.AppUserModelId);
            }

            _notifier.Show(toast);
            return ToastOutcome.Shown;
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or ArgumentException or UnauthorizedAccessException or InvalidOperationException)
        {
            log("Warning", $"Toast could not be shown: {ex.GetType().Name} {ex.Message}");
            return ToastOutcome.Failed;
        }
    }

    public void ClearAll()
    {
        try
        {
            ToastNotificationManager.History.Clear(ProductPaths.AppUserModelId);
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or ArgumentException)
        {
        }
    }

    internal static string BuildXml(ReminderText t, Stage stage, string? logoFile, string sound, string priority, bool canSnooze, string language)
    {
        static string E(string s) => SecurityElement.Escape(s) ?? "";
        var scenario = stage == Stage.FinalCountdown || priority is "High" or "Urgent" ? " scenario=\"reminder\"" : "";
        var sb = new StringBuilder();
        sb.Append("<toast launch=\"action=open\" activationType=\"foreground\" duration=\"long\"").Append(scenario).Append('>');
        sb.Append("<visual><binding template=\"ToastGeneric\">");
        sb.Append("<text>").Append(E(t.ToastTitle)).Append("</text>");
        sb.Append("<text>").Append(E(t.Message)).Append("</text>");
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
            "Alarm" => "<audio src=\"ms-winsoundevent:Notification.Reminder\"/>",
            _ => "<audio src=\"ms-winsoundevent:Notification.Default\"/>",
        });
        sb.Append("</toast>");
        return sb.ToString();
    }
}
