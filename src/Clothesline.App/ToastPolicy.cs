namespace Clothesline.App;

/// <summary>Severity class of a status toast; drives duration, whether it
/// holds the shelf, and the dismissal hint. There is no colour channel: the
/// plain text pill encodes severity only through persistence.</summary>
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
/// The single authority for how a toast presents (docs/06 UX): each category
/// gets a duration tuned to how long its message takes to read, only
/// failures persist beyond dismissal, and persistence — not colour — is the
/// severity signal. Every toast is click-dismissable.
/// </summary>
public static class ToastPolicy
{
    /// <summary>How long a sticky failure may hold the shelf open without interaction.</summary>
    public const double StickyCapSeconds = 30;

    /// <summary>
    /// The presentation of one toast: how long it stays, whether it holds the
    /// shelf open, and the dismissal hint shown when it does.
    /// </summary>
    public readonly record struct Presentation(
        double DurationSeconds,
        bool HoldsShelf,
        string? Hint);

    /// <summary>Resolves the presentation for a status; the category alone
    /// decides everything.</summary>
    public static Presentation For(ToastCategory category) => new(
        DurationSeconds(category),
        category == ToastCategory.Failure,
        category == ToastCategory.Failure ? "点击关闭" : null);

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
