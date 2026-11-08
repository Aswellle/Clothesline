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
    public sealed record OwnerInfo(string Name, string? Executable);

    /// <summary>
    /// Resolves the owner while the clipboard is open (owner is stable then).
    /// Only cheap Win32 calls happen here; process-name lookup is deferred to
    /// ResolveProcessName so the clipboard lock is never held across it.
    /// </summary>
    public static OwnerInfo ResolveWhileOpen()
    {
        var hwnd = NativeMethods.GetClipboardOwner();
        if (hwnd == IntPtr.Zero)
        {
            return new OwnerInfo(ClipEntry.SourceUnknown, null);
        }

        if (!NativeMethods.GetWindowThreadProcessId(hwnd, out var pid) || pid == 0)
        {
            return new OwnerInfo(ClipEntry.SourceUnknown, null);
        }

        var (name, executable) = ResolveProcessName(pid);
        return new OwnerInfo(name, executable);
    }

    /// <summary>Returns (displayName, executableFileName or null); Unknown on any failure.</summary>
    public static (string Name, string? Executable) ResolveProcessName(uint pid)
    {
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
