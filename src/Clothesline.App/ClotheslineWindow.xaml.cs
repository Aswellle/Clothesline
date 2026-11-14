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
    private bool _isDarkTheme;

    private readonly ShelfScrollController _scroll;
    private readonly ShelfToastPresenter _toast;
    private readonly System.Windows.Threading.DispatcherTimer _autoHideTimer = new();
    private readonly ShelfHoldState _holds = new();
    private int _autoHideSeconds;
    private bool _isShown;
    private bool _isAnimatingHide;

    /// <summary>True during the 140ms exit fade: Visibility is still Visible
    /// but the window is leaving, so it must not own a confirmation.</summary>
    public bool IsFadingOut => _isAnimatingHide;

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
        _scroll = new ShelfScrollController(CardsScroll, CardsHost, ScrollLeftHint, ScrollRightHint, RightCutLine, LeftCutLine);
        _toast = new ShelfToastPresenter(StatusToast, StatusText, ToastHint);
        _toast.Dismissed += (_, _) => RestartAutoHide();
        _holds.ToastChanged(_toast.IsSticky);
        ShelfHoldState.ModalScope.ModalReleasedToEndDeferred += OnModalReleasedDeferredHide;
        _autoHideTimer.Tick += (_, _) => HideShelf();
    }

    private void OnModalReleasedDeferredHide(ShelfHoldState state) => HideShelf();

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
        // Hovering the shelf means the user is reading or choosing, an open card
        // menu means they are still deciding, and a sticky failure needs time to
        // be acted on: pause the countdown instead of yanking the rope away
        // mid-read. The event sequences that set these live in ShelfHoldState
        // tests — see the comment there about MouseLeave under a popup and
        // Closed never reaching the window.
        if (_holds.CountdownAllowed(_autoHideSeconds, _isShown))
        {
            _autoHideTimer.Start();
        }
    }

    /// <summary>
    /// Holds the shelf while a modal dialog it owns is up. The box is owned by
    /// this window so it stays above the topmost shelf; if the shelf hid on its
    /// countdown mid-dialog the box would lose that owner and fall behind the
    /// foreground app, leaving a destructive action stuck unanswered. Dispose
    /// the returned scope when the box closes — hides requested meanwhile are
    /// replayed at that point.
    /// </summary>
    internal ShelfHoldState.ModalScope HoldForModal()
    {
        var scope = _holds.BeginModal();
        _autoHideTimer.Stop();
        return scope;
    }

    public ClotheslineViewModel ViewModel => _viewModel;

    /// <summary>Foreground target recorded when the shelf was last shown.</summary>
    public ForegroundTarget LastForeground => _lastForeground;

    /// <summary>Monitor device the shelf last appeared on; used to remember manual placements.</summary>
    public string? LastShownMonitorDevice { get; private set; }

    /// <summary>Applies the light/dark palette to the shelf resources.</summary>
    /// <summary>
    /// Swaps the role-based colour tokens. Every brush referenced by the card
    /// template is a DynamicResource so the swap repaints live cards.
    /// </summary>
    public void ApplyTheme(string theme, string ropeTheme = "walnut")
    {
        var dark = theme == "dark";
        _isDarkTheme = dark;
        foreach (var (key, light, darkColor) in ThemeTokens.Palette)
        {
            SetBrush(key, dark ? darkColor : light);
        }

        var rope = RopeThemes.Resolve(ropeTheme, dark);
        SetBrush("PinBrush", rope.Pin);
        SetBrush("RopeBrush", rope.Rope);
        SetBrush("RingBrush", dark ? "#BAC4D0" : "#9BA6B4");
        SetBrush("RingHighlightBrush", dark ? "#586472" : "#E6ECF3");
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

    /// <summary>Raised when an image card asks for on-demand text recognition.</summary>
    public event EventHandler<ClipCardViewModel>? OcrRequested;

    /// <summary>Raised when an image card asks to copy its recognised text.</summary>
    public event EventHandler<ClipCardViewModel>? CopyOcrTextRequested;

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
            _scroll.HandleHorizontalWheel(delta);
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
    public void ShowShelf() => ShowShelf(preferredMonitorDevice: null);

    public void ShowShelf(string? preferredMonitorDevice)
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

        var (area, device) = ResolveMonitor(preferredMonitorDevice);
        LastShownMonitorDevice = device;
        PositionOnArea(area);

        _isShown = true;
        _isAnimatingHide = false;
        Visibility = Visibility.Visible;
        RootContent.Opacity = 1;
        _scroll.Reset(); // newest card first on every show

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

    /// <summary>Explicit user request (tray menu): show the shelf and prefer
    /// the monitor the user last chose; fall back to the current foreground
    /// monitor when the remembered display is gone.</summary>
    public void ShowShelfHere(string? preferredMonitorDevice)
    {
        if (_isShown)
        {
            _lastForeground = ForegroundTargetTracker.Capture();
            var (area, device) = ResolveMonitor(preferredMonitorDevice);
            LastShownMonitorDevice = device;
            PositionOnArea(area);
            _scroll.UpdateHints();
            RestartAutoHide();
            return;
        }

        ShowShelf(preferredMonitorDevice);
    }

    private (MonitorAreaInfo? Area, string? Device) ResolveMonitor(string? preferredMonitorDevice)
    {
        if (!string.IsNullOrWhiteSpace(preferredMonitorDevice) &&
            ForegroundTargetTracker.GetMonitorWorkAreaByDevice(preferredMonitorDevice) is { } remembered)
        {
            return (remembered, preferredMonitorDevice);
        }

        var area = ForegroundTargetTracker.GetMonitorWorkArea(_lastForeground.Window);
        return (area, ForegroundTargetTracker.GetMonitorDevice(_lastForeground.Window));
    }

    private void PositionOnArea(MonitorAreaInfo? area)
    {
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

    /// <summary>Hides the shelf with a quick, softer exit (140ms) than the
    /// enter. While a menu or a confirmation holds the shelf the request is
    /// deferred instead: the owner of a modal box must not vanish under it.</summary>
    public void HideShelf()
    {
        if (!_holds.TryHide())
        {
            return; // deferred; replayed when the last hold releases
        }

        _autoHideTimer.Stop();
        _toast.Clear();
        _isShown = false;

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
        _holds.PointerEntered();
        _autoHideTimer.Stop(); // reading or choosing: hold the rope in place
    }

    private void RootContent_MouseLeave(object sender, MouseEventArgs e)
    {
        _holds.PointerLeft();
        RestartAutoHide();
    }

    private void RootContent_MouseMove(object sender, MouseEventArgs e) => RestartAutoHide();

    /// <summary>Vertical wheel anywhere over the shelf pans the card strip.</summary>
    private void RootContent_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (_scroll.HandleVerticalWheel(e.Delta))
        {
            e.Handled = true;
        }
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
        DragGhostWindow? ghost = null;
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
                // Explorer-style drag image: the preview sticks to the cursor
                // for the whole drag and hides the moment the loop returns.
                ghost = new DragGhostWindow();
                ghost.ApplyTheme(_isDarkTheme);
                ghost.Begin(DragGhostContent.From(card));
                DragDrop.DoDragDrop(this, data, DragDropEffects.Copy);
            }
        }
        catch (Exception)
        {
            // Drag-out is best-effort; copy remains available.
        }
        finally
        {
            ghost?.End();
            if (liftedCard is not null)
            {
                liftedCard.Opacity = 1;
                liftedCard.RenderTransform = System.Windows.Media.Transform.Identity;
            }

            if (_dragInProgress)
            {
                // The OLE loop usually swallows the mouse-up: the release lands
                // on the drop target, not the card, so Card_MouseLeftButtonUp
                // never runs and the flag would stay set, silently killing every
                // later drag. Reset at background priority so a genuinely queued
                // MouseLeftButtonUp (input priority) resets the flag first.
                _ = Dispatcher.BeginInvoke(
                    System.Windows.Threading.DispatcherPriority.Background,
                    () => _dragInProgress = false);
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
        if (sender is not FrameworkElement { Tag: ClipCardViewModel card })
        {
            return;
        }

        e.Handled = true;
        _autoHideTimer.Stop();

        if (TryFindResource("CardContextMenu") is not ContextMenu menu)
        {
            RestartAutoHide();
            return;
        }

        _holds.MenuOpened(menu);

        menu.DataContext = card;
        SetMenuGroupVisible(menu, "only-text", card.Kind is ClipKind.Text or ClipKind.Link);
        SetMenuGroupVisible(menu, "only-image", card.Kind == ClipKind.Image);
        SetMenuGroupVisible(menu, "ocr-run", card.Kind == ClipKind.Image && !card.HasOcrText);
        SetMenuGroupVisible(menu, "ocr-copy", card.Kind == ClipKind.Image && card.HasOcrText);

        if (FindMenuElement(menu, "pin") is MenuItem pin)
        {
            pin.Header = card.IsPinned ? "取消置顶" : "置顶";
            System.Windows.Automation.AutomationProperties.SetName(pin, pin.Header as string ?? string.Empty);
        }

        menu.PlacementTarget = sender as UIElement;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
        menu.Closed += OnCardMenuClosed;
        menu.IsOpen = true;
    }

    /// <summary>
    /// The menu lives in its own popup window, so its Closed event is the only
    /// reliable signal that the user finished choosing; the shelf resumes its
    /// countdown from there. The resource is x:Shared="False" — each open is a
    /// new instance — so only the menu currently holding the shelf may release
    /// it; a late Closed from a replaced menu is ignored.
    /// </summary>
    private void OnCardMenuClosed(object sender, RoutedEventArgs e)
    {
        if (sender is ContextMenu menu)
        {
            menu.Closed -= OnCardMenuClosed;
        }

        _holds.MenuClosed(sender);
        RestartAutoHide();
    }

    /// <summary>Menu entries carry stable tags because names inside a resource
    /// dictionary do not generate fields.</summary>
    private static FrameworkElement? FindMenuElement(ItemsControl menu, string tag) =>
        menu.Items.OfType<FrameworkElement>().FirstOrDefault(
            item => string.Equals(item.Tag as string, tag, StringComparison.Ordinal));

    private static void SetMenuGroupVisible(ItemsControl menu, string tag, bool visible)
    {
        foreach (var item in menu.Items.OfType<FrameworkElement>())
        {
            if (string.Equals(item.Tag as string, tag, StringComparison.Ordinal))
            {
                item.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            }
        }
    }

    private void CardMenu_Pin_Click(object sender, RoutedEventArgs e) =>
        RaiseForCard(sender, PinRequested);

    private void CardMenu_Delete_Click(object sender, RoutedEventArgs e) =>
        RaiseForCard(sender, DeleteRequested);

    private void CardMenu_FullText_Click(object sender, RoutedEventArgs e) =>
        RaiseForCard(sender, FullTextRequested);

    private void CardMenu_ImagePreview_Click(object sender, RoutedEventArgs e) =>
        RaiseForCard(sender, ImagePreviewRequested);

    private void CardMenu_CopyPng_Click(object sender, RoutedEventArgs e) =>
        RaiseForCard(sender, CopyPngRequested);

    private void CardMenu_Ocr_Click(object sender, RoutedEventArgs e) =>
        RaiseForCard(sender, OcrRequested);

    private void CardMenu_CopyOcr_Click(object sender, RoutedEventArgs e) =>
        RaiseForCard(sender, CopyOcrTextRequested);

    private void CardMenu_Clear_Click(object sender, RoutedEventArgs e) =>
        ClearRequested?.Invoke(this, EventArgs.Empty);

    private void RaiseForCard(object sender, EventHandler<ClipCardViewModel>? handler)
    {
        if (sender is FrameworkElement { DataContext: ClipCardViewModel card })
        {
            handler?.Invoke(this, card);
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
    /// stay until the user clicks the toast or a newer status arrives (capped
    /// by <see cref="ToastPolicy.StickyCapSeconds"/>); everything else
    /// dismisses itself at a category-tuned duration.
    /// </summary>
    public void ShowStatus(string message, bool sticky = false) =>
        ShowStatus(message, sticky ? ToastCategory.Failure : ToastCategory.Info, sticky);

    public void ShowStatus(string message, ToastCategory category, bool sticky = false)
    {
        _toast.Show(message, category, sticky);
        _holds.ToastChanged(_toast.IsSticky);

        // A sticky failure holds the shelf open until the next status or an
        // explicit dismissal; everything else keeps the normal countdown.
        RestartAutoHide();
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
