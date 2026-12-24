using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Screen = System.Windows.Forms.Screen;

namespace RebootManager.UI;

/// <summary>Puts the reminder on the monitor in use and keeps it inside the work area. Works in physical pixels, so monitors with
/// different scaling do not matter, and never takes the keyboard from the app in use.</summary>
internal static class WindowPlacement
{
    private const int Margin = 16;
    private const uint NoSize = 0x1, NoMove = 0x2, NoZOrder = 0x4, NoActivate = 0x10;
    private const int ShowNoActivate = 4;
    private static readonly IntPtr TopMost = new(-1), NotTopMost = new(-2);

    /// <summary>Top left corner for a window of the given size; a window larger than the area starts at the area's top left corner.</summary>
    internal static System.Drawing.Point Find(string position, Rectangle area, System.Drawing.Size window, int margin)
    {
        var x = position is "BottomRight" or "TopRight" ? area.Right - window.Width - margin : area.Left + ((area.Width - window.Width) / 2);
        var y = position switch
        {
            "BottomRight" => area.Bottom - window.Height - margin,
            "TopRight" => area.Top + margin,
            _ => area.Top + ((area.Height - window.Height) / 2),
        };
        return Clamp(new System.Drawing.Point(x, y), area, window);
    }

    internal static System.Drawing.Point Clamp(System.Drawing.Point at, Rectangle area, System.Drawing.Size window) => new(
        Math.Max(area.Left, Math.Min(at.X, area.Right - window.Width)),
        Math.Max(area.Top, Math.Min(at.Y, area.Bottom - window.Height)));

    /// <summary>First placement, on the monitor with the mouse pointer.</summary>
    public static void Place(Window w, string position)
    {
        var handle = new WindowInteropHelper(w).Handle;
        var area = Screen.FromPoint(System.Windows.Forms.Cursor.Position).WorkingArea;

        // The window takes the scaling of the target monitor first; only then its size in pixels is final.
        _ = SetWindowPos(handle, IntPtr.Zero, area.Left, area.Top, 0, 0, NoSize | NoZOrder | NoActivate);
        var scale = VisualTreeHelper.GetDpi(w).DpiScaleY;
        w.MaxHeight = area.Height / scale;
        w.UpdateLayout();
        if (Bounds(handle) is { } bounds)
        {
            var at = Find(position, area, bounds.Size, (int)(Margin * scale));
            _ = SetWindowPos(handle, IntPtr.Zero, at.X, at.Y, 0, 0, NoSize | NoZOrder | NoActivate);
        }
    }

    /// <summary>After the window grew (for example when options are shown): moves it back into the work area when needed.</summary>
    public static void KeepInside(Window w)
    {
        var handle = new WindowInteropHelper(w).Handle;
        if (Bounds(handle) is not { } bounds || w.WindowState != WindowState.Normal)
        {
            return;
        }

        var at = Clamp(bounds.Location, Screen.FromHandle(handle).WorkingArea, bounds.Size);
        if (at != bounds.Location)
        {
            _ = SetWindowPos(handle, IntPtr.Zero, at.X, at.Y, 0, 0, NoSize | NoZOrder | NoActivate);
        }
    }

    /// <summary>Restores and shows the window in front of the others without activating it.</summary>
    public static void BringToFront(Window w)
    {
        var handle = new WindowInteropHelper(w).Handle;
        if (w.WindowState == WindowState.Minimized)
        {
            _ = ShowWindow(handle, ShowNoActivate);
        }

        _ = SetWindowPos(handle, TopMost, 0, 0, 0, 0, NoSize | NoMove | NoActivate);
        if (!w.Topmost)
        {
            _ = SetWindowPos(handle, NotTopMost, 0, 0, 0, 0, NoSize | NoMove | NoActivate);
        }
    }

    private static Rectangle? Bounds(IntPtr handle) =>
        GetWindowRect(handle, out var r) ? Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom) : null;

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left, Top, Right, Bottom;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr window, out NativeRect rect);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShowWindow(IntPtr window, int command);
}
