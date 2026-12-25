using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace RebootManager.UI;

/// <summary>Notification area icon shown while a reminder is active. It offers "Open" and "Restart now..."; it never restarts by itself.</summary>
internal sealed class TrayIcon : IDisposable
{
    private readonly NotifyIcon _icon = new();
    private readonly ToolStripMenuItem _open = new();
    private readonly ToolStripMenuItem _restart = new();
    private string? _iconFile;

    public TrayIcon(Action open, Action restart)
    {
        _open.Click += (_, _) => open();
        _restart.Click += (_, _) => restart();
        var menu = new ContextMenuStrip();
        menu.Items.Add(_open);
        menu.Items.Add(_restart);
        _icon.ContextMenuStrip = menu;
        _icon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
            {
                open();
            }
        };
        _icon.Icon = DefaultIcon();
    }

    public void Update(bool visible, string tooltip, string openText, string restartText, bool canRestart, string? iconFile)
    {
        _open.Text = openText;
        _restart.Text = restartText;
        _restart.Visible = canRestart;
        _icon.Text = Tooltip(tooltip);
        if (iconFile != _iconFile)
        {
            _iconFile = iconFile;
            _icon.Icon = LoadIcon(iconFile) ?? DefaultIcon();
        }

        _icon.Visible = visible;
    }

    /// <summary>NotifyIcon.Text throws above 63 characters.</summary>
    internal static string Tooltip(string text) => text.Length > 63 ? text[..62] + "…" : text;

    internal static Icon? LoadIcon(string? file)
    {
        if (file is null || !File.Exists(file) || !file.EndsWith(".ico", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        try
        {
            return new Icon(file, SystemInformation.SmallIconSize);
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or Win32Exception)
        {
            return null;
        }
    }

    private static Icon DefaultIcon() =>
        Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? SystemIcons.Information;

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
    }
}
