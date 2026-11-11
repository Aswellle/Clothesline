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
    private readonly Func<ClipCardViewModel, Task<DataObject?>>? _dragDataBuilder;
    private ForegroundTarget _lastForeground = new(IntPtr.Zero, 0);

    private ClipCardViewModel? _pressCard;
    private Point _pressPos;
    private bool _dragInProgress;

    public ClotheslineWindow(
        ClotheslineViewModel viewModel,
        Func<ClipCardViewModel, Task> copyHandler,
        Func<ClipCardViewModel, Task<DataObject?>>? dragDataBuilder = null)
    {
        InitializeComponent();
        _viewModel = viewModel;
        _copyHandler = copyHandler;
        _dragDataBuilder = dragDataBuilder;
        DataContext = _viewModel;
        _viewModel.VisibleChanged += () => UpdateEmptyState();
    }

    public ClotheslineViewModel ViewModel => _viewModel;

    /// <summary>Foreground target recorded when the shelf was last shown.</summary>
    public ForegroundTarget LastForeground => _lastForeground;

    /// <summary>Applies the light/dark palette to the shelf resources.</summary>
    /// <summary>
    /// Swaps the role-based colour tokens. Every brush referenced by the card
    /// template is a DynamicResource so the swap repaints live cards.
    /// </summary>
    public void ApplyTheme(string theme)
    {
        var dark = theme == "dark";
        SetBrush("SurfaceBrush", dark ? "#2A2B30" : "#F7F8FA");
        SetBrush("SurfaceBorderBrush", dark ? "#3C3E46" : "#DCDEE5");
        SetBrush("TextBrush", dark ? "#F1F2F5" : "#181A1F");
        SetBrush("SubtleTextBrush", dark ? "#A9ADB6" : "#5C616B");
        SetBrush("AccentBrush", dark ? "#8FB6E4" : "#2F6299");
        SetBrush("AccentSoftBrush", dark ? "#22303F" : "#E7EFF8");
        SetBrush("WarnBrush", dark ? "#E4B768" : "#8A5300");
        SetBrush("WarnSoftBrush", dark ? "#3A2C14" : "#FDF1DC");
        SetBrush("PinBrush", dark ? "#A9744A" : "#C08A57");
        SetBrush("RopeBrush", dark ? "#9A7A58" : "#7C6248");
        SetBrush("RingBrush", dark ? "#BAC4D0" : "#9BA6B4");
        SetBrush("RingHighlightBrush", dark ? "#586472" : "#E6ECF3");
        SetBrush("ImageOutlineBrush", dark ? "#1AFFFFFF" : "#1A000000");
    }

    private void SetBrush(string key, string color)
    {
        Resources[key] = new System.Windows.Media.SolidColorBrush(
            (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(color));
    }

    /// <summary>Raised when the search entry is clicked.</summary>
    public event EventHandler? SearchRequested;

    /// <summary>Raised when a card pin/unpin is requested.</summary>
    public event EventHandler<ClipCardViewModel>? PinRequested;

    /// <summary>Raised when a card delete is requested.</summary>
    public event EventHandler<ClipCardViewModel>? DeleteRequested;

    /// <summary>Raised when clear-unpinned is requested.</summary>
    public event EventHandler? ClearRequested;

    /// <summary>Raised when an image card requests full-size preview.</summary>
    public event EventHandler<ClipCardViewModel>? ImagePreviewRequested;

    /// <summary>Raised when an image card requests copy-as-PNG.</summary>
    public event EventHandler<ClipCardViewModel>? CopyPngRequested;

    /// <summary>Raised when something is dropped onto the shelf (docs/01 §5: 拖入晾衣绳).</summary>
    public event EventHandler<System.Windows.IDataObject>? ShelfDropReceived;

    private void UpdateEmptyState()
    {
        EmptyState.Visibility = _viewModel.VisibleCards.Count == 0
            ? Visibility.Visible
            : Visibility.Hidden;
    }

    private void SearchButton_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        SearchRequested?.Invoke(this, EventArgs.Empty);
    }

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

        // Card drop-in animation, skipped when the system asks for reduced motion.
        if (SystemParameters.ClientAreaAnimation)
        {
            CardsHost.Opacity = 0;
            var animation = new System.Windows.Media.Animation.DoubleAnimation
            {
                From = 0,
                To = 1,
                Duration = new Duration(TimeSpan.FromMilliseconds(220)),
            };
            CardsHost.BeginAnimation(OpacityProperty, animation);
        }
        else
        {
            CardsHost.Opacity = 1;
        }
    }

    /// <summary>Shows or hides the capture-paused banner.</summary>
    public void SetPaused(bool paused)
    {
        PausedBanner.Visibility = paused ? Visibility.Visible : Visibility.Hidden;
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

            // A completed drag consumes the click (no copy on drop).
            if (_dragInProgress)
            {
                _dragInProgress = false;
                _pressCard = null;
                return;
            }

            // Double-click on an image card opens the full-size preview.
            if (card.Kind == ClipKind.Image && e.ClickCount >= 2)
            {
                ImagePreviewRequested?.Invoke(this, card);
                return;
            }

            _ = HandleCopyAsync(card);
        }
    }

    private void Card_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { Tag: ClipCardViewModel card } && _dragDataBuilder is not null)
        {
            _pressCard = card;
            _pressPos = e.GetPosition(this);
        }
    }

    private async void Card_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (_pressCard is null || _dragDataBuilder is null || _dragInProgress || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        var pos = e.GetPosition(this);
        var dx = pos.X - _pressPos.X;
        var dy = pos.Y - _pressPos.Y;
        if ((dx * dx) + (dy * dy) < 16) // 4 px threshold
        {
            return;
        }

        _dragInProgress = true;
        var card = _pressCard;
        try
        {
            var data = await _dragDataBuilder(card);
            if (data is not null)
            {
                DragDrop.DoDragDrop(this, data, DragDropEffects.Copy);
            }
        }
        catch (Exception)
        {
            // Drag-out is best-effort; copy remains available.
        }
        finally
        {
            _pressCard = null;
        }
    }

    private void Card_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { Tag: ClipCardViewModel card })
        {
            e.Handled = true;
            var menu = new ContextMenu();

            var pinItem = new MenuItem { Header = card.IsPinned ? "取消置顶" : "置顶" };
            System.Windows.Automation.AutomationProperties.SetName(pinItem, pinItem.Header as string ?? string.Empty);
            pinItem.Click += (_, _) => PinRequested?.Invoke(this, card);
            menu.Items.Add(pinItem);

            var deleteItem = new MenuItem { Header = "删除" };
            System.Windows.Automation.AutomationProperties.SetName(deleteItem, "删除");
            deleteItem.Click += (_, _) => DeleteRequested?.Invoke(this, card);
            menu.Items.Add(deleteItem);

            menu.Items.Add(new Separator());

            if (card.Kind == ClipKind.Image)
            {
                var previewItem = new MenuItem { Header = "查看原图" };
                System.Windows.Automation.AutomationProperties.SetName(previewItem, "查看原图");
                previewItem.Click += (_, _) => ImagePreviewRequested?.Invoke(this, card);
                menu.Items.Add(previewItem);

                var pngItem = new MenuItem { Header = "复制为 PNG" };
                System.Windows.Automation.AutomationProperties.SetName(pngItem, "复制为 PNG");
                pngItem.Click += (_, _) => CopyPngRequested?.Invoke(this, card);
                menu.Items.Add(pngItem);

                menu.Items.Add(new Separator());
            }

            var clearItem = new MenuItem { Header = "清空未置顶历史" };
            System.Windows.Automation.AutomationProperties.SetName(clearItem, "清空未置顶历史");
            clearItem.Click += (_, _) => ClearRequested?.Invoke(this, EventArgs.Empty);
            menu.Items.Add(clearItem);

            menu.PlacementTarget = sender as UIElement;
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
            menu.IsOpen = true;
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
            // Long enough to read a failure message without hovering; toasts
            // that carry an outcome never rely on motion alone.
            Interval = TimeSpan.FromSeconds(2.6),
        };
        timer.Tick += (_, _) =>
        {
            StatusToast.Visibility = Visibility.Hidden;
            timer.Stop();
        };
        timer.Start();
    }

    private void Root_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ||
                    e.Data.GetDataPresent(DataFormats.UnicodeText) ||
                    e.Data.GetDataPresent(DataFormats.Bitmap)
            ? DragDropEffects.Copy
            : DragDropEffects.None;
        e.Handled = true;
    }

    private void Root_Drop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        ShelfDropReceived?.Invoke(this, e.Data);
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
