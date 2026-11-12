using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Clothesline.App;

/// <summary>
/// Owns the shelf's status toast: text, visibility, one dismissal timer and
/// the sticky flag. Sticky toasts (failures, dead ends) stay until the next
/// status or until the shelf hides; success toasts dismiss themselves. A
/// single timer per toast means a stale success tick can never hide a newer
/// sticky failure.
/// </summary>
public sealed class ShelfToastPresenter
{
    private const double DismissAfterSeconds = 2.6;

    private readonly Border _toast;
    private readonly TextBlock _text;
    private DispatcherTimer? _timer;

    public ShelfToastPresenter(Border toast, TextBlock text)
    {
        _toast = toast;
        _text = text;
    }

    /// <summary>True while a sticky message must hold the shelf open.</summary>
    public bool IsSticky { get; private set; }

    public void Show(string message, bool sticky)
    {
        _timer?.Stop();
        _timer = null;

        _text.Text = message;
        _toast.Visibility = Visibility.Visible;
        IsSticky = sticky;
        if (sticky)
        {
            return;
        }

        var timer = new DispatcherTimer
        {
            // Long enough to read a failure message without hovering; toasts
            // that carry an outcome never rely on motion alone.
            Interval = TimeSpan.FromSeconds(DismissAfterSeconds),
        };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            if (ReferenceEquals(_timer, timer))
            {
                _timer = null;
                _toast.Visibility = Visibility.Hidden;
            }
        };
        _timer = timer;
        timer.Start();
    }

    /// <summary>Stops any countdown and hides the toast (shelf hiding).</summary>
    public void Clear()
    {
        _timer?.Stop();
        _timer = null;
        IsSticky = false;
        _toast.Visibility = Visibility.Hidden;
    }
}
