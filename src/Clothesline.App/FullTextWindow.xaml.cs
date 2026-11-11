using System.Windows;
using System.Windows.Input;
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

    private void CopyButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(_text);
            CopyButton.Content = "已复制";
        }
        catch (Exception)
        {
            CopyButton.Content = "复制失败";
        }
    }
}
