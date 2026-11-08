using Clothesline.Windows;
using Xunit;

namespace Clothesline.Windows.Tests;

/// <summary>
/// Listener tests simulate WM_CLIPBOARDUPDATE delivery by posting the window message
/// directly; they never modify the user's real system clipboard.
/// </summary>
public class Win32ClipboardListenerTests
{
    private static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task Start_creates_listener_window_and_stop_releases_it()
    {
        await using var listener = new Win32ClipboardListener();

        await listener.StartAsync(CancellationToken.None);

        Assert.True(listener.IsRunning);
        Assert.NotEqual(IntPtr.Zero, listener.WindowHandle);

        await listener.StopAsync(CancellationToken.None);

        Assert.False(listener.IsRunning);
        Assert.Equal(IntPtr.Zero, listener.WindowHandle);
    }

    [Fact]
    public async Task Simulated_clipboard_notification_raises_event_with_current_sequence()
    {
        await using var listener = new Win32ClipboardListener();
        await listener.StartAsync(CancellationToken.None);

        var received = new TaskCompletionSource<uint>(TaskCreationOptions.RunContinuationsAsynchronously);
        listener.ClipboardChanged += (_, args) => received.TrySetResult(args.Sequence);

        // The OS delivers WM_CLIPBOARDUPDATE with wParam/lParam reserved (0);
        // posting the message directly simulates delivery without touching the clipboard.
        var hwnd = listener.WindowHandle;
        Assert.True(NativeMethods.PostMessageW(hwnd, NativeMethods.WM_CLIPBOARDUPDATE, IntPtr.Zero, IntPtr.Zero));

        var sequence = await received.Task.WaitAsync(TestTimeout, CancellationToken.None);
        Assert.Equal(NativeMethods.GetClipboardSequenceNumber(), sequence);

        await listener.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task Listener_can_be_stopped_and_started_again()
    {
        await using var listener = new Win32ClipboardListener();

        await listener.StartAsync(CancellationToken.None);
        await listener.StopAsync(CancellationToken.None);
        await listener.StartAsync(CancellationToken.None);

        Assert.True(listener.IsRunning);

        var received = new TaskCompletionSource<uint>(TaskCreationOptions.RunContinuationsAsynchronously);
        listener.ClipboardChanged += (_, args) => received.TrySetResult(args.Sequence);
        Assert.True(NativeMethods.PostMessageW(listener.WindowHandle, NativeMethods.WM_CLIPBOARDUPDATE, IntPtr.Zero, IntPtr.Zero));

        await received.Task.WaitAsync(TestTimeout, CancellationToken.None);

        await listener.StopAsync(CancellationToken.None);
        Assert.False(listener.IsRunning);
    }

    [Fact]
    public async Task Starting_twice_throws()
    {
        await using var listener = new Win32ClipboardListener();
        await listener.StartAsync(CancellationToken.None);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => listener.StartAsync(CancellationToken.None));

        await listener.StopAsync(CancellationToken.None);
    }
}
