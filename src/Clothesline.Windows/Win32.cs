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
    public const uint WmMouseActivate = 0x0021;
    public static readonly IntPtr MaNoActivate = new(3);

    /// <summary>Applies WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW to a window.</summary>
    public static void ApplyNoActivateToolWindow(IntPtr hwnd)
    {
        var exStyle = NativeMethods.GetWindowLongPtrW(hwnd, GwlExStyle).ToInt64();
        NativeMethods.SetWindowLongPtrW(hwnd, GwlExStyle,
            new IntPtr(exStyle | WsExNoActivate | WsExToolWindow));
    }

    /// <summary>Default shelf hotkey: Ctrl+Alt+V (docs/01 §8).</summary>
    public static HotkeyCombination DefaultHotkey => new(ModControl | ModAlt, 0x56);
}
