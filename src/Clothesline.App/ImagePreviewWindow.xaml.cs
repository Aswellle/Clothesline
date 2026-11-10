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
    }
}
