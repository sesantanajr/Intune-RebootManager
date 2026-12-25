using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using RebootManager.Core.Engine;
using RebootManager.Core.Localization;
using RebootManager.IPC;

namespace RebootManager.UI;

/// <summary>Actions the window asks for. The agent implements them over the pipe; the preview implements them with sample data.</summary>
internal interface IReminderActions
{
    Task<(bool Ok, string Message)> SnoozeAsync(int? minutes);

    Task<(bool Ok, string Message)> RestartNowAsync();

    Task<(bool Ok, string Message)> ScheduleAsync(DateTime utc);

    Task<(bool Ok, string Message)> CancelScheduleAsync();

    void ReportClosed();

    void ReportIgnored();

    void OpenSupport();
}

/// <summary>The reminder dialog. Closing it never grants a snooze; in the final countdown the policy decides whether it can be
/// minimized or closed. It never blocks input to other windows, is never modal for the desktop and does not take the keyboard
/// when it opens by itself.</summary>
public partial class ReminderWindow : Window
{
    private readonly IReminderActions _actions;
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly DispatcherTimer _ignored = new();
    private StatusDto _status = new();
    private TimeSpan _skew;
    private string _language = UiText.English;
    private bool _interacted;
    private bool _closingByCode;
    private string _lastSpoken = "";
    private int _actionCount;

    internal ReminderWindow(IReminderActions actions, bool preview)
    {
        _actions = actions;
        InitializeComponent();
        MarkHeading(TitleText);
        IsPreview = preview;
        _tick.Tick += (_, _) => Refresh();
        _ignored.Tick += (_, _) => OnIgnoredTimeout();
        PreviewKeyDown += OnKey;
        SourceInitialized += (_, _) => Theme.ApplyTitleBar(this);
        Closing += OnClosing;
        Loaded += (_, _) => { if (!OffScreen) { WindowPlacement.Place(this, _status.Ui.DialogPosition); } };
        SizeChanged += (_, _) => { if (IsLoaded && !OffScreen) { WindowPlacement.KeepInside(this); } };
        StateChanged += (_, _) => _interacted = true;
    }

    internal bool IsPreview { get; }

    /// <summary>Keeps the window outside the visible desktop (documentation images and tests).</summary>
    internal bool OffScreen { get; init; }

    /// <summary>Shows the window in front. Only a window that the user asked for (<paramref name="activate"/>) gets the keyboard:
    /// a reminder that appears while somebody is typing must not receive that input.</summary>
    internal void Display(bool activate)
    {
        if (!IsVisible)
        {
            if (OffScreen)
            {
                (Left, Top) = (-32000, -32000);
            }

            ShowActivated = activate;
            Show();
        }

        if (activate)
        {
            WindowState = WindowState.Normal;
            Activate();
        }
        else
        {
            WindowPlacement.BringToFront(this);
        }
    }

    internal Stage CurrentStage => Enum.TryParse<Stage>(_status.Stage, out var s) ? s : Stage.Normal;

    /// <summary>Updates the content from a new status. <paramref name="skew"/> is service time minus local time.</summary>
    internal void Update(StatusDto status, TimeSpan skew, string language, bool startIgnoredTimer)
    {
        var before = _status.State;
        _status = status;
        _skew = skew;
        _language = language;
        Theme.Apply(status.Ui, CurrentStage);
        Theme.ApplyTitleBar(this);
        LoadImages(status.Ui);
        ApplyStageWindowRules();
        Refresh();
        if (before != status.State && status.State == nameof(EngineState.RestartInitiated))
        {
            ShowResult(UiText.Get("Result.Restarting", language));
        }
        else if (before != status.State && before == nameof(EngineState.RestartInitiated))
        {
            ShowResult(UiText.Get("Result.NotRestarted", language));
        }

        _tick.Start();
        if (startIgnoredTimer && status.Ui.IgnoredNotificationTimeoutMinutes > 0 && CurrentStage != Stage.FinalCountdown)
        {
            _interacted = false;
            _ignored.Interval = TimeSpan.FromMinutes(status.Ui.IgnoredNotificationTimeoutMinutes);
            _ignored.Stop();
            _ignored.Start();
        }
    }

    internal void PromptRestart() => OnRestart(this, new RoutedEventArgs());

    internal void CloseByCode()
    {
        _closingByCode = true;
        _tick.Stop();
        _ignored.Stop();
        Close();
    }

