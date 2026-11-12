using System.Globalization;
using System.Windows.Media;
using Clothesline.App;
using Clothesline.Core;
using Xunit;

namespace Clothesline.App.Tests;

/// <summary>Cover colours for the file-type empty-state tile.</summary>
public class FileBadgeBrushConverterTests
{
    private static readonly FileBadgeBrushConverter Converter = new();

    [Fact]
    public void Different_kinds_get_distinct_cover_accents()
    {
        var pdf = Accent(FileKindInfo.FromName("report.pdf"));
        var video = Accent(FileKindInfo.FromName("clip.mp4"));
        var generic = Accent(FileKindInfo.FromName("unknown.xyz"));

        Assert.NotEqual(pdf, video);
        Assert.NotEqual(pdf, generic);
    }

    [Fact]
    public void Soft_parameter_returns_a_different_tint_than_the_accent()
    {
        var badge = FileKindInfo.FromName("report.pdf");
        var accent = Brush(badge, parameter: null);
        var soft = Brush(badge, parameter: "soft");

        Assert.NotEqual(accent.Color, soft.Color);
    }

    [Fact]
    public void Unknown_kinds_fall_back_to_the_neutral_file_colour()
    {
        var unknown = Accent(FileKindInfo.FromName("unknown.xyz"));
        var generic = Accent(FileKindInfo.FromName(""));

        Assert.Equal(generic, unknown);
    }

    [Fact]
    public void Every_known_group_has_a_well_formed_cover_pair()
    {
        foreach (var label in FileKindInfo.KnownLabels)
        {
            var badge = new FileKindInfo.Badge(label, "\uE7C3");
            var accent = Brush(badge, parameter: null);
            var soft = Brush(badge, parameter: "soft");

            Assert.NotEqual(accent.Color, soft.Color);
        }
    }

    [Fact]
    public void Group_cover_colours_stay_distinct_enough_to_tell_apart()
    {
        var accents = FileKindInfo.KnownLabels
            .Select(label => Accent(new FileKindInfo.Badge(label, "\uE7C3")))
            .ToList();

        Assert.Equal(accents.Count, accents.Distinct().Count());
    }

    private static Color Accent(FileKindInfo.Badge badge) => Brush(badge, parameter: null).Color;

    private static SolidColorBrush Brush(FileKindInfo.Badge badge, object? parameter)
    {
        var result = Converter.Convert(badge, typeof(Brush), parameter, CultureInfo.InvariantCulture);
        var brush = Assert.IsType<SolidColorBrush>(result);
        Assert.True(brush.IsFrozen);
        return brush;
    }
}
