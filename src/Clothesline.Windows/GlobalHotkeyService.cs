using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Clothesline.Windows;

public sealed record HotkeyCombination(uint Modifiers, uint VirtualKey)
{
    public override string ToString() => $"{Modifiers:X}+VK{VirtualKey}";
}

/// <summary>
/// Global hotkey via RegisterHotKey on a dedicated message window thread.
/// Re-registration follows the documented rule: register the new combination
/// first; on success release the old one; on failure keep the old combination
/// and surface the error instead of silently dropping the hotkey.
/// </summary>
public sealed class GlobalHotkeyService : IDisposable
{
    private const string WindowClassName = "Clothesline_Hotkey_c41d9";

    /// <summary>Window message that carries a re-registration request onto
    /// the hotkey thread: RegisterHotKey/UnregisterHotKey must run on the
    /// thread that created the window, and the settings path calls this
    /// service from the UI thread.</summary>
    private const uint RehotkeyMessage = 0x8000 + 3; // WM_APP+3

    private static readonly NativeMethods.WndProcDelegate WndProc = WndProcCore;

    private readonly object _stateLock = new();
    private Thread? _thread;
    private IntPtr _hwnd;
    private int _currentHotkeyId = -1;
    private HotkeyCombination _currentCombination = new(0, 0);
    private GCHandle _selfHandle;
    private bool _disposed;

    /// <summary>Raised on the hotkey window thread when the combination is pressed.</summary>
    public event EventHandler? Activated;

    /// <summary>Raised when registration fails (e.g. conflict) with a diagnostic message.</summary>
    public event EventHandler<string>? RegistrationFailed;

    /// <summary>Raised when the ADR-015 chord hook could not be installed. The
    /// service keeps working via RegisterHotKey for non-UWP foregrounds.</summary>
    public event EventHandler<string>? HookInstallationFailed;

    /// <summary>
    /// Raised when the hotkey message loop ends without a requested Stop
    /// (GetMessage error). The hotkey is dead at that point; the argument is
    /// a diagnostic reason (never content).
    /// </summary>
    public event EventHandler<string>? ServiceExited;

    private readonly ChordKeyboardHook _chordHook = new();

    public HotkeyCombination? CurrentCombination => _currentHotkeyId >= 0 ? _currentCombination : null;

