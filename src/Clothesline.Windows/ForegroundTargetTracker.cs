using System.Runtime.InteropServices;
using Clothesline.Core;

namespace Clothesline.Windows;

/// <summary>
/// Lightweight identity of the foreground window at shelf-show time. Only
/// HWND/PID are recorded — never window titles or control content.
/// </summary>
public sealed record ForegroundTarget(IntPtr Window, uint ProcessId);

/// <summary>Monitor work area in physical pixels plus effective DPI.</summary>
public sealed record MonitorAreaInfo(int Left, int Top, int Width, int Height, uint DpiX, uint DpiY);

public static class ForegroundTargetTracker
{
    public static ForegroundTarget Capture()
    {
        var hwnd = NativeMethods.GetForegroundWindow();
        if (hwnd == IntPtr.Zero)
        {
            return new ForegroundTarget(IntPtr.Zero, 0);
        }

        NativeMethods.GetWindowThreadProcessId(hwnd, out var pid);
        return new ForegroundTarget(hwnd, pid);
    }

    /// <summary>
    /// Work area (physical pixels) and effective DPI of the monitor that contains
    /// the given window; falls back to the nearest monitor. Returns null when the
    /// window has no monitor (e.g. minimized to a disconnected display).
    /// </summary>
    public static MonitorAreaInfo? GetMonitorWorkArea(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
        {
            return null;
        }

        var monitor = NativeMethods.MonitorFromWindow(hwnd, NativeMethods.MONITOR_DEFAULTTONEAREST);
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

        var work = info.rcWork;
        return new MonitorAreaInfo(work.Left, work.Top, work.Right - work.Left, work.Bottom - work.Top, dpiX, dpiY);
    }

    /// <summary>
    /// Display device name (e.g. "\\.\DISPLAY1") of the monitor containing the
    /// given window; null when the window has no monitor. Used to remember
    /// where the user last asked the shelf to appear.
    /// </summary>
    public static string? GetMonitorDevice(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
        {
            return null;
        }

        var monitor = NativeMethods.MonitorFromWindow(hwnd, NativeMethods.MONITOR_DEFAULTTONEAREST);
        if (monitor == IntPtr.Zero)
        {
            return null;
        }

        var info = new NativeMethods.MONITORINFOEXW { cbSize = Marshal.SizeOf<NativeMethods.MONITORINFOEXW>() };
        return NativeMethods.GetMonitorInfoW(monitor, ref info) ? info.szDevice : null;
    }

    /// <summary>
    /// Work area + DPI for a remembered monitor device name; null when the
    /// device is no longer attached (unplugged display, changed layout).
    /// </summary>
    public static MonitorAreaInfo? GetMonitorWorkAreaByDevice(string? device)
    {
        if (string.IsNullOrWhiteSpace(device))
        {
            return null;
        }

        MonitorAreaInfo? found = null;
        NativeMethods.EnumDisplayMonitors(
            IntPtr.Zero,
            IntPtr.Zero,
            (hMonitor, _, ref _, _) =>
            {
                var info = new NativeMethods.MONITORINFOEXW { cbSize = Marshal.SizeOf<NativeMethods.MONITORINFOEXW>() };
                if (!NativeMethods.GetMonitorInfoW(hMonitor, ref info) ||
                    !string.Equals(info.szDevice, device, StringComparison.OrdinalIgnoreCase))
                {
                    return true; // keep enumerating
                }

                if (NativeMethods.GetDpiForMonitor(hMonitor, NativeMethods.MDT_EFFECTIVE_DPI, out var dpiX, out var dpiY) != 0)
                {
                    dpiX = 96;
                    dpiY = 96;
                }

                var work = info.rcWork;
                found = new MonitorAreaInfo(work.Left, work.Top, work.Right - work.Left, work.Bottom - work.Top, dpiX, dpiY);
                return false; // matched
            },
            IntPtr.Zero);

        return found;
    }
}
