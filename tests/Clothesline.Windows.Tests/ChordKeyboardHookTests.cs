using Clothesline.Core;
using Clothesline.Windows;
using Xunit;

namespace Clothesline.Windows.Tests;

/// <summary>
/// The ADR-015 chord predicate: the low-level hook must match exactly the
/// registered combination (Ctrl down, Alt down, no extra modifiers, key-down
/// only) and pass every other key through untouched.
/// </summary>
public class ChordKeyboardHookTests
{
    private static readonly HotkeyCombination Default = new(Win32.ModControl | Win32.ModAlt, 0x56);

    private const uint KeyDown = 0x0100;
    private const uint SysKeyDown = 0x0104;
    private const uint KeyUp = 0x0102;

    private static bool Match(int vk, uint msg, object flags, bool shift = false, bool win = false) =>
        ChordKeyboardHook.IsChordDown(vk, msg, Convert.ToUInt32(flags), shift, win, Default);

    [Fact]
    public void V_key_down_with_ctrl_and_alt_matches()
    {
        Assert.True(Match(0x56, KeyDown, NativeMethods.LLKHF_CONTROL | NativeMethods.LLKHF_ALTDOWN));
        // Alt held makes V a SYSKEYDOWN; both must match.
        Assert.True(Match(0x56, SysKeyDown, NativeMethods.LLKHF_CONTROL | NativeMethods.LLKHF_ALTDOWN));
    }

    [Fact]
    public void Key_up_never_matches()
    {
        Assert.False(Match(0x56, KeyUp, NativeMethods.LLKHF_CONTROL | NativeMethods.LLKHF_ALTDOWN));
    }

    [Fact]
    public void Other_keys_never_match()
    {
        var flags = NativeMethods.LLKHF_CONTROL | NativeMethods.LLKHF_ALTDOWN;
        Assert.False(Match(0x57, KeyDown, flags)); // W
        Assert.False(Match(0x51, KeyDown, flags)); // Q
    }

    [Fact]
    public void Missing_modifier_does_not_match()
    {
        Assert.False(Match(0x56, KeyDown, NativeMethods.LLKHF_CONTROL));
        Assert.False(Match(0x56, KeyDown, NativeMethods.LLKHF_ALTDOWN));
        Assert.False(Match(0x56, KeyDown, 0));
    }

    [Fact]
    public void Extra_shift_breaks_the_match()
    {
        var flags = NativeMethods.LLKHF_CONTROL | NativeMethods.LLKHF_ALTDOWN;
        Assert.False(Match(0x56, KeyDown, flags, shift: true));
    }

    [Fact]
    public void Extra_win_key_breaks_the_match()
    {
        var flags = NativeMethods.LLKHF_CONTROL | NativeMethods.LLKHF_ALTDOWN;
        Assert.False(Match(0x56, KeyDown, flags, win: true));
    }

    [Fact]
    public void Shift_variant_matches_only_when_registered()
    {
        var withShift = new HotkeyCombination(Win32.ModControl | Win32.ModAlt | Win32.ModShift, 0x56);
        var flags = Convert.ToUInt32(NativeMethods.LLKHF_CONTROL | NativeMethods.LLKHF_ALTDOWN);
        Assert.False(ChordKeyboardHook.IsChordDown(0x56, KeyDown, flags, shiftDown: false, winDown: false, withShift));
        Assert.True(ChordKeyboardHook.IsChordDown(0x56, KeyDown, flags, shiftDown: true, winDown: false, withShift));
    }

    [Fact]
    public void Other_modifier_combinations_do_not_match()
    {
        // Ctrl+Shift+V against the Ctrl+Alt+V registration.
        var ctrlShift = new HotkeyCombination(Win32.ModControl | Win32.ModShift, 0x56);
        Assert.False(ChordKeyboardHook.IsChordDown(0x56, KeyDown, Convert.ToUInt32(NativeMethods.LLKHF_CONTROL), shiftDown: true, winDown: false, ctrlShift));
    }
}
