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

    public ObservableCollection<ClipCardViewModel> Cards { get; } = new();

    public ObservableCollection<ClipCardViewModel> VisibleCards { get; } = new();

    public void Reset(IReadOnlyList<ClipEntry> entries)
    {
        Cards.Clear();
        foreach (var entry in SearchQuery.OrderDefault(entries))
        {
            Cards.Add(new ClipCardViewModel(entry));
        }

        RebuildVisible();
    }

    /// <summary>Moves an existing card to the front or inserts a new one at the front.</summary>
    public void ApplyCaptured(ClipEntry entry)
    {
        var existing = Cards.FirstOrDefault(c => c.Id == entry.Id);
        if (existing is not null)
        {
            Cards.Remove(existing);
            Cards.Insert(0, existing);
        }
        else
        {
            Cards.Insert(0, new ClipCardViewModel(entry));
        }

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

    public void UpdatePin(Guid id, bool pinned)
    {
        var card = Cards.FirstOrDefault(c => c.Id == id);
        if (card is not null)
        {
            var index = Cards.IndexOf(card);
            Cards[index] = new ClipCardViewModel(new ClipEntry
            {
                Id = card.Id,
                Fingerprint = string.Empty,
                Kind = card.Kind,
                PreviewText = card.PreviewText,
                DisplayTitle = card.DisplayTitle,
                SourceName = card.SourceName,
                LastCopiedAtUtcMs = 0,
                CopiedAtUtcMs = 0,
                Pinned = pinned,
            });
            RebuildVisible();
        }
    }

    private void RebuildVisible()
    {
        VisibleCards.Clear();
        foreach (var card in Cards.Take(MaxVisibleCards))
        {
            VisibleCards.Add(card);
        }
    }
}
