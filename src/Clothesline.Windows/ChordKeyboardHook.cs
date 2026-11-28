using System.Runtime.InteropServices;

namespace Clothesline.Windows;

/// <summary>
/// Low-level keyboard hook that watches for exactly the registered hotkey
/// chord (ADR-015). RegisterHotKey does not fire when the foreground window is
/// a UWP application frame — the chord is consumed before the hotkey path.
/// The hook sees every key first and can restore the chord in that scenario.
///
/// Privacy/stability contract: every key event that is not the exact chord is
/// passed to the next hook immediately — normal typing is never intercepted,
/// never inspected and never delayed. The chord press is reported once and
/// swallowed (it is ours). The hook runs on its own dedicated thread with a
/// message pump; the callback returns immediately after raising the event.
/// </summary>
public sealed class ChordKeyboardHook : IDisposable
{
    private const string WindowClassName = "Clothesline_HotkeyHook_5c11";

    /// <summary>The delegate identity handed to SetWindowsHookExW must live as
    /// long as the hook: a collectable delegate is GC'd while the system still
    /// calls it, and the next key press fails fast the whole process
    /// (crash captured live in round 22). Static root + static instance ref.</summary>
    private static readonly NativeMethods.LowLevelKeyboardProc HookProc = HookProcCore;
    private static ChordKeyboardHook? _active;

    private readonly object _stateLock = new();
    private Thread? _thread;
    private uint _threadId;
    private IntPtr _hook;
    private HotkeyCombination _combination = new(0, 0);
    private volatile bool _disposed;
    private GCHandle _selfHandle;

    /// <summary>Raised on the hook thread when the registered chord is pressed.</summary>
    public event EventHandler? ChordPressed;

    /// <summary>Raised when the hook could not be installed (degraded mode: the
    /// RegisterHotKey path keeps working for non-UWP foregrounds).</summary>
    public event EventHandler<string>? InstallationFailed;

    public bool Running { get; private set; }

    /// <summary>Static, side-effect-free chord predicate (unit-tested). The
    /// live callback supplies the modifier state from GetAsyncKeyState: the
    /// KBDLLHOOKSTRUCT flags carry no Ctrl bit at all — the widely-copied
    /// "LLKHF_CONTROL = 0x02" is LLKHF_LOWER_IL_INJECTED, and keying the
    /// match on it meant real hardware input never satisfied the chord.</summary>
    public static bool IsChordDown(
        int vkCode,
        uint message,
        uint llFlags,
        bool ctrlDown,
        bool shiftDown,
        bool winDown,
        HotkeyCombination combination)
    {
        if (vkCode != combination.VirtualKey)
        {
            return false;
        }

        if (message is not NativeMethods.WM_KEYDOWN and not NativeMethods.WM_SYSKEYDOWN)
        {
            return false;
        }

        if ((llFlags & NativeMethods.LLKHF_ALTDOWN) == 0)
        {
            return false;
        }

        var expected = combination.Modifiers;
        var wantsCtrl = (expected & Win32.ModControl) != 0;
        var wantsShift = (expected & Win32.ModShift) != 0;
        var wantsWin = (expected & Win32.ModWin) != 0;
        return ctrlDown == wantsCtrl && shiftDown == wantsShift && winDown == wantsWin;
    }

    public void Start(HotkeyCombination combination)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        lock (_stateLock)
        {
            if (_thread is not null && _thread.IsAlive)
            {
                throw new InvalidOperationException("Chord keyboard hook is already running.");
            }

            _combination = combination;
            _thread = new Thread(ThreadProc)
            {
                IsBackground = true,
                Name = "Clothesline.HotkeyHook",
            };
            _thread.Start();
        }
    }

    /// <summary>Updates the watched chord (hotkey re-registration path).</summary>
    public void UpdateCombination(HotkeyCombination combination)
    {
        lock (_stateLock)
        {
            _combination = combination;
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        uint threadId;
        lock (_stateLock)
        {
            threadId = _threadId;
        }

        if (threadId != 0)
        {
            NativeMethods.PostThreadMessageW(threadId, NativeMethods.WM_APP_HOOK_STOP, IntPtr.Zero, IntPtr.Zero);
            _thread?.Join(TimeSpan.FromSeconds(3));
        }
    }

    private void ThreadProc()
    {
        _threadId = NativeMethods.GetCurrentThreadId();
        var hook = IntPtr.Zero;
        try
        {
            _selfHandle = GCHandle.Alloc(this);
            _active = this;
            hook = NativeMethods.SetWindowsHookExW(
                NativeMethods.WH_KEYBOARD_LL, HookProc, NativeMethods.GetModuleHandleW(null), 0);
            if (hook == IntPtr.Zero)
            {
                Running = false;
                InstallationFailed?.Invoke(this, $"install failed: win32 {Marshal.GetLastWin32Error()}");
                return;
            }

            lock (_stateLock)
            {
                _hook = hook;
            }

            Running = true;
            PumpMessages();
        }
        finally
        {
            if (hook != IntPtr.Zero)
            {
                NativeMethods.UnhookWindowsHookEx(hook);
            }

            lock (_stateLock)
            {
                _hook = IntPtr.Zero;
            }

            if (ReferenceEquals(_active, this))
            {
                _active = null;
            }

            _selfHandle.Free();
            Running = false;
        }
    }

    /// <summary>Pumps until the stop signal; the LL hook callbacks dispatch on
    /// this thread, so it must keep pumping while the hook is installed.</summary>
    private void PumpMessages()
    {
        while (true)
        {
            var result = NativeMethods.GetMessageW(out var msg, IntPtr.Zero, 0, 0);
            if (result <= 0)
            {
                return;
            }

            if (msg.hwnd == IntPtr.Zero && msg.message == NativeMethods.WM_APP_HOOK_STOP)
            {
                return;
            }

            NativeMethods.TranslateMessage(ref msg);
            NativeMethods.DispatchMessageW(ref msg);
        }
    }

    private static IntPtr HookProcCore(int nCode, IntPtr wParam, IntPtr lParam)
    {
        var self = _active;
        if (self is null)
        {
            return NativeMethods.CallNextHookEx(IntPtr.Zero, nCode, wParam, lParam);
        }

        return self.HookProcImpl(nCode, wParam, lParam);
    }

    private IntPtr HookProcImpl(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            var info = Marshal.PtrToStructure<NativeMethods.KBDLLHOOKSTRUCT>(lParam);
            var message = (uint)wParam;
            var combination = _combination;
            if (IsChordDown(
                    (int)info.vkCode,
                    message,
                    info.flags,
                    CtrlDown(),
                    ShiftDown(),
                    WinDown(),
                    combination))
            {
                try
                {
                    ChordPressed?.Invoke(this, EventArgs.Empty);
                }
                catch (Exception)
                {
                    // The hook must return immediately; subscriber failures
                    // (already marshalled via BeginInvoke) never break input.
                }

                return new IntPtr(1); // the chord is ours; do not forward
            }
        }

        return NativeMethods.CallNextHookEx(IntPtr.Zero, nCode, wParam, lParam);
    }

    private static bool CtrlDown() =>
        (NativeMethods.GetAsyncKeyState(0x11) & 0x8000) != 0; // VK_CONTROL: either Ctrl key

    private static bool ShiftDown() =>
        (NativeMethods.GetAsyncKeyState(0x10) & 0x8000) != 0;

    private static bool WinDown() =>
        (NativeMethods.GetAsyncKeyState(0x5B) & 0x8000) != 0 ||
        (NativeMethods.GetAsyncKeyState(0x5C) & 0x8000) != 0;
}
