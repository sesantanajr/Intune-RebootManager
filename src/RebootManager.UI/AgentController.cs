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
    private readonly Application _app;
    private readonly CancellationTokenSource _cts = new();
    private readonly ToastService _toasts;
    private readonly TrayIcon _tray;
    private readonly DispatcherTimer _signals = new() { Interval = TimeSpan.FromSeconds(60) };
    private readonly DispatcherTimer _restore = new() { Interval = TimeSpan.FromMinutes(1) };
    private StatusDto? _status;
    private StatusDto? _toastFor; // what the toast on the screen says
    private TimeSpan _skew;
    private ReminderWindow? _window;
    private long _lastNotifiedSeq = -1;
    private long _pendingSeq = -1;
    private ClientSignals? _lastSignals;
    private DateTime _lastSignalSentUtc = DateTime.MinValue;
    private string _language = UiText.English;
    private (string Name, string? Icon) _registered;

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
        _toasts.Failed += () => _app.Dispatcher.InvokeAsync(OnToastFailed);
        _tray = new TrayIcon(() => ShowWindow(userOpened: true), () => ShowWindow(userOpened: true, confirmRestart: true));
        _signals.Tick += (_, _) => _ = SendSignalsAsync(force: false);
        _restore.Tick += (_, _) => KeepFinalCountdownVisible();
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
    }

    public void Start()
    {
        _signals.Start();
        _restore.Start();
        _ = Task.Run(PollAsync);
    }

    /// <summary>Last message of an agent that is about to end because of an unexpected error.</summary>
    public void ReportCrash(Exception ex) =>
        Fire(new IpcRequest { Command = IpcCommand.Log, LogLevel = "Error", LogMessage = Shorten("Agent ends after an unexpected error: " + ex) }).Wait(TimeSpan.FromSeconds(3));

    public void Dispose()
    {
        SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
        _cts.Cancel();
        _tray.Dispose();
        _cts.Dispose();
    }

    // ---------------------------------------------------------------- service loop

    private async Task PollAsync()
    {
        var poller = new StatusPoller((request, timeout, ct) => PipeClient.SendAsync(request, timeout, ct), async status =>
        {
            await _app.Dispatcher.InvokeAsync(() => OnStatus(status));
            return !status.AgentShouldExit;
        })
        {
            Unexpected = ex => Log("Error", $"Agent error, trying again: {ex.GetType().Name} {ex.Message}"),
        };
        await poller.RunAsync(_cts.Token).ConfigureAwait(false);
        if (!_cts.IsCancellationRequested)
        {
            // The service starts the agent again when it is needed.
            await _app.Dispatcher.InvokeAsync(Exit);
        }
    }

    private void OnStatus(StatusDto s)
    {
        var first = _status is null;
        _status = s;
        _skew = s.NowUtc - DateTime.UtcNow;
        _language = UiText.ResolveLanguage(s.Ui.Language, CultureInfo.CurrentUICulture);
        var identity = (string.IsNullOrWhiteSpace(s.Ui.ApplicationDisplayName) ? UiText.Get("AppName", _language) : s.Ui.ApplicationDisplayName, s.Ui.LogoFile);
        if (identity != _registered)
        {
            _registered = identity;
            _toasts.Register(identity.Item1, identity.LogoFile);
        }

        if (first)
        {
            _toasts.ClearAll(); // Of an agent that was ended: nobody answers its buttons anymore.
            _ = SendSignalsAsync(force: true);
        }
        else if (_toastFor is { } shown && ToastIsOutdated(shown, s))
        {
            WithdrawToast();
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
            _toastFor = toastShown ? s : null;
            ReportNotification(toastShown ? "Shown" : "Failed", "toast");
            wantDialog |= WindowReplacesToast(ui, outcome);
        }
        else if (!ui.ToastEnabled)
        {
            wantDialog |= WindowReplacesToast(ui, ToastOutcome.Disabled);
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

    /// <summary>Whether something happened that makes a toast wrong: somebody answered the reminder in another way, the final
    /// countdown runs, or there is nothing to remind of anymore.</summary>
    internal static bool ToastIsOutdated(StatusDto shown, StatusDto now) =>
        !now.NotifyThisSession || now.CycleId != shown.CycleId || now.SnoozesUsed != shown.SnoozesUsed || now.SnoozeUntilUtc != shown.SnoozeUntilUtc ||
        now.ScheduledRestartUtc != shown.ScheduledRestartUtc ||
        (Stage(now) == Core.Engine.Stage.FinalCountdown && Stage(shown) != Core.Engine.Stage.FinalCountdown);

    private void WithdrawToast()
    {
        _toastFor = null;
        _toasts.ClearAll();
    }

    /// <summary>Whether the policy lets the window take over from a toast that was not shown.</summary>
    internal static bool WindowReplacesToast(UiPolicyDto ui, ToastOutcome outcome) =>
        ui.DialogEnabled && ui.NotificationMode is "ToastWithDialogFallback" or "ToastOnly" && ui.ToastFallback switch
        {
            "OnFailure" => outcome == ToastOutcome.Failed,
            "OnFailureOrDisabled" => outcome != ToastOutcome.Shown,
            _ => false,
        };

    private void OnToastFailed()
    {
        ReportNotification("Failed", "toast");
        if (_status is { NotifyThisSession: true } s && WindowReplacesToast(s.Ui, ToastOutcome.Failed) && _window is not { IsVisible: true })
        {
            ShowWindow(userOpened: false);
            ReportNotification("Shown", "dialog");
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

        if (userOpened && _toastFor is not null)
        {
            WithdrawToast(); // The window that the user opened says the same.
        }

        _window.Update(s, _skew, _language, startIgnoredTimer: !userOpened);
        _window.Display(activate: userOpened);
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
            _ = SnoozeFromToastAsync();
            return;
        }

        ShowWindow(userOpened: true);
    }

    /// <summary>The toast is gone after the click, so a refused snooze is explained in the window.</summary>
    private async Task SnoozeFromToastAsync()
    {
        var (ok, message) = await SnoozeAsync(null);
        if (!ok)
        {
            ShowWindow(userOpened: true);
            _window?.ShowResult(message);
        }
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

    public Task<(bool Ok, string Message)> CancelScheduleAsync() =>
        ActAsync(new IpcRequest { Command = IpcCommand.CancelSchedule }, "Result.ScheduleCancelled");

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
        else if (ui.SupportEmail.Length > 0 && ui.SupportEmail.Contains('@') && !ui.SupportEmail.Any(char.IsWhiteSpace))
        {
            target = "mailto:" + Uri.EscapeDataString(ui.SupportEmail).Replace("%40", "@");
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

            return (response.Ok, Describe(response, successKey, _language));
        }
        catch (Exception ex) when (PipeClient.IsConnectionFailure(ex) || ex is ObjectDisposedException)
        {
            return (false, UiText.Get("Error.Service", _language));
        }
    }

    /// <summary>Answer of the service in the user's language. The messages of the service itself are written for its log.</summary>
    internal static string Describe(IpcResponse response, string successKey, string language)
    {
        if (response.Ok)
        {
            return UiText.Get(successKey, language);
        }

        var key = "Rejected." + response.Code;
        return UiText.Format(UiText.Keys.Contains(key) ? key : "Result.Rejected", language, response.Message);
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
        _ = Fire(new IpcRequest { Command = IpcCommand.Log, LogLevel = level, LogMessage = Shorten(message) });

    private static string Shorten(string message) => message.Length > 2000 ? message[..2000] : message;

    private async Task Fire(IpcRequest request)
    {
        try
        {
            await PipeClient.SendAsync(request, TimeSpan.FromSeconds(10), _cts.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (PipeClient.IsConnectionFailure(ex) || ex is ObjectDisposedException)
        {
            Debug.WriteLine(ex.Message);
        }
    }
}
