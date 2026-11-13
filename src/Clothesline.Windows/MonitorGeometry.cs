using System.Runtime.InteropServices;

namespace Clothesline.Windows;

/// <summary>
/// Full-monitor geometry at a screen point. The drag ghost needs the whole
/// monitor rectangle (a drag image may sit at the screen edge, unlike a shelf
/// that respects the tray) plus the effective DPI to convert the cursor's
/// physical pixels into WPF DIPs.
/// </summary>
public static class MonitorGeometry
{
    /// <summary>Cursor position in physical pixels; false when the cursor
    /// position is unavailable.</summary>
    public static bool TryGetCursorPos(out int x, out int y)
    {
        x = 0;
        y = 0;
        if (!NativeMethods.GetCursorPos(out var point))
        {
            return false;
        }

        x = point.X;
        y = point.Y;
        return true;
    }

    /// <summary>Full monitor rect + effective DPI for the monitor containing
    /// the point (nearest wins for boundary points); null when no monitor
    /// owns the point.</summary>
    public static MonitorAreaInfo? FromPoint(int x, int y)
    {
        var monitor = NativeMethods.MonitorFromPoint(
            new NativeMethods.POINT { X = x, Y = y },
            NativeMethods.MONITOR_DEFAULTTONEAREST);
        if (monitor == IntPtr.Zero)
        {
            return null;
        }

        var info = new NativeMethods.MONITORINFOEXW
        {
            cbSize = Marshal.SizeOf<NativeMethods.MONITORINFOEXW>(),
        };
        if (!NativeMethods.GetMonitorInfoW(monitor, ref info))
        {
            return null;
        }

        if (NativeMethods.GetDpiForMonitor(monitor, NativeMethods.MDT_EFFECTIVE_DPI, out var dpiX, out var dpiY) != 0)
        {
            dpiX = 96;
            dpiY = 96;
        }

        var rect = info.rcMonitor;
        return new MonitorAreaInfo(
            rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top, dpiX, dpiY);
    }
}
