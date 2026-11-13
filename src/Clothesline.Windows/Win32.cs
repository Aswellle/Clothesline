namespace Clothesline.Windows;

/// <summary>Win32 constants the App layer needs (window styles, hotkey modifiers).</summary>
public static class Win32
{
    public const uint ModAlt = 0x0001;
    public const uint ModControl = 0x0002;
    public const uint ModShift = 0x0004;
    public const uint ModWin = 0x0008;

    public const int GwlExStyle = -20;
    public const long WsExToolWindow = 0x00000080;
    public const long WsExNoActivate = 0x08000000;
    public const long WsExTransparent = 0x00000020;
    public const uint WmMouseActivate = 0x0021;
    public static readonly IntPtr MaNoActivate = new(3);

    /// <summary>Applies WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW to a window.</summary>
    public static void ApplyNoActivateToolWindow(IntPtr hwnd)
    {
        var exStyle = NativeMethods.GetWindowLongPtrW(hwnd, GwlExStyle).ToInt64();
        NativeMethods.SetWindowLongPtrW(hwnd, GwlExStyle,
            new IntPtr(exStyle | WsExNoActivate | WsExToolWindow));
    }

    /// <summary>
    /// Applies the drag-ghost style: no activation, no alt-tab entry, and
    /// click-through (WS_EX_TRANSPARENT) so the floating preview never
    /// intercepts the mouse or blocks the drop target under the cursor.
    /// </summary>
    public static void ApplyDragGhostWindow(IntPtr hwnd)
    {
        var exStyle = NativeMethods.GetWindowLongPtrW(hwnd, GwlExStyle).ToInt64();
        NativeMethods.SetWindowLongPtrW(hwnd, GwlExStyle,
            new IntPtr(exStyle | WsExNoActivate | WsExToolWindow | WsExTransparent));
    }

    /// <summary>True when the window handle is still valid (ADR-009 target check).</summary>
    public static bool IsWindowAlive(IntPtr hwnd) => NativeMethods.IsWindow(hwnd);

    /// <summary>Current process id that owns the window; 0 when unavailable.</summary>
    public static uint GetWindowProcessId(IntPtr hwnd)
    {
        return NativeMethods.GetWindowThreadProcessId(hwnd, out var pid) ? pid : 0;
    }

    /// <summary>Best-effort foreground restoration for auto-paste (ADR-009).</summary>
    public static bool RestoreForeground(IntPtr hwnd) => NativeMethods.SetForegroundWindow(hwnd);

    /// <summary>
    /// Brings one of our own windows to the foreground. The shelf is a
    /// no-activate overlay, so windows it spawns must claim the foreground
    /// explicitly or they open behind the app the user is working in.
    /// </summary>
    public static void BringToForeground(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        NativeMethods.SetForegroundWindow(hwnd);
    }

    /// <summary>Injects Ctrl+V via SendInput; true when the call was accepted.</summary>
    public static bool SendPasteKeys()
    {
        var inputs = new NativeMethods.INPUT[4];
        for (var i = 0; i < inputs.Length; i++)
        {
            inputs[i].type = NativeMethods.InputKeyboard;
        }

        inputs[0].U.ki.wVk = NativeMethods.VkControl;
        inputs[1].U.ki.wVk = NativeMethods.VkV;
        inputs[2].U.ki.wVk = NativeMethods.VkV;
        inputs[2].U.ki.dwFlags = NativeMethods.KeyeventfKeyup;
        inputs[3].U.ki.wVk = NativeMethods.VkControl;
        inputs[3].U.ki.dwFlags = NativeMethods.KeyeventfKeyup;

        return NativeMethods.SendInput((uint)inputs.Length, inputs, System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.INPUT>());
    }

    /// <summary>Default shelf hotkey: Ctrl+Alt+V (docs/01 §8).</summary>
    public static HotkeyCombination DefaultHotkey => new(ModControl | ModAlt, 0x56);
}
