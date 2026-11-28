using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Clothesline.App.ViewModels;
using Clothesline.Core;

namespace Clothesline.App;

/// <summary>
/// Explicitly activated search window (ADR-006): the non-activating overlay
/// cannot reliably receive keyboard input, so search gets its own focusable
/// window. Enter copies the selected card and closes; Escape closes. Keyboard
/// users can also pin (Ctrl+P) or delete (Delete) the selected row.
/// </summary>
public partial class SearchWindow : Window
{
    private readonly SearchViewModel _viewModel;
    private readonly Func<SearchResultViewModel, Task<CopyResult>> _copyHandler;
    private readonly Func<SearchResultViewModel, Task>? _pinHandler;
    private readonly Func<SearchResultViewModel, Task<bool>>? _deleteHandler;
    private readonly Action<CopyResult>? _statusSink;

    public SearchViewModel ViewModel => _viewModel;

    public SearchWindow(
        Func<Task<IReadOnlyList<ClipEntry>>> loadEntries,
        Func<ClipEntry, bool> availabilityChecker,
        Func<ClipEntry, string?> thumbnailResolver,
        Func<DisplayOptions> displayOptions,
        Func<SearchResultViewModel, Task<CopyResult>> copyHandler,
        Action<CopyResult>? statusSink = null,
        Func<SearchResultViewModel, Task>? pinHandler = null,
        Func<SearchResultViewModel, Task<bool>>? deleteHandler = null,
        Func<string, bool>? sourcePathProbe = null)
    {
        InitializeComponent();
        _viewModel = new SearchViewModel(loadEntries, availabilityChecker, thumbnailResolver, displayOptions, sourcePathProbe);
        _copyHandler = copyHandler;
        _pinHandler = pinHandler;
        _deleteHandler = deleteHandler;
        _statusSink = statusSink;
        DataContext = _viewModel;
        Loaded += (_, _) =>
        {
            AnimateEntrance();
            QueryBox.Focus();
            _ = _viewModel.ReloadAsync();
            Activate();
            Clothesline.Windows.Win32.BringToForeground(
                new System.Windows.Interop.WindowInteropHelper(this).Handle);
        };
    }

