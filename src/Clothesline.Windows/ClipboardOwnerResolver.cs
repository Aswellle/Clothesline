using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Diagnostics;
using Clothesline.Core;

namespace Clothesline.Windows;

/// <summary>
/// Best-effort clipboard owner identification. Failure anywhere degrades to
/// "Unknown" — never fabricated. Only the process name is used; window titles
/// and document paths are not read.
/// </summary>
public static class ClipboardOwnerResolver
{

    /// <summary>
    /// Captures the owner identity while the clipboard is open (owner is stable
    /// then). Only cheap Win32 queries happen here; the potentially slow process
    /// lookup runs after the clipboard lock is released via ResolveProcessName.
    /// </summary>
    public static uint ResolveOwnerPid()
    {
        var hwnd = NativeMethods.GetClipboardOwner();
        if (hwnd == IntPtr.Zero)
        {
            return 0;
        }

        return NativeMethods.GetWindowThreadProcessId(hwnd, out var pid) ? pid : 0;
    }

    /// <summary>Returns (displayName, executableFileName or null); Unknown on any failure.</summary>
    public static (string Name, string? Executable) ResolveProcessName(uint pid)
    {
        if (pid == 0)
        {
            // No owner window and no usable fallback: report Unknown, never "Idle".
            return (ClipEntry.SourceUnknown, null);
        }

        try
        {
            using var process = Process.GetProcessById((int)pid);
            var exeName = TryGetExecutableName(process);
            var display = process.ProcessName;
            return string.IsNullOrEmpty(display)
                ? (ClipEntry.SourceUnknown, exeName)
                : (display, exeName);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or SystemException)
        {
            // Process exited between owner query and lookup, or access denied.
            return (ClipEntry.SourceUnknown, null);
        }
    }

    private static string? TryGetExecutableName(Process process)
    {
        try
        {
            return Path.GetFileName(process.MainModule?.FileName);
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            return null;
        }
    }
}
