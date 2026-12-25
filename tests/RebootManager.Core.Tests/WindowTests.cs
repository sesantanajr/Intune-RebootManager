using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using RebootManager.Core.Engine;
using RebootManager.Core.Localization;
using RebootManager.IPC;
using RebootManager.UI;

namespace RebootManager.Core.Tests;

/// <summary>One WPF application on its own thread, shared by the tests of this file. The windows stay outside the visible desktop.</summary>
public sealed class WpfHost : IDisposable
{
    private readonly Dispatcher _dispatcher;

    public WpfHost()
    {
        var ready = new TaskCompletionSource<Dispatcher>();
        var thread = new Thread(() =>
        {
            Application.ResourceAssembly = typeof(App).Assembly;
            AppThatDoesNotStart().InitializeComponent();
            ready.SetResult(Dispatcher.CurrentDispatcher);
            Dispatcher.Run();
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        _dispatcher = ready.Task.GetAwaiter().GetResult();
    }

    public Task RunAsync(Func<Task> test) => _dispatcher.InvokeAsync(test).Task.Unwrap();

    public void Dispose() => _dispatcher.InvokeShutdown();

    /// <summary>The start, which a new application puts into the queue of its thread, would make it the agent of this session. The session
    /// may already have one: of an installed product, or of the same tests in another folder.</summary>
    private static App AppThatDoesNotStart()
    {
        static void Forget(object sender, DispatcherHookEventArgs e) => e.Operation.Abort();
        var hooks = Dispatcher.CurrentDispatcher.Hooks;
        hooks.OperationPosted += Forget;
        var app = new App();
        hooks.OperationPosted -= Forget;
        return app;
    }
}

[Collection(nameof(SerialTests))]
public sealed class WindowTests(WpfHost wpf) : IClassFixture<WpfHost>
{
    private static readonly string Pt = UiText.Portuguese;

    [Fact]
    public Task Every_stage_language_and_theme_can_be_shown() => wpf.RunAsync(async () =>
    {
        foreach (var stage in new[] { Stage.Normal, Stage.Warning, Stage.Critical, Stage.FinalCountdown })
        {
            foreach (var language in new[] { UiText.English, UiText.Portuguese })
            {
                foreach (var theme in new[] { "Light", "Dark" })
                {
                    var w = await ShowAsync(Sample(stage) with { Ui = Sample(stage).Ui with { ThemeMode = theme } }, language: language);
                    Assert.True(w.TitleText.Text.Length > 0);
                    Assert.True(w.RestartButton.IsVisible);
                    Assert.Equal(stage == Stage.FinalCountdown, w.CountdownPanel.IsVisible);
                    w.CloseByCode();
                }
            }
        }
    });

    [Fact]
    public Task Window_opened_by_the_service_does_not_take_the_keyboard() => wpf.RunAsync(async () =>
    {
        var w = await ShowAsync(Sample(Stage.Warning));
        Assert.False(w.ShowActivated);
        Assert.False(w.IsActive);
        w.CloseByCode();
    });

    [Fact]
    public Task Window_that_ends_with_the_session_was_not_closed_by_the_user() => wpf.RunAsync(async () =>
    {
        var actions = new Actions();
        var w = await ShowAsync(Sample(Stage.Warning), actions);
        w.Close();
        Assert.Equal(["closed"], actions.Calls);

        // Windows restarts or the user signs out: WPF tells the application first and then closes its windows.
        const System.Reflection.BindingFlags Hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var ending = Activator.CreateInstance(typeof(SessionEndingCancelEventArgs), Hidden, null, [ReasonSessionEnding.Shutdown], null);
        typeof(Application).GetMethod("OnSessionEnding", Hidden)!.Invoke(Application.Current, [ending]);
        try
        {
            w = await ShowAsync(Sample(Stage.Warning), actions);
            w.Close();
            Assert.Equal(["closed"], actions.Calls);
        }
        finally
        {
            App.SessionEnds = false;
        }
    });

    [Fact]
    public Task Scheduled_restart_can_be_cancelled_from_the_window() => wpf.RunAsync(async () =>
    {
        var actions = new Actions();
        var w = await ShowAsync(Sample(Stage.Warning) with { ScheduledRestartUtc = DateTime.UtcNow.AddHours(2), CanCancelSchedule = true }, actions, Pt);
        Assert.True(w.CancelScheduleButton.IsVisible);
        Assert.Equal("Cancelar agendamento", w.CancelScheduleButton.Content);
        Assert.False(w.SnoozeButton.IsVisible); // nothing to postpone: the user already chose the time
        Assert.False(w.ScheduleButton.IsVisible);

        Click(w.CancelScheduleButton);
        await Settle();

        Assert.Equal(["cancel"], actions.Calls);
        Assert.Equal("ok:cancel", w.ResultText.Text);
        w.Update(Sample(Stage.Warning), TimeSpan.Zero, Pt, false);
        Assert.False(w.CancelScheduleButton.IsVisible);
        w.CloseByCode();
    });

    [Fact]
    public Task Schedule_is_offered_only_when_a_time_is_left() => wpf.RunAsync(async () =>
    {
        var w = await ShowAsync(Sample(Stage.Warning) with { CanSchedule = true, DeadlineUtc = DateTime.UtcNow.AddMinutes(14) }); // the user can choose a time from 15 minutes on
        Assert.False(w.ScheduleButton.IsVisible);
        w.Update(Sample(Stage.Warning) with { CanSchedule = true, DeadlineUtc = DateTime.UtcNow.AddHours(6) }, TimeSpan.Zero, Pt, false);
        Assert.True(w.ScheduleButton.IsVisible);
        w.CloseByCode();
    });

    [Fact]
    public Task Restart_that_did_not_happen_is_explained() => wpf.RunAsync(async () =>
    {
        var w = await ShowAsync(Sample(Stage.Warning) with { State = nameof(EngineState.RestartInitiated), CanRestartNow = false }, language: Pt);

        w.Update(Sample(Stage.Warning), TimeSpan.Zero, Pt, false);

        Assert.Equal(UiText.Get("Result.NotRestarted", Pt), w.ResultText.Text);
        Assert.True(w.ResultText.IsVisible);
        w.CloseByCode();
    });

    [Fact]
    public Task Automatic_restart_is_announced_in_the_open_window() => wpf.RunAsync(async () =>
    {
        var w = await ShowAsync(Sample(Stage.FinalCountdown), language: Pt);
        Assert.False(w.ResultText.IsVisible);

        w.Update(Sample(Stage.FinalCountdown) with { State = nameof(EngineState.RestartInitiated) }, TimeSpan.Zero, Pt, false);

        Assert.Equal(UiText.Get("Result.Restarting", Pt), w.ResultText.Text);
        w.CloseByCode();
    });

    [Fact]
    public Task Double_click_does_not_skip_the_confirmation() => wpf.RunAsync(async () =>
    {
        var actions = new Actions();
        var w = await ShowAsync(Sample(Stage.Warning), actions);

        Click(w.RestartButton);
        Click(w.RestartButton);
        await Settle();
        Assert.Empty(actions.Calls);

        Click((Button)w.ChoiceButtons.Children[0]);
        await Settle();
        Assert.Equal(["restart"], actions.Calls);
        w.CloseByCode();
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)] // the policy skips the question about the user's own work, not the one about the work of others
    public Task User_is_asked_before_the_work_of_other_people_is_lost(bool confirm) => wpf.RunAsync(async () =>
    {
        var s = Sample(Stage.Warning);
        var actions = new Actions();
        var w = await ShowAsync(s with { OtherUsersSignedIn = true, Ui = s.Ui with { ConfirmRestartNow = confirm } }, actions, Pt);
        Assert.Contains("Outras pessoas", AutomationProperties.GetHelpText(w.RestartButton)); // what a screen reader says about the button

        Click(w.RestartButton);
        await Settle();
        Assert.Empty(actions.Calls);
        Assert.Contains("Outras pessoas", w.ChoiceText.Text);

        Click((Button)w.ChoiceButtons.Children[0]);
        await Settle();
        Assert.Equal(["restart"], actions.Calls);
        w.CloseByCode();
    });

    [Fact]
    public Task Support_phone_and_mail_are_shown() => wpf.RunAsync(async () =>
    {
        var s = Sample(Stage.Warning);
        var w = await ShowAsync(s with { Ui = s.Ui with { SupportUrl = "", SupportEmail = "", SupportPhone = "+55 11 5555-0100" } }, language: Pt);
        Assert.False(w.SupportButton.IsVisible); // no address to open
        Assert.True(w.ContactText.IsVisible);
        Assert.Equal("Suporte: +55 11 5555-0100", w.ContactText.Text);

        w.Update(s with { Ui = s.Ui with { SupportEmail = "suporte@contoso.com", SupportPhone = "+55 11 5555-0100" } }, TimeSpan.Zero, Pt, false);
        Assert.True(w.SupportButton.IsVisible);
        Assert.Equal("Suporte: +55 11 5555-0100 · suporte@contoso.com", w.ContactText.Text);

        w.Update(s with { Ui = s.Ui with { SupportPhone = "+55 11 5555-0100", ShowSupportLink = false } }, TimeSpan.Zero, Pt, false);
        Assert.False(w.ContactText.IsVisible);
        w.Update(s with { Ui = s.Ui with { SupportPhone = "" } }, TimeSpan.Zero, Pt, false);
        Assert.False(w.ContactText.IsVisible);
        w.CloseByCode();
    });

    [Fact]
    public Task Long_button_texts_from_the_policy_stay_inside_the_window() => wpf.RunAsync(async () =>
    {
        var s = Sample(Stage.Warning);
        var w = await ShowAsync(s with { Ui = s.Ui with { RestartNowButtonText = "Reiniciar o computador agora", ScheduleButtonText = "Escolher outro horário", SnoozeButtonText = "Lembrar novamente mais tarde", SupportButtonText = "Falar com a central de serviços" } });

        foreach (var b in new[] { w.SupportButton, w.SnoozeButton, w.ScheduleButton, w.RestartButton })
        {
            var left = b.TranslatePoint(new Point(0, 0), w.ContentRoot).X;
            Assert.True(b.IsVisible && left >= 0 && left + b.ActualWidth <= w.ContentRoot.ActualWidth && b.ActualWidth >= b.DesiredSize.Width - b.Margin.Left - 0.5, $"{b.Content}: {left:F0} + {b.ActualWidth:F0} of {w.ContentRoot.ActualWidth:F0}");
        }

        w.CloseByCode();
    });

    [Theory]
    [InlineData("Center", 700, 390)]
    [InlineData("BottomRight", 1384, 764)]
    [InlineData("TopRight", 1384, 16)]
    [InlineData("anything else", 700, 390)]
    public void Window_is_placed_on_the_monitor(string position, int x, int y)
    {
        Assert.Equal(new System.Drawing.Point(x, y), WindowPlacement.Find(position, new System.Drawing.Rectangle(0, 0, 1920, 1080), new System.Drawing.Size(520, 300), 16));
    }

    [Fact]
    public void Window_larger_than_the_monitor_starts_at_its_corner()
    {
        var second = new System.Drawing.Rectangle(-1280, 100, 1280, 680);
        Assert.Equal(new System.Drawing.Point(-1280, 100), WindowPlacement.Find("BottomRight", second, new System.Drawing.Size(1400, 900), 16));
        Assert.Equal(new System.Drawing.Point(-1000, 280), WindowPlacement.Clamp(new System.Drawing.Point(-1000, 500), second, new System.Drawing.Size(560, 500)));
    }

    [Fact]
    public Task Buttons_stay_reachable_on_a_small_screen() => wpf.RunAsync(async () =>
    {
        var w = await ShowAsync(Sample(Stage.Warning), maxHeight: 300);
        Click(w.ScheduleButton); // makes the content even taller
        await Settle();

        var bottom = w.RestartButton.TranslatePoint(new Point(0, w.RestartButton.ActualHeight), w).Y;
        Assert.True(w.ActualHeight <= 300, $"{w.ActualHeight}");
        Assert.True(bottom <= w.ActualHeight, $"{bottom} > {w.ActualHeight}");
        w.CloseByCode();
    });

    [Theory]
    [InlineData("#0F6CBD")]
    [InlineData("#FFD400")]
    [InlineData("#101010")]
    [InlineData("#F5F5F5")]
    public Task Links_and_countdown_are_readable_with_any_company_color(string color) => wpf.RunAsync(() =>
    {
        foreach (var theme in new[] { "Light", "Dark" })
        {
            foreach (var stage in new[] { Stage.Normal, Stage.Warning, Stage.FinalCountdown })
            {
                Theme.Apply(new UiPolicyDto { PrimaryColor = color, WarningColor = color, CriticalColor = color, ThemeMode = theme }, stage);
                Assert.True(Contrast("Link", "Surface") >= 4.5, $"link {color} {theme}: {Contrast("Link", "Surface"):F1}");
                Assert.True(Contrast("Stage", "Bg") >= 3, $"stage {color} {theme}: {Contrast("Stage", "Bg"):F1}");
                Assert.True(Contrast("AccentText", "Accent") >= 4.5, $"button {color} {theme}: {Contrast("AccentText", "Accent"):F1}");
                Assert.True(Contrast("AccentText", "AccentHover") >= 4.5, $"button under the mouse {color} {theme}: {Contrast("AccentText", "AccentHover"):F1}");
            }
        }

        return Task.CompletedTask;
    });

    private static double Contrast(string a, string b) =>
        Theme.Contrast(((SolidColorBrush)Application.Current.Resources[a]).Color, ((SolidColorBrush)Application.Current.Resources[b]).Color);

    private static StatusDto Sample(Stage stage) => PreviewMode.SampleStatus(stage, DateTime.UtcNow);

    private static void Click(Button b) => b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));

