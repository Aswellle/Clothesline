using System.Runtime.InteropServices;

namespace Clothesline.Windows;

/// <summary>
/// Detects an exclusive-fullscreen foreground window (window covering its
/// monitor's full rect) so auto-show can stay out of games and presentations
/// while the hotkey keeps working (docs/00 §5.2 P1: 全屏检测).
/// </summary>
public static class FullscreenDetection
{
    public static bool IsForegroundFullscreen()
    {
        var hwnd = NativeMethods.GetForegroundWindow();
        if (hwnd == IntPtr.Zero)
        {
            return false;
        }

        var monitor = NativeMethods.MonitorFromWindow(hwnd, NativeMethods.MONITOR_DEFAULTTONEAREST);
        if (monitor == IntPtr.Zero)
        {
            return false;
        }

        var info = new NativeMethods.MONITORINFOEXW
        {
            cbSize = Marshal.SizeOf<NativeMethods.MONITORINFOEXW>(),
        };
        if (!NativeMethods.GetMonitorInfoW(monitor, ref info))
        {
            return false;
        }

        if (!NativeMethods.GetWindowRect(hwnd, out var rc))
        {
            return false;
        }

        return rc.Left <= info.rcMonitor.Left &&
               rc.Top <= info.rcMonitor.Top &&
               rc.Right >= info.rcMonitor.Right &&
               rc.Bottom >= info.rcMonitor.Bottom;
    }
}
