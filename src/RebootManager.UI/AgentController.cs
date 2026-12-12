using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Media;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using RebootManager.Core.Engine;
using RebootManager.Core.Localization;
using RebootManager.IPC;

namespace RebootManager.UI;

/// <summary>Runs in the user's session. Long-polls the service for status changes, shows toasts and the reminder window when the
/// service asks for a notification, reports what happened and forwards the user's choices. All decisions are taken by the service:
/// the agent cannot extend the cycle or restart the computer by itself.</summary>
internal sealed class AgentController : IReminderActions, IDisposable
{
    private static readonly TimeSpan ResponseTimeout = TimeSpan.FromSeconds(35);
    private static readonly TimeSpan MaxServiceOutage = TimeSpan.FromMinutes(10);

    private readonly Application _app;
    private readonly CancellationTokenSource _cts = new();
    private readonly ToastService _toasts;
    private readonly TrayIcon _tray;
    private readonly DispatcherTimer _signals = new() { Interval = TimeSpan.FromSeconds(60) };
    private readonly DispatcherTimer _restore = new() { Interval = TimeSpan.FromMinutes(1) };
    private StatusDto? _status;
    private TimeSpan _skew;
    private ReminderWindow? _window;
    private long _lastNotifiedSeq = -1;
    private long _pendingSeq = -1;
    private ClientSignals? _lastSignals;
    private DateTime _lastSignalSentUtc = DateTime.MinValue;
    private string _language = UiText.English;

    public AgentController(Application app)
    {
        _app = app;
        _toasts = new ToastService(Log);
        _toasts.Activated += a => _app.Dispatcher.InvokeAsync(() => OnToastActivated(a));
        _toasts.Dismissed += byUser => _app.Dispatcher.InvokeAsync(() =>
        {
            if (byUser)
            {
                ReportNotification("Closed", "toast");
            }
        });
        _tray = new TrayIcon(() => ShowWindow(userOpened: true), () => ShowWindow(userOpened: true, confirmRestart: true));
        _signals.Tick += (_, _) => _ = SendSignalsAsync(force: false);
        _restore.Tick += (_, _) => KeepFinalCountdownVisible();
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
    }

    public void Start()
    {
        _signals.Start();
        _restore.Start();
        _ = Task.Run(() => LoopAsync(_cts.Token));
    }

    public void Dispose()
    {
        SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
        _cts.Cancel();
        _tray.Dispose();
        _cts.Dispose();
    }

    // ---------------------------------------------------------------- service loop

    private async Task LoopAsync(CancellationToken ct)
    {
        long version = -1;
        var lastContact = DateTime.UtcNow;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var request = version < 0
                    ? new IpcRequest { Command = IpcCommand.GetStatus }
                    : new IpcRequest { Command = IpcCommand.WaitForUpdate, LastSeq = version };
                var response = await PipeClient.SendAsync(request, ResponseTimeout, ct).ConfigureAwait(false);
                lastContact = DateTime.UtcNow;
                if (response.Status is { } status)
                {
                    version = status.StatusVersion;
                    await _app.Dispatcher.InvokeAsync(() => OnStatus(status));
                    if (status.AgentShouldExit)
                    {
                        await _app.Dispatcher.InvokeAsync(Exit);
                        return;
                    }
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex) when (ex is IOException or TimeoutException or UnauthorizedAccessException or InvalidDataException or OperationCanceledException or System.Text.Json.JsonException)
            {
                if (DateTime.UtcNow - lastContact > MaxServiceOutage)
                {
                    // The service starts the agent again when needed.
                    await _app.Dispatcher.InvokeAsync(Exit);
                    return;
                }

                version = -1;
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(15), ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }
    }

    private void OnStatus(StatusDto s)
    {
        var first = _status is null;
        _status = s;
        _skew = s.NowUtc - DateTime.UtcNow;
        _language = UiText.ResolveLanguage(s.Ui.Language, CultureInfo.CurrentUICulture);
        if (first)
        {
            _toasts.Register(string.IsNullOrWhiteSpace(s.Ui.ApplicationDisplayName) ? UiText.Get("AppName", _language) : s.Ui.ApplicationDisplayName, s.Ui.LogoFile);
            _ = SendSignalsAsync(force: true);
        }

        var stage = Stage(s);
        var text = ReminderText.Build(s, DateTime.UtcNow + _skew, _language, TimeZoneInfo.Local);
        _tray.Update(s.NotifyThisSession && stage != Core.Engine.Stage.None, UiText.Format("Tray.Tooltip", _language, text.AppName),
            UiText.Get("Tray.Open", _language), UiText.Get("Tray.RestartNow", _language), s.CanRestartNow, s.Ui.IconFile);
        if (_window is { IsVisible: true })
        {
            _window.Update(s, _skew, _language, startIgnoredTimer: false);
        }

        if (s.NotifyThisSession && s.NotificationSeq > _lastNotifiedSeq)
        {
            _pendingSeq = s.NotificationSeq;
        }

        TryNotify();
    }

