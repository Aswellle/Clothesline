using System.Windows;
using System.Windows.Input;
using Clothesline.App.ViewModels;
using Clothesline.Core;

namespace Clothesline.App;

/// <summary>
/// Explicitly activated search window (ADR-006): the non-activating overlay
/// cannot reliably receive keyboard input, so search gets its own focusable
/// window. Enter copies the selected card; Escape closes.
/// </summary>
public partial class SearchWindow : Window
{
    private readonly SearchViewModel _viewModel;
    private readonly Func<ClipCardViewModel, Task<string>> _copyHandler;

    public SearchViewModel ViewModel => _viewModel;

    public SearchWindow(
        Func<Task<IReadOnlyList<ClipEntry>>> loadEntries,
        Func<ClipEntry, bool> availabilityChecker,
        Func<ClipEntry, string?> thumbnailResolver,
        Func<ClipCardViewModel, Task<string>> copyHandler)
    {
        InitializeComponent();
        _viewModel = new SearchViewModel(loadEntries, availabilityChecker, thumbnailResolver);
        _copyHandler = copyHandler;
        DataContext = _viewModel;
        Loaded += (_, _) =>
        {
            QueryBox.Focus();
            _ = _viewModel.ReloadAsync();
            Activate();
            Clothesline.Windows.Win32.BringToForeground(
                new System.Windows.Interop.WindowInteropHelper(this).Handle);
        };
    }

    private void QueryBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        _viewModel.Query = QueryBox.Text;
        _viewModel.Apply();
    }

    private void Filter_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        // ComboBoxItem IsSelected="True" fires during XAML initialization,
        // before the constructor assigned the view model.
        if (_viewModel is null)
        {
            return;
        }

        var kindTag = (KindFilterBox.SelectedItem as System.Windows.Controls.ComboBoxItem)?.Tag as string;
        _viewModel.KindFilter = Enum.TryParse<ClipKind>(kindTag, out var kind) ? kind : null;

        var daysTag = (TimeFilterBox.SelectedItem as System.Windows.Controls.ComboBoxItem)?.Tag as string;
        if (int.TryParse(daysTag, out var days) && days > 0)
        {
            _viewModel.SinceUtcMs = DateTimeOffset.UtcNow
                .AddDays(-days).ToUnixTimeMilliseconds();
        }
        else
        {
            _viewModel.SinceUtcMs = null;
        }

        _viewModel.Apply();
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

            case Key.Escape:
                Close();
                e.Handled = true;
                break;
        }
    }

    private void ResultsList_MouseLeftButtonUp(object sender, MouseButtonEventArgs e) =>
        _ = CopySelectedAsync();

    private async Task CopySelectedAsync()
    {
        var selected = _viewModel.Selected;
        if (selected is null)
        {
            return;
        }

        var status = await _copyHandler(selected);
        Close();
        MessageBox.Show(this, status, "Clothesline", MessageBoxButton.OK, MessageBoxImage.Information);
    }
}
