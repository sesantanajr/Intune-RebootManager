using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using RebootManager.Core.Engine;
using RebootManager.Core.Localization;
using RebootManager.IPC;

namespace RebootManager.UI;

/// <summary>Shows the reminder with sample data and no connection to the service. Buttons only print what would happen.
/// With --screenshot the window content is rendered to a PNG (used for the documentation images) and the process exits.</summary>
internal static class PreviewMode
{
    public static void Run(Stage stage, bool scheduled, string? language, string? theme, string? screenshot)
    {
        var lang = language ?? UiText.ResolveLanguage("Auto", CultureInfo.CurrentUICulture);
        var status = SampleStatus(stage, DateTime.UtcNow);
        var ui = status.Ui with { ThemeMode = theme is "Light" or "Dark" ? theme : status.Ui.ThemeMode };
        status = status with
        {
            Ui = ui,
            ScheduledRestartUtc = scheduled ? DateTime.Today.AddDays(1).AddHours(8).ToUniversalTime() : null,
            CanCancelSchedule = scheduled,
        };
        var window = new ReminderWindow(new PreviewActions(lang), preview: true) { OffScreen = screenshot is not null };
        window.Closed += (_, _) => Application.Current.Shutdown(0);
        window.Update(status, TimeSpan.Zero, lang, startIgnoredTimer: false);
        window.Display(activate: screenshot is null);
        if (screenshot is null)
        {
            return;
        }

        window.Dispatcher.InvokeAsync(() =>
        {
            var exit = 0;
            try
            {
                Save(window.ContentRoot, screenshot, scale: 2.0);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                Console.Error.WriteLine("Screenshot failed: " + ex.Message);
                exit = 1;
            }

            Application.Current.Shutdown(exit);
        }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
    }

    private static void Save(FrameworkElement element, string path, double scale)
    {
        element.UpdateLayout();
        var width = (int)Math.Ceiling(element.ActualWidth * scale);
        var height = (int)Math.Ceiling(element.ActualHeight * scale);
        var bitmap = new RenderTargetBitmap(width, height, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle((Brush)Application.Current.Resources["Bg"], null, new Rect(0, 0, element.ActualWidth, element.ActualHeight));
            dc.DrawRectangle(new VisualBrush(element), null, new Rect(0, 0, element.ActualWidth, element.ActualHeight));
        }

        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        var dir = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        using var file = File.Create(path);
        encoder.Save(file);
    }

    internal static StatusDto SampleStatus(Stage stage, DateTime now)
    {
        var uptimeHours = stage switch
        {
            Stage.Normal => 121,
            Stage.Warning => 150,
            Stage.Critical => 166,
            _ => 168,
        };
        var boot = now.AddHours(-uptimeHours);
        var deadline = boot.AddHours(168);
        var used = stage switch { Stage.Normal => 0, Stage.Warning => 2, Stage.Critical => 4, _ => 5 };
        return new StatusDto
        {
            State = stage == Stage.FinalCountdown ? nameof(EngineState.FinalWarning) : nameof(EngineState.Warning),
            Mode = nameof(EffectiveMode.MandatoryRestart),
            Stage = stage.ToString(),
            NotifyThisSession = true,
            NowUtc = now,
            UptimeMs = (long)TimeSpan.FromHours(uptimeHours).TotalMilliseconds,
            LastBootUtc = boot,
            DeadlineUtc = stage == Stage.FinalCountdown ? now.AddMinutes(12).AddSeconds(30) : deadline,
            CountdownEndsUtc = stage == Stage.FinalCountdown ? now.AddMinutes(12).AddSeconds(30) : null,
            SnoozesUsed = used,
            SnoozesRemaining = 5 - used,
            NextSnoozeMinutes = stage switch { Stage.Normal => 480, Stage.Warning => 120, Stage.Critical => 30, _ => null },
            SnoozeOptionsMinutes = stage switch { Stage.Normal => [480], Stage.Warning => [120], Stage.Critical => [30], _ => [] },
            CanSnooze = stage != Stage.FinalCountdown,
            CanSchedule = stage is Stage.Normal or Stage.Warning,
            CanRestartNow = true,
            PendingUpdateRestart = stage is Stage.Warning or Stage.Critical,
            ProgressPercent = uptimeHours * 100.0 / 168,
            Ui = new UiPolicyDto
            {
                CompanyName = "Jornada 365",
                DepartmentName = "IT Service Desk",
                ApplicationDisplayName = "Reboot Manager",
                SupportUrl = "https://jornada365.cloud",
                SupportPhone = "+1 425 555 0100",
                FinalCountdownVisibility = "AllowMinimize",
            },
        };
    }

    private sealed class PreviewActions(string language) : IReminderActions
    {
        private static Task<(bool, string)> Done(string text) => Task.FromResult((true, text));

        public Task<(bool Ok, string Message)> SnoozeAsync(int? minutes) =>
            Done($"{UiText.Get("Result.Snoozed", language)} ({UiText.Get("Label.Preview", language)})");

        public Task<(bool Ok, string Message)> RestartNowAsync() =>
            Done(UiText.Get("Label.Preview", language));

        public Task<(bool Ok, string Message)> ScheduleAsync(DateTime utc) =>
            Done($"{UiText.Get("Result.Scheduled", language)} ({UiText.Get("Label.Preview", language)})");

        public Task<(bool Ok, string Message)> CancelScheduleAsync() =>
            Done(UiText.Get("Label.Preview", language));

        public void ReportClosed()
        {
        }

        public void ReportIgnored()
        {
        }

        public void OpenSupport()
        {
        }
    }
}
