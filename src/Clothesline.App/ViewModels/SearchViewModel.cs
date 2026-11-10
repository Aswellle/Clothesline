using System.Collections.ObjectModel;
using Clothesline.Core;

namespace Clothesline.App.ViewModels;

/// <summary>
/// Search state for the explicitly activated SearchWindow. Results are a
/// filtered projection; the underlying order in storage never changes.
/// </summary>
public sealed class SearchViewModel
{
    private readonly Func<IReadOnlyList<ClipEntry>> _source;
    private readonly Func<ClipEntry, bool> _availabilityChecker;
    private readonly Func<ClipEntry, string?> _thumbnailResolver;

    public string Query { get; set; } = string.Empty;

    public ObservableCollection<ClipCardViewModel> Results { get; } = new();

    public int SelectedIndex { get; set; } = -1;

    public SearchViewModel(
        Func<IReadOnlyList<ClipEntry>> source,
        Func<ClipEntry, bool> availabilityChecker,
        Func<ClipEntry, string?> thumbnailResolver)
    {
        _source = source;
        _availabilityChecker = availabilityChecker;
        _thumbnailResolver = thumbnailResolver;
    }

    public void Reload()
    {
        Apply();
    }

    public void Apply()
    {
        var entries = _source();
        var ordered = SearchQuery.OrderDefault(entries);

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
