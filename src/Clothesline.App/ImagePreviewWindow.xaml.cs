using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Clothesline.Core;
using Clothesline.Windows;
using Microsoft.Win32;

namespace Clothesline.App;

/// <summary>
/// Full-resolution image viewer: fit / 100% / free zoom, drag-pan, 90° rotations,
/// flips, copy-as-PNG and save-as-PNG. Decoding stays at native resolution (only
/// an extreme-edge guard) and rendering uses high-quality scaling.
/// </summary>
public partial class ImagePreviewWindow : Window
{
    /// <summary>Memory guard for pathological screenshots (still far above 4K).</summary>
    private const int MaxDecodeEdge = 12000;

    private readonly BitmapSource _source;
    private readonly string _displayName;
    private BitmapSource _current;
    private double _scale = 1.0;
    private double _dpiScale = 1.0;
    private bool _fitMode = true;

    /// <summary>HWND captured on the UI thread; the clipboard owner must not be
    /// queried from the writer's background thread.</summary>
    private IntPtr _ownerHandle;

    private Point _dragOrigin;
    private double _dragStartHorizontal;
    private double _dragStartVertical;
    private bool _dragging;

    /// <summary>Creates the viewer with the native-resolution decode done on
    /// a worker thread — large screenshots otherwise block the UI thread for
    /// hundreds of milliseconds before the window even appears.</summary>
    public static async Task<ImagePreviewWindow> CreateAsync(byte[] pngBytes, string title)
    {
        var displayName = string.IsNullOrWhiteSpace(title) ? "图片" : title;
        var source = await Task.Run(() => Decode(pngBytes));
        return new ImagePreviewWindow(source, displayName);
    }

    private ImagePreviewWindow(BitmapSource source, string displayName)
    {
        InitializeComponent();

        _displayName = displayName;
        _source = source;
        _current = _source;
        Preview.Source = _current;

        Title = $"图片预览 — {_displayName}";
        Loaded += (_, _) =>
        {
            ClampToWorkArea();
            _ownerHandle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            _dpiScale = VisualTreeHelper.GetDpi(this).DpiScaleX;
            Dispatcher.BeginInvoke(InitialView, System.Windows.Threading.DispatcherPriority.Loaded);
            UpdateInfo();
            Activate();
            Win32.BringToForeground(new System.Windows.Interop.WindowInteropHelper(this).Handle);
        };
        SizeChanged += (_, _) =>
        {
            if (_fitMode)
            {
                FitToWindow();
            }
        };
        DpiChanged += (_, _) =>
        {
            _dpiScale = VisualTreeHelper.GetDpi(this).DpiScaleX;
            if (_fitMode)
            {
                FitToWindow();
            }
            else
            {
                UpdateInfo();
            }
        };
        PreviewKeyDown += OnPreviewKeyDown;
    }

    /// <summary>Native-resolution decode; only an extreme edge is capped to bound memory.</summary>
    private static BitmapSource Decode(byte[] bytes)
    {
        var image = new BitmapImage();
        using (var stream = new MemoryStream(bytes))
        {
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = stream;
            image.CreateOptions = BitmapCreateOptions.PreservePixelFormat;
            image.EndInit();
        }

        if (Math.Max(image.PixelWidth, image.PixelHeight) > MaxDecodeEdge)
        {
            var factor = MaxDecodeEdge / (double)Math.Max(image.PixelWidth, image.PixelHeight);
            var scaled = new TransformedBitmap(image, new ScaleTransform(factor, factor));
            scaled.Freeze();
            return scaled;
        }

        image.Freeze();
        return image;
    }

    private void ClampToWorkArea()
    {
        var area = SystemParameters.WorkArea;
        Width = Math.Min(Width, area.Width);
        Height = Math.Min(Height, area.Height);
        Left = Math.Max(area.Left, Math.Min(Left, area.Right - Width));
        Top = Math.Max(area.Top, Math.Min(Top, area.Bottom - Height));
    }

    /// <summary>
    /// Opens at 100% when the image fits at one physical pixel per image pixel
    /// (crisp screenshots); only larger images start fitted.
    /// </summary>
    private void InitialView()
    {
        // Compare against the screen work area: if the whole image fits on the
        // display at 1:1 physical pixels, open at 100% (crisp) even when the
        // viewer window itself is narrower and will scroll.
        var work = SystemParameters.WorkArea;
        var oneToOne = 1.0 / Math.Max(0.1, _dpiScale);

        var fitsAtOneToOne =
            _current.PixelWidth * oneToOne <= work.Width &&
            _current.PixelHeight * oneToOne <= work.Height;

        if (fitsAtOneToOne)
        {
            SetScale(oneToOne);
        }
        else
        {
            FitToWindow();
        }
    }

