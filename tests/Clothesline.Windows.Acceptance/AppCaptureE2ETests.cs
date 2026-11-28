using System.IO;
using System.Text;
using Xunit;

namespace Clothesline.Windows.Acceptance;

/// <summary>
/// End-to-end capture matrix: real clipboard → real listener → real pipeline →
/// real SQLite, driven through the shipping Clothesline.App.exe process with an
/// isolated data root. Overwrites the system clipboard (opt-in).
/// </summary>
public class AppCaptureE2ETests
{
    private static readonly TimeSpan CaptureTimeout = TimeSpan.FromSeconds(10);

    [RealClipboardFact]
    public void Unicode_text_is_captured()
    {
        using var temp = new TempDataRoot();
        using var host = temp.StartHost();

        ClipboardDriver.SetText("E2E plain text");

        Assert.True(host.WaitForClipCount(1), "capture did not reach storage");
        var row = host.Single();
        Assert.NotNull(row);
        Assert.Equal("text", row!.Kind);
        Assert.Equal("E2E plain text", row.PreviewText);
        // The source identity is best-effort ("unknown" is a legitimate value
        // when the clipboard owner is gone), but it must never be blank.
        Assert.False(string.IsNullOrWhiteSpace(row.SourceName));
        Assert.True(row.PayloadBytes > 0);
    }

    [RealClipboardFact]
    public void Cjk_and_emoji_text_round_trips_without_mangling()
    {
        using var temp = new TempDataRoot();
        using var host = temp.StartHost();
        const string text = "中文测试：全角ＡＢＣ、emoji \U0001F600 与换行\n第二行";

        ClipboardDriver.SetText(text);

        Assert.True(host.WaitForClipCount(1));
        var row = host.Single()!;
        Assert.Equal("text", row.Kind);
        Assert.Equal(text, row.PreviewText);
    }

    [RealClipboardFact]
    public void Standalone_url_is_classified_as_link_with_host_title()
    {
        using var temp = new TempDataRoot();
        using var host = temp.StartHost();

        ClipboardDriver.SetUrl("https://Example.COM/docs/page?q=1");

        Assert.True(host.WaitForClipCount(1));
        var row = host.Single()!;
        Assert.Equal("link", row.Kind);
        Assert.Equal("example.com", row.DisplayTitle);
    }

    [RealClipboardFact]
    public void Url_with_embedded_credentials_stays_text()
    {
        using var temp = new TempDataRoot();
        using var host = temp.StartHost();

        ClipboardDriver.SetUrl("https://user:pass@example.com/");

        Assert.True(host.WaitForClipCount(1));
        Assert.Equal("text", host.Single()!.Kind);
    }

    [RealClipboardFact]
    public void Whitespace_only_text_is_not_captured()
    {
        using var temp = new TempDataRoot();
        using var host = temp.StartHost();

        ClipboardDriver.SetText("   \r\n\t  ");
        // Deterministic ordering: the single worker handles generations FIFO,
        // so once the sentinel is stored the whitespace generation was
        // processed too — a captured whitespace card would show up as a
        // second row.
        ClipboardDriver.SetText("whitespace-sentinel");
        Assert.True(host.WaitForClipCount(1));
        var sentinelRow = host.Single()!;
        Assert.Equal("whitespace-sentinel", sentinelRow.PreviewText);
    }

    [RealClipboardFact]
    public void Html_and_rtf_representations_are_preserved_alongside_text()
    {
        using var temp = new TempDataRoot();
        using var host = temp.StartHost();

        ClipboardDriver.SetTextPlus(
            "rich text body",
            ("HTML Format", Encoding.UTF8.GetBytes("<html><body>rich text body</body></html>")),
            ("Rich Text Format", Encoding.ASCII.GetBytes(@"{\rtf1 rich text body}")));

        Assert.True(host.WaitForClipCount(1));
        var row = host.Single()!;
        var formats = host.FormatNamesOf(row.Fingerprint);
        Assert.Contains("CF_UNICODETEXT", formats);
        Assert.Contains("HTML Format", formats);
        Assert.Contains("Rich Text Format", formats);
    }

