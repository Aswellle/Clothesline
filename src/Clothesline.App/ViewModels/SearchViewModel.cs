using System.Collections.ObjectModel;
using System.ComponentModel;
using Clothesline.Core;

namespace Clothesline.App.ViewModels;

/// <summary>
/// Search state for the explicitly activated SearchWindow. Results are a
/// filtered projection; the underlying order in storage never changes.
/// </summary>
public sealed class SearchViewModel : INotifyPropertyChanged
{
    private readonly Func<Task<IReadOnlyList<ClipEntry>>> _loadEntries;
    private readonly Func<ClipEntry, bool> _availabilityChecker;
    private readonly Func<ClipEntry, string?> _thumbnailResolver;
    private readonly Func<DisplayOptions> _displayOptions;

    /// <summary>Probe for original file paths in file-list entries; may be
    /// null to use the default direct check. Callers pass a cached probe so
    /// dead UNC paths do not stall every keystroke's re-projection.</summary>
    private readonly Func<string, bool>? _sourcePathProbe;
    private IReadOnlyList<ClipEntry> _entries = Array.Empty<ClipEntry>();

    public string Query { get; set; } = string.Empty;

    /// <summary>Kind filter; null shows all kinds (docs/00 §5.2 P1).</summary>
    public ClipKind? KindFilter { get; set; }

    /// <summary>Time filter: only entries copied at or after this unix-ms timestamp.</summary>
    public long? SinceUtcMs { get; set; }

    public ObservableCollection<SearchResultViewModel> Results { get; } = new();

    private int _selectedIndex = -1;

    /// <summary>Two-way bound to the results list; raises change notifications
    /// so programmatic moves (the reset in <see cref="Apply"/> and arrow-key
    /// navigation) keep the list's visual selection in sync.</summary>
    public int SelectedIndex
    {
        get => _selectedIndex;
        set
        {
            if (_selectedIndex == value)
            {
                return;
            }

            _selectedIndex = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SelectedIndex)));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public int VisibleCount => Results.Count;

    /// <summary>Human-readable result count for the status line; raised with
    /// every results change so the panel reflects reloads, deletes and pins
    /// instead of only query keystrokes.</summary>
    public string CountText => Results.Count == 0 ? "没有匹配的历史" : $"{Results.Count} 条结果";

    public SearchViewModel(
        Func<Task<IReadOnlyList<ClipEntry>>> loadEntries,
        Func<ClipEntry, bool> availabilityChecker,
        Func<ClipEntry, string?> thumbnailResolver,
        Func<DisplayOptions> displayOptions,
        Func<string, bool>? sourcePathProbe = null)
    {
        _loadEntries = loadEntries;
        _availabilityChecker = availabilityChecker;
        _thumbnailResolver = thumbnailResolver;
        _displayOptions = displayOptions;
        _sourcePathProbe = sourcePathProbe;
        Results.CollectionChanged += (_, _) =>
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CountText)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(VisibleCount)));
        };
    }

    /// <summary>Loads history off the UI thread, then filters with the current query.</summary>
    public async Task ReloadAsync()
    {
        _entries = await _loadEntries();
        Apply();
    }

    public void Apply()
    {
        var filtered = SearchQuery.Filter(_entries, Query, KindFilter, SinceUtcMs);

        Results.Clear();
        foreach (var entry in filtered)
        {
            Results.Add(new SearchResultViewModel(
                entry, _thumbnailResolver(entry), _availabilityChecker(entry), _displayOptions(),
                _sourcePathProbe));
            if (Results.Count >= 100)
            {
                break;
            }
        }

        SelectedIndex = Results.Count > 0 ? 0 : -1;
    }

    public SearchResultViewModel? Selected => SelectedIndex >= 0 && SelectedIndex < Results.Count
        ? Results[SelectedIndex]
        : null;
}