    private void Refresh()
    {
        var now = DateTime.UtcNow + _skew;
        var t = ReminderText.Build(_status, now, _language, TimeZoneInfo.Local);
        var ui = _status.Ui;
        Title = t.WindowTitle;
        AppNameText.Text = t.AppName;
        CompanyText.Text = t.Company;
        CompanyText.Visibility = ui.ShowCompanyName && t.Company.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        PreviewBadge.Visibility = IsPreview ? Visibility.Visible : Visibility.Collapsed;
        PreviewText.Text = UiText.Get("Label.Preview", _language);
        TitleText.Text = t.Title;
        MessageText.Text = t.Message;
        UptimeLabel.Text = UiText.Get("Label.Uptime", _language);
        UptimeValue.Text = t.Uptime;
        DeadlineLabel.Text = UiText.Get("Label.Deadline", _language);
        DeadlineValue.Text = t.Deadline;
        SnoozesLabel.Text = UiText.Get("Label.Snoozes", _language);
        SnoozesValue.Text = t.Snoozes;
        UptimeCell.Visibility = ui.ShowUptime ? Visibility.Visible : Visibility.Collapsed;
        DeadlineCell.Visibility = ui.ShowDeadline ? Visibility.Visible : Visibility.Collapsed;
        var canSnooze = _status.CanSnooze && !_status.CanCancelSchedule; // a scheduled restart has nothing to postpone
        SnoozeCell.Visibility = ui.ShowRemainingSnoozes && canSnooze ? Visibility.Visible : Visibility.Collapsed;
        Progress.Value = t.Progress;
        Progress.Visibility = ui.ShowProgressBar ? Visibility.Visible : Visibility.Collapsed;
        AutomationProperties.SetName(Progress, $"{UiText.Get("Label.Uptime", _language)}: {t.Progress:0}%");
        NoteText.Text = t.Note;
        NoteText.Visibility = t.Note.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        FooterText.Text = t.Footer;
        FooterText.Visibility = t.Footer.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

        CountdownPanel.Visibility = t.Countdown is null ? Visibility.Collapsed : Visibility.Visible;
        CountdownLabel.Text = UiText.Get("Label.Countdown", _language);
        CountdownText.Text = t.Countdown ?? "";
        if (t.CountdownSpoken is not null && t.CountdownSpoken != _lastSpoken && t.Countdown is not null)
        {
            // Screen readers hear the countdown once per minute, not every second.
            _lastSpoken = t.CountdownSpoken;
            AutomationProperties.SetName(CountdownText, $"{CountdownLabel.Text} {t.CountdownSpoken}");
            UIElementAutomationPeer.FromElement(CountdownText)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }

        RestartButton.Content = t.RestartLabel;
        RestartButton.Visibility = _status.CanRestartNow ? Visibility.Visible : Visibility.Collapsed;
        SnoozeButton.Content = t.SnoozeLabel;
        SnoozeButton.Visibility = canSnooze ? Visibility.Visible : Visibility.Collapsed;
        ScheduleButton.Content = t.ScheduleLabel;
        ScheduleButton.Visibility = _status.CanSchedule && !_status.CanCancelSchedule && ScheduleSlots(now, _status.DeadlineUtc, TimeZoneInfo.Local).Count > 0
            ? Visibility.Visible : Visibility.Collapsed;
        CancelScheduleButton.Content = UiText.Get("Button.CancelSchedule", _language);
        CancelScheduleButton.Visibility = _status.CanCancelSchedule ? Visibility.Visible : Visibility.Collapsed;
        SupportButton.Content = t.SupportLabel;
        SupportButton.Visibility = ui.ShowSupportLink && (IsHttps(ui.SupportUrl) || ui.SupportEmail.Length > 0) ? Visibility.Visible : Visibility.Collapsed;
        ContactText.Text = t.Contact;
        ContactText.Visibility = ui.ShowSupportLink && t.Contact.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        AutomationProperties.SetHelpText(RestartButton, RestartWarning);
    }

    private string RestartWarning => UiText.Get(_status.OtherUsersSignedIn ? "Confirm.TextOthers" : "Confirm.Text", _language);

    private void ApplyStageWindowRules()
    {
        var final = CurrentStage == Stage.FinalCountdown;
        var visibility = _status.Ui.FinalCountdownVisibility;
        Topmost = final && visibility == "AlwaysVisible";
        ResizeMode = final && visibility == "AlwaysVisible" ? ResizeMode.NoResize : ResizeMode.CanMinimize;
        if (final && _status.Ui.UiAutoRestore && WindowState == WindowState.Minimized && visibility != "AllowMinimize")
        {
            WindowPlacement.BringToFront(this);
        }
    }