    /// <summary>Shows the pending notification unless a presentation, full-screen app or meeting asks to wait (never in the final
    /// countdown or the critical stage). Postponed notifications are retried when the signals change.</summary>
    private void TryNotify()
    {
        if (_status is not { } s || _pendingSeq <= _lastNotifiedSeq)
        {
            return;
        }

        var stage = Stage(s);
        if (stage < Core.Engine.Stage.Critical)
        {
            var signals = SessionSignals.Read();
            var busy = (s.Ui.DeferDuringPresentation && signals.PresentationMode) || (s.Ui.DeferDuringFullScreen && signals.FullScreen) ||
                       (s.Ui.DeferDuringMeetings && signals.MeetingLikely);
            if (busy)
            {
                Log("Information", "Reminder held in this session: presentation, full-screen app or meeting in progress.");
                return;
            }
        }

        _lastNotifiedSeq = _pendingSeq;
        Notify(s, stage);
    }

    private void Notify(StatusDto s, Stage stage)
    {
        var ui = s.Ui;
        var text = ReminderText.Build(s, DateTime.UtcNow + _skew, _language, TimeZoneInfo.Local);
        var toastModes = ui.NotificationMode is "ToastOnly" or "ToastAndDialog" or "ToastWithDialogFallback";
        // The final countdown always opens the window (a restart is minutes away), even when DialogEnabled is off.
        var wantDialog = stage == Core.Engine.Stage.FinalCountdown
            || (ui.DialogEnabled && ui.NotificationMode is "DialogOnly" or "ToastAndDialog");
        var toastShown = false;

        if (ui.ToastEnabled && toastModes && !(wantDialog && ui.PreventDuplicateNotifications && ui.NotificationMode != "ToastAndDialog"))
        {
            var outcome = _toasts.Show(text, stage, ui.LogoFile, ui.NotificationSound, ui.NotificationPriority, s.CanSnooze, ui.PreventDuplicateNotifications, _language);
            toastShown = outcome == ToastOutcome.Shown;
            ReportNotification(toastShown ? "Shown" : "Failed", "toast");
            var fallback = ui.ToastFallback switch
            {
                "OnFailure" => outcome == ToastOutcome.Failed,
                "OnFailureOrDisabled" => outcome != ToastOutcome.Shown,
                _ => false,
            };
            wantDialog |= ui.DialogEnabled && fallback && ui.NotificationMode is "ToastWithDialogFallback" or "ToastOnly";
        }
        else if (!ui.ToastEnabled && ui.ToastFallback == "OnFailureOrDisabled" && ui.NotificationMode is "ToastWithDialogFallback" or "ToastOnly")
        {
            // Toasts disabled by policy: "OnFailureOrDisabled" means the window takes over.
            wantDialog |= ui.DialogEnabled;
        }

        if (wantDialog)
        {
            if (ui.PreventDuplicateNotifications && toastShown && ui.NotificationMode != "ToastAndDialog")
            {
                return;
            }

            ShowWindow(userOpened: false);
            ReportNotification("Shown", "dialog");
            PlaySound(ui.NotificationSound, stage);
        }
        else if (!toastShown)
        {
            Log("Warning", "No notification channel is available (toast and dialog disabled or failed). The reminder is in the notification area icon only.");
            ReportNotification("Failed", "tray");
        }
    }

    private void ShowWindow(bool userOpened, bool confirmRestart = false)
    {
        if (_status is not { } s)
        {
            return;
        }

        if (_window is null || !_window.IsLoaded)
        {
            _window = new ReminderWindow(this, preview: false);
            _window.Closed += (_, _) => _window = null;
        }

        _window.Update(s, _skew, _language, startIgnoredTimer: !userOpened);
        _window.Show();
        if (_window.WindowState == WindowState.Minimized)
        {
            _window.WindowState = WindowState.Normal;
        }

        // Bring to front without stealing input focus from the app the user is typing in, unless the user opened it.
        if (userOpened)
        {
            _window.Activate();
        }
        else
        {
            _window.Topmost = true;
            _window.Topmost = Stage(s) == Core.Engine.Stage.FinalCountdown && s.Ui.FinalCountdownVisibility == "AlwaysVisible";
        }

        if (confirmRestart && s.CanRestartNow)
        {
            _window.PromptRestart();
        }
    }

    private void KeepFinalCountdownVisible()
    {
        if (_status is not { } s || Stage(s) != Core.Engine.Stage.FinalCountdown || !s.NotifyThisSession || !s.Ui.UiAutoRestore)
        {
            return;
        }

        var allowHidden = s.Ui.FinalCountdownVisibility == "AllowMinimize";
        if (_window is null || !_window.IsVisible || (_window.WindowState == WindowState.Minimized && !allowHidden))
        {
            ShowWindow(userOpened: false);
        }
    }

