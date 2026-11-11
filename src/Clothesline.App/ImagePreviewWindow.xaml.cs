using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;

namespace Clothesline.App;

/// <summary>
/// Full-size image preview (docs/00 §5.2 P1: 图片快速预览、原尺寸查看).
/// Receives decoded PNG bytes; scrollable at natural size.
/// </summary>
public partial class ImagePreviewWindow : Window
{
    public ImagePreviewWindow(byte[] pngBytes, string title)
    {
        InitializeComponent();

        var image = new BitmapImage();
        using (var stream = new MemoryStream(pngBytes))
        {
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = stream;
            image.EndInit();
        }

        image.Freeze();
        Preview.Source = image;
        InfoText.Text = $"{title} — {image.PixelWidth} × {image.PixelHeight} px";
        Title = $"图片预览 — {title}";

        Loaded += (_, _) =>
        {
            ClampToWorkArea();
            Activate();
            Clothesline.Windows.Win32.BringToForeground(
                new System.Windows.Interop.WindowInteropHelper(this).Handle);
        };
    }

    /// <summary>Keeps the whole window (title bar included) inside the work area.</summary>
    private void ClampToWorkArea()
    {
        var area = SystemParameters.WorkArea;
        Width = Math.Min(Width, area.Width);
        Height = Math.Min(Height, area.Height);
        Left = Math.Max(area.Left, Math.Min(Left, area.Right - Width));
        Top = Math.Max(area.Top, Math.Min(Top, area.Bottom - Height));
    }
}
