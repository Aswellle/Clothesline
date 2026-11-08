using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using Clothesline.App.ViewModels;
using Clothesline.Core;
using Clothesline.Windows;

namespace Clothesline.App;

/// <summary>
/// Non-activating top shelf overlay. Show never changes the foreground window:
/// WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW and WM_MOUSEACTIVATE = MA_NOACTIVATE.
/// Card click copies the stored payload back to the clipboard (no auto-paste).
/// </summary>
public partial class ClotheslineWindow : Window
{
    private readonly ClotheslineViewModel _viewModel;
    private readonly Func<ClipCardViewModel, Task> _copyHandler;
    private ForegroundTarget _lastForeground = new(IntPtr.Zero, 0);

    public ClotheslineWindow(Func<ClipEntry, bool> availabilityChecker, Func<ClipCardViewModel, Task> copyHandler)
    {
        InitializeComponent();
        _viewModel = new ClotheslineViewModel(availabilityChecker);
        _copyHandler = copyHandler;
        DataContext = _viewModel;
    }

    public ClotheslineViewModel ViewModel => _viewModel;

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        var hwnd = new WindowInteropHelper(this).Handle;
        Win32.ApplyNoActivateToolWindow(hwnd);

        var source = HwndSource.FromHwnd(hwnd);
        source?.AddHook(WndProc);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if ((uint)msg == Win32.WmMouseActivate)
        {
            handled = true;
            return Win32.MaNoActivate;
        }

        return IntPtr.Zero;
    }

    /// <summary>Shows the shelf on the monitor of the current foreground window without stealing focus.</summary>
    public void ShowShelf()
    {
        _lastForeground = ForegroundTargetTracker.Capture();
        PositionOnTargetMonitor(_lastForeground.Window);
        Visibility = Visibility.Visible;
    }

    public void HideShelf() => Visibility = Visibility.Hidden;

    public void ToggleShelf()
    {
        if (Visibility == Visibility.Visible)
        {
            HideShelf();
        }
        else
        {
            ShowShelf();
        }
    }

    private void PositionOnTargetMonitor(IntPtr foregroundHwnd)
    {
        var area = ForegroundTargetTracker.GetMonitorWorkArea(foregroundHwnd);
        if (area is null)
        {
            // No monitor for the foreground window: fall back to the primary work area.
            Left = 100;
            Top = SystemParameters.WorkArea.Top + 4;
            Width = Math.Min(1200, SystemParameters.WorkArea.Width);
            return;
        }

        var (left, top, width, _, dpiX, _) = area;
        var scale = dpiX / 96.0;
        Left = left / scale;
        Top = top / scale;
        Width = width / scale;
    }

    protected override void OnPreviewMouseRightButtonUp(MouseButtonEventArgs e)
    {
        // Card context menus arrive in G; keep the shelf passive for now.
        base.OnPreviewMouseRightButtonUp(e);
    }

    private void Card_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { Tag: ClipCardViewModel card })
        {
            e.Handled = true;
            _ = HandleCopyAsync(card);
        }
    }

    private async Task HandleCopyAsync(ClipCardViewModel card)
    {
        try
        {
            await _copyHandler(card);
        }
        catch (Exception)
        {
            ShowStatus("复制失败");
        }
    }

    public void ShowStatus(string message)
    {
        StatusText.Text = message;
        StatusToast.Visibility = Visibility.Visible;
        var timer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(1.6),
        };
        timer.Tick += (_, _) =>
        {
            StatusToast.Visibility = Visibility.Hidden;
            timer.Stop();
        };
        timer.Start();
    }

    private void Background_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        // Click on the blank shelf area collapses the rope.
        if (e.OriginalSource is DependencyObject source &&
            FindAncestorCard(source) is null)
        {
            HideShelf();
        }
    }

    private static Border? FindAncestorCard(DependencyObject source)
    {
        while (source is not null)
        {
            if (source is Border border && border.Name == "CardRoot")
            {
                return border;
            }

            source = System.Windows.Media.VisualTreeHelper.GetParent(source);
        }

        return null;
    }
}
