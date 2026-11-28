using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Clothesline.Windows;

/// <summary>
/// Notification-area icon on a dedicated message window thread.
/// The App supplies menu entries; the service raises MenuSelected with the id.
/// </summary>
public sealed class TrayIconService : IDisposable
{
    private const string WindowClassName = "Clothesline_Tray_e59a2";
    private const uint CallbackMessage = 0x8000 + 2; // WM_APP+2
    private const uint WmContextMenu = 0x007B;

    private static readonly NativeMethods.WndProcDelegate WndProc = WndProcCore;

    private readonly object _stateLock = new();
    private Thread? _thread;
    private IntPtr _hwnd;
    private IntPtr _icon;
    private bool _ownsIcon;
    private GCHandle _selfHandle;
    private bool _iconAdded;
    private bool _disposed;
    private uint _threadId;

    private IReadOnlyList<(int Id, string Label, bool Checked, bool Enabled)> _menuItems =
        Array.Empty<(int, string, bool, bool)>();

    /// <summary>Left click / double click activation.</summary>
    public event EventHandler? Activated;

    /// <summary>Raised with the selected menu id (popup menu runs on the tray thread).</summary>
    public event EventHandler<int>? MenuSelected;

    /// <summary>
    /// Raised when the tray thread ends without a requested Stop — e.g. the
    /// notification icon could not be created (taskbar not ready at autostart).
    /// The argument is a diagnostic reason (never content). Not raised during
    /// normal stop.
    /// </summary>
    public event EventHandler<string>? TrayExited;