    public void Start(HotkeyCombination combination)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        lock (_stateLock)
        {
            if (_thread is not null && _thread.IsAlive)
            {
                throw new InvalidOperationException("Hotkey service is already running.");
            }

            _currentCombination = combination;
            _thread = new Thread(ThreadProc)
            {
                IsBackground = true,
                Name = "Clothesline.Hotkey",
            };
            _thread.Start();

            // ADR-015: the chord hook is the UWP-foreground fallback for the
            // same combination. It swallows the chord itself, so RegisterHotKey
            // never sees a second trigger and no dedup is needed.
            _chordHook.ChordPressed += (_, e) => Activated?.Invoke(this, e);
            _chordHook.InstallationFailed += (_, message) =>
                HookInstallationFailed?.Invoke(this, message);
            _chordHook.Start(combination);
        }
    }

    /// <summary>State of one re-registration request handed to the hotkey
    /// thread via <see cref="RehotkeyMessage"/>.</summary>
    private sealed class PendingChange
    {
        public bool Success;

        public string? FailureMessage;
    }

    private PendingChange? _pendingChange;
    private ManualResetEventSlim? _changeCompleted;

    /// <summary>
    /// Attempts to switch to a new combination; keeps the old one on failure.
    /// The registration itself runs on the hotkey thread (RegisterHotKey is
    /// bound to the thread that created the window — a cross-thread call
    /// always fails), and this method waits for the outcome.
    /// </summary>
    public bool TryChangeCombination(HotkeyCombination newCombination)
    {
        var hwnd = _hwnd;
        if (hwnd == IntPtr.Zero)
        {
            return false;
        }

        var completion = new ManualResetEventSlim(false);
        var request = new PendingChange();
        lock (_stateLock)
        {
            _pendingChange = request;
            _changeCompleted = completion;
        }

        if (!NativeMethods.PostMessageW(hwnd, RehotkeyMessage, (IntPtr)newCombination.Modifiers, (IntPtr)newCombination.VirtualKey))
        {
            lock (_stateLock)
            {
                _pendingChange = null;
                _changeCompleted = null;
            }

            completion.Dispose();
            RegistrationFailed?.Invoke(this, "re-register could not be posted");
            return false;
        }

        var signalled = completion.Wait(TimeSpan.FromSeconds(2));
        lock (_stateLock)
        {
            _pendingChange = null;
            _changeCompleted = null;
        }

        completion.Dispose();
        if (!signalled)
        {
            RegistrationFailed?.Invoke(this, "re-register timed out");
            return false;
        }

        if (!request.Success)
        {
            RegistrationFailed?.Invoke(this, request.FailureMessage ?? "re-register failed");
            return false;
        }

        _chordHook.UpdateCombination(newCombination);
        return true;
    }

    /// <summary>Runs on the hotkey thread: performs the register-new /
    /// unregister-old swap and reports the outcome back to the waiter.</summary>
    private void HandleRehotkey(uint modifiers, uint virtualKey)
    {
        PendingChange? request;
        ManualResetEventSlim? completion;
        lock (_stateLock)
        {
            request = _pendingChange;
            completion = _changeCompleted;
        }

        if (request is null || completion is null)
        {
            return;
        }

        lock (_stateLock)
        {
            if (_currentHotkeyId >= 0)
            {
                if (NativeMethods.RegisterHotKey(_hwnd, _currentHotkeyId + 100, modifiers, virtualKey))
                {
                    NativeMethods.UnregisterHotKey(_hwnd, _currentHotkeyId);
                    _currentHotkeyId += 100;
                    _currentCombination = new HotkeyCombination(modifiers, virtualKey);
                    request.Success = true;
                }
                else
                {
                    request.Success = false;
                    request.FailureMessage = $"register failed: win32 {Marshal.GetLastWin32Error()}";
                }
            }
            else
            {
                if (NativeMethods.RegisterHotKey(_hwnd, 1, modifiers, virtualKey))
                {
                    _currentHotkeyId = 1;
                    _currentCombination = new HotkeyCombination(modifiers, virtualKey);
                    request.Success = true;
                }
                else
                {
                    request.Success = false;
                    request.FailureMessage = $"register failed: win32 {Marshal.GetLastWin32Error()}";
                }
            }

            completion.Set();
        }
    }

    public void Stop()
    {
        var thread = _thread;
        if (thread is null)
        {
            return;
        }

        // Wait briefly for the hotkey thread to publish its id before posting
        // the stop signal; a Stop racing Start must not post to thread id 0.
        var deadline = Environment.TickCount64 + 2000;
        var threadId = _threadIdSnapshot;
        while (threadId == 0 && Environment.TickCount64 < deadline)
        {
            Thread.Sleep(10);
            threadId = _threadIdSnapshot;
        }

        if (!ReferenceEquals(thread, Thread.CurrentThread) && threadId != 0)
        {
            NativeMethods.PostThreadMessageW(threadId, NativeMethods.WM_APP_STOP, IntPtr.Zero, IntPtr.Zero);
        }

        thread.Join(TimeSpan.FromSeconds(2));

        lock (_stateLock)
        {
            _thread = null;
            _hwnd = IntPtr.Zero;
            _currentHotkeyId = -1;
        }
    }

    private uint _threadIdSnapshot;

    private void ThreadProc()
    {
        _threadIdSnapshot = NativeMethods.GetCurrentThreadId();

        try
        {
            EnsureWindowClassRegistered();

            _selfHandle = GCHandle.Alloc(this);
            var hwnd = NativeMethods.CreateWindowExW(
                0, WindowClassName, null, 0, 0, 0, 0, 0,
                NativeMethods.HWND_MESSAGE, IntPtr.Zero,
                NativeMethods.GetModuleHandleW(null), IntPtr.Zero);
            if (hwnd == IntPtr.Zero)
            {
                throw NativeMethods.LastWin32("CreateWindowExW(hotkey)");
            }

            var selfPtr = GCHandle.ToIntPtr(_selfHandle);
            NativeMethods.SetWindowLongPtrW(hwnd, NativeMethods.GWLP_USERDATA, selfPtr);
            if (NativeMethods.GetWindowLongPtrW(hwnd, NativeMethods.GWLP_USERDATA) != selfPtr)
            {
                NativeMethods.DestroyWindow(hwnd);
                throw new InvalidOperationException("Could not attach hotkey state to the window.");
            }

            if (!NativeMethods.RegisterHotKey(hwnd, 1, _currentCombination.Modifiers, _currentCombination.VirtualKey))
            {
                var error = Marshal.GetLastWin32Error();
                NativeMethods.DestroyWindow(hwnd);
                RegistrationFailed?.Invoke(this, $"register failed: win32 {error}");
                return;
            }

            lock (_stateLock)
            {
                _hwnd = hwnd;
                _currentHotkeyId = 1;
            }

            while (NativeMethods.GetMessageW(out var msg, IntPtr.Zero, 0, 0) > 0)
            {
                if (msg.hwnd == IntPtr.Zero && msg.message == NativeMethods.WM_APP_STOP)
                {
                    return;
                }

                NativeMethods.TranslateMessage(ref msg);
                NativeMethods.DispatchMessageW(ref msg);
            }

            // GetMessage only falls through here on error (the stop signal
            // returns from inside the loop); the hotkey is dead at this
            // point — surface it instead of dying silently.
            ServiceExited?.Invoke(this, $"message-loop-error:{Marshal.GetLastWin32Error()}");
        }
        catch (Exception ex)
        {
            RegistrationFailed?.Invoke(this, ex.Message);
        }
        finally
        {
            lock (_stateLock)
            {
                if (_hwnd != IntPtr.Zero)
                {
                    if (_currentHotkeyId >= 0)
                    {
                        NativeMethods.UnregisterHotKey(_hwnd, _currentHotkeyId);
                    }

                    NativeMethods.DestroyWindow(_hwnd);
                    _hwnd = IntPtr.Zero;
                    _currentHotkeyId = -1;
                }

                if (_selfHandle.IsAllocated)
                {
                    _selfHandle.Free();
                }
            }
        }
    }

    private static void EnsureWindowClassRegistered()
    {
        var wndClass = new NativeMethods.WNDCLASSEXW
        {
            cbSize = (uint)Marshal.SizeOf<NativeMethods.WNDCLASSEXW>(),
            lpfnWndProc = WndProc,
            hInstance = NativeMethods.GetModuleHandleW(null),
            lpszClassName = WindowClassName,
        };

        if (NativeMethods.RegisterClassExW(ref wndClass) == 0)
        {
            // ERROR_CLASS_ALREADY_EXISTS is fine across Start/Stop cycles.
            if (Marshal.GetLastWin32Error() != 1410)
            {
                throw NativeMethods.LastWin32("RegisterClassExW(hotkey)");
            }
        }
    }

    private static IntPtr WndProcCore(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        var ptr = NativeMethods.GetWindowLongPtrW(hwnd, NativeMethods.GWLP_USERDATA);
        if (ptr == IntPtr.Zero)
        {
            return NativeMethods.DefWindowProcW(hwnd, msg, wParam, lParam);
        }

        var self = (GlobalHotkeyService?)GCHandle.FromIntPtr(ptr).Target;
        if (self is null)
        {
            return NativeMethods.DefWindowProcW(hwnd, msg, wParam, lParam);
        }

        if (msg == NativeMethods.WM_HOTKEY)
        {
            self.Activated?.Invoke(self, EventArgs.Empty);
            return IntPtr.Zero;
        }

        if (msg == RehotkeyMessage)
        {
            self.HandleRehotkey((uint)wParam, (uint)lParam);
            return IntPtr.Zero;
        }

        return NativeMethods.DefWindowProcW(hwnd, msg, wParam, lParam);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Stop();
        _chordHook.Dispose();
    }
}
