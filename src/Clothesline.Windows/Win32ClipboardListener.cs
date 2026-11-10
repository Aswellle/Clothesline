using System.Runtime.InteropServices;

namespace Clothesline.Windows;

public sealed record ClipboardChangedEventArgs(uint Sequence);

/// <summary>
/// Contract for the Win32 clipboard format listener. Implementations must keep the
/// WM_CLIPBOARDUPDATE handler lightweight: read the sequence number and return.
/// The event is raised on the listener's message-loop thread.
/// </summary>
public interface IClipboardListener : IAsyncDisposable
{
    event EventHandler<ClipboardChangedEventArgs>? ClipboardChanged;

    Task StartAsync(CancellationToken cancellationToken);
}

/// <summary>
/// Hidden message-only window registered with AddClipboardFormatListener.
/// A dedicated thread creates the HWND, pumps messages and owns the lifetime;
/// Start/Stop cycles must not leak the HWND or leave the listener registered.
/// </summary>
public sealed class Win32ClipboardListener : IClipboardListener
{
    private const string WindowClassName = "Clothesline_Listener_b7e21";

    // Keeps the WndProc delegate referenced for the process lifetime; the OS
    // stores a raw function pointer, so a collected delegate would crash.
    private static readonly NativeMethods.WndProcDelegate WndProc = WndProcCore;

    private static readonly object RegistrationLock = new();
    private static bool _windowClassRegistered;

    private readonly object _stateLock = new();

    private Thread? _thread;
    private uint _threadId;
    private IntPtr _hwnd;
    private bool _listenerRegistered;
    private GCHandle _selfHandle;
    private TaskCompletionSource _startTcs = CreateStartTcs();
    private readonly ManualResetEventSlim _threadExited = new(false);
    private bool _disposed;

    public event EventHandler<ClipboardChangedEventArgs>? ClipboardChanged;

    /// <summary>
    /// Raised when the listener loop ends without a requested Stop — e.g. the
    /// message pump failed or the window was destroyed externally. The argument
    /// is a diagnostic reason (never content). Not raised during normal stop.
    /// </summary>
    public event EventHandler<string>? ListenerExited;

    /// <summary>Listener window handle; zero when not running.</summary>
    public IntPtr WindowHandle => _hwnd;

    public bool IsRunning => _hwnd != IntPtr.Zero;

    private volatile bool _stopping;

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        lock (_stateLock)
        {
            if (_thread is not null && _thread.IsAlive)
            {
                throw new InvalidOperationException("Clipboard listener is already running.");
            }

            _threadExited.Reset();
            _startTcs = CreateStartTcs();
            _threadId = 0;
            _thread = new Thread(ThreadProc)
            {
                IsBackground = true,
                Name = "Clothesline.ClipboardListener",
            };
            _thread.Start();
        }

        // ConfigureAwait(false): callers may block the WPF UI thread on this task;
        // the completion must not be marshalled back through the Dispatcher.
        await _startTcs.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Stops the message loop, unregisters the listener and destroys the HWND.</summary>
    public async Task StopAsync(CancellationToken cancellationToken = default)
    {
        var thread = _thread;
        if (thread is null)
        {
            return;
        }

        _stopping = true;

        var hwnd = _hwnd;
        var threadId = _threadId;

        // The listener thread publishes its id (and window) early in ThreadProc;
        // wait briefly for that publication before posting the stop signal, so a
        // Stop racing Start cannot post to thread id 0 and hang the join loop.
        var deadline = Environment.TickCount64 + 2000;
        while (threadId == 0 && hwnd == IntPtr.Zero && Environment.TickCount64 < deadline)
        {
            await Task.Delay(10, cancellationToken);
            threadId = _threadId;
            hwnd = _hwnd;
        }

        if (!ReferenceEquals(thread, Thread.CurrentThread))
        {
            if (threadId != 0)
            {
                NativeMethods.PostThreadMessageW(threadId, NativeMethods.WM_APP_STOP, IntPtr.Zero, IntPtr.Zero);
            }
            else if (hwnd != IntPtr.Zero)
            {
                // Fallback: the window procedure treats WM_CLOSE as DestroyWindow,
                // which ends the pump via WM_DESTROY/PostQuitMessage.
                NativeMethods.PostMessageW(hwnd, NativeMethods.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
            }
        }

        while (!thread.Join(50))
        {
            cancellationToken.ThrowIfCancellationRequested();
        }

        lock (_stateLock)
        {
            _thread = null;
            _threadId = 0;
            _hwnd = IntPtr.Zero;
            _listenerRegistered = false;
        }

        _stopping = false;
    }

    public ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return ValueTask.CompletedTask;
        }

