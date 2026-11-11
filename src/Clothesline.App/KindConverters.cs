using System.Globalization;
using System.Windows;
using System.Windows.Data;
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
