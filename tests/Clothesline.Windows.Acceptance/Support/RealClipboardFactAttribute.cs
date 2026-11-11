using Xunit;

namespace Clothesline.Windows.Acceptance;

/// <summary>
/// Marks a test that overwrites the real system clipboard. Such tests are skipped
/// unless CLOTHESLINE_REAL_CLIPBOARD_TESTS=1 is set, so a plain `dotnet test`
/// never silently replaces the user's clipboard (docs/08 §7).
/// </summary>
public sealed class RealClipboardFactAttribute : FactAttribute
{
    public RealClipboardFactAttribute()
    {
        if (!RealClipboardTestsEnabled)
        {
            Skip = "Real clipboard tests are opt-in: set CLOTHESLINE_REAL_CLIPBOARD_TESTS=1.";
        }
    }

    public static bool RealClipboardTestsEnabled =>
        Environment.GetEnvironmentVariable("CLOTHESLINE_REAL_CLIPBOARD_TESTS") == "1";
}
