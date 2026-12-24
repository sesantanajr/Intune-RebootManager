using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;
using RebootManager.Core.Engine;
using RebootManager.IPC;

namespace RebootManager.UI;

/// <summary>Applies light, dark or high contrast colors plus the policy accent colors. High contrast always wins: the system colors
/// are used and the policy colors are ignored so the user's contrast theme is respected.</summary>
internal static class Theme
{
    public static bool IsDark { get; private set; }

    public static void Apply(UiPolicyDto ui, Stage stage, string? forcedTheme = null)
    {
        var r = Application.Current.Resources;
        if (SystemParameters.HighContrast)
        {
            r["Bg"] = SystemColors.WindowBrush;
            r["Surface"] = SystemColors.WindowBrush;
            r["Text"] = SystemColors.WindowTextBrush;
            r["SubText"] = SystemColors.WindowTextBrush;
            r["Line"] = SystemColors.WindowTextBrush;
            r["Link"] = SystemColors.HotTrackBrush;
            r["Accent"] = SystemColors.HighlightBrush;
            r["AccentHover"] = SystemColors.HighlightBrush;
            r["AccentText"] = SystemColors.HighlightTextBrush;
            r["Stage"] = SystemColors.WindowTextBrush;
            r["ButtonBg"] = SystemColors.ControlBrush;
            r["ButtonText"] = SystemColors.ControlTextBrush;
            r["ButtonHover"] = SystemColors.HighlightBrush;
            r["ButtonHoverText"] = SystemColors.HighlightTextBrush;
            r["Focus"] = SystemColors.WindowTextBrush;
            IsDark = false;
            return;
        }

        var mode = forcedTheme ?? ui.ThemeMode;
        IsDark = mode switch
        {
            "Dark" => true,
            "Light" => false,
            _ => SystemUsesDarkApps(),
        };

        r["Bg"] = Brush(IsDark ? "#202020" : "#FFFFFF");
        r["Surface"] = Brush(IsDark ? "#2B2B2B" : "#F5F5F5");
        r["Text"] = Brush(IsDark ? "#FFFFFF" : "#1B1B1B");
        r["SubText"] = Brush(IsDark ? "#C8C8C8" : "#5C5C5C");
        r["Line"] = Brush(IsDark ? "#3D3D3D" : "#D6D6D6");
        r["ButtonBg"] = Brush(IsDark ? "#2D2D2D" : "#FFFFFF");
        r["ButtonText"] = r["Text"];
        r["ButtonHover"] = Brush(IsDark ? "#383838" : "#F0F0F0");
        r["ButtonHoverText"] = r["Text"];
        r["Focus"] = Brush(IsDark ? "#FFFFFF" : "#1B1B1B");

        var accent = Parse(ui.PrimaryColor, "#0F6CBD");
        var secondary = Parse(ui.SecondaryColor, "#0A3D73");
        if (IsDark && Luminance(accent) < 0.08)
        {
            // A very dark corporate color disappears on the dark background: use a lighter tint for text and links.
            accent = Mix(accent, Colors.White, 0.45);
        }

        var accentText = Contrast(accent, Colors.White) >= 4.5 ? Colors.White : Colors.Black;
        var hover = Luminance(secondary) < Luminance(accent) ? secondary : Mix(accent, Colors.Black, 0.15);
        r["Accent"] = new SolidColorBrush(accent);
        r["AccentText"] = new SolidColorBrush(accentText);
        r["AccentHover"] = new SolidColorBrush(Readable(hover, accentText, 4.5));
        r["Link"] = new SolidColorBrush(Readable(accent, ((SolidColorBrush)r["Surface"]).Color, 4.5));
        var stageColor = stage switch
        {
            Stage.Warning => Parse(ui.WarningColor, "#F7B500"),
            Stage.Critical or Stage.FinalCountdown => Parse(ui.CriticalColor, "#C42B1C"),
            _ => accent,
        };
        r["Stage"] = new SolidColorBrush(Readable(stageColor, ((SolidColorBrush)r["Bg"]).Color, 3)); // large text
    }

    /// <summary>Dark title bar on Windows 10 2004+ and Windows 11 (DWMWA_USE_IMMERSIVE_DARK_MODE).</summary>
    public static void ApplyTitleBar(Window w)
    {
        var handle = new WindowInteropHelper(w).Handle;
        if (handle == IntPtr.Zero)
        {
            return;
        }

        var dark = IsDark && !SystemParameters.HighContrast ? 1 : 0;
        _ = DwmSetWindowAttribute(handle, 20, ref dark, sizeof(int));
    }

    public static bool SystemUsesDarkApps()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is int v && v == 0;
        }
        catch (System.Security.SecurityException)
        {
            return false;
        }
    }

    private static SolidColorBrush Brush(string hex)
    {
        var b = new SolidColorBrush(Parse(hex, "#000000"));
        b.Freeze();
        return b;
    }

    internal static Color Parse(string? hex, string fallback)
    {
        try
        {
            return (Color)ColorConverter.ConvertFromString(string.IsNullOrWhiteSpace(hex) ? fallback : hex);
        }
        catch (FormatException)
        {
            return (Color)ColorConverter.ConvertFromString(fallback);
        }
    }

    /// <summary>The color itself, or the closest shade of it with the wanted WCAG contrast ratio against the other color.</summary>
    internal static Color Readable(Color color, Color against, double ratio)
    {
        var target = Contrast(against, Colors.White) > Contrast(against, Colors.Black) ? Colors.White : Colors.Black;
        for (var t = 0.0; t < 1; t += 0.05)
        {
            var shade = Mix(color, target, t);
            if (Contrast(shade, against) >= ratio)
            {
                return shade;
            }
        }

        return target;
    }

    private static Color Mix(Color a, Color b, double t) => Color.FromRgb(
        (byte)(a.R + ((b.R - a.R) * t)), (byte)(a.G + ((b.G - a.G) * t)), (byte)(a.B + ((b.B - a.B) * t)));

    internal static double Luminance(Color c)
    {
        static double Channel(byte v)
        {
            var s = v / 255.0;
            return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }

        return (0.2126 * Channel(c.R)) + (0.7152 * Channel(c.G)) + (0.0722 * Channel(c.B));
    }

    internal static double Contrast(Color a, Color b)
    {
        var (l1, l2) = (Luminance(a), Luminance(b));
        return (Math.Max(l1, l2) + 0.05) / (Math.Min(l1, l2) + 0.05);
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
