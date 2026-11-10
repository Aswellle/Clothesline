using System.Collections.ObjectModel;
using Clothesline.Core;

namespace Clothesline.App.ViewModels;

/// <summary>
/// Search state for the explicitly activated SearchWindow. Results are a
/// filtered projection; the underlying order in storage never changes.
/// </summary>
public sealed class SearchViewModel
{
    private readonly Func<Task<IReadOnlyList<ClipEntry>>> _loadEntries;
    private readonly Func<ClipEntry, bool> _availabilityChecker;
    private readonly Func<ClipEntry, string?> _thumbnailResolver;
    private IReadOnlyList<ClipEntry> _entries = Array.Empty<ClipEntry>();

    public string Query { get; set; } = string.Empty;

    public ObservableCollection<ClipCardViewModel> Results { get; } = new();

    public int SelectedIndex { get; set; } = -1;

    public SearchViewModel(
        Func<Task<IReadOnlyList<ClipEntry>>> loadEntries,
        Func<ClipEntry, bool> availabilityChecker,
        Func<ClipEntry, string?> thumbnailResolver)
    {
        _loadEntries = loadEntries;
        _availabilityChecker = availabilityChecker;
        _thumbnailResolver = thumbnailResolver;
    }

    /// <summary>Loads history off the UI thread, then filters with the current query.</summary>
    public async Task ReloadAsync()
    {
        _entries = await _loadEntries();
        Apply();
    }

    public void Apply()
    {
        var ordered = SearchQuery.OrderDefault(_entries);

        Results.Clear();
        foreach (var entry in ordered)
        {
            if (SearchQuery.Matches(entry, Query))
            {
                Results.Add(new ClipCardViewModel(entry, _thumbnailResolver(entry), _availabilityChecker(entry)));
                if (Results.Count >= 100)
                {
                    break;
                }
            }
        }

        SelectedIndex = Results.Count > 0 ? 0 : -1;
    }

    public ClipCardViewModel? Selected => SelectedIndex >= 0 && SelectedIndex < Results.Count
        ? Results[SelectedIndex]
        : null;
}
