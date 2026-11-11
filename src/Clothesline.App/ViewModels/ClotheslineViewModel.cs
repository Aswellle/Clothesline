using System.Collections.ObjectModel;
using Clothesline.Core;

namespace Clothesline.App.ViewModels;

/// <summary>
/// Shelf state. Updated from the capture pipeline and repository; the window
/// binds to these collections. UI-thread only.
/// </summary>
public sealed class ClotheslineViewModel
{
    private const int MaxVisibleCards = 60;

    private readonly Func<ClipEntry, bool> _availabilityChecker;
    private readonly Func<ClipEntry, string?> _thumbnailResolver;
    private readonly Func<DisplayOptions> _displayOptions;

    public ObservableCollection<ClipCardViewModel> Cards { get; } = new();

    public ObservableCollection<ClipCardViewModel> VisibleCards { get; } = new();

    /// <summary>Raised after the visible set changes (UI-thread).</summary>
    public event Action? VisibleChanged;

    public ClotheslineViewModel(
        Func<ClipEntry, bool> availabilityChecker,
        Func<ClipEntry, string?> thumbnailResolver,
        Func<DisplayOptions> displayOptions)
    {
        _availabilityChecker = availabilityChecker;
        _thumbnailResolver = thumbnailResolver;
        _displayOptions = displayOptions;
    }

    public void Reset(IReadOnlyList<ClipEntry> entries)
    {
        Cards.Clear();
        foreach (var entry in SearchQuery.OrderDefault(entries))
        {
            Cards.Add(CreateCard(entry));
        }

        RebuildVisible();
    }

    /// <summary>
    /// Moves an existing card to the front of its group or inserts a new one.
    /// Pinned cards always stay above unpinned ones (FR-009 ordering).
    /// </summary>
    public void ApplyCaptured(ClipEntry entry)
    {
        var card = CreateCard(entry);
        var existing = Cards.FirstOrDefault(c => c.Id == entry.Id);
        if (existing is not null)
        {
            Cards.Remove(existing);
        }

        var insertIndex = entry.Pinned ? 0 : Cards.Count(c => c.IsPinned);
        Cards.Insert(Math.Min(insertIndex, Cards.Count), card);

        RebuildVisible();
    }

    public void Remove(Guid id)
    {
        var card = Cards.FirstOrDefault(c => c.Id == id);
        if (card is not null)
        {
            Cards.Remove(card);
            RebuildVisible();
        }
    }

    private ClipCardViewModel CreateCard(ClipEntry entry) => new(
        entry,
        _thumbnailResolver(entry),
        _availabilityChecker(entry),
        _displayOptions());

    private void RebuildVisible()
    {
        VisibleCards.Clear();
        foreach (var card in Cards.Take(MaxVisibleCards))
        {
            VisibleCards.Add(card);
        }

        VisibleChanged?.Invoke();
    }
}
