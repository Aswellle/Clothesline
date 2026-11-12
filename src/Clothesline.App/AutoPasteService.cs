using System.Runtime.InteropServices;
using Clothesline.Core;
using Clothesline.Windows;
using System.Windows.Automation;

namespace Clothesline.App;

/// <summary>
/// Opt-in auto-paste (ADR-009): validates the recorded foreground target,
/// skips password fields via UIA, restores the target and injects Ctrl+V.
/// Any validation failure falls back to copy-only with an honest status.
/// </summary>
public static class AutoPasteService
{
    public static async Task<CopyResult> TryPasteAfterCopyAsync(ForegroundTarget target, CopyResult copy)
    {
        if (!copy.Succeeded)
        {
            return copy; // copy failed: nothing to paste
        }

        // The copy itself succeeded; a skipped paste keeps the clipboard intact
        // and therefore stays a success outcome with an honest message.
        return CopyResult.Success(await Task.Run(() => TryPasteCore(target)));
    }

    private static string TryPasteCore(ForegroundTarget target)
    {
        var windowExists = Win32.IsWindowAlive(target.Window);
        var currentPid = Win32.GetWindowProcessId(target.Window);
        var pidMatches = currentPid == target.ProcessId && target.ProcessId != 0;
        var isOwnWindow = currentPid == (uint)Environment.ProcessId;

        bool focusedIsPassword = false;
        try
        {
            // UIA probe: skip paste for password fields that expose the flag.
            // Elements that cannot be probed are treated as not-password
            // (best-effort; documented in ADR-009).
            var focused = AutomationElement.FocusedElement;
            if (focused is not null)
            {
                focusedIsPassword = (bool)focused.GetCurrentPropertyValue(AutomationElement.IsPasswordProperty);
            }
        }
        catch (Exception ex) when (ex is ElementNotAvailableException or InvalidOperationException)
        {
            focusedIsPassword = false;
        }

        var action = AutoPastePolicy.Evaluate(windowExists, pidMatches, isOwnWindow, focusedIsPassword);
        if (action != AutoPasteAction.Paste)
        {
            return AutoPastePolicy.StatusText(action, target.ProcessId.ToString());
        }

        // Bring the target back to the foreground, then inject Ctrl+V.
        if (!Win32.RestoreForeground(target.Window))
        {
            return "已复制（前台恢复失败，未自动粘贴）";
        }

        Thread.Sleep(60); // allow the target to process activation before input

        if (!Win32.SendPasteKeys())
        {
            return "已复制（按键注入失败，未自动粘贴）";
        }

        return AutoPastePolicy.StatusText(AutoPasteAction.Paste, target.ProcessId.ToString());
    }
}
