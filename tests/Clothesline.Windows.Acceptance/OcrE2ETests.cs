using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Xunit;

namespace Clothesline.Windows.Acceptance;

/// <summary>
/// OCR end-to-end against the shipping process: with OcrSearchEnabled seeded
/// in the data-root settings, a captured image card gets clips.ocr_text from
/// the real on-device engine; with the default (off) the worker never runs
/// (no [INFO] ocr: line in the diagnostic log at all). Recognised content
/// must never reach the log either (docs/08 §7).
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

        ClipboardDriver.SetPng(RenderTokenPng());

        Assert.True(host.WaitForClipCount(1));
        Assert.True(host.WaitFor(
            () => host.Single()?.OcrText is { Length: > 0 },
            TimeSpan.FromSeconds(120)),
            "clips.ocr_text stayed empty within 120s.");
        var ocr = host.Single()!.OcrText!;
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

        ClipboardDriver.SetPng(RenderTokenPng());

        Assert.True(host.WaitForClipCount(1));
        // The worker logs every outcome (done/skip/failed) under the "ocr"
        // category; the setting gates ProcessAsync before any engine call, so
        // absence of the category is the proof — no wall-clock guessing.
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

        var png = RenderTokenPng();
        ClipboardDriver.SetPng(png);
        Assert.True(host.WaitForClipCount(1));
        Assert.True(host.WaitFor(
            () => host.Single()?.OcrText is { Length: > 0 },
            TimeSpan.FromSeconds(120)),
            "clips.ocr_text stayed empty within 120s.");
        var before = host.Single()!;

        ClipboardDriver.SetPng(png);
        Assert.True(host.WaitFor(
            () => host.Single()?.LastCopiedAtUtcMs > before.LastCopiedAtUtcMs,
            TimeSpan.FromSeconds(15)),
            "last_copied_at_utc never advanced after the recopy.");

        Thread.Sleep(500); // let a hypothetical duplicate insert settle, then assert
        Assert.Equal(1, host.CountClips());
        Assert.Equal(before.OcrText, host.Single()!.OcrText);
    }

    /// <summary>Reading pixels for OCR must never rewrite what the card holds:
    /// copy-out still has to hand back the exact bytes that were captured.</summary>
    [RealClipboardFact]
    public void Recognising_an_image_leaves_its_stored_payload_untouched()
    {
        using var temp = new TempDataRoot();
        SeedOcrEnabledSettings(temp.Root);
        using var host = temp.StartHost();

        var png = RenderTokenPng();
        ClipboardDriver.SetPng(png);
        Assert.True(host.WaitForClipCount(1));
        var before = host.Single()!;
        Assert.True(host.WaitFor(
            () => host.Single()?.OcrText is { Length: > 0 },
            TimeSpan.FromSeconds(120)),
            "clips.ocr_text stayed empty within 120s.");
        var after = host.Single()!;

        Assert.Equal(before.PayloadBytes, after.PayloadBytes);
        Assert.Equal(before.Fingerprint, after.Fingerprint);
        Assert.Equal(before.ThumbnailRelativePath, after.ThumbnailRelativePath);
        AssertOcrLogCarriesNoBody(host);
    }

    /// <summary>Writes the settings row the app keeps; migrations fill in the rest.</summary>
    private static void SeedOcrEnabledSettings(string dataRoot)
    {
        var dbFile = Path.Combine(dataRoot, "history.sqlite");
        using var connection = new Microsoft.Data.Sqlite.SqliteConnection(
            new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource = dbFile }.ToString());
        connection.Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS settings (key TEXT PRIMARY KEY, value TEXT NOT NULL);
            INSERT INTO settings (key, value) VALUES ('app', '{"OcrSearchEnabled":true}');
            """;
        cmd.ExecuteNonQuery();
    }

    /// <summary>Renders the token on a white card and returns the PNG bytes.
    /// Runs on a dedicated STA thread; a render failure is captured and
    /// rethrown on the joining thread so it fails the test instead of
    /// tearing down the host.</summary>
    private static byte[] RenderTokenPng()
    {
        byte[]? png = null;
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var typeface = new Typeface(
                    new FontFamily("Consolas"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
                var text = new FormattedText(
                    RenderedToken,
                    CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight,
                    typeface,
                    48,
                    Brushes.Black,
                    1.25);
                var width = (int)Math.Ceiling(text.Width) + 80;
                var height = (int)Math.Ceiling(text.Height) + 80;

                var visual = new DrawingVisual();
                using (var dc = visual.RenderOpen())
                {
                    dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, width, height));
                    dc.DrawText(text, new Point(40, 40));
                }

                var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
                bitmap.Render(visual);
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using var stream = new MemoryStream();
                encoder.Save(stream);
                png = stream.ToArray();
            }
            catch (Exception e)
            {
                failure = e;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join(TimeSpan.FromSeconds(30));
        if (failure is not null)
        {
            throw new InvalidOperationException("Fixture rendering failed.", failure);
        }

        return png ?? throw new InvalidOperationException("Fixture rendering produced no PNG.");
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