    /// <summary>
    /// Fit-to-window, never upscaling past one physical pixel per image pixel
    /// (so small screenshots stay crisp instead of blurring).
    /// </summary>
    private void FitToWindow()
    {
        var viewportWidth = Math.Max(200, Scroller.ViewportWidth - 24);
        var viewportHeight = Math.Max(200, Scroller.ViewportHeight - 24);

        // DIP per image pixel that yields a perfect fit...
        var fit = Math.Min(viewportWidth / _current.PixelWidth, viewportHeight / _current.PixelHeight);
        // ...and the DIP scale that maps 1 image pixel to 1 physical pixel.
        var oneToOne = 1.0 / Math.Max(0.1, _dpiScale);

        _scale = ZoomPolicy.Clamp(Math.Min(fit, oneToOne));
        _fitMode = true;
        ApplyScale();
    }

    private void ApplyScale()
    {
        _scale = ZoomPolicy.Clamp(_scale);
        Preview.LayoutTransform = new ScaleTransform(_scale, _scale);

        // Keep the visual centre roughly stable while zooming.
        Dispatcher.BeginInvoke(() =>
        {
            Scroller.UpdateLayout();
            Preview.UpdateLayout();
        });

        ZoomText.Text = ZoomPolicy.FormatPercent(_scale * _dpiScale);
        UpdateInfo();
    }

    private void SetScale(double scale)
    {
        _scale = ZoomPolicy.Clamp(scale);
        _fitMode = false;
        ApplyScale();
    }

    private void UpdateInfo()
    {
        InfoText.Text =
            $"{_displayName} · {_current.PixelWidth} × {_current.PixelHeight} px · " +
            $"{ZoomPolicy.FormatPercent(_scale * _dpiScale)}";
    }

    private void ZoomIn_Click(object sender, RoutedEventArgs e) => SetScale(ZoomPolicy.Step(_scale, 1.25));

    private void ZoomOut_Click(object sender, RoutedEventArgs e) => SetScale(ZoomPolicy.Step(_scale, 0.8));

    private void Fit_Click(object sender, RoutedEventArgs e) => FitToWindow();

    /// <summary>"100%" means one image pixel per physical screen pixel.</summary>
    private void Actual_Click(object sender, RoutedEventArgs e) => SetScale(1.0 / Math.Max(0.1, _dpiScale));

    private void RotateRight_Click(object sender, RoutedEventArgs e) => ApplyTransform(new RotateTransform(90));

    private void RotateLeft_Click(object sender, RoutedEventArgs e) => ApplyTransform(new RotateTransform(270));

    private void FlipHorizontal_Click(object sender, RoutedEventArgs e) => ApplyTransform(new ScaleTransform(-1, 1));

    private void FlipVertical_Click(object sender, RoutedEventArgs e) => ApplyTransform(new ScaleTransform(1, -1));

    private void Reset_Click(object sender, RoutedEventArgs e)
    {
        _current = _source;
        Preview.Source = _current;
        FitToWindow();
    }

    /// <summary>Bakes a 90° rotation or a flip into the displayed bitmap (no resampling).</summary>
    private void ApplyTransform(Transform transform)
    {
        var transformed = new TransformedBitmap(_current, transform);
        transformed.Freeze();
        _current = transformed;
        Preview.Source = _current;
        FitToWindow();
    }

    private void Scroller_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if ((Keyboard.Modifiers & ModifierKeys.Control) == 0)
        {
            return; // plain wheel scrolls the canvas natively
        }

