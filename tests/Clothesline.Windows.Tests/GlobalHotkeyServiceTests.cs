using Clothesline.Windows;
using Xunit;

namespace Clothesline.Windows.Tests;

/// <summary>
/// Hotkey registration tests only register/release hotkeys — they never send
/// input and never touch the clipboard. WM_HOTKEY delivery under real key
/// presses is a desktop acceptance item.
///
/// The combinations here are deliberately unlikely ones (Ctrl+Alt+Shift+F13+),
/// NOT the app's default Ctrl+Alt+V: registering the default made these tests
/// fail randomly whenever a Clothesline instance (or any other program) held
/// that very chord.
/// </summary>
public class GlobalHotkeyServiceTests
{
    private static readonly HotkeyCombination RareA = new(
        NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT | NativeMethods.MOD_SHIFT, 0x7C); // F13

    private static readonly HotkeyCombination RareB = new(
        NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT | NativeMethods.MOD_SHIFT, 0x7D); // F14

    private static async Task WaitForAsync(Func<bool> condition, int timeoutMs = 5000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTime.UtcNow < deadline)
        {
            if (condition())
            {
                return;
            }

            await Task.Delay(25);
        }

        Assert.Fail("condition was not reached before the timeout");
    }

    [Fact]
    public async Task Start_registers_the_combination_and_stop_releases_it()
    {
        using var service = new GlobalHotkeyService();
        string? failure = null;
        service.RegistrationFailed += (_, message) => failure = message;

        service.Start(RareA);
        await WaitForAsync(() => service.CurrentCombination is not null || failure is not null);

        Assert.Null(failure);
        Assert.NotNull(service.CurrentCombination);

        service.Stop();
        Assert.Null(service.CurrentCombination);
    }

    [Fact]
    public async Task Second_service_with_same_combination_reports_conflict()
    {
        using var first = new GlobalHotkeyService();
        first.Start(RareA);
        await WaitForAsync(() => first.CurrentCombination is not null);

        using var second = new GlobalHotkeyService();
        string? failure = null;
        second.RegistrationFailed += (_, message) => failure = message;
        second.Start(RareA);

        await WaitForAsync(() => failure is not null);
        Assert.NotNull(failure);

        first.Stop();
    }

    [Fact]
    public async Task Change_combination_switches_the_registration()
    {
        // Regression for the cross-thread registration bug: the swap used to
        // run on the caller's thread and always failed, so settings changes
        // silently never took effect.
        using var service = new GlobalHotkeyService();
        service.Start(RareA);
        await WaitForAsync(() => service.CurrentCombination is not null);

        string? failure = null;
        service.RegistrationFailed += (_, message) => failure = message;

        var changed = service.TryChangeCombination(RareB);

        Assert.True(changed, failure);
        Assert.Null(failure);
        Assert.Equal(RareB, service.CurrentCombination);

        service.Stop();
    }

    [Fact]
    public async Task Change_combination_keeps_old_on_conflict()
    {
        using var holder = new GlobalHotkeyService();
        holder.Start(RareB);
        await WaitForAsync(() => holder.CurrentCombination is not null);

        using var service = new GlobalHotkeyService();
        service.Start(RareA);
        await WaitForAsync(() => service.CurrentCombination is not null);

        string? failure = null;
        service.RegistrationFailed += (_, message) => failure = message;
        var changed = service.TryChangeCombination(RareB); // taken by holder

        Assert.False(changed);
        Assert.NotNull(failure);
        Assert.Equal(RareA, service.CurrentCombination);

        holder.Stop();
        service.Stop();
    }
}
