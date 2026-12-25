using System.Globalization;
using System.Windows;
using RebootManager.Core.Engine;

namespace RebootManager.UI;

/// <summary>Entry point. Modes:
/// <list type="bullet">
/// <item><c>--agent</c> (default): started by the service in the user's session; talks to the service over the named pipe.</item>
/// <item><c>--preview &lt;Normal|Warning|Critical|FinalCountdown|Scheduled&gt;</c>: shows the reminder with sample data; never restarts.</item>
/// <item><c>--preview &lt;stage&gt; --screenshot &lt;file.png&gt;</c>: renders the preview to a PNG and exits (documentation).</item>
/// </list>
/// Optional: <c>--lang en-US|pt-BR</c>, <c>--theme Light|Dark</c>.</summary>
public partial class App : Application
{
    private AgentController? _agent;
    private Mutex? _singleInstance;

    /// <summary>Windows is closing the programs of this session, because of a restart or a sign-out.</summary>
    internal static bool SessionEnds { get; set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var args = e.Args;
        var preview = Value(args, "--preview");
        if (preview is not null)
        {
            var scheduled = string.Equals(preview, "Scheduled", StringComparison.OrdinalIgnoreCase);
            if (!Enum.TryParse<Stage>(preview, ignoreCase: true, out var stage) || stage == Stage.None)
            {
                stage = Stage.Warning;
            }

            var lang = Value(args, "--lang") is "pt-BR" ? "pt-BR" : Value(args, "--lang") is "en-US" ? "en-US" : null;
            var theme = Value(args, "--theme");
            var screenshot = Value(args, "--screenshot");
            PreviewMode.Run(stage, scheduled, lang, theme, screenshot);
            return;
        }

        // One agent per session; the service starts it again if it exits while a reminder is due.
        _singleInstance = new Mutex(true, @"Local\Jornada365.RebootManager.Agent", out var created);
        if (!created)
        {
            Shutdown(0);
            return;
        }

        _agent = new AgentController(this);
        DispatcherUnhandledException += (_, error) =>
        {
            // The service starts the agent again while a reminder is due, which is safer than going on in an unknown state.
            error.Handled = true;
            _agent.ReportCrash(error.Exception);
            Shutdown(1);
        };
        _agent.Start();
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        SessionEnds = true;
        base.OnSessionEnding(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _agent?.Dispose();
        if (_singleInstance is not null)
        {
            try
            {
                _singleInstance.ReleaseMutex();
            }
            catch (ApplicationException)
            {
            }

            _singleInstance.Dispose();
        }

        base.OnExit(e);
    }

    private static string? Value(string[] args, string name)
    {
        var i = Array.FindIndex(args, a => string.Equals(a, name, StringComparison.OrdinalIgnoreCase));
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    internal static CultureInfo Culture(string language) => CultureInfo.GetCultureInfo(language);
}
