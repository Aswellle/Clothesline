using System.ComponentModel;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Clothesline.App.ViewModels;
using Clothesline.Core;
using Clothesline.Windows;

namespace Clothesline.App;

/// <summary>
/// Semi-transparent preview stuck to the cursor during a card drag — the
/// Explorer-style "what am I carrying" ghost the OLE drag loop itself never
/// draws for non-shell drag sources. A DispatcherTimer polls the cursor while
/// <see cref="DragDrop.DoDragDrop"/>'s modal loop pumps messages, so the ghost
/// tracks across every target window without hooking input. The window is
/// WS_EX_TRANSPARENT (click-through) and WS_EX_NOACTIVATE: it must never
/// become the drop target, steal focus or appear in alt-tab.
/// </summary>
public partial class DragGhostWindow : Window
{
    /// <summary>Cursor poll rate; ~66 fps reads as attached without stealing
    /// cycles from the drag loop.</summary>
    private static readonly TimeSpan FollowInterval = TimeSpan.FromMilliseconds(15);

    private readonly DispatcherTimer _follow = new() { Interval = FollowInterval };
    private bool _tracking;

    /// <summary>Test surface: true between Begin and End.</summary>
    internal bool IsTracking => _tracking;

    public DragGhostWindow()
    {
        InitializeComponent();
        _follow.Tick += (_, _) => MoveToCursor();
    }

    /// <summary>Swaps to the shared light/dark role brushes so the ghost
    /// matches the theme of the shelf it lifted off.</summary>
    public void ApplyTheme(bool dark)
    {
        foreach (var (key, light, darkColor) in ThemeTokens.Palette)
        {
            Resources[key] = new System.Windows.Media.SolidColorBrush(
                (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(dark ? darkColor : light));
        }
    }

    /// <summary>Shows the ghost at the cursor and starts following. The
    /// content must already be privacy-filtered (DragGhostContent.From).</summary>
    public void Begin(DragGhostContent content)
    {
        DataContext = content;
        MoveToCursor();
        Show();
        _tracking = true;
        _follow.Start();
    }

    /// <summary>Stops following and closes the ghost; safe to call twice and
    /// safe to call when the window never made it to screen.</summary>
    public void End()
    {
        if (!_tracking)
        {
            return;
        }

        _tracking = false;
        _follow.Stop();
        Close();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        Win32.ApplyDragGhostWindow(new WindowInteropHelper(this).Handle);
    }

    protected override void OnContentRendered(EventArgs e)
    {
        base.OnContentRendered(e);
        // Begin positions before the first layout pass, when ActualWidth is
        // still zero; one correction right after render removes the flash.
        if (_tracking)
        {
            MoveToCursor();
        }
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        // A drag that ends abnormally (host teardown) must not leave the
        // timer ticking on a dead window.
        _follow.Stop();
        base.OnClosing(e);
    }

    /// <summary>Reads the cursor, converts ghost size to physical pixels with
    /// the cursor monitor's DPI, and places via DragGhostPlacement.</summary>
    internal void MoveToCursor()
    {
        if (!MonitorGeometry.TryGetCursorPos(out var cursorX, out var cursorY))
        {
            return;
        }

        var area = MonitorGeometry.FromPoint(cursorX, cursorY);
        if (area is null)
        {
            return;
        }

        var scale = area.DpiX / 96.0;
        var (x, y) = DragGhostPlacement.Position(
            cursorX, cursorY,
            (int)Math.Ceiling(ActualWidth * scale),
            (int)Math.Ceiling(ActualHeight * scale),
            area.Left, area.Top, area.Width, area.Height);

        Left = x / scale;
        Top = y / scale;
    }
}
