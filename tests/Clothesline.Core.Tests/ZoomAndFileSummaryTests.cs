using Clothesline.Core;
using Xunit;

namespace Clothesline.Core.Tests;

public class ZoomPolicyTests
{
    [Fact]
    public void Fit_scale_fills_the_smaller_dimension()
    {
        // 960x520 inside 480x400 → 0.5 by width.
        Assert.Equal(0.5, ZoomPolicy.ComputeFitScale(960, 520, 480, 400), 3);
        // 100x1000 inside 800x500 → 0.5 by height.
        Assert.Equal(0.5, ZoomPolicy.ComputeFitScale(100, 1000, 800, 500), 3);
    }

    [Fact]
    public void Fit_never_upscales_a_small_image()
    {
        Assert.Equal(1.0, ZoomPolicy.ComputeFitScale(100, 100, 800, 600), 3);
    }

    [Fact]
    public void Fit_is_one_for_degenerate_input()
    {
        Assert.Equal(1.0, ZoomPolicy.ComputeFitScale(0, 10, 100, 100));
        Assert.Equal(1.0, ZoomPolicy.ComputeFitScale(10, 10, 0, 100));
    }

    [Fact]
    public void Clamp_keeps_scales_inside_the_supported_range()
    {
        Assert.Equal(ZoomPolicy.MinScale, ZoomPolicy.Clamp(0.001));
        Assert.Equal(ZoomPolicy.MaxScale, ZoomPolicy.Clamp(99));
        Assert.Equal(1.0, ZoomPolicy.Clamp(double.NaN));
    }

    [Fact]
    public void Step_multiplies_and_clamps()
    {
        Assert.Equal(1.5, ZoomPolicy.Step(1.0, 1.5), 3);
        Assert.Equal(ZoomPolicy.MaxScale, ZoomPolicy.Step(12, 2), 3);
    }

    [Fact]
    public void Percent_label_never_shows_zero()
    {
        Assert.Equal("100%", ZoomPolicy.FormatPercent(1.0));
        Assert.Equal("84%", ZoomPolicy.FormatPercent(0.84));
        Assert.Equal("5%", ZoomPolicy.FormatPercent(0.0001)); // clamped to MinScale
    }
}

public class FileListSummaryTests
{
    private static string Json(params string[] paths) =>
        System.Text.Json.JsonSerializer.Serialize(paths);

    [Fact]
    public void Single_existing_file_shows_its_name_without_warning()
    {
        var summary = FileListSummary.FromJson(Json(@"C:\docs\report.docx"), _ => true);

        Assert.Equal(1, summary.Count);
        Assert.Equal("report.docx", summary.FirstName);
        Assert.Equal("report.docx", summary.FileSummary);
        Assert.False(summary.HasMissing);
        Assert.Equal(string.Empty, summary.ExistenceLabel);
    }

    [Fact]
    public void Multiple_files_summarize_count()
    {
        var summary = FileListSummary.FromJson(
            Json(@"C:\a\one.txt", @"C:\b\two.png", @"C:\c\three.pdf"), _ => true);

        Assert.Equal(3, summary.Count);
        Assert.Equal("one.txt 等 3 项", summary.FileSummary);
        Assert.False(summary.HasMissing);
    }

    [Fact]
    public void Missing_paths_are_counted_and_labelled()
    {
        var summary = FileListSummary.FromJson(
            Json(@"C:\gone\a.txt", @"C:\gone\b.txt", @"C:\kept\c.txt"),
            p => p.Contains("kept", StringComparison.Ordinal));

        Assert.Equal(2, summary.MissingCount);
        Assert.True(summary.HasMissing);
        Assert.Equal("有 2 项已不存在", summary.ExistenceLabel);
    }

    [Fact]
    public void Probe_errors_count_as_missing()
    {
        var summary = FileListSummary.FromJson(Json(@"C:\x\a.txt"), _ => throw new IOException("locked"));

        Assert.Equal(1, summary.MissingCount);
    }

    [Fact]
    public void Malformed_or_empty_json_degrades_gracefully()
    {
        Assert.Equal(0, FileListSummary.FromJson(null, _ => true).Count);
        Assert.Equal(0, FileListSummary.FromJson("not json", _ => true).Count);
        Assert.Equal(0, FileListSummary.FromJson("[]", _ => true).Count);
    }

    [Fact]
    public void Probe_limit_bounds_file_system_work()
    {
        var paths = Enumerable.Range(0, 100).Select(i => $@"C:\f\{i}.txt").ToArray();
        var probes = 0;

        var summary = FileListSummary.FromJson(Json(paths), _ =>
        {
            probes++;
            return true;
        }, probeLimit: 20);

        Assert.Equal(100, summary.Count);
        Assert.Equal(20, probes);
    }

    [Fact]
    public void Partially_probed_lists_do_not_claim_an_exact_missing_count()
    {
        // Regression: the probe window may be smaller than the list — saying
        // "有 3 项已不存在" for a miss found inside the first 5 of 30 paths
        // understates the situation. Partial probing gets a non-numeric label.
        var paths = Enumerable.Range(0, 30).Select(i => $@"C:\f\{i}.txt").ToArray();

        var summary = FileListSummary.FromJson(
            Json(paths),
            p => !p.EndsWith("\\0.txt", StringComparison.Ordinal),
            probeLimit: 5);

        Assert.Equal(1, summary.MissingCount);
        Assert.Equal("部分文件已不存在", summary.ExistenceLabel);
    }

    [Fact]
    public void Fully_probed_lists_keep_the_exact_missing_count()
    {
        var paths = Enumerable.Range(0, 4).Select(i => $@"C:\f\{i}.txt").ToArray();

        var summary = FileListSummary.FromJson(
            Json(paths),
            p => !p.EndsWith("2.txt", StringComparison.Ordinal) && !p.EndsWith("3.txt", StringComparison.Ordinal),
            probeLimit: 5);

        Assert.Equal(2, summary.MissingCount);
        Assert.Equal("有 2 项已不存在", summary.ExistenceLabel);
    }
}
