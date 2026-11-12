using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace Clothesline.App;

/// <summary>
/// Owns the shelf's status toast: text, severity strip, dismissal hint, one
/// timer and the sticky flag. Lifecycle rules live in <see cref="ToastPolicy"/>:
/// success/info/warning dismiss themselves at category-tuned durations;
/// failures persist until the user clicks the toast or a newer status arrives,
/// capped at <see cref="ToastPolicy.StickyCapSeconds"/> so a dead toast can
/// never pin the shelf open. A single timer per toast means a stale tick can
/// never hide a newer message.
/// </summary>
public sealed class ShelfToastPresenter
{
    private readonly Border _toast;
    private readonly TextBlock _text;
    private readonly TextBlock _hint;
    private readonly Border _strip;
    private DispatcherTimer? _timer;
    private string? _message;

    public ShelfToastPresenter(Border toast, TextBlock text, TextBlock hint, Border strip)
    {
        _toast = toast;
        _text = text;
        _hint = hint;
        _strip = strip;
        toast.MouseLeftButtonUp += OnToastClick;
        toast.Cursor = Cursors.Hand;
    }

    /// <summary>Raised after the user dismissed the toast (or its cap expired),
    /// so the host can resume the auto-hide countdown.</summary>
    public event EventHandler? Dismissed;

    /// <summary>True while a sticky failure is holding the shelf open.</summary>
    public bool IsSticky { get; private set; }

    public string? CurrentMessage => _message;

    public void Show(string message, bool sticky) => Show(message, ToastCategory.Info, sticky);

    public void Show(string message, ToastCategory category, bool sticky = false)
    {
        _timer?.Stop();
        _timer = null;

        _message = message;
        _text.Text = message;
        System.Windows.Automation.AutomationProperties.SetName(_toast, message);
        ApplyCategory(category);
        _toast.Visibility = Visibility.Visible;
        IsSticky = ToastPolicy.IsSticky(sticky, category);

        var timer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(ToastPolicy.DurationSeconds(category)),
        };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            if (ReferenceEquals(_timer, timer))
            {
                _timer = null;
                HideAndNotify();
            }
        };
        _timer = timer;
        timer.Start();
    }

    /// <summary>Stops any countdown and hides the toast (shelf hiding). Does
    /// not raise Dismissed — the shelf is going away anyway.</summary>
    public void Clear()
    {
        _timer?.Stop();
        _timer = null;
        IsSticky = false;
        _message = null;
        _toast.Visibility = Visibility.Hidden;
    }

    private void OnToastClick(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        _timer?.Stop();
        _timer = null;
        HideAndNotify();
    }

    private void HideAndNotify()
    {
        var wasSticky = IsSticky;
        IsSticky = false;
        _message = null;
        _toast.Visibility = Visibility.Hidden;
        if (wasSticky)
        {
            // Only sticky toasts hold the shelf open; resuming the countdown
            // after they go away is the host's job.
            Dismissed?.Invoke(this, EventArgs.Empty);
        }
    }

    private void ApplyCategory(ToastCategory category)
    {
        _hint.Text = ToastPolicy.Hint(category, sticky: true) ?? string.Empty;
        _hint.Visibility = string.IsNullOrEmpty(_hint.Text) ? Visibility.Collapsed : Visibility.Visible;
        _strip.Background = category switch
        {
            ToastCategory.Success => TryFindBrush("ToastSuccessBrush", "#3FA76C"),
            ToastCategory.Info => TryFindBrush("ToastInfoBrush", "#4E8FBF"),
            ToastCategory.Warning => TryFindBrush("ToastWarnBrush", "#C98A2B"),
            ToastCategory.Failure => TryFindBrush("ToastErrorBrush", "#C25146"),
            _ => TryFindBrush("ToastInfoBrush", "#4E8FBF"),
        };
    }

    private static System.Windows.Media.Brush TryFindBrush(string key, string fallbackHex)
    {
        if (System.Windows.Application.Current?.TryFindResource(key) is System.Windows.Media.Brush brush)
        {
            return brush;
        }

        var fallback = new System.Windows.Media.SolidColorBrush(
            (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(fallbackHex));
        fallback.Freeze();
        return fallback;
    }
}
