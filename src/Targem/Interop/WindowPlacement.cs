using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using static Targem.Interop.NativeMethods;

namespace Targem.Interop;

/// <summary>
/// Positions windows in physical pixels so placement is correct on mixed-DPI multi-monitor setups.
/// </summary>
public static class WindowPlacement
{
    private const int CursorGap = 18;

    public static (int X, int Y) CursorPosition()
    {
        GetCursorPos(out var p);
        return (p.X, p.Y);
    }

    /// <summary>Places the window below-right of the anchor point, flipping above/left when it does not fit.</summary>
    public static void PlaceNear(Window window, (int X, int Y) anchor)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero || !GetWindowRect(hwnd, out var r)) return;
        int w = r.Right - r.Left, h = r.Bottom - r.Top;
        var work = WorkAreaAt(new POINT { X = anchor.X, Y = anchor.Y });

        int x = anchor.X - w / 3;
        int y = anchor.Y + CursorGap;
        if (y + h > work.Bottom && anchor.Y - CursorGap - h >= work.Top)
            y = anchor.Y - CursorGap - h; // not enough room below - open above the cursor

        x = Math.Clamp(x, work.Left, Math.Max(work.Left, work.Right - w));
        y = Math.Clamp(y, work.Top, Math.Max(work.Top, work.Bottom - h));
        SetWindowPos(hwnd, IntPtr.Zero, x, y, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
    }

    /// <summary>Moves the window back inside its monitor's work area (after it grew).</summary>
    public static void KeepOnScreen(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero || !GetWindowRect(hwnd, out var r)) return;
        var work = WorkAreaOf(hwnd);
        int w = r.Right - r.Left, h = r.Bottom - r.Top;
        int x = Math.Clamp(r.Left, work.Left, Math.Max(work.Left, work.Right - w));
        int y = Math.Clamp(r.Top, work.Top, Math.Max(work.Top, work.Bottom - h));
        if (x != r.Left || y != r.Top)
            SetWindowPos(hwnd, IntPtr.Zero, x, y, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
    }

    /// <summary>Work-area height of the monitor under the cursor, in device-independent units of the given DPI scale.</summary>
    public static double WorkAreaHeightDip((int X, int Y) point, double dpiScale)
    {
        var work = WorkAreaAt(new POINT { X = point.X, Y = point.Y });
        return (work.Bottom - work.Top) / dpiScale;
    }

    private static RECT WorkAreaAt(POINT p) => WorkArea(MonitorFromPoint(p, MONITOR_DEFAULTTONEAREST));

    private static RECT WorkAreaOf(IntPtr hwnd) => WorkArea(MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST));

    private static RECT WorkArea(IntPtr monitor)
    {
        var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        return GetMonitorInfo(monitor, ref mi) ? mi.rcWork : new RECT { Right = 1920, Bottom = 1040 };
    }
}