    public void Start(string tooltip, IReadOnlyList<(int Id, string Label, bool Checked, bool Enabled)> menuItems)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        lock (_stateLock)
        {
            if (_thread is not null && _thread.IsAlive)
            {
                throw new InvalidOperationException("Tray icon service is already running.");
            }

            _menuItems = menuItems;
            _thread = new Thread(() => ThreadProc(tooltip))
            {
                IsBackground = true,
                Name = "Clothesline.Tray",
            };
            _thread.Start();
        }
    }

    /// <summary>Updates the menu definition (next right-click reflects it).</summary>
    public void UpdateMenu(IReadOnlyList<(int Id, string Label, bool Checked, bool Enabled)> menuItems)
    {
        lock (_stateLock)
        {
            _menuItems = menuItems;
        }
    }

    public void Stop()
    {
        var thread = _thread;
        if (thread is null)
        {
            return;
        }

        // Wait briefly for the tray thread to publish its id before posting the
        // stop signal; a Stop racing Start must not post to thread id 0.
        var deadline = Environment.TickCount64 + 2000;
        var threadId = _threadId;
        while (threadId == 0 && Environment.TickCount64 < deadline)
        {
            Thread.Sleep(10);
            threadId = _threadId;
        }

        if (threadId != 0)
        {
            NativeMethods.PostThreadMessageW(threadId, NativeMethods.WM_APP_STOP, IntPtr.Zero, IntPtr.Zero);
        }

        // A thread message is swallowed by the modal loop TrackPopupMenuEx
        // runs while the tray menu is open (dispatched to no window). A
        // window message makes it into that loop and our WndProc turns it
        // into a real shutdown, so the stop signal cannot be lost.
        var hwnd = _hwnd;
        if (hwnd != IntPtr.Zero)
        {
            NativeMethods.PostMessageW(hwnd, NativeMethods.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
        }

        var exited = thread.Join(TimeSpan.FromSeconds(2));

        lock (_stateLock)
        {
            if (exited)
            {
                _thread = null;
                _hwnd = IntPtr.Zero;
            }
        }

        if (!exited)
        {
            // Leave the fields intact: clearing them here would let a later
            // Start spawn a second icon while the first one leaks, and the
            // still-running thread could never clean up (its finally guards
            // on _hwnd). The process exit reclaims it; report the anomaly.
            try
            {
                TrayExited?.Invoke(this, "stop timed out: tray thread still running");
            }
            catch (Exception)
            {
                // Diagnostics must never break the caller.
            }
        }
    }

    private void ThreadProc(string tooltip)
    {
        _threadId = NativeMethods.GetCurrentThreadId();
        string? exitReason = null;

        try
        {
            RegisterClassOnce();

            _selfHandle = GCHandle.Alloc(this);
            var hwnd = NativeMethods.CreateWindowExW(
                0, WindowClassName, null, 0, 0, 0, 0, 0,
                NativeMethods.HWND_MESSAGE, IntPtr.Zero,
                NativeMethods.GetModuleHandleW(null), IntPtr.Zero);
            if (hwnd == IntPtr.Zero)
            {
                throw NativeMethods.LastWin32("CreateWindowExW(tray)");
            }

            var selfPtr = GCHandle.ToIntPtr(_selfHandle);
            NativeMethods.SetWindowLongPtrW(hwnd, NativeMethods.GWLP_USERDATA, selfPtr);
            if (NativeMethods.GetWindowLongPtrW(hwnd, NativeMethods.GWLP_USERDATA) != selfPtr)
            {
                NativeMethods.DestroyWindow(hwnd);
                throw new InvalidOperationException("Could not attach tray state to the window.");
            }

            (_icon, _ownsIcon) = LoadAppIcon();
            var data = new NativeMethods.NOTIFYICONDATAW
            {
                cbSize = Marshal.SizeOf<NativeMethods.NOTIFYICONDATAW>(),
                hWnd = hwnd,
                uID = 1,
                uFlags = NativeMethods.NIF_MESSAGE | NativeMethods.NIF_ICON | NativeMethods.NIF_TIP,
                uCallbackMessage = CallbackMessage,
                hIcon = _icon,
                szTip = tooltip,
            };

            if (!NativeMethods.Shell_NotifyIconW(NativeMethods.NIM_ADD, ref data))
            {
                NativeMethods.DestroyWindow(hwnd);
                throw NativeMethods.LastWin32("Shell_NotifyIconW(NIM_ADD)");
            }

            lock (_stateLock)
            {
                _hwnd = hwnd;
                _iconAdded = true;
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

            // GetMessage only falls through here on error (0 = WM_QUIT,
            // negative = error); the stop signal returns from inside the
            // loop. Surface the abnormal end instead of dying silently.
            exitReason = $"message-loop-error:{Marshal.GetLastWin32Error()}";
        }
        catch (Exception ex)
        {
            // An exception here would otherwise be unhandled on this thread
            // and terminate the process (e.g. the taskbar not being ready at
            // autostart); degrade to running without a tray icon instead.
            exitReason = $"startup-failed:{ex.GetType().Name}";
        }
        finally
        {
            lock (_stateLock)
            {
                if (_iconAdded && _hwnd != IntPtr.Zero)
                {
                    var data = new NativeMethods.NOTIFYICONDATAW
                    {
                        cbSize = Marshal.SizeOf<NativeMethods.NOTIFYICONDATAW>(),
                        hWnd = _hwnd,
                        uID = 1,
                    };
                    NativeMethods.Shell_NotifyIconW(NativeMethods.NIM_DELETE, ref data);
                    _iconAdded = false;
                }

                if (_hwnd != IntPtr.Zero)
                {
                    NativeMethods.DestroyWindow(_hwnd);
                    _hwnd = IntPtr.Zero;
                }

                if (_ownsIcon && _icon != IntPtr.Zero)
                {
                    NativeMethods.DestroyIcon(_icon);
                }

                _icon = IntPtr.Zero;
                _ownsIcon = false;

                if (_selfHandle.IsAllocated)
                {
                    _selfHandle.Free();
                }
            }

            if (!_disposed && exitReason is not null)
            {
                try
                {
                    TrayExited?.Invoke(this, exitReason);
                }
                catch (Exception)
                {
                    // Diagnostics must never break the thread teardown.
                }
            }
        }
    }

    /// <summary>
    /// Loads the application's own icon at the notification-area size.
    /// The apphost embeds the icon group from ApplicationIcon under
    /// IDI_APPLICATION; LoadImage picks the best frame for the current DPI
    /// (16/20/24/32/40/48 are all present) instead of scaling a single bitmap.
    /// Falls back to extracting the icon group from the executable, then to
    /// the generic Windows icon.
    /// </summary>
    private static (IntPtr Icon, bool Owned) LoadAppIcon()
    {
        var cx = Math.Max(16, NativeMethods.GetSystemMetrics(NativeMethods.SM_CXSMICON));
        var cy = Math.Max(16, NativeMethods.GetSystemMetrics(NativeMethods.SM_CYSMICON));
        var icon = NativeMethods.LoadImageW(
            NativeMethods.GetModuleHandleW(null), "#32512",
            NativeMethods.IMAGE_ICON, cx, cy, NativeMethods.LR_DEFAULTCOLOR);
        if (icon != IntPtr.Zero)
        {
            return (icon, true);
        }

        var exe = Environment.ProcessPath;
        if (!string.IsNullOrEmpty(exe) &&
            NativeMethods.ExtractIconExW(exe, 0, out var large, out var small, 1) > 0)
        {
            if (small != IntPtr.Zero)
            {
                if (large != IntPtr.Zero)
                {
                    NativeMethods.DestroyIcon(large);
                }

                return (small, true);
            }

            if (large != IntPtr.Zero)
            {
                return (large, true);
            }
        }

        return (NativeMethods.LoadIconW(IntPtr.Zero, "#32512"), false);
    }

    private static void RegisterClassOnce()
    {
        var wndClass = new NativeMethods.WNDCLASSEXW
        {
            cbSize = (uint)Marshal.SizeOf<NativeMethods.WNDCLASSEXW>(),
            lpfnWndProc = WndProc,
            hInstance = NativeMethods.GetModuleHandleW(null),
            lpszClassName = WindowClassName,
        };

        if (NativeMethods.RegisterClassExW(ref wndClass) == 0 && Marshal.GetLastWin32Error() != 1410)
        {
            throw NativeMethods.LastWin32("RegisterClassExW(tray)");
        }
    }

    private static IntPtr WndProcCore(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        var ptr = NativeMethods.GetWindowLongPtrW(hwnd, NativeMethods.GWLP_USERDATA);
        if (ptr == IntPtr.Zero)
        {
            return NativeMethods.DefWindowProcW(hwnd, msg, wParam, lParam);
        }

        var self = (TrayIconService?)GCHandle.FromIntPtr(ptr).Target;
        if (self is null)
        {
            return NativeMethods.DefWindowProcW(hwnd, msg, wParam, lParam);
        }

        if (msg == CallbackMessage)
        {
            var mouse = (uint)lParam.ToInt64();
            // 0x0202 = WM_LBUTTONUP, 0x0203 = WM_LBUTTONDBLCLK, WM_CONTEXTMENU on some shells
            if (mouse is 0x0202 or 0x0203)
            {
                self.Activated?.Invoke(self, EventArgs.Empty);
                return IntPtr.Zero;
            }

            if (mouse is 0x0205 or WmContextMenu) // WM_RBUTTONUP
            {
                self.ShowMenu(hwnd);
                return IntPtr.Zero;
            }
        }

        if (msg == NativeMethods.WM_CLOSE)
        {
            // Stop fallback that survives the TrackPopupMenuEx modal loop:
            // destroy the window and quit the pump so the tray thread ends.
            NativeMethods.DestroyWindow(hwnd);
            NativeMethods.PostQuitMessage(0);
            return IntPtr.Zero;
        }

        return NativeMethods.DefWindowProcW(hwnd, msg, wParam, lParam);
    }

    private void ShowMenu(IntPtr hwnd)
    {
        // Foreground trick so the menu dismisses when clicking elsewhere.
        NativeMethods.SetForegroundWindow(hwnd);

        var menu = NativeMethods.CreatePopupMenu();
        if (menu == IntPtr.Zero)
        {
            return;
        }

        try
        {
            IReadOnlyList<(int Id, string Label, bool Checked, bool Enabled)> items;
            lock (_stateLock)
            {
                items = _menuItems;
            }

            foreach (var (id, label, @checked, enabled) in items)
            {
                var flags = NativeMethods.MF_STRING;
                if (@checked)
                {
                    flags |= NativeMethods.MF_CHECKED;
                }

                if (!enabled)
                {
                    flags |= NativeMethods.MF_GRAYED;
                }

                NativeMethods.AppendMenuW(menu, flags, (nuint)id, label);
            }

            NativeMethods.GetCursorPos(out var pt);
            var selected = NativeMethods.TrackPopupMenuEx(
                menu,
                NativeMethods.TPM_LEFTALIGN | NativeMethods.TPM_RIGHTBUTTON |
                NativeMethods.TPM_RETURNCMD | NativeMethods.TPM_NONOTIFY,
                pt.X, pt.Y, hwnd, IntPtr.Zero);

            NativeMethods.PostMessageW(hwnd, 0x0000, IntPtr.Zero, IntPtr.Zero); // WM_NULL
            if (selected != 0)
            {
                MenuSelected?.Invoke(this, (int)selected);
            }
        }
        finally
        {
            NativeMethods.DestroyMenu(menu);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Stop();
    }
}