    private void OnToastActivated(string arguments)
    {
        if (arguments.Contains("action=snooze", StringComparison.Ordinal))
        {
            _ = SnoozeAsync(null);
            return;
        }

        ShowWindow(userOpened: true);
    }

    private static void PlaySound(string sound, Stage stage)
    {
        if (sound == "Silent")
        {
            return;
        }

        (sound == "Alarm" || stage == Core.Engine.Stage.FinalCountdown ? SystemSounds.Exclamation : SystemSounds.Asterisk).Play();
    }

    private void OnUserPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category is UserPreferenceCategory.General or UserPreferenceCategory.Color or UserPreferenceCategory.Accessibility or UserPreferenceCategory.VisualStyle)
        {
            _app.Dispatcher.InvokeAsync(() =>
            {
                if (_status is { } s && _window is { IsVisible: true })
                {
                    _window.Update(s, _skew, _language, startIgnoredTimer: false);
                }
            });
        }
    }

    private void Exit()
    {
        _toasts.ClearAll();
        _window?.CloseByCode();
        _tray.Dispose();
        _app.Shutdown(0);
    }

    private static Stage Stage(StatusDto s) => Enum.TryParse<Stage>(s.Stage, out var st) ? st : Core.Engine.Stage.None;

    // ---------------------------------------------------------------- actions (IReminderActions)

    public Task<(bool Ok, string Message)> SnoozeAsync(int? minutes) =>
        ActAsync(new IpcRequest { Command = IpcCommand.Snooze, SnoozeMinutes = minutes }, "Result.Snoozed");

    public Task<(bool Ok, string Message)> RestartNowAsync() =>
        ActAsync(new IpcRequest { Command = IpcCommand.RestartNow }, "Result.Restarting");

    public Task<(bool Ok, string Message)> ScheduleAsync(DateTime utc) =>
        ActAsync(new IpcRequest { Command = IpcCommand.ScheduleRestart, ScheduleUtc = utc }, "Result.Scheduled");

    public void ReportClosed() => ReportNotification("Closed", "dialog");

    public void ReportIgnored() => ReportNotification("Ignored", "dialog");

    public void OpenSupport()
    {
        var ui = _status?.Ui;
        if (ui is null)
        {
            return;
        }

        string? target = null;
        if (Uri.TryCreate(ui.SupportUrl, UriKind.Absolute, out var url) && url.Scheme == Uri.UriSchemeHttps)
        {
            target = url.AbsoluteUri;
        }
        else if (ui.SupportEmail.Length > 0 && ui.SupportEmail.Contains('@', StringComparison.Ordinal) && !ui.SupportEmail.Any(char.IsWhiteSpace))
        {
            target = "mailto:" + Uri.EscapeDataString(ui.SupportEmail).Replace("%40", "@", StringComparison.Ordinal);
        }

        if (target is null)
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Log("Warning", "Support link could not be opened: " + ex.Message);
        }
    }

    private async Task<(bool Ok, string Message)> ActAsync(IpcRequest request, string successKey)
    {
        try
        {
            var response = await PipeClient.SendAsync(request, TimeSpan.FromSeconds(15), _cts.Token);
            if (response.Status is { } status)
            {
                OnStatus(status);
            }

            return response.Ok
                ? (true, UiText.Get(successKey, _language))
                : (false, UiText.Format("Result.Rejected", _language, response.Message));
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or UnauthorizedAccessException or InvalidDataException or OperationCanceledException)
        {
            return (false, UiText.Get("Error.Service", _language));
        }
    }

    private void ReportNotification(string report, string channel) =>
        _ = Fire(new IpcRequest { Command = IpcCommand.ReportNotification, Report = report, Channel = channel });

    private async Task SendSignalsAsync(bool force)
    {
        var signals = SessionSignals.Read();
        var now = DateTime.UtcNow;
        if (!force && signals == _lastSignals && now - _lastSignalSentUtc < TimeSpan.FromMinutes(2))
        {
            return;
        }

        var changed = signals != _lastSignals;
        _lastSignals = signals;
        _lastSignalSentUtc = now;
        await Fire(new IpcRequest { Command = IpcCommand.ReportSignals, Signals = signals });
        if (changed)
        {
            TryNotify();
        }
    }

    private void Log(string level, string message) =>
        _ = Fire(new IpcRequest { Command = IpcCommand.Log, LogLevel = level, LogMessage = message.Length > 2000 ? message[..2000] : message });

    private async Task Fire(IpcRequest request)
    {
        try
        {
            await PipeClient.SendAsync(request, TimeSpan.FromSeconds(10), _cts.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or UnauthorizedAccessException or InvalidDataException or OperationCanceledException or ObjectDisposedException)
        {
            Debug.WriteLine(ex.Message);
        }
    }
}
