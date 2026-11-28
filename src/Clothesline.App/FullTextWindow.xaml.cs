using System.Windows;
using System.Windows.Input;
using Clothesline.Core;
using Clothesline.Windows;

namespace Clothesline.App;

/// <summary>
/// Read-only full text for text/link cards (docs/00 §5: truncated previews
/// must have a reachable complete view). Escape closes, Ctrl+C copies the
/// selection natively, the button copies everything.
/// </summary>
public partial class FullTextWindow : Window
{
    private readonly string _text;
    private IntPtr _ownerHandle;

    public FullTextWindow(string text, string title)
    {
        InitializeComponent();
        _text = text;
        Title = string.IsNullOrWhiteSpace(title) ? "查看全文" : $"查看全文 — {TruncateTitle(title)}";
        FullText.Text = text;
        MetaText.Text = $"{text.Length:N0} 个字符";
    }

    private static string TruncateTitle(string title) =>
        title.Length <= 40 ? title : title[..40] + "…";

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        // HWND captured on the UI thread; the clipboard owner must not be
        // queried from the writer's background thread.
        _ownerHandle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
        Win32.BringToForeground(new System.Windows.Interop.WindowInteropHelper(this).Handle);
    }

    protected override void OnContentRendered(EventArgs e)
    {
        base.OnContentRendered(e);
        FullText.Focus();
        FullText.SelectAll();
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Key == Key.Escape)
        {
            Close();
            e.Handled = true;
        }
    }

    private async void CopyButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            // Copy through the same write-back path as card copies (marker +
            // background thread) instead of WPF's Clipboard.SetText, which
            // would race the UI thread's clipboard access and be re-captured
            // by our own listener as a fresh generation.
            var owner = _ownerHandle;
            var bytes = System.Text.Encoding.Unicode.GetBytes(_text + "\0");
            var writer = new NativeClipboardWriter(() => owner);
            var result = await writer.WriteAsync(
                new StoredClipboardSnapshot(new[]
                {
                    new ClipboardPayload(Clothesline.Core.ClipboardFormats.CfUnicodeText, "CF_UNICODETEXT", bytes),
                }),
                CancellationToken.None);
            CopyStatusText.Text = result.Success ? "已复制全文" : "复制失败，可重试";
        }
        catch (Exception)
        {
            CopyStatusText.Text = "复制失败，可重试";
        }
    }
}
