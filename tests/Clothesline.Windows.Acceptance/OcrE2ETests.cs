using System.IO;
using System.Reflection;
using Clothesline.Core;
using Clothesline.Storage;
using Xunit;

namespace Clothesline.Windows.Acceptance;

/// <summary>
/// OCR end-to-end against the shipping process: with OcrSearchEnabled seeded
/// through the real settings store, a captured image card gets clips.ocr_text
/// from the on-device engine; with the default (off) the worker never runs
/// (no [INFO] ocr: line at all). Recognised content must never reach the log
/// either (docs/08 §7).
///
/// The fixture is a checked-in PNG (Fixtures/ocr-token.png) rather than a
/// rendered one: acceptance drives the shipping binary and must not grow a
/// UI stack, depend on installed fonts, or need a DPI to produce its input.
/// </summary>
public class OcrE2ETests
{
    private const string RenderedToken = "CLOTHESLINE E2E 2049";

    [RealClipboardFact]
    public void Captured_image_gets_local_ocr_text_when_the_feature_is_enabled()
    {
        using var temp = new TempDataRoot();
        SeedOcrEnabledSettings(temp.Root);
        using var host = temp.StartHost();

        ClipboardDriver.SetPng(FixturePng());

        Assert.True(host.WaitForClipCount(1));
        var ocr = WaitForOcrText(host);
        // Two tokens, one of them the unique numeric one: a garbled pass fails.
        Assert.Contains("E2E", ocr, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("2049", ocr, StringComparison.OrdinalIgnoreCase);
        AssertOcrLogCarriesNoBody(host);
    }

    [RealClipboardFact]
    public void Captured_images_stay_unrecognised_while_the_feature_is_off()
    {
        using var temp = new TempDataRoot();
        using var host = temp.StartHost();

        ClipboardDriver.SetPng(FixturePng());

        Assert.True(host.WaitForClipCount(1));
        // The worker logs every outcome (done/skip/failed) under the "ocr"
        // category; the setting gates it before any engine call, so absence of
        // the category is the proof — no wall-clock guessing.
        AssertOcrCategoryNeverLogged(host);
        var row = host.Single()!;
        Assert.Equal("image", row.Kind);
        Assert.Null(row.OcrText);
        AssertOcrLogCarriesNoBody(host);
    }

    /// <summary>Re-copying the same picture refreshes the card instead of
    /// adding one, and the recognised text has to survive that refresh — the
    /// upsert deliberately keeps the original payload and the OCR column.
    /// The refresh is observed through last_copied_at_utc actually advancing,
    /// not a fixed sleep.</summary>
    [RealClipboardFact]
    public void Recopying_the_same_image_keeps_its_ocr_text_and_one_card()
    {
        using var temp = new TempDataRoot();
        SeedOcrEnabledSettings(temp.Root);
        using var host = temp.StartHost();

        var png = FixturePng();
        ClipboardDriver.SetPng(png);
        Assert.True(host.WaitForClipCount(1));
        var firstOcr = WaitForOcrText(host);
        var before = host.Single()!;

        ClipboardDriver.SetPng(png);
        Assert.True(host.WaitFor(
            () => host.Single()?.LastCopiedAtUtcMs > before.LastCopiedAtUtcMs,
            TimeSpan.FromSeconds(15)),
            "last_copied_at_utc never advanced after the recopy.");

        // FIFO ordering: once a new text card is stored, the recopy
        // generation has been fully processed — a duplicate insert would show
        // up as a third row.
        ClipboardDriver.SetText("ocr-dedup-sentinel");
        Assert.True(host.WaitFor(() => host.CountClips() == 2),
            $"unexpected row count: {host.CountClips()}");
        Assert.Equal(2, host.CountClips());
        Assert.Equal(firstOcr, host.AllRows().Single(r => r.Kind == "image").OcrText);
    }

    /// <summary>Reading pixels for OCR must never rewrite what the card holds:
    /// copy-out still has to hand back the exact bytes that were captured.</summary>
    [RealClipboardFact]
    public void Recognising_an_image_leaves_its_stored_payload_untouched()
    {
        using var temp = new TempDataRoot();
        SeedOcrEnabledSettings(temp.Root);
        using var host = temp.StartHost();

        ClipboardDriver.SetPng(FixturePng());
        Assert.True(host.WaitForClipCount(1));
        var before = host.Single()!;
        WaitForOcrText(host);
        var after = host.Single()!;

        Assert.Equal(before.PayloadBytes, after.PayloadBytes);
        Assert.Equal(before.Fingerprint, after.Fingerprint);
        Assert.Equal(before.ThumbnailRelativePath, after.ThumbnailRelativePath);
        AssertOcrLogCarriesNoBody(host);
    }

    /// <summary>
    /// Seeds the setting through the shipping <see cref="SettingsStore"/>
    /// after <see cref="SqliteDatabase"/> migrations, so a serialization or
    /// schema change fails here instead of drifting into a second JSON
    /// implementation inside the test.
    /// </summary>
    private static void SeedOcrEnabledSettings(string dataRoot)
    {
        var database = new SqliteDatabase(Path.Combine(dataRoot, "history.sqlite"));
        database.Initialize();
        new SettingsStore(database).SaveApp(new AppSettings { OcrSearchEnabled = true });
    }

    /// <summary>
    /// Waits for the worker's result. If the log already shows the engine
    /// skipped or failed, fail immediately with that line instead of burning
    /// the full timeout — a missing native runtime or model used to read as
    /// "ocr_text stayed empty".
    /// </summary>
    private static string WaitForOcrText(ClotheslineAppHost host)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(120);
        while (DateTime.UtcNow < deadline)
        {
            var ocr = host.Single()?.OcrText;
            if (ocr is { Length: > 0 })
            {
                return ocr;
            }

            var failure = FindOcrOutcomeLine(host, "ocr: skip") ?? FindOcrOutcomeLine(host, "ocr: failed");
            if (failure is not null)
            {
                Assert.Fail($"OCR worker gave up before writing text: {failure}");
            }

            Thread.Sleep(250);
        }

        Assert.Fail("clips.ocr_text stayed empty within 120s.");
        return string.Empty; // unreachable
    }

    private static string? FindOcrOutcomeLine(ClotheslineAppHost host, string marker)
    {
        var logPath = Path.Combine(host.DataRoot, "logs", "clothesline.log");
        if (!File.Exists(logPath))
        {
            return null;
        }

        return File.ReadAllLines(logPath)
            .FirstOrDefault(line => line.Contains(marker, StringComparison.Ordinal));
    }

    /// <summary>The checked-in fixture, loaded from this test assembly.</summary>
    private static byte[] FixturePng()
    {
        var assembly = Assembly.GetExecutingAssembly();
        using var stream = assembly.GetManifestResourceStream(
            "Clothesline.Windows.Acceptance.Fixtures.ocr-token.png")
            ?? throw new InvalidOperationException("Embedded OCR fixture is missing.");
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    private static void AssertOcrLogCarriesNoBody(ClotheslineAppHost host)
    {
        foreach (var word in RenderedToken.Split(' '))
        {
            AssertDoesNotLog(host, word);
        }
    }

    private static void AssertOcrCategoryNeverLogged(ClotheslineAppHost host) =>
        AssertDoesNotLog(host, "ocr:");

    private static void AssertDoesNotLog(ClotheslineAppHost host, string needle)
    {
        var logPath = Path.Combine(host.DataRoot, "logs", "clothesline.log");
        if (!File.Exists(logPath))
        {
            return;
        }

        Assert.DoesNotContain(needle, File.ReadAllText(logPath), StringComparison.Ordinal);
    }
}
