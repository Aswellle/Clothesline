using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using Clothesline.Core;

namespace Clothesline.App;

/// <summary>
/// Shows an element only when the card kind matches ConverterParameter.
/// Parameter accepts a pipe-separated list, e.g. "Text|Link".
/// </summary>
public sealed class KindToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not ClipKind kind || parameter is not string expected)
        {
            return Visibility.Collapsed;
        }

        foreach (var part in expected.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (Enum.TryParse<ClipKind>(part, ignoreCase: true, out var expectedKind) && kind == expectedKind)
            {
                return Visibility.Visible;
            }
        }

        return Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>
/// Visible when available (bool). With ConverterParameter "invert": visible
/// when NOT available.
/// </summary>
public sealed class AvailableToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var available = value is true;
        var invert = parameter as string == "invert";
        return (available ^ invert) ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Collapses the badge strip when a card has no file-type badges.</summary>
public sealed class FileBadgesToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is System.Collections.IEnumerable badges && badges.GetEnumerator().MoveNext()
            ? Visibility.Visible
            : Visibility.Collapsed;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Visible only when the bound string is non-null/non-empty (code badge).</summary>
public sealed class NullToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        string.IsNullOrEmpty(value as string) ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>True only when the bound string is non-null/non-empty (style triggers).</summary>
public sealed class NullToBoolConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        !string.IsNullOrEmpty(value as string);

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>
/// Brush for a colour card swatch. Null or unparseable input (redacted card)
/// yields a neutral grey so a hidden colour cannot leak through the swatch.
/// </summary>
public sealed class ColorTokenBrushConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is string canonical &&
            canonical.StartsWith('#') &&
            System.Windows.Media.ColorConverter.ConvertFromString(canonical) is System.Windows.Media.Color color)
        {
            return Freeze(color);
        }

        return Freeze(System.Windows.Media.Color.FromRgb(0xAE, 0xB6, 0xC2));
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();

    private static System.Windows.Media.SolidColorBrush Freeze(System.Windows.Media.Color color)
    {
        var brush = new System.Windows.Media.SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}

/// <summary>
/// Low-saturation accent or tint for a file-kind badge, so the cover tile
/// hints at the document type without needing a real preview. Converter
/// parameter "soft" selects the background tint; anything else is the accent.
/// </summary>
public sealed class FileBadgeBrushConverter : IValueConverter
{
    private static readonly (string Accent, string Soft) Fallback = ("#2F6299", "#E7EFF8");

    private static readonly Dictionary<string, (string Accent, string Soft)> Palette =
        new(StringComparer.Ordinal)
        {
            ["PDF"] = ("#B23B32", "#FBEAE8"),
            ["文档"] = ("#2F6299", "#E7EFF8"),
            ["表格"] = ("#1E7A46", "#E6F4EC"),
            ["演示"] = ("#B25E09", "#FDF0E1"),
            ["图片"] = ("#7A4BA6", "#F2EAF9"),
            ["音视频"] = ("#0F7C8C", "#E4F5F7"),
            ["压缩包"] = ("#8A6D1F", "#F8F0DA"),
            ["安装包"] = ("#5C616B", "#EEF0F3"),
            ["代码"] = ("#44546A", "#E9EDF4"),
            ["电子书"] = ("#8C5A2B", "#F5EDE3"),
            ["设计"] = ("#A84B82", "#F6E9F1"),
            ["字体"] = ("#3E6E8E", "#E7EFF5"),
            ["数据"] = ("#6E8B3D", "#EFF3E4"),
            ["镜像"] = ("#555F8C", "#E9EBF4"),
            ["3D"] = ("#2F7E6E", "#E4F1EE"),
            ["文件"] = Fallback,
        };

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var label = value switch
        {
            FileKindInfo.Badge badge => badge.Label,
            string text => text,
            _ => string.Empty,
        };

        var (accent, soft) = Palette.TryGetValue(label, out var pair) ? pair : Fallback;
        var hex = parameter as string == "soft" ? soft : accent;
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