    [RealClipboardFact]
    public void Png_image_is_captured_with_thumbnail_and_dimensions()
    {
        using var temp = new TempDataRoot();
        using var host = temp.StartHost();

        ClipboardDriver.SetPng(ClipboardDriver.BuildPng(48, 32));

        Assert.True(host.WaitForClipCount(1));
        var row = host.Single()!;
        Assert.Equal("image", row.Kind);
        Assert.Equal("48×32", row.DisplayTitle);
        Assert.NotNull(row.ThumbnailRelativePath);
        Assert.True(File.Exists(Path.Combine(host.DataRoot, row.ThumbnailRelativePath!)));
    }

    [RealClipboardFact]
    public void Dib_image_is_captured()
    {
        using var temp = new TempDataRoot();
        using var host = temp.StartHost();

        ClipboardDriver.SetDib(ClipboardDriver.BuildDib(40, 24, 24));

        Assert.True(host.WaitForClipCount(1), "DIB capture failed");
        var row = host.Single()!;
        Assert.Equal("image", row.Kind);
        Assert.Equal("40×24", row.DisplayTitle);
    }

    [RealClipboardFact]
    public void DibV5_image_is_captured()
    {
        using var temp = new TempDataRoot();
        using var host = temp.StartHost();

        ClipboardDriver.SetDibV5(ClipboardDriver.BuildDib(32, 32, 32, v5: true));

        Assert.True(host.WaitForClipCount(1), "DIBV5 capture failed");
        Assert.Equal("image", host.Single()!.Kind);
    }

    [RealClipboardFact]
    public void File_list_is_captured_with_paths()
    {
        using var temp = new TempDataRoot();
        using var host = temp.StartHost();

        ClipboardDriver.SetHDrop(@"C:\e2e\report.docx", @"C:\e2e\photo.png");

        Assert.True(host.WaitForClipCount(1));
        var row = host.Single()!;
        Assert.Equal("files", row.Kind);
        Assert.Equal("2 files", row.DisplayTitle);
        Assert.Contains("report.docx", row.FileListJson);
    }

    [RealClipboardFact]
    public void Mixed_media_file_list_is_captured_with_every_name()
    {
        using var temp = new TempDataRoot();
        using var host = temp.StartHost();

        // Real files on disk covering the badge groups: video, document, archive.
        var dir = Path.Combine(temp.Root, "media-mix");
        Directory.CreateDirectory(dir);
        var video = Path.Combine(dir, "宣传片.mp4");
        var doc = Path.Combine(dir, "需求说明.docx");
        var archive = Path.Combine(dir, "素材包.zip");
        File.WriteAllBytes(video, new byte[] { 0x00, 0x01, 0x02, 0x03 });
        File.WriteAllBytes(doc, new byte[] { 0x50, 0x4B, 0x03, 0x04 });
        File.WriteAllBytes(archive, new byte[] { 0x50, 0x4B, 0x05, 0x06 });

        ClipboardDriver.SetHDrop(video, doc, archive);

        Assert.True(host.WaitForClipCount(1));
        var row = host.Single()!;
        Assert.Equal("files", row.Kind);
        Assert.NotNull(row.FileListJson);

        // The JSON escapes non-ASCII, so compare by parsed file names.
        var names = System.Text.Json.JsonSerializer.Deserialize<string[]>(row.FileListJson!)
            ?? Array.Empty<string>();
        foreach (var name in new[] { "宣传片.mp4", "需求说明.docx", "素材包.zip" })
        {
            Assert.Contains(names, n => Path.GetFileName(n) == name);
        }

        // Every recorded file still exists, so the card reports no missing-files warning.
        Assert.DoesNotContain("已不存在", row.PreviewText ?? string.Empty);
    }

    [RealClipboardFact]
    public void Same_content_copied_twice_refreshes_one_card()
    {
        using var temp = new TempDataRoot();
        using var host = temp.StartHost();

        ClipboardDriver.SetText("dedup me");
        Assert.True(host.WaitForClipCount(1));
        var first = host.Single()!;

        ClipboardDriver.SetText("dedup me");
        Assert.True(
            host.WaitFor(() => host.Single()?.LastCopiedAtUtcMs > first.LastCopiedAtUtcMs),
            "last_copied_at_utc never advanced after the recopy.");

        var second = host.Single()!;
        Assert.Equal(1, host.CountClips());
        Assert.Equal(first.Fingerprint, second.Fingerprint);
    }

