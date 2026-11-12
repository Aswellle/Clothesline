using System.Text;
using Clothesline.Core;
using Clothesline.Windows;
using Xunit;

namespace Clothesline.Windows.Acceptance;

/// <summary>
/// Real-clipboard contract tests for the shipping writer and reader: HGLOBAL
/// ownership, internal marker, per-format round-trip, sequence race handling.
/// </summary>
public class ClipboardWriterReaderAcceptanceTests
{
    [RealClipboardFact]
    public async Task Writer_round_trips_unicode_text_and_adds_internal_marker()
    {
        var writer = new NativeClipboardWriter();
        var text = "writer round trip 中文 \U0001F600";

        var result = await writer.WriteAsync(
            new StoredClipboardSnapshot(new[]
            {
                new ClipboardPayload(ClipboardFormats.CfUnicodeText, "CF_UNICODETEXT",
                    Encoding.Unicode.GetBytes(text + "\0")),
            }),
            CancellationToken.None);

        Assert.True(result.Success);
        Assert.Equal(text, ClipboardDriver.TryGetText());
        Assert.True(ClipboardDriver.HasFormat(ClipboardFormats.InternalMarker));
    }

    [RealClipboardFact]
    public async Task Writer_replaces_previous_content_instead_of_mixing()
    {
        var writer = new NativeClipboardWriter();
        ClipboardDriver.SetText("stale content");

        var result = await writer.WriteAsync(
            new StoredClipboardSnapshot(new[]
            {
                new ClipboardPayload(ClipboardFormats.CfUnicodeText, "CF_UNICODETEXT",
                    Encoding.Unicode.GetBytes("fresh\0")),
            }),
            CancellationToken.None);

        Assert.True(result.Success);
        Assert.Equal("fresh", ClipboardDriver.TryGetText());
    }

    [RealClipboardFact]
    public async Task Writer_round_trips_file_list()
    {
        var writer = new NativeClipboardWriter();
        var hdrop = FileDropParser.BuildHDrop(new[] { @"C:\e2e\a.txt", @"C:\e2e\b.txt" });

        var result = await writer.WriteAsync(
            new StoredClipboardSnapshot(new[]
            {
                new ClipboardPayload(ClipboardFormats.CfHDrop, "CF_HDROP", hdrop),
            }),
            CancellationToken.None);

        Assert.True(result.Success);

        var readBack = ClipboardDriver.TryGetFormat(ClipboardFormats.CfHDrop);
        Assert.NotNull(readBack);
        Assert.True(FileDropParser.TryParse(readBack, out var paths, out var error), error);
        Assert.Equal(new[] { @"C:\e2e\a.txt", @"C:\e2e\b.txt" }, paths);
    }

    [RealClipboardFact]
    public async Task Writer_round_trips_png_bytes_verbatim()
    {
        var writer = new NativeClipboardWriter();
        var png = ClipboardDriver.BuildPng(8, 8);

        var result = await writer.WriteAsync(
            new StoredClipboardSnapshot(new[]
            {
                new ClipboardPayload(0, "PNG", png),
            }),
            CancellationToken.None);

        Assert.True(result.Success);
        var readBack = ClipboardDriver.TryGetFormat(ClipboardDriver.RegisterFormat("PNG"));
        Assert.NotNull(readBack);
        Assert.Equal(png, readBack![..png.Length]);
    }

    [RealClipboardFact]
    public async Task Writer_round_trips_dib_bytes_verbatim()
    {
        var writer = new NativeClipboardWriter();
        var dib = ClipboardDriver.BuildDib(24, 16, 24);

        var result = await writer.WriteAsync(
            new StoredClipboardSnapshot(new[]
            {
                new ClipboardPayload(ClipboardFormats.CfDib, "CF_DIB", dib),
            }),
            CancellationToken.None);

        Assert.True(result.Success);
        var readBack = ClipboardDriver.TryGetFormat(ClipboardFormats.CfDib);
        Assert.NotNull(readBack);
        Assert.Equal(dib, readBack![..dib.Length]);
    }

    [RealClipboardFact]
    public async Task Writer_rejects_an_empty_snapshot_without_touching_the_clipboard()
    {
        var writer = new NativeClipboardWriter();
        ClipboardDriver.SetText("keep me");

        var result = await writer.WriteAsync(
            new StoredClipboardSnapshot(Array.Empty<ClipboardPayload>()), CancellationToken.None);

        Assert.False(result.Success);
        Assert.Equal("no-formats", result.FailureCode);
        Assert.Equal("keep me", ClipboardDriver.TryGetText());
    }

    [RealClipboardFact]
    public void Reader_captures_current_generation()
    {
        ClipboardDriver.SetText("reader text");
        var sequence = ClipboardDriver.Sequence;
        var reader = new NativeClipboardReader();

        var result = reader.ReadCurrent(sequence, CancellationToken.None);

        Assert.Equal(ClipboardAdmissionDecision.Accepted, result.Decision);
        var payload = Assert.Single(result.Payloads);
        Assert.True(PayloadValidators.TryValidateUnicodeText(payload.Data, out var text, out _));
        Assert.Equal("reader text", text);
    }

    [RealClipboardFact]
    public void Reader_detects_a_stale_sequence()
    {
        ClipboardDriver.SetText("generation one");
        var staleSequence = ClipboardDriver.Sequence;
        ClipboardDriver.SetText("generation two");
        var reader = new NativeClipboardReader();

        var result = reader.ReadCurrent(staleSequence, CancellationToken.None);

        Assert.Equal(ClipboardAdmissionDecision.RaceDetected, result.Decision);
        Assert.Empty(result.Payloads);
    }

    [RealClipboardFact]
    public void Reader_rejects_private_generation_without_payloads()
    {
        ClipboardDriver.SetTextPlus(
            "private body",
            ("org.nspasteboard.TransientType", Encoding.UTF8.GetBytes("1")));
        var reader = new NativeClipboardReader();

        var result = reader.ReadCurrent(ClipboardDriver.Sequence, CancellationToken.None);

        Assert.Equal(ClipboardAdmissionDecision.RejectedPrivate, result.Decision);
        Assert.Empty(result.Payloads);
    }

    [RealClipboardFact]
    public void Reader_rejects_oversize_text_payload()
    {
        // 1 MiB + 2 bytes: one code unit over the per-format limit.
        var oversize = new byte[(1024 * 1024) + 2];
        ClipboardDriver.Set((13, oversize));
        var reader = new NativeClipboardReader();

        var result = reader.ReadCurrent(ClipboardDriver.Sequence, CancellationToken.None);

        Assert.Equal(ClipboardAdmissionDecision.RejectedTooLarge, result.Decision);
        Assert.Empty(result.Payloads);
    }
}