        _disposed = true;
        StopAsync().GetAwaiter().GetResult();
        _threadExited.Dispose();
        return ValueTask.CompletedTask;
    }

    private static TaskCompletionSource CreateStartTcs() =>
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    private void ThreadProc()
    {
        string? exitReason = null;
        try
        {
            // The thread id is needed for PostThreadMessageW stop signals;
            // StopAsync tolerates it still being 0 while the thread starts up.
            _threadId = NativeMethods.GetCurrentThreadId();

            EnsureWindowClassRegistered();

            _selfHandle = GCHandle.Alloc(this);
            var hwnd = NativeMethods.CreateWindowExW(
                0,
                WindowClassName,
                null,
                0,
                0, 0, 0, 0,
                NativeMethods.HWND_MESSAGE,
                IntPtr.Zero,
                NativeMethods.GetModuleHandleW(null),
                IntPtr.Zero);

            if (hwnd == IntPtr.Zero)
            {
                throw NativeMethods.LastWin32("CreateWindowExW(listener)");
            }

            // SetWindowLongPtrW returns the previous value (0 for a fresh window),
            // so verify by reading the value back rather than treating 0 as failure.
            var selfPtr = GCHandle.ToIntPtr(_selfHandle);
            NativeMethods.SetWindowLongPtrW(hwnd, NativeMethods.GWLP_USERDATA, selfPtr);
            if (NativeMethods.GetWindowLongPtrW(hwnd, NativeMethods.GWLP_USERDATA) != selfPtr)
            {
                NativeMethods.DestroyWindow(hwnd);
                throw new InvalidOperationException("Could not attach listener state to the message-only window.");
            }

            if (!NativeMethods.AddClipboardFormatListener(hwnd))
            {
                NativeMethods.DestroyWindow(hwnd);
                throw NativeMethods.LastWin32("AddClipboardFormatListener");
            }

            lock (_stateLock)
            {
                _hwnd = hwnd;
                _listenerRegistered = true;
            }

            _startTcs.TrySetResult();

            exitReason = PumpMessages(hwnd);
        }
        catch (Exception ex)
        {
            _startTcs.TrySetException(ex);
            exitReason = $"startup-failed:{ex.GetType().Name}";
        }
        finally
        {
            CleanupOnListenerThread();
            _threadExited.Set();

            if (!_stopping && !_disposed && exitReason is not null)
            {
                try
                {
                    ListenerExited?.Invoke(this, exitReason);
                }
                catch (Exception)
                {
                    // Diagnostics must never break the thread teardown.
                }
            }
        }
    }

    /// <summary>Pumps until the stop signal, WM_QUIT or an error; returns a diagnostic reason.</summary>
    private string? PumpMessages(IntPtr hwnd)
    {
        while (true)
        {
            var result = NativeMethods.GetMessageW(out var msg, IntPtr.Zero, 0, 0);
            if (result == 0)
            {
                // WM_QUIT: expected after our own DestroyWindow (stop or fallback WM_CLOSE).
                return "message-loop-quit";
            }

            if (result < 0)
            {
                return "getmessage-error";
            }

            // Thread-posted stop signal: hwnd is null for PostThreadMessageW.
            if (msg.hwnd == IntPtr.Zero && msg.message == NativeMethods.WM_APP_STOP)
            {
                return null;
            }

            NativeMethods.TranslateMessage(ref msg);
            NativeMethods.DispatchMessageW(ref msg);
        }
    }

    private void CleanupOnListenerThread()
    {
        lock (_stateLock)
        {
            if (_listenerRegistered && _hwnd != IntPtr.Zero)
            {
                NativeMethods.RemoveClipboardFormatListener(_hwnd);
                _listenerRegistered = false;
            }

            if (_hwnd != IntPtr.Zero)
            {
                NativeMethods.DestroyWindow(_hwnd);
                _hwnd = IntPtr.Zero;
            }

            if (_selfHandle.IsAllocated)
            {
                _selfHandle.Free();
            }
        }
    }

    private static void EnsureWindowClassRegistered()
    {
        lock (RegistrationLock)
        {
            if (_windowClassRegistered)
            {
                return;
            }

            var wndClass = new NativeMethods.WNDCLASSEXW
            {
                cbSize = (uint)Marshal.SizeOf<NativeMethods.WNDCLASSEXW>(),
                lpfnWndProc = WndProc,
                hInstance = NativeMethods.GetModuleHandleW(null),
                lpszClassName = WindowClassName,
            };

            if (NativeMethods.RegisterClassExW(ref wndClass) == 0)
            {
                throw NativeMethods.LastWin32("RegisterClassExW(listener)");
            }

            _windowClassRegistered = true;
        }
    }

    private static IntPtr WndProcCore(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        var self = ResolveInstance(hwnd);
        if (self is null)
        {
            // WM_NCCREATE / WM_CREATE arrive before the instance is attached.
            return NativeMethods.DefWindowProcW(hwnd, msg, wParam, lParam);
        }

        switch (msg)
        {
            case NativeMethods.WM_CLIPBOARDUPDATE:
                var sequence = NativeMethods.GetClipboardSequenceNumber();
                self.ClipboardChanged?.Invoke(self, new ClipboardChangedEventArgs(sequence));
                return IntPtr.Zero;

            case NativeMethods.WM_CLOSE:
                NativeMethods.DestroyWindow(hwnd);
                return IntPtr.Zero;

            case NativeMethods.WM_DESTROY:
                NativeMethods.PostQuitMessage(0);
                return IntPtr.Zero;

            default:
                return NativeMethods.DefWindowProcW(hwnd, msg, wParam, lParam);
        }
    }

    private static Win32ClipboardListener? ResolveInstance(IntPtr hwnd)
    {
        var ptr = NativeMethods.GetWindowLongPtrW(hwnd, NativeMethods.GWLP_USERDATA);
        return ptr == IntPtr.Zero ? null : (Win32ClipboardListener?)GCHandle.FromIntPtr(ptr).Target;
    }
}