    [RealClipboardFact]
    public void Rapid_consecutive_copies_do_not_lose_the_newest_generation()
    {
        using var temp = new TempDataRoot();
        using var host = temp.StartHost();

        for (var i = 1; i <= 20; i++)
        {
            ClipboardDriver.SetText($"rapid-{i:D2}");
            Thread.Sleep(35);
        }

        Assert.True(
            host.WaitFor(() => host.AllRows().Any(r => r.PreviewText == "rapid-20")),
            "newest generation was not captured");
        Assert.True(host.CountClips() <= 20);
    }

    [RealClipboardFact]
    public void Text_and_png_together_capture_as_an_image()
    {
        using var temp = new TempDataRoot();
        using var host = temp.StartHost();

        // Many editors place a caption and a rendered image on the clipboard
        // at the same time; the image representation must win.
        ClipboardDriver.SetTextAndPng("caption text", ClipboardDriver.BuildPng(64, 48));

        Assert.True(host.WaitForClipCount(1));
        var row = host.Single()!;
        Assert.Equal("image", row.Kind);
        Assert.Equal("64×48", row.DisplayTitle);
    }

    [RealClipboardFact]
    public void Text_and_file_drop_together_capture_as_files()
    {
        using var temp = new TempDataRoot();
        using var host = temp.StartHost();

        ClipboardDriver.SetTextAndHDrop("caption", @"C:\e2e\one.txt", @"C:\e2e\two.docx");

        Assert.True(host.WaitForClipCount(1));
        var row = host.Single()!;
        Assert.Equal("files", row.Kind);
        Assert.Equal("2 files", row.DisplayTitle);
        Assert.Contains("one.txt", row.FileListJson);
    }

    [RealClipboardFact]
    public void Oversize_text_is_rejected_without_a_card()
    {
        using var temp = new TempDataRoot();
        using var host = temp.StartHost();

        ClipboardDriver.SetText(new string('x', 1_100_000));
        // The rejection decision is the deterministic signal; a fixed sleep
        // could pass the zero-clip assertion without the read ever running.
        Assert.True(host.WaitForLogLine("decision=RejectedTooLarge"),
            "the oversize rejection never reached the capture diagnostic log.");
        Assert.Equal(0, host.CountClips());
    }

    [RealClipboardFact]
    public void Empty_file_drop_is_not_captured()
    {
        using var temp = new TempDataRoot();
        using var host = temp.StartHost();

        ClipboardDriver.SetHDrop();
        Assert.True(host.WaitForLogLine("decision=RejectedUnsupported"),
            "the empty HDROP rejection never reached the capture diagnostic log.");
        Assert.Equal(0, host.CountClips());
    }

    [RealClipboardFact]
    public void Same_file_list_copied_twice_refreshes_one_card()
    {
        using var temp = new TempDataRoot();
        using var host = temp.StartHost();
        var dir = Path.Combine(temp.Root, "dedup-files");
        Directory.CreateDirectory(dir);
        var one = Path.Combine(dir, "one.txt");
        var two = Path.Combine(dir, "two.txt");
        File.WriteAllText(one, "one");
        File.WriteAllText(two, "two");

        ClipboardDriver.SetHDrop(one, two);
        Assert.True(host.WaitForClipCount(1));
        var first = host.Single()!;

        ClipboardDriver.SetHDrop(one, two);
        Assert.True(
            host.WaitFor(() => host.Single()?.LastCopiedAtUtcMs > first.LastCopiedAtUtcMs),
            "last_copied_at_utc never advanced after the recopy.");

        var second = host.Single()!;
        Assert.Equal(1, host.CountClips());
        Assert.Equal(first.Fingerprint, second.Fingerprint);
    }

    [RealClipboardFact]
    public void File_list_larger_than_the_summary_probe_keeps_every_path()
    {
        using var temp = new TempDataRoot();
        using var host = temp.StartHost();
        var paths = Enumerable.Range(1, 30)
            .Select(i => $@"C:\e2e\bulk\file-{i:D2}.txt")
            .ToArray();

        ClipboardDriver.SetHDrop(paths);

        Assert.True(host.WaitForClipCount(1));
        var row = host.Single()!;
        Assert.Equal("files", row.Kind);
        Assert.Equal("30 files", row.DisplayTitle);
        var stored = System.Text.Json.JsonSerializer.Deserialize<string[]>(row.FileListJson!)
            ?? Array.Empty<string>();
        Assert.Equal(30, stored.Length);
        Assert.Contains(@"C:\e2e\bulk\file-30.txt", stored);
    }