        e.Handled = true;
        SetScale(ZoomPolicy.Step(_scale, e.Delta > 0 ? 1.15 : 1 / 1.15));
    }

    private void Scroller_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        // The pan/zoom handlers sit on the ScrollViewer in the tunnel phase
        // and would otherwise capture every descendant — including the
        // scrollbars, whose own thumb dragging and double-click semantics
        // must survive. Let native scrollbar input through untouched.
        if (IsWithinScrollBar(e.OriginalSource as System.Windows.Media.Visual))
        {
            return;
        }

        if (e.ClickCount == 2)
        {
            // Double-click toggles between fit and 100%, a familiar viewer idiom.
            if (_fitMode)
            {
                SetScale(1.0 / Math.Max(0.1, _dpiScale));
            }
            else
            {
                FitToWindow();
            }

            e.Handled = true;
            return;
        }

        _dragging = true;
        _dragOrigin = e.GetPosition(Scroller);
        _dragStartHorizontal = Scroller.HorizontalOffset;
        _dragStartVertical = Scroller.VerticalOffset;
        Scroller.CaptureMouse();
        Scroller.Cursor = Cursors.SizeAll;
    }

    private void Scroller_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (!_dragging)
        {
            return;
        }

        var current = e.GetPosition(Scroller);
        Scroller.ScrollToHorizontalOffset(_dragStartHorizontal - (current.X - _dragOrigin.X));
        Scroller.ScrollToVerticalOffset(_dragStartVertical - (current.Y - _dragOrigin.Y));
    }

    private void Scroller_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_dragging)
        {
            return;
        }

        _dragging = false;
        Scroller.ReleaseMouseCapture();
        Scroller.Cursor = Cursors.Arrow;
    }

    private static bool IsWithinScrollBar(System.Windows.Media.Visual? start)
    {
        var current = start;
        while (current is not null)
        {
            if (current is System.Windows.Controls.Primitives.ScrollBar)
            {
                return true;
            }

            current = System.Windows.Media.VisualTreeHelper.GetParent(current) as System.Windows.Media.Visual;
        }

        return false;
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        var ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;

        switch (e.Key)
        {
            case Key.Escape:
                Close();
                e.Handled = true;
                break;
            case Key.D0 or Key.NumPad0:
                FitToWindow();
                e.Handled = true;
                break;
            case Key.D1 or Key.NumPad1:
                SetScale(1.0 / Math.Max(0.1, _dpiScale));
                e.Handled = true;
                break;
            case Key.OemPlus or Key.Add:
                SetScale(ZoomPolicy.Step(_scale, 1.25));
                e.Handled = true;
                break;
            case Key.OemMinus or Key.Subtract:
                SetScale(ZoomPolicy.Step(_scale, 0.8));
                e.Handled = true;
                break;
            case Key.R:
                if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0)
                {
                    ApplyTransform(new RotateTransform(270));
                }
                else
                {
                    ApplyTransform(new RotateTransform(90));
                }

                e.Handled = true;
                break;
            case Key.C when ctrl:
                _ = CopyAsync();
                e.Handled = true;
                break;
            case Key.S when ctrl:
                _ = SaveAsync();
                e.Handled = true;
                break;
        }
    }

    private async void Copy_Click(object sender, RoutedEventArgs e) => await CopyAsync();

    private async Task CopyAsync()
    {
        try
        {
            // _current is always frozen, so the full-resolution PNG encode is
            // safe on a worker thread; the write-back already runs there too.
            var png = await Task.Run(() => EncodePng(_current));
            var owner = _ownerHandle;
            var writer = new NativeClipboardWriter(() => owner);
            var result = await writer.WriteAsync(
                new StoredClipboardSnapshot(new[]
                {
                    new ClipboardPayload(0, ClipboardFormats.PngFormatName, png),
                }),
                CancellationToken.None);

            StatusText.Text = result.Success ? "已复制为 PNG" : "复制失败";
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or NotSupportedException)
        {
            StatusText.Text = "复制失败";
        }
    }

    private void Save_Click(object sender, RoutedEventArgs e) => _ = SaveAsync();

    private async Task SaveAsync()
    {
        var dialog = new SaveFileDialog
        {
            Title = "另存为 PNG",
            FileName = SanitizeFileName(_displayName) + ".png",
            DefaultExt = ".png",
            Filter = "PNG 图片 (*.png)|*.png",
            AddExtension = true,
            OverwritePrompt = true,
        };

        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        var fileName = dialog.FileName;
        try
        {
            // PNG encoding of the full-resolution bitmap plus the disk write
            // run off the UI thread; the continuation returns to the
            // dispatcher for the status line.
            await Task.Run(() => File.WriteAllBytes(fileName, EncodePng(_current)));
            StatusText.Text = $"已保存：{Path.GetFileName(fileName)}";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StatusText.Text = "保存失败";
        }
    }

    private static byte[] EncodePng(BitmapSource source)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(source));
        using var output = new MemoryStream();
        encoder.Save(output);
        return output.ToArray();
    }

    private static string SanitizeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(name.Select(c => Array.IndexOf(invalid, c) >= 0 ? '_' : c).ToArray());
        return string.IsNullOrWhiteSpace(cleaned) ? "image" : cleaned;
    }
}
