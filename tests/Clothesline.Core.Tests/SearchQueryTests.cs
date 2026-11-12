using Clothesline.Core;
using Xunit;

namespace Clothesline.Core.Tests;

public class SearchQueryTests
{
    private static ClipEntry Entry(string? preview, string? title = null, string? files = null, bool pinned = false, long last = 1) => new()
    {
        Fingerprint = Guid.NewGuid().ToString("N"),
        PreviewText = preview,
        DisplayTitle = title,
        FileListJson = files,
        Pinned = pinned,
        LastCopiedAtUtcMs = last,
        SourceName = "notepad",
    };

    [Fact]
    public void Case_insensitive_match()
    {
        var entry = Entry("Hello World");

        Assert.True(SearchQuery.Matches(entry, "hello"));
        Assert.True(SearchQuery.Matches(entry, "WORLD"));
        Assert.False(SearchQuery.Matches(entry, "goodbye"));
    }

    [Fact]
    public void Nfc_normalization_matches_equivalent_compositions()
    {
        // "é" composed (U+00E9) vs decomposed (U+0065 U+0301) — NFC folds both.
        var entry = Entry("caf\u00E9");
        var query = "caf\u0065\u0301";

        Assert.True(SearchQuery.Matches(entry, query));
    }

    [Fact]
    public void CJK_search_matches()
    {
        var entry = Entry("中文剪贴板测试");

        Assert.True(SearchQuery.Matches(entry, "剪贴板"));
        Assert.False(SearchQuery.Matches(entry, "不存在"));
    }

    [Fact]
    public void Searches_title_files_and_source()
    {
        Assert.True(SearchQuery.Matches(Entry(null, "example.com"), "example"));
        Assert.True(SearchQuery.Matches(Entry(null, files: "[\"C:/a/report.docx\"]"), "report"));
        Assert.True(SearchQuery.Matches(Entry("body"), "NOTEPAD"));
    }

    [Fact]
    public void Empty_query_matches_everything()
    {
        Assert.True(SearchQuery.Matches(Entry(null), string.Empty));
        Assert.True(SearchQuery.Matches(Entry(null), "  "));
    }

    [Fact]
    public void Default_order_puts_pinned_first_then_recent()
    {
        var entries = new[]
        {
            Entry("a", pinned: false, last: 3),
            Entry("b", pinned: true, last: 1),
            Entry("c", pinned: false, last: 5),
            Entry("d", pinned: true, last: 2),
        };

        var ordered = SearchQuery.OrderDefault(entries).ToList();

        // Pinned group ordered by recency (d, b), then unpinned by recency (c, a).
        Assert.Equal(new[] { "d", "b", "c", "a" }, ordered.Select(e => e.PreviewText));
    }

    private static ClipEntry TypedEntry(ClipKind kind, long last) => new()
    {
        Fingerprint = Guid.NewGuid().ToString("N"),
        Kind = kind,
        PreviewText = kind switch
        {
            ClipKind.Link => "https://example.com",
            ClipKind.Text => "plain text",
            ClipKind.Image => "pic",
            _ => "files",
        },
        LastCopiedAtUtcMs = last,
        CopiedAtUtcMs = last,
    };

    [Fact]
    public void Kind_filter_keeps_only_matching_kind()
    {
        var entries = new[]
        {
            TypedEntry(ClipKind.Text, 10),
            TypedEntry(ClipKind.Link, 20),
            TypedEntry(ClipKind.Image, 30),
        };

        var result = SearchQuery.Filter(entries, string.Empty, ClipKind.Link).ToList();

        Assert.Single(result);
        Assert.Equal(ClipKind.Link, result[0].Kind);
    }

    [Fact]
    public void Time_filter_keeps_only_recent_entries()
    {
        var entries = new[]
        {
            TypedEntry(ClipKind.Text, 100),
            TypedEntry(ClipKind.Link, 900),
            TypedEntry(ClipKind.Image, 500),
        };

        var result = SearchQuery.Filter(entries, string.Empty, null, 500).ToList();

        Assert.Equal(new[] { 900L, 500L }, result.Select(e => e.LastCopiedAtUtcMs));
    }

    [Fact]
    public void Combined_query_kind_and_time_filter()
    {
        var entries = new[]
        {
            TypedEntry(ClipKind.Link, 900),
            TypedEntry(ClipKind.Text, 800),
            TypedEntry(ClipKind.Link, 100),
        };

        var result = SearchQuery.Filter(entries, string.Empty, ClipKind.Link, 500).ToList();

        Assert.Single(result);
        Assert.Equal(900, result[0].LastCopiedAtUtcMs);
    }
}

public class SearchQueryOcrTests
{
    private static ClipEntry ImageWithOcr(string ocr) => new()
    {
        Fingerprint = Guid.NewGuid().ToString("N"),
        Kind = ClipKind.Image,
        OcrText = ocr,
        SourceName = "snip",
    };

    [Fact]
    public void Ocr_text_makes_image_cards_searchable()
    {
        var entry = ImageWithOcr("会议纪要：下周一交付");

        Assert.True(SearchQuery.Matches(entry, "纪要"));
        Assert.True(SearchQuery.Matches(entry, "周一"));
        Assert.False(SearchQuery.Matches(entry, "python"));
        Assert.True(SearchQuery.Matches(entry, "")); // empty query matches everything
    }

    [Fact]
    public void Ocr_text_participates_in_kind_and_time_filters_like_other_fields()
    {
        var entry = ImageWithOcr("total 12345");

        var hits = SearchQuery.Filter(new[] { entry }, "12345", kind: ClipKind.Image, sinceUtcMs: 0).ToList();

        Assert.Single(hits);
        Assert.Empty(SearchQuery.Filter(new[] { entry }, "12345", kind: ClipKind.Text).ToList());
    }
}