    [RealClipboardFact]
    public void Whole_text_colour_token_captures_as_color()
    {
        using var temp = new TempDataRoot();
        using var host = temp.StartHost();

        ClipboardDriver.SetText("#FF7F50");

        Assert.True(host.WaitForClipCount(1));
        var row = host.Single()!;
        Assert.Equal("color", row.Kind);
        Assert.Equal("#FF7F50", row.DisplayTitle);
        Assert.Equal("#FF7F50", row.PreviewText);
    }

    [RealClipboardFact]
    public void Text_png_and_files_together_capture_as_files()
    {
        using var temp = new TempDataRoot();
        using var host = temp.StartHost();

        // Priority is Files > Image > Text; the card must be the file list.
        ClipboardDriver.SetTextPngAndHDrop(
            "caption", ClipboardDriver.BuildPng(32, 32), @"C:\e2e\a.txt", @"C:\e2e\b.png");

        Assert.True(host.WaitForClipCount(1));
        var row = host.Single()!;
        Assert.Equal("files", row.Kind);
        Assert.Equal("2 files", row.DisplayTitle);
    }

    [RealClipboardFact]
    public void Folder_path_in_a_file_drop_is_captured()
    {
        using var temp = new TempDataRoot();
        using var host = temp.StartHost();

        // Explorer drops of folders produce HDROP entries that are directories.
        ClipboardDriver.SetHDrop(@"C:\e2e\素材文件夹");

        Assert.True(host.WaitForClipCount(1));
        var row = host.Single()!;
        Assert.Equal("files", row.Kind);
        var stored = System.Text.Json.JsonSerializer.Deserialize<string[]>(row.FileListJson!)
            ?? Array.Empty<string>();
        Assert.Equal(new[] { @"C:\e2e\素材文件夹" }, stored);
    }

    [RealClipboardFact]
    public void File_list_at_the_100_path_limit_is_captured()
    {
        using var temp = new TempDataRoot();
        using var host = temp.StartHost();

        var paths = Enumerable.Range(1, 100)
            .Select(i => $@"C:\e2e\limit\file-{i:D3}.txt")
            .ToArray();
        ClipboardDriver.SetHDrop(paths);

        Assert.True(host.WaitForClipCount(1));
        var row = host.Single()!;
        Assert.Equal("files", row.Kind);
        Assert.Equal("100 files", row.DisplayTitle);
        var stored = System.Text.Json.JsonSerializer.Deserialize<string[]>(row.FileListJson!)
            ?? Array.Empty<string>();
        Assert.Equal(100, stored.Length);
    }

    [RealClipboardFact]
    public void File_list_over_the_100_path_limit_is_rejected_visibly()
    {
        using var temp = new TempDataRoot();
        using var host = temp.StartHost();

        var paths = Enumerable.Range(1, 101)
            .Select(i => $@"C:\e2e\limit\file-{i:D3}.txt")
            .ToArray();
        ClipboardDriver.SetHDrop(paths);

        // The rejection must be user-visible: the decision code reaches the log
        // and the UI toast, not a silent no-card fall-through.
        Assert.True(host.WaitForLogLine("file-list-too-many-paths"),
            "over-limit file list was not reported as a user-visible failure");
        Assert.Equal(0, host.CountClips());
    }

    [RealClipboardFact]
    public void Payload_files_match_the_recorded_sha256()
    {
        using var temp = new TempDataRoot();
        using var host = temp.StartHost();

        ClipboardDriver.SetText("integrity check payload");

        Assert.True(host.WaitForClipCount(1));
        using var connection = host.OpenDatabase();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT relative_path, byte_length, sha256 FROM clip_formats;";
        using var reader = cmd.ExecuteReader();
        Assert.True(reader.Read());
        var relativePath = reader.GetString(0);
        var byteLength = reader.GetInt64(1);
        var sha = reader.GetString(2);

        var fullPath = Path.Combine(host.DataRoot, relativePath);
        Assert.True(File.Exists(fullPath));
        var bytes = File.ReadAllBytes(fullPath);
        Assert.Equal(byteLength, bytes.Length);
        Assert.Equal(sha, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)), ignoreCase: true);
    }
}