    private static async Task Settle() => await Dispatcher.CurrentDispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);

    private static async Task<ReminderWindow> ShowAsync(StatusDto status, IReminderActions? actions = null, string language = UiText.English, double maxHeight = double.PositiveInfinity)
    {
        var w = new ReminderWindow(actions ?? new Actions(), preview: false) { OffScreen = true, MaxHeight = maxHeight };
        w.Update(status, TimeSpan.Zero, language, startIgnoredTimer: false);
        w.Display(activate: false);
        await Settle();
        return w;
    }

    private sealed class Actions : IReminderActions
    {
        public List<string> Calls { get; } = [];

        private Task<(bool, string)> Call(string name)
        {
            Calls.Add(name);
            return Task.FromResult((true, "ok:" + name));
        }

        public Task<(bool Ok, string Message)> SnoozeAsync(int? minutes) => Call("snooze");
        public Task<(bool Ok, string Message)> RestartNowAsync() => Call("restart");
        public Task<(bool Ok, string Message)> ScheduleAsync(DateTime utc) => Call("schedule");
        public Task<(bool Ok, string Message)> CancelScheduleAsync() => Call("cancel");
        public void ReportClosed() => Calls.Add("closed");
        public void ReportIgnored() => Calls.Add("ignored");
        public void OpenSupport() => Calls.Add("support");
    }
}
