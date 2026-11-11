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

    private readonly System.Windows.Threading.DispatcherTimer _autoHideTimer = new();
    private int _autoHideSeconds;
    private bool _isShown;
    private bool _isAnimatingHide;
    private bool _pointerOver;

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
        _autoHideTimer.Tick += (_, _) => HideShelf();
    }

    /// <summary>
    /// Configures the inactivity auto-hide delay (0 disables it). Called when
    /// settings change; takes effect on the next show.
    /// </summary>
    public void SetAutoHide(int seconds)
    {
        _autoHideSeconds = Math.Clamp(seconds, 0, 300);
        _autoHideTimer.Interval = TimeSpan.FromSeconds(_autoHideSeconds == 0 ? 3600 : _autoHideSeconds);
        RestartAutoHide();
    }

    private void RestartAutoHide()
    {
        _autoHideTimer.Stop();
        // Hovering the shelf means the user is reading or choosing: pause the
        // countdown entirely instead of yanking the rope away mid-read.
        if (_autoHideSeconds > 0 && _isShown && !_pointerOver)
        {
            _autoHideTimer.Start();
        }
    }

    public ClotheslineViewModel ViewModel => _viewModel;

    /// <summary>Foreground target recorded when the shelf was last shown.</summary>
    public ForegroundTarget LastForeground => _lastForeground;

    /// <summary>Applies the light/dark palette to the shelf resources.</summary>
    /// <summary>
    /// Swaps the role-based colour tokens. Every brush referenced by the card
    /// template is a DynamicResource so the swap repaints live cards.
    /// </summary>
    public void ApplyTheme(string theme, string ropeTheme = "walnut")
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
        var rope = RopeThemes.Resolve(ropeTheme, dark);
        SetBrush("PinBrush", rope.Pin);
        SetBrush("RopeBrush", rope.Rope);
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

    /// <summary>Raised when a text/link card requests the full-text view.</summary>
    public event EventHandler<ClipCardViewModel>? FullTextRequested;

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

        // Touchpad two-finger horizontal swipes arrive as WM_MOUSEHWHEEL;
        // WPF exposes no routed event for them, so scroll the strip here.
        // The delta travels in the high word of wParam; lParam carries the
        // pointer's screen position, which must never be read as a delta.
        if ((uint)msg == WmMouseHWheel)
        {
            var delta = unchecked((short)(((long)wParam >> 16) & 0xFFFF));
            if (CardsScroll.ScrollableWidth > 0)
            {
                CardsScroll.ScrollToHorizontalOffset(
                    Math.Clamp(CardsScroll.HorizontalOffset + delta * 1.4, 0, CardsScroll.ScrollableWidth));
                UpdateScrollHints();
            }

            handled = true;
            return IntPtr.Zero;
        }

        return IntPtr.Zero;
    }

    private const int WmMouseHWheel = 0x020E;

    /// <summary>
    /// Fade-out duration shared with callers that hand off to another surface
    /// (the search panel waits for it before appearing).
    /// </summary>
    public const int FadeOutMilliseconds = 140;

    /// <summary>
    /// Shows the shelf with a short slide/fade so it feels attached to the
    /// screen edge rather than popping in. Reduced-motion users get an instant
    /// appearance; the auto-hide timer restarts on every interaction. A copy
    /// arriving while the shelf is already open holds the pose (no replay, no
    /// reposition, no scroll reset) — use <see cref="ShowShelfHere"/> for the
    /// explicit user request to bring the shelf to the current monitor.
    /// </summary>
    public void ShowShelf()
    {
        _lastForeground = ForegroundTargetTracker.Capture();

        // A copy that arrives while the shelf is already open must not replay
        // the entrance or yank the strip back to the newest card — that is the
        // jitter users see during a burst of copies. Hold the pose instead.
        if (_isShown)
        {
            RestartAutoHide();
            return;
        }

        PositionOnTargetMonitor(_lastForeground.Window);

        _isShown = true;
        _isAnimatingHide = false;
        Visibility = Visibility.Visible;
        RootContent.Opacity = 1;
        CardsScroll.ScrollToHorizontalOffset(0); // newest card first on every show
        UpdateScrollHints();

        if (SystemParameters.ClientAreaAnimation)
        {
            const double SlideFrom = -12;
            var slide = new System.Windows.Media.TranslateTransform { Y = SlideFrom };
            RootContent.RenderTransform = slide;
            RootContent.Opacity = 0;

            var ease = new System.Windows.Media.Animation.CubicEase
            {
                EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut,
            };
            var duration = new Duration(TimeSpan.FromMilliseconds(200));
            slide.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty,
                new System.Windows.Media.Animation.DoubleAnimation(SlideFrom, 0, duration) { EasingFunction = ease });
            RootContent.BeginAnimation(OpacityProperty,
                new System.Windows.Media.Animation.DoubleAnimation(0, 1, duration) { EasingFunction = ease });
        }

        RestartAutoHide();
    }

    /// <summary>Explicit user request (tray menu): show the shelf and always
    /// position it on the monitor the user is working on, even when it is
    /// already visible elsewhere. Capture bursts keep using ShowShelf.</summary>
    public void ShowShelfHere()
    {
        if (_isShown)
        {
            _lastForeground = ForegroundTargetTracker.Capture();
            PositionOnTargetMonitor(_lastForeground.Window);
            UpdateScrollHints();
            RestartAutoHide();
            return;
        }

        ShowShelf();
    }

    /// <summary>Hides the shelf with a quick, softer exit (140ms) than the enter.</summary>
    public void HideShelf()
    {
        _autoHideTimer.Stop();
        _toastTimer?.Stop();
        _toastTimer = null;
        _isShown = false;
        StatusToast.Visibility = Visibility.Hidden; // clear any sticky toast

        if (Visibility != Visibility.Visible || _isAnimatingHide)
        {
            return;
        }

        if (!SystemParameters.ClientAreaAnimation)
        {
            Visibility = Visibility.Hidden;
            return;
        }

        _isAnimatingHide = true;
        var slide = RootContent.RenderTransform as System.Windows.Media.TranslateTransform
                    ?? new System.Windows.Media.TranslateTransform();
        RootContent.RenderTransform = slide;

        var ease = new System.Windows.Media.Animation.CubicEase
        {
            EasingMode = System.Windows.Media.Animation.EasingMode.EaseIn,
        };
        var duration = new Duration(TimeSpan.FromMilliseconds(140));
        var fade = new System.Windows.Media.Animation.DoubleAnimation(1, 0, duration) { EasingFunction = ease };
        fade.Completed += (_, _) =>
        {
            if (!_isShown)
            {
                Visibility = Visibility.Hidden;
                RootContent.Opacity = 1;
            }

            _isAnimatingHide = false;
        };

        RootContent.BeginAnimation(OpacityProperty, fade);
        slide.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty,
            new System.Windows.Media.Animation.DoubleAnimation(0, -8, duration) { EasingFunction = ease });
    }

    private void RootContent_MouseEnter(object sender, MouseEventArgs e)
    {
        _pointerOver = true;
        _autoHideTimer.Stop(); // reading or choosing: hold the rope in place
    }

    private void RootContent_MouseLeave(object sender, MouseEventArgs e)
    {
        _pointerOver = false;
        RestartAutoHide();
    }

    private void RootContent_MouseMove(object sender, MouseEventArgs e) => RestartAutoHide();

    /// <summary>Shows the left/right chevrons only when cards sit out of view.</summary>
    private void UpdateScrollHints()
    {
        if (CardsScroll is null || double.IsNaN(CardsScroll.ViewportWidth))
        {
            return;
        }

        var offset = CardsScroll.HorizontalOffset;
        var canLeft = ScrollHints.CanScrollLeft(offset);
        var canRight = ScrollHints.CanScrollRight(
            offset, CardsScroll.ViewportWidth, CardsScroll.ScrollableWidth + CardsScroll.ViewportWidth);
        ScrollLeftHint.Visibility = canLeft ? Visibility.Visible : Visibility.Hidden;
        ScrollRightHint.Visibility = canRight ? Visibility.Visible : Visibility.Hidden;
    }

    private void CardsScroll_ScrollChanged(object sender, ScrollChangedEventArgs e) => UpdateScrollHints();

    private void CardsScroll_SizeChanged(object sender, SizeChangedEventArgs e) => UpdateScrollHints();

    /// <summary>Vertical wheel anywhere over the shelf scrolls the card strip
    /// horizontally, so hidden cards stay reachable without hunting for the strip.</summary>
    private void RootContent_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (CardsScroll.ScrollableWidth <= 0)
        {
            return;
        }

        e.Handled = true;
        var lines = e.Delta / 120.0;
        var target = CardsScroll.HorizontalOffset - lines * 96 * 2;
        SmoothScrollTo(Math.Clamp(target, 0, CardsScroll.ScrollableWidth));
    }

    /// <summary>One card slot (card + its side gutters); the smallest meaningful step.</summary>
    private const double CardStep = 268;

    private void ScrollLeftHint_Click(object sender, RoutedEventArgs e) =>
        SmoothScrollTo(Math.Max(0, CardsScroll.HorizontalOffset - CardStep));

    private void ScrollRightHint_Click(object sender, RoutedEventArgs e) =>
        SmoothScrollTo(Math.Min(CardsScroll.ScrollableWidth, CardsScroll.HorizontalOffset + CardStep));

    /// <summary>Eases the horizontal offset toward the target instead of jumping.</summary>
    private int _scrollAnimationId;

    private void SmoothScrollTo(double target)
    {
        var viewer = CardsScroll;
        var start = viewer.HorizontalOffset;
        var distance = target - start;
        if (Math.Abs(distance) < 0.5)
        {
            return;
        }

        var id = ++_scrollAnimationId; // a newer gesture supersedes this run
        var watch = System.Diagnostics.Stopwatch.StartNew();
        EventHandler? tick = null;
        tick = (_, _) =>
        {
            if (id != _scrollAnimationId)
            {
                System.Windows.Media.CompositionTarget.Rendering -= tick;
                return;
            }

            const int durationMs = 220;
            var t = Math.Min(1, watch.Elapsed.TotalMilliseconds / durationMs);
            var eased = 1 - Math.Pow(1 - t, 3); // cubic ease-out
            viewer.ScrollToHorizontalOffset(start + distance * eased);
            if (t >= 1)
            {
                _scrollAnimationId++;
                System.Windows.Media.CompositionTarget.Rendering -= tick;
            }
        };
        System.Windows.Media.CompositionTarget.Rendering += tick;
    }

    /// <summary>Keeps the empty-state hint honest when the user rebinds the
    /// global hotkey (docs/03 §8).</summary>
    public void SetHotkeyHint(string hotkeyText) =>
        HotkeyHint.Text = $"{hotkeyText} 随时呼出 · 点击卡片即可复制";

    /// <summary>Shows or hides the capture-paused banner.</summary>
    public void SetPaused(bool paused)
    {
        PausedBanner.Visibility = paused ? Visibility.Visible : Visibility.Hidden;
    }

    public void ToggleShelf()
    {
        if (_isShown)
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
            RestartAutoHide();

            // A completed drag consumes the click (no copy on drop).
            if (_dragInProgress)
            {
                _dragInProgress = false;
                _pressCard = null;
                return;
            }

            // Double-click on an image card opens the full-size preview.
            // The first click of the pair must not also copy — schedule the
            // copy briefly and cancel it when the second click arrives.
            if (card.Kind == ClipKind.Image)
            {
                if (e.ClickCount >= 2)
                {
                    _pendingImageCopy?.Stop();
                    _pendingImageCopy = null;
                    ImagePreviewRequested?.Invoke(this, card);
                    return;
                }

                ScheduleImageCopy(card);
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
        var liftedCard = FindCardRoot(sender as DependencyObject);
        try
        {
            // Lift the dragged card so the grab reads as "picked off the rope".
            if (liftedCard is not null)
            {
                liftedCard.Opacity = 0.82;
                liftedCard.RenderTransform = new System.Windows.Media.ScaleTransform(0.97, 0.97);
            }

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
            if (liftedCard is not null)
            {
                liftedCard.Opacity = 1;
                liftedCard.RenderTransform = System.Windows.Media.Transform.Identity;
            }

            _pressCard = null;
        }
    }

    /// <summary>Finds the pressed card's visual root for the drag lift effect.</summary>
    private static System.Windows.Controls.Border? FindCardRoot(DependencyObject? source)
    {
        while (source is not null)
        {
            if (source is System.Windows.Controls.Border border && border.Name == "CardRoot")
            {
                return border;
            }

            source = System.Windows.Media.VisualTreeHelper.GetParent(source);
        }

        return null;
    }

    private void Card_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { Tag: ClipCardViewModel card })
        {
            e.Handled = true;
            RestartAutoHide();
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

            if (card.Kind is ClipKind.Text or ClipKind.Link)
            {
                var fullTextItem = new MenuItem { Header = "查看全文" };
                System.Windows.Automation.AutomationProperties.SetName(fullTextItem, "查看全文");
                fullTextItem.Click += (_, _) => FullTextRequested?.Invoke(this, card);
                menu.Items.Add(fullTextItem);
                menu.Items.Add(new Separator());
            }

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

    private System.Windows.Threading.DispatcherTimer? _pendingImageCopy;

    /// <summary>Delays an image card copy just past the double-click window so
    /// opening the preview does not silently rewrite the clipboard first.</summary>
    private void ScheduleImageCopy(ClipCardViewModel card)
    {
        _pendingImageCopy?.Stop();
        var timer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(320), // just past the double-click window
        };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            if (ReferenceEquals(_pendingImageCopy, timer))
            {
                _pendingImageCopy = null;
                _ = HandleCopyAsync(card);
            }
        };
        _pendingImageCopy = timer;
        timer.Start();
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

    /// <summary>
    /// Shows the status toast. Sticky toasts (failures and dead-end states)
    /// stay until the next status or the shelf hides, so the user can always
    /// read and act on them; success toasts dismiss themselves. One shared
    /// timer per toast keeps a stale success tick from hiding a newer sticky
    /// failure.
    /// </summary>
    private System.Windows.Threading.DispatcherTimer? _toastTimer;

    public void ShowStatus(string message, bool sticky = false)
    {
        _toastTimer?.Stop();
        _toastTimer = null;
        StatusText.Text = message;
        StatusToast.Visibility = Visibility.Visible;
        if (sticky)
        {
            return;
        }

        var timer = new System.Windows.Threading.DispatcherTimer
        {
            // Long enough to read a failure message without hovering; toasts
            // that carry an outcome never rely on motion alone.
            Interval = TimeSpan.FromSeconds(2.6),
        };
        timer.Tick += ToastTimer_Tick;
        _toastTimer = timer;
        timer.Start();
    }

    private void ToastTimer_Tick(object? sender, EventArgs e)
    {
        if (sender is System.Windows.Threading.DispatcherTimer timer)
        {
            timer.Stop();
            timer.Tick -= ToastTimer_Tick;
        }

        if (ReferenceEquals(_toastTimer, sender))
        {
            _toastTimer = null;
            StatusToast.Visibility = Visibility.Hidden;
        }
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