    private void LoadImages(UiPolicyDto ui)
    {
        Logo.Source = LoadImage(ui.LogoFile) ?? new BitmapImage(new Uri("pack://application:,,,/Assets/app-icon-256.png"));
        var banner = LoadImage(ui.BannerFile);
        Banner.Source = banner;
        Banner.Visibility = banner is null ? Visibility.Collapsed : Visibility.Visible;
        var icon = LoadImage(ui.IconFile);
        if (icon is not null)
        {
            Icon = icon;
        }
    }

    /// <summary>Loads a validated cache image fully into memory so the file is not kept open.</summary>
    internal static BitmapImage? LoadImage(string? path)
    {
        if (string.IsNullOrEmpty(path) || !File.Exists(path))
        {
            return null;
        }

        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            image.UriSource = new Uri(path);
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or UriFormatException or FileFormatException)
        {
            return null;
        }
    }

    // ---------------------------------------------------------------- buttons

    private async void OnSnooze(object sender, RoutedEventArgs e)
    {
        _interacted = true;
        var options = _status.SnoozeOptionsMinutes;
        if (options.Count > 1)
        {
            ShowChoice(UiText.Get("Snooze.Choose", _language), "", options.Select(m => (UiText.SnoozeOption(m, _language), (Func<Task>)(() => DoSnooze(m)))).ToList());
            return;
        }

        await DoSnooze(null);
    }

    private async Task DoSnooze(int? minutes)
    {
        var (ok, message) = await Run(() => _actions.SnoozeAsync(minutes));
        if (ok && !IsPreview)
        {
            CloseByCode();
        }
        else
        {
            ShowResult(message);
        }
    }

    private void OnSchedule(object sender, RoutedEventArgs e)
    {
        _interacted = true;
        var now = DateTime.UtcNow + _skew;
        var slots = ScheduleSlots(now, _status.DeadlineUtc, TimeZoneInfo.Local);
        ShowChoice(UiText.Get("Schedule.Title", _language), UiText.Get("Schedule.Text", _language),
            slots.Select(s => (UiText.DateTimeShort(s, _language, TimeZoneInfo.Local), (Func<Task>)(() => DoSchedule(s)))).ToList());
    }

    private async Task DoSchedule(DateTime utc)
    {
        var (ok, message) = await Run(() => _actions.ScheduleAsync(utc));
        HideChoice();
        ShowResult(message);
        if (ok && !IsPreview)
        {
            _ = CloseLater();
        }
    }

    private async void OnCancelSchedule(object sender, RoutedEventArgs e)
    {
        _interacted = true;
        HideChoice();
        var (_, message) = await Run(_actions.CancelScheduleAsync);
        ShowResult(message);
    }

    private async void OnRestart(object sender, RoutedEventArgs e)
    {
        _interacted = true;
        if (_status.Ui.ConfirmRestartNow || _status.OtherUsersSignedIn)
        {
            // Asking again (a double click, for example) only shows the question: the answer is one of its two buttons.
            ShowChoice(UiText.Get("Confirm.Title", _language), RestartWarning,
                [(UiText.Get("Button.RestartNow", _language), DoRestart), (UiText.Get("Button.Cancel", _language), () => { HideChoice(); return Task.CompletedTask; })],
                accentFirst: true);
            return;
        }

        await DoRestart();
    }

    private async Task DoRestart()
    {
        HideChoice();
        var (_, message) = await Run(_actions.RestartNowAsync);
        ShowResult(message);
    }

    private void OnSupport(object sender, RoutedEventArgs e)
    {
        _interacted = true;
        _actions.OpenSupport();
    }

    private async Task<(bool, string)> Run(Func<Task<(bool Ok, string Message)>> action)
    {
        _actionCount++;
        SetButtons(false);
        try
        {
            return await action();
        }
        finally
        {
            SetButtons(true);
        }
    }

    private void SetButtons(bool enabled)
    {
        foreach (var b in new[] { RestartButton, SnoozeButton, ScheduleButton, CancelScheduleButton })
        {
            b.IsEnabled = enabled;
        }

        foreach (var b in ChoiceButtons.Children.OfType<Button>())
        {
            b.IsEnabled = enabled;
        }
    }

    private void ShowChoice(string title, string text, IReadOnlyList<(string Label, Func<Task> Action)> options, bool accentFirst = false)
    {
        ChoiceTitle.Text = title;
        ChoiceText.Text = text;
        ChoiceText.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        ChoiceButtons.Children.Clear();
        var first = true;
        foreach (var (label, action) in options)
        {
            var button = new Button { Content = label, Margin = new Thickness(8, 4, 0, 4) };
            if (accentFirst && first)
            {
                button.Style = (Style)FindResource("AccentButton");
            }

            button.Click += async (_, _) => await action();
            ChoiceButtons.Children.Add(button);
            first = false;
        }

        ResultText.Visibility = Visibility.Collapsed;
        ChoicePanel.Visibility = Visibility.Visible;
        ChoicePanel.UpdateLayout();
        ChoicePanel.BringIntoView();
        (ChoiceButtons.Children.Count > 0 ? ChoiceButtons.Children[0] as UIElement : null)?.Focus();
    }

    private void HideChoice()
    {
        ChoicePanel.Visibility = Visibility.Collapsed;
        ChoiceButtons.Children.Clear();
    }

    internal void ShowResult(string message)
    {
        ResultText.Text = message;
        ResultText.Visibility = message.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        ResultText.UpdateLayout();
        ResultText.BringIntoView();
        UIElementAutomationPeer.FromElement(ResultText)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    /// <summary>Leaves time to read the result; the window stays when the user goes on using it.</summary>
    private async Task CloseLater()
    {
        var action = _actionCount;
        await Task.Delay(TimeSpan.FromSeconds(4));
        if (IsVisible && action == _actionCount && ChoicePanel.Visibility != Visibility.Visible)
        {
            CloseByCode();
        }
    }

    /// <summary>Restart time options: half-hour marks from 15 minutes ahead, 1, 2, 4 and 8 hours ahead and tomorrow morning, all before
    /// the deadline (or the countdown start when it is known).</summary>
    internal static IReadOnlyList<DateTime> ScheduleSlots(DateTime nowUtc, DateTime? deadlineUtc, TimeZoneInfo zone)
    {
        var first = nowUtc.AddMinutes(15);
        first = new DateTime(first.Year, first.Month, first.Day, first.Hour, first.Minute >= 30 ? 30 : 0, 0, DateTimeKind.Utc).AddMinutes(30);
        var candidates = new List<DateTime> { first, first.AddHours(1), first.AddHours(2), first.AddHours(4), first.AddHours(8) };
        var local = TimeZoneInfo.ConvertTimeFromUtc(nowUtc, zone).Date.AddDays(1).AddHours(8);
        candidates.Add(TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), zone));
        return candidates
            .Where(c => deadlineUtc is null || c <= deadlineUtc.Value)
            .Distinct()
            .OrderBy(c => c)
            .Take(6)
            .ToList();
    }

    // ---------------------------------------------------------------- closing and keyboard

    private void OnKey(object sender, KeyEventArgs e)
    {
        _interacted = true;
        if (e.IsRepeat && e.Key is Key.Enter or Key.Space)
        {
            // Holding the key must not answer the question that the first press opened.
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Escape)
        {
            if (ChoicePanel.Visibility == Visibility.Visible)
            {
                HideChoice();
            }
            else
            {
                Close();
            }

            e.Handled = true;
        }
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_closingByCode || IsPreview || App.SessionEnds)
        {
            return;
        }

        var final = CurrentStage == Stage.FinalCountdown;
        if (final && _status.Ui.FinalCountdownVisibility is "AlwaysVisible" or "AllowMinimize")
        {
            // The final countdown stays visible; minimizing is allowed only by policy.
            e.Cancel = true;
            if (_status.Ui.FinalCountdownVisibility == "AllowMinimize")
            {
                WindowState = WindowState.Minimized;
            }

            return;
        }

        if (_status.Ui.WindowCloseBehavior == "MinimizeToTray")
        {
            e.Cancel = true;
            Hide();
        }

        _tick.Stop();
        _ignored.Stop();
        _actions.ReportClosed();
    }

    private void OnIgnoredTimeout()
    {
        _ignored.Stop();
        if (_interacted || IsPreview || CurrentStage == Stage.FinalCountdown)
        {
            return;
        }

        _actions.ReportIgnored();
        CloseByCode();
    }

    private static bool IsHttps(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps;

    /// <summary>Lets screen readers list the title as a heading. The property exists from .NET Framework 4.8 on.</summary>
    private static void MarkHeading(UIElement title)
    {
        var set = typeof(AutomationProperties).GetMethod("SetHeadingLevel");
        set?.Invoke(null, [title, Enum.Parse(set.GetParameters()[1].ParameterType, "Level1")]);
    }

    internal FrameworkElement ContentRoot => RootGrid;
}
