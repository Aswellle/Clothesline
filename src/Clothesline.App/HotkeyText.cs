using Clothesline.Windows;

namespace Clothesline.App;

/// <summary>Renders a hotkey combination as user-facing text (Ctrl+Alt+V).</summary>
public static class HotkeyText
{
    public static string Describe(uint modifiers, uint virtualKey)
    {
        var parts = new List<string>();
        if ((modifiers & Win32.ModControl) != 0)
        {
            parts.Add("Ctrl");
        }

        if ((modifiers & Win32.ModAlt) != 0)
        {
            parts.Add("Alt");
        }

        if ((modifiers & Win32.ModShift) != 0)
        {
            parts.Add("Shift");
        }

        if ((modifiers & Win32.ModWin) != 0)
        {
            parts.Add("Win");
        }

        // Key names via the framework mapping so digits, F-keys and punctuation
        // render correctly ((char)vk only works for letters).
        var key = System.Windows.Input.KeyInterop.KeyFromVirtualKey((int)virtualKey);
        parts.Add(key.ToString());
        return string.Join("+", parts);
    }
}
