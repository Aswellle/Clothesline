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
/// the real on-device engine; with the default (off) the text never appears.
/// Recognised content must never reach the diagnostic log (docs/08 §7).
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
        Assert.Contains(RenderedToken.Split(' ')[0], ocr, StringComparison.OrdinalIgnoreCase);
        AssertOcrLogCarriesNoBody(host);
    }

    [RealClipboardFact]
    public void Captured_images_stay_unrecognised_while_the_feature_is_off()
    {
        using var temp = new TempDataRoot();
        using var host = temp.StartHost();

        ClipboardDriver.SetPng(RenderTokenPng());

        Assert.True(host.WaitForClipCount(1));
        Thread.Sleep(4_000); // longer than a typical recognition, to prove no lazy run
        var row = host.Single()!;
        Assert.Equal("image", row.Kind);
        Assert.Null(row.OcrText);
        AssertOcrLogCarriesNoBody(host);
    }

    /// <summary>Re-copying the same picture refreshes the card instead of
    /// adding one, and the recognised text has to survive that refresh — the
    /// upsert deliberately keeps the original payload and the OCR column.</summary>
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
        var firstOcr = host.Single()!.OcrText;

        ClipboardDriver.SetPng(png);
        Assert.True(host.WaitForClipCount(1)); // still one card: the refresh path
        Thread.Sleep(2_000);

        var row = host.Single()!;
        Assert.Equal(1, host.CountClips());
        Assert.Equal(firstOcr, row.OcrText);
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

    /// <summary>Renders the token on a white card and returns the PNG bytes.</summary>
    private static byte[] RenderTokenPng()
    {
        byte[]? png = null;
        var thread = new Thread(() =>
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
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        return png!;
    }

    private static void AssertOcrLogCarriesNoBody(ClotheslineAppHost host)
    {
        var logPath = Path.Combine(host.DataRoot, "logs", "clothesline.log");
        if (!File.Exists(logPath))
        {
            return;
        }

        var log = File.ReadAllText(logPath);
        Assert.DoesNotContain(RenderedToken, log, StringComparison.Ordinal);
    }
}
