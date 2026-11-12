namespace Clothesline.App;

/// <summary>
/// Outcome of a copy attempt: the text shown to the user plus whether the
/// operation did what was asked. Sticky failure toasts and auto-paste gating
/// key off <see cref="Succeeded"/> instead of matching display strings.
/// A copy that succeeded but skipped auto-paste (password target, window
/// changed) counts as success — the clipboard holds the content.
/// </summary>
public readonly record struct CopyResult(string Text, bool Succeeded)
{
    public static CopyResult Success(string text) => new(text, true);

    public static CopyResult Failure(string text) => new(text, false);
}