    /// <summary>Fades the panel in with a small rise so the handoff from the
    /// shelf reads as one motion. Reduced-motion users get an instant window.</summary>
    private void AnimateEntrance()
    {
        if (!SystemParameters.ClientAreaAnimation)
        {
            return;
        }

        var slide = new System.Windows.Media.TranslateTransform { Y = 12 };
        RootContent.RenderTransform = slide;
        RootContent.Opacity = 0;

        var ease = new System.Windows.Media.Animation.CubicEase
        {
            EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut,
        };
        var duration = new Duration(TimeSpan.FromMilliseconds(180));
        slide.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty,
            new System.Windows.Media.Animation.DoubleAnimation(12, 0, duration) { EasingFunction = ease });
        RootContent.BeginAnimation(OpacityProperty,
            new System.Windows.Media.Animation.DoubleAnimation(0, 1, duration) { EasingFunction = ease });
    }

    private void QueryBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        _viewModel.Query = QueryBox.Text;
        UpdateResults();
    }

    private void Filter_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        // ComboBoxItem IsSelected="True" fires during XAML initialization,
        // before the constructor assigned the view model.
        if (_viewModel is null)
        {
            return;
        }

        var kindTag = (KindFilterBox.SelectedItem as ComboBoxItem)?.Tag as string;
        _viewModel.KindFilter = Enum.TryParse<ClipKind>(kindTag, out var kind) ? kind : null;

        var daysTag = (TimeFilterBox.SelectedItem as ComboBoxItem)?.Tag as string;
        if (int.TryParse(daysTag, out var days) && days > 0)
        {
            _viewModel.SinceUtcMs = DateTimeOffset.UtcNow
                .AddDays(-days).ToUnixTimeMilliseconds();
        }
        else
        {
            _viewModel.SinceUtcMs = null;
        }

        UpdateResults();
    }

    private void UpdateResults()
    {
        _viewModel.Apply();
        // CountText is bound to the view model, which raises change
        // notifications on every results change — reloads, pins and deletes
        // included — so the count is never stale here.
        CountText.GetBindingExpression(System.Windows.Controls.TextBlock.TextProperty)?.UpdateTarget();
    }

    private void QueryBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Down:
                if (_viewModel.SelectedIndex < _viewModel.Results.Count - 1)
                {
                    _viewModel.SelectedIndex++;
                    ResultsList.ScrollIntoView(_viewModel.Selected);
                }

                e.Handled = true;
                break;

            case Key.Up:
                if (_viewModel.SelectedIndex > 0)
                {
                    _viewModel.SelectedIndex--;
                    ResultsList.ScrollIntoView(_viewModel.Selected);
                }

                e.Handled = true;
                break;

            case Key.Enter:
                _ = CopySelectedAsync();
                e.Handled = true;
                break;

            case Key.P when Keyboard.Modifiers == ModifierKeys.Control:
                _ = PinSelectedAsync();
                e.Handled = true;
                break;

            // Delete deletes the selected row only when the query box holds no
            // text; while typing it must keep its normal editing meaning.
            case Key.Delete when QueryBox.Text.Length == 0:
                _ = DeleteSelectedAsync();
                e.Handled = true;
                break;

            case Key.Escape:
                Close();
                e.Handled = true;
                break;
        }
    }

    private async Task PinSelectedAsync()
    {
        var selected = _viewModel.Selected;
        if (selected is null || _pinHandler is null)
        {
            return;
        }

        try
        {
            await _pinHandler(selected);
        }
        catch (Exception)
        {
            ReportStatus("操作失败");
            return;
        }

        await RefreshKeepingSelectionAsync();
    }

    private async Task DeleteSelectedAsync()
    {
        var selected = _viewModel.Selected;
        if (selected is null || _deleteHandler is null)
        {
            return;
        }

        var wasRemoved = false;
        try
        {
            wasRemoved = await _deleteHandler(selected);
        }
        catch (Exception)
        {
            ReportStatus("操作失败");
            return;
        }

        if (wasRemoved)
        {
            // Deleting collapses the list; keep the caret on the same row.
            _viewModel.SelectedIndex = Math.Min(_viewModel.SelectedIndex, _viewModel.Results.Count - 1);
        }

        await RefreshKeepingSelectionAsync();
    }

    private async Task RefreshKeepingSelectionAsync()
    {
        // Keep the ROW, not the index: pin/delete reorders the list, so the
        // previously selected entry is found by id after the reload.
        var selectedId = _viewModel.Selected?.Id;
        await _viewModel.ReloadAsync();
        var index = selectedId is null
            ? -1
            : _viewModel.Results.ToList().FindIndex(r => r.Id == selectedId.Value);
        _viewModel.SelectedIndex = index >= 0
            ? index
            : _viewModel.Results.Count > 0 ? Math.Clamp(_viewModel.SelectedIndex, 0, _viewModel.Results.Count - 1) : -1;
        ResultsList.ScrollIntoView(_viewModel.Selected);
    }

    private void ReportStatus(string message) => _statusSink?.Invoke(CopyResult.Failure(message));

    private void ResultsList_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        // The handler sits on the whole ListBox: a click on the blank area
        // below the last row would otherwise copy the still-selected row and
        // close the window. Only a click that landed inside a row counts.
        if (FindRowItem(e.OriginalSource as System.Windows.Media.Visual) is null)
        {
            return;
        }

        _ = CopySelectedAsync();
    }

    private static System.Windows.Controls.ListBoxItem? FindRowItem(System.Windows.Media.Visual? start)
    {
        var current = start;
        while (current is not null)
        {
            if (current is System.Windows.Controls.ListBoxItem item)
            {
                return item;
            }

            current = System.Windows.Media.VisualTreeHelper.GetParent(current) as System.Windows.Media.Visual;
        }

        return null;
    }

    /// <summary>
    /// Copies the selection, closes and reports the outcome through the shelf
    /// toast instead of a modal dialog (no blocking interruption, better-interface).
    /// </summary>
    private async Task CopySelectedAsync()
    {
        var selected = _viewModel.Selected;
        if (selected is null)
        {
            return;
        }

        CopyResult result;
        try
        {
            result = await _copyHandler(selected);
        }
        catch (Exception)
        {
            result = CopyResult.Failure("复制失败");
        }

        Close();
        _statusSink?.Invoke(result);
    }
}
