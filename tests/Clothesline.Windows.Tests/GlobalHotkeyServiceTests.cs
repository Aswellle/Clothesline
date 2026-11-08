using Clothesline.Windows;
using Xunit;

namespace Clothesline.Windows.Tests;

/// <summary>
/// Hotkey registration tests only register/release hotkeys — they never send
/// input and never touch the clipboard. WM_HOTKEY delivery under real key
/// presses is a desktop acceptance item.
/// </summary>
public class GlobalHotkeyServiceTests
{
    private static readonly HotkeyCombination CtrlAltV = new(NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT, 0x56);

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
    }

    [Fact]
    public async Task Start_registers_the_combination_and_stop_releases_it()
    {
        using var service = new GlobalHotkeyService();
        string? failure = null;
        service.RegistrationFailed += (_, message) => failure = message;

        service.Start(CtrlAltV);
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
        first.Start(CtrlAltV);
        await WaitForAsync(() => first.CurrentCombination is not null);

        using var second = new GlobalHotkeyService();
        string? failure = null;
        second.RegistrationFailed += (_, message) => failure = message;
        second.Start(CtrlAltV);

        await WaitForAsync(() => failure is not null);
        Assert.NotNull(failure);

        first.Stop();
    }

    [Fact]
    public async Task Change_combination_keeps_old_on_conflict()
    {
        using var holder = new GlobalHotkeyService();
        holder.Start(CtrlAltV);
        await WaitForAsync(() => holder.CurrentCombination is not null);

        using var service = new GlobalHotkeyService();
        service.Start(new HotkeyCombination(NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT, 0x4D)); // Ctrl+Alt+M
        await WaitForAsync(() => service.CurrentCombination is not null);

        string? failure = null;
        service.RegistrationFailed += (_, message) => failure = message;
        var changed = service.TryChangeCombination(CtrlAltV); // taken by holder

        Assert.False(changed);
        Assert.NotNull(failure);
        Assert.Equal(new HotkeyCombination(NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT, 0x4D), service.CurrentCombination);

        holder.Stop();
        service.Stop();
    }
}
