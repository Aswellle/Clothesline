using Clothesline.Core;
using Xunit;

namespace Clothesline.Core.Tests;

public class FileKindInfoTests
{
    [Theory]
    [InlineData("报告.pdf", "PDF")]
    [InlineData("会议纪要.docx", "文档")]
    [InlineData("notes.txt", "文档")]
    [InlineData("README.md", "文档")]
    [InlineData("app.log", "文档")]
    [InlineData("config.toml", "文档")]
    [InlineData("预算.xlsx", "表格")]
    [InlineData("数据.csv", "表格")]
    [InlineData("对照.tsv", "表格")]
    [InlineData("提案.pptx", "演示")]
    [InlineData("截图.png", "图片")]
    [InlineData("照片.jpeg", "图片")]
    [InlineData("photo.avif", "图片")]
    [InlineData("raw.nef", "图片")]
    [InlineData("宣传片.mp4", "音视频")]
    [InlineData("录音.mp3", "音视频")]
    [InlineData("clip.m4v", "音视频")]
    [InlineData("audio.opus", "音视频")]
    [InlineData("备份.zip", "压缩包")]
    [InlineData("backup.tar.gz", "压缩包")]
    [InlineData("lib.jar", "压缩包")]
    [InlineData("安装包.exe", "安装包")]
    [InlineData("程序.msi", "安装包")]
    [InlineData("package.deb", "安装包")]
    [InlineData("index.ts", "代码")]
    [InlineData("config.json", "代码")]
    [InlineData("script.php", "代码")]
    [InlineData("build.gradle", "代码")]
    [InlineData("notebook.ipynb", "代码")]
    [InlineData("setup.bat", "代码")]
    [InlineData("小说.epub", "电子书")]
    [InlineData("海报.psd", "设计")]
    [InlineData("草图.xd", "设计")]
    [InlineData("Inter.ttf", "字体")]
    [InlineData("icons.woff2", "字体")]
    [InlineData("history.sqlite", "数据")]
    [InlineData("export.parquet", "数据")]
    [InlineData("win11.iso", "镜像")]
    [InlineData("disk.vhdx", "镜像")]
    [InlineData("model.glb", "3D")]
    [InlineData("part.stl", "3D")]
    public void FromName_maps_common_extensions_to_badges(string fileName, string expectedLabel)
    {
        Assert.Equal(expectedLabel, FileKindInfo.FromName(fileName).Label);
    }

    [Fact]
    public void Every_known_group_label_is_listed_for_cover_palettes()
    {
        Assert.Equal(15, FileKindInfo.KnownLabels.Count);
        Assert.Equal(
            new[] { "PDF", "文档", "表格", "演示", "图片", "音视频", "压缩包", "安装包", "代码", "电子书", "设计", "字体", "数据", "镜像", "3D" },
            FileKindInfo.KnownLabels);
    }

    [Fact]
    public void FromName_is_case_insensitive()
    {
        Assert.Equal("音视频", FileKindInfo.FromName("clip.MP4").Label);
        Assert.Equal("PDF", FileKindInfo.FromName("manual.Pdf").Label);
    }

    [Theory]
    [InlineData("没有扩展名")]
    [InlineData("archive.unknownext")]
    [InlineData("")]
    public void FromName_falls_back_to_a_generic_badge(string fileName)
    {
        var badge = FileKindInfo.FromName(fileName);
        Assert.Equal("文件", badge.Label);
        Assert.False(string.IsNullOrEmpty(badge.Glyph));
    }
}

public class DragExportNamesTests
{
    [Fact]
    public void ImageFileName_uses_a_local_timestamp_and_session_prefix()
    {
        var session = Guid.Parse("0123456789abcdef4231987654321001");
        var utc = new DateTimeOffset(2026, 11, 12, 5, 30, 15, TimeSpan.Zero);

        var name = DragExportNames.ImageFileName(utc.ToUnixTimeMilliseconds(), session);

        Assert.StartsWith("图片_", name);
        Assert.EndsWith(".png", name);
        Assert.Contains("01234567", name);
        Assert.Matches(@"^图片_\d{8}_\d{6}_01234567\.png$", name);
    }

    [Fact]
    public void ImageFileName_distinguishes_copies_of_the_same_moment()
    {
        var utc = new DateTimeOffset(2026, 11, 12, 5, 30, 15, TimeSpan.Zero);
        var ms = utc.ToUnixTimeMilliseconds();
        Assert.NotEqual(
            DragExportNames.ImageFileName(ms, Guid.NewGuid()),
            DragExportNames.ImageFileName(ms, Guid.NewGuid()));
    }

    [Fact]
    public void Repeated_drags_of_the_same_card_never_collide()
    {
        // The live-check regression: the same entry dragged twice minted the
        // same name, so the second drop raised an Explorer replace dialog.
        var utc = new DateTimeOffset(2026, 11, 12, 5, 30, 15, TimeSpan.Zero);
        var ms = utc.ToUnixTimeMilliseconds();
        var names = Enumerable.Range(0, 64)
            .Select(_ => DragExportNames.ImageFileName(ms, Guid.NewGuid()))
            .ToHashSet();

        Assert.Equal(64, names.Count);
    }
}

public class RopeThemesTests
{
    [Fact]
    public void Keys_starts_with_the_default_and_contains_no_duplicates()
    {
        Assert.Equal("walnut", RopeThemes.Keys[0]);
        Assert.Equal(RopeThemes.Keys.Count, RopeThemes.Keys.Distinct().Count());
        Assert.True(RopeThemes.Keys.Count >= 5);
    }

    [Fact]
    public void Resolve_returns_the_requested_preset()
    {
        var light = RopeThemes.Resolve("indigo", dark: false);
        var dark = RopeThemes.Resolve("indigo", dark: true);
        Assert.NotEqual(light.Rope, dark.Rope);
        Assert.NotEqual(RopeThemes.Resolve("walnut", dark: false).Rope, light.Rope);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("does-not-exist")]
    public void Resolve_falls_back_to_walnut_for_unknown_keys(string? theme)
    {
        var expected = RopeThemes.Resolve("walnut", dark: false);
        Assert.Equal(expected, RopeThemes.Resolve(theme, dark: false));
    }

    [Fact]
    public void Palettes_stay_low_key_hex_colors()
    {
        foreach (var key in RopeThemes.Keys)
        {
            var light = RopeThemes.Resolve(key, dark: false);
            var dark = RopeThemes.Resolve(key, dark: true);
            foreach (var color in new[] { light.Rope, light.Pin, dark.Rope, dark.Pin })
            {
                Assert.Matches("^#[0-9A-Fa-f]{6}$", color);
            }
        }
    }
}
