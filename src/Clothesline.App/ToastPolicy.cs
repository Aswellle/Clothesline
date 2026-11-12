namespace Clothesline.App;

/// <summary>Severity class of a status toast; drives colour, duration and dismissal.</summary>
public enum ToastCategory
{
    /// <summary>Operation succeeded (copy, undo, restore).</summary>
    Success,

    /// <summary>Neutral state change (paused, listener recovered).</summary>
    Info,

    /// <summary>Actionable but not fatal (pin limit, content unavailable).</summary>
    Warning,

    /// <summary>Dead end the user must know about (capture failure, hotkey conflict).</summary>
    Failure,
}

/// <summary>
/// Pure toast lifecycle rules (docs/06 UX): each category gets a duration
/// tuned to how long its message takes to read, failures hold the shelf until
/// the user dismisses them but never forever (a 30s cap prevents a dead toast
/// from pinning the shelf open), and every toast is click-dismissable.
/// </summary>
public static class ToastPolicy
{
    /// <summary>How long a sticky failure may hold the shelf open without interaction.</summary>
    public const double StickyCapSeconds = 30;

    public static double DurationSeconds(ToastCategory category) => category switch
    {
        ToastCategory.Success => 2.4,
        ToastCategory.Info => 3.2,
        ToastCategory.Warning => 5.0,
        // Failures are sticky: they persist until dismissed or superseded;
        // the caller applies the cap timer.
        ToastCategory.Failure => StickyCapSeconds,
        _ => 3.2,
    };

    /// <summary>True when the toast persists beyond its timer until dismissed
    /// or superseded (failures only).</summary>
    public static bool IsSticky(bool sticky, ToastCategory category) =>
        sticky && category == ToastCategory.Failure;

    /// <summary>Short hint appended to persistent toasts so dismissal is discoverable.</summary>
    public static string? Hint(ToastCategory category, bool sticky) =>
        IsSticky(sticky, category) ? "点击关闭" : null;
}
