using Clothesline.Core;
using Clothesline.Windows;
using Xunit;

namespace Clothesline.Windows.Tests;

/// <summary>
/// The ADR-015 chord predicate: the low-level hook must match exactly the
/// registered combination (Ctrl down, Alt down, no extra modifiers, key-down
/// only) and pass every other key through untouched. Ctrl/Shift/Win state is
/// supplied as explicit bools (the live callback reads GetAsyncKeyState);
/// the KBDLLHOOKSTRUCT flags only carry the Alt bit.
/// </summary>
public class ChordKeyboardHookTests
{
    private static readonly HotkeyCombination Default = new(Win32.ModControl | Win32.ModAlt, 0x56);

    private const uint KeyDown = 0x0100;
    private const uint SysKeyDown = 0x0104;
    private const uint KeyUp = 0x0102;

    private static bool Match(
        int vk,
        uint msg,
        bool ctrl = true,
        bool alt = true,
        bool shift = false,
        bool win = false,
        HotkeyCombination? combination = null) =>
        ChordKeyboardHook.IsChordDown(vk, msg, alt ? (uint)NativeMethods.LLKHF_ALTDOWN : 0u, ctrl, shift, win, combination ?? Default);

    [Fact]
    public void V_key_down_with_ctrl_and_alt_matches()
    {
        Assert.True(Match(0x56, KeyDown));
        // Alt held makes V a SYSKEYDOWN; both must match.
        Assert.True(Match(0x56, SysKeyDown));
    }

    [Fact]
    public void Key_up_never_matches()
    {
        Assert.False(Match(0x56, KeyUp));
    }

    [Fact]
    public void Other_keys_never_match()
    {
        Assert.False(Match(0x57, KeyDown)); // W
        Assert.False(Match(0x51, KeyDown)); // Q
    }

    [Fact]
    public void Missing_modifier_does_not_match()
    {
        Assert.False(Match(0x56, KeyDown, ctrl: false));
        Assert.False(Match(0x56, KeyDown, alt: false));
        Assert.False(Match(0x56, KeyDown, ctrl: false, alt: false));
    }

    [Fact]
    public void Extra_shift_breaks_the_match()
    {
        Assert.False(Match(0x56, KeyDown, shift: true));
    }

    [Fact]
    public void Extra_win_key_breaks_the_match()
    {
        Assert.False(Match(0x56, KeyDown, win: true));
    }

    [Fact]
    public void Shift_variant_matches_only_when_registered()
    {
        var withShift = new HotkeyCombination(Win32.ModControl | Win32.ModAlt | Win32.ModShift, 0x56);
        Assert.False(Match(0x56, KeyDown, combination: withShift));
        Assert.True(Match(0x56, KeyDown, shift: true, combination: withShift));
    }

    [Fact]
    public void Other_modifier_combinations_do_not_match()
    {
        // Ctrl+Shift+V against the Ctrl+Alt+V registration.
        var ctrlShift = new HotkeyCombination(Win32.ModControl | Win32.ModShift, 0x56);
        Assert.False(Match(0x56, KeyDown, alt: false, shift: true, combination: ctrlShift));
    }
}
