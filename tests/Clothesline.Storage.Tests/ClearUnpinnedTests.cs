using Clothesline.Core;
using Clothesline.Storage;
using Xunit;

namespace Clothesline.Storage.Tests;

/// <summary>
/// "清空未置顶历史" is destructive and irreversible, so its contract is locked
/// here: pinned rows survive, every unpinned row goes, and the caller receives
/// the payload/thumbnail paths it must delete from disk.
/// </summary>
public class ClearUnpinnedTests
{
    private static ClipEntry Text(string text, bool pinned, string relativePath)
    {
        var payload = System.Text.Encoding.Unicode.GetBytes(text + "\0");
        return new ClipEntry
        {
            Fingerprint = ClipboardPolicy.ComputeFingerprint(ClipKind.Text, new[] { ("CF_UNICODETEXT", payload) }),
            Kind = ClipKind.Text,
            PreviewText = text,
            DisplayTitle = text,
            SourceName = "test",
            CopiedAtUtcMs = 1,
            LastCopiedAtUtcMs = 1,
            Pinned = pinned,
            Formats = new[] { new ClipFormatRecord(13, "CF_UNICODETEXT", relativePath, payload.Length, "sha") },
        };
    }

    [Fact]
    public void Pinned_rows_survive_and_unpinned_rows_are_reported_for_cleanup()
    {
        using var storage = new TempStorage();
        var database = new SqliteDatabase(storage.Paths.DatabaseFile);
        database.Initialize();
        var repo = new ClipRepository(database);

        var keep = Text("keep-pinned", pinned: true, "payloads/keep/0001-CF_UNICODETEXT.bin");
        var drop1 = Text("drop-one", pinned: false, "payloads/drop1/0001-CF_UNICODETEXT.bin");
        var drop2 = Text("drop-two", pinned: false, "payloads/drop2/0001-CF_UNICODETEXT.bin");
        repo.InsertWithFormats(keep);
        repo.InsertWithFormats(drop1);
        repo.InsertWithFormats(drop2);

        var (count, payloads, _) = repo.ClearUnpinned();

        Assert.Equal(2, count);
        Assert.Equal(2, payloads.Count);
        Assert.Contains("payloads/drop1/0001-CF_UNICODETEXT.bin", payloads);
        Assert.Contains("payloads/drop2/0001-CF_UNICODETEXT.bin", payloads);
        Assert.DoesNotContain("payloads/keep/0001-CF_UNICODETEXT.bin", payloads);
        Assert.Equal(new[] { "keep-pinned" }, repo.GetAll().Select(e => e.PreviewText));
    }

    [Fact]
    public void Clearing_with_only_pinned_rows_reports_nothing_and_keeps_them()
    {
        using var storage = new TempStorage();
        var database = new SqliteDatabase(storage.Paths.DatabaseFile);
        database.Initialize();
        var repo = new ClipRepository(database);
        repo.InsertWithFormats(Text("only-pinned", pinned: true, "payloads/p/0001-CF_UNICODETEXT.bin"));

        var (count, payloads, thumbnails) = repo.ClearUnpinned();

        Assert.Equal(0, count);
        Assert.Empty(payloads);
        Assert.Empty(thumbnails);
        Assert.Single(repo.GetAll());
    }

    [Fact]
    public void Thumbnails_of_unpinned_cards_are_reported_but_pinned_ones_are_not()
    {
        using var storage = new TempStorage();
        var database = new SqliteDatabase(storage.Paths.DatabaseFile);
        database.Initialize();
        var repo = new ClipRepository(database);

        var dropped = Text("thumb-dropped", pinned: false, "payloads/t1/0001-CF_UNICODETEXT.bin");
        dropped.ThumbnailRelativePath = "thumbnails/dropped.png";
        var kept = Text("thumb-kept", pinned: true, "payloads/t2/0001-CF_UNICODETEXT.bin");
        kept.ThumbnailRelativePath = "thumbnails/kept.png";
        repo.InsertWithFormats(dropped);
        repo.InsertWithFormats(kept);

        var (_, _, thumbnails) = repo.ClearUnpinned();

        Assert.Equal(new[] { "thumbnails/dropped.png" }, thumbnails);
    }
}
