using System.Globalization;

namespace Clothesline.Core;

/// <summary>
/// A parsed standalone colour token (docs/01 §5 P2: 颜色卡片). The whole text
/// must be exactly one token — copied colours come from pickers and palettes
/// as a single value, never as prose. Parsing is deliberately conservative so
/// ordinary words never turn into colour cards. <see cref="Canonical"/> is the
/// CSS-style normal form: "#RRGGBB", or "#RRGGBBAA" when alpha differs from 255.
/// </summary>
public sealed record ColorToken(string Canonical, byte R, byte G, byte B, byte A)
{
    private static readonly Dictionary<string, (byte R, byte G, byte B)> Named =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["black"] = (0, 0, 0),
            ["white"] = (255, 255, 255),
            ["red"] = (255, 0, 0),
            ["green"] = (0, 128, 0),
            ["lime"] = (0, 255, 0),
            ["blue"] = (0, 0, 255),
            ["yellow"] = (255, 255, 0),
            ["cyan"] = (0, 255, 255),
            ["aqua"] = (0, 255, 255),
            ["magenta"] = (255, 0, 255),
            ["fuchsia"] = (255, 0, 255),
            ["gray"] = (128, 128, 128),
            ["grey"] = (128, 128, 128),
            ["silver"] = (192, 192, 192),
            ["maroon"] = (128, 0, 0),
            ["olive"] = (128, 128, 0),
            ["navy"] = (0, 0, 128),
            ["teal"] = (0, 128, 128),
            ["purple"] = (128, 0, 128),
            ["orange"] = (255, 165, 0),
            ["pink"] = (255, 192, 203),
            ["gold"] = (255, 215, 0),
            ["coral"] = (255, 127, 80),
            ["crimson"] = (220, 20, 60),
            ["indigo"] = (75, 0, 130),
            ["violet"] = (238, 130, 238),
            ["brown"] = (165, 42, 42),
        };

    public static bool TryParse(string? text, out ColorToken token)
    {
        token = new ColorToken(string.Empty, 0, 0, 0, 0);
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var candidate = text.Trim();
        foreach (var c in candidate)
        {
            if (char.IsControl(c))
            {
                return false;
            }
        }

        if (candidate.StartsWith('#'))
        {
            return TryParseHex(candidate, ref token);
        }

        if (candidate.EndsWith(')') && TryParseFunction(candidate, ref token))
        {
            return true;
        }

        if (candidate.Equals("transparent", StringComparison.OrdinalIgnoreCase))
        {
            token = new ColorToken("#00000000", 0, 0, 0, 0);
            return true;
        }

        if (Named.TryGetValue(candidate, out var rgb))
        {
            token = new ColorToken(ToCanonical(rgb.R, rgb.G, rgb.B, 255), rgb.R, rgb.G, rgb.B, 255);
            return true;
        }

        return false;
    }

    private static bool TryParseHex(string candidate, ref ColorToken token)
    {
        var digits = candidate[1..];
        if (digits.Length is not (3 or 4 or 6 or 8))
        {
            return false;
        }

        foreach (var c in digits)
        {
            if (!Uri.IsHexDigit(c))
            {
                return false;
            }
        }

        byte Expand(char c) => (byte)(Uri.IsHexDigit(c)
            ? Convert.ToInt32(c.ToString(), 16) * 17
            : 0);

        byte r, g, b, a;
        if (digits.Length is 3 or 4)
        {
            r = Expand(digits[0]);
            g = Expand(digits[1]);
            b = Expand(digits[2]);
            a = digits.Length == 4 ? Expand(digits[3]) : (byte)255;
        }
        else
        {
            r = Convert.ToByte(digits[..2], 16);
            g = Convert.ToByte(digits[2..4], 16);
            b = Convert.ToByte(digits[4..6], 16);
            a = digits.Length == 8 ? Convert.ToByte(digits[6..8], 16) : (byte)255;
        }

        token = new ColorToken(ToCanonical(r, g, b, a), r, g, b, a);
        return true;
    }

    private static bool TryParseFunction(string candidate, ref ColorToken token)
    {
        // "hello)" reaches this path via the EndsWith gate but carries no
        // function open paren; a range with -1 would throw and abort capture.
        var open = candidate.IndexOf('(');
        if (open < 0)
        {
            return false;
        }

        var name = candidate[..open];
        var isRgb = name.Equals("rgb", StringComparison.OrdinalIgnoreCase) ||
                    name.Equals("rgba", StringComparison.OrdinalIgnoreCase);
        var isHsl = name.Equals("hsl", StringComparison.OrdinalIgnoreCase) ||
                    name.Equals("hsla", StringComparison.OrdinalIgnoreCase);
        if (!isRgb && !isHsl)
        {
            return false;
        }

        var inner = candidate[(open + 1)..^1].Trim();
        if (inner.Length == 0)
        {
            return false;
        }

        var parts = inner.Split(new[] { ',', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length is not (3 or 4))
        {
            return false;
        }

        if (isRgb)
        {
            if (!TryParseChannel(parts[0], out var r) ||
                !TryParseChannel(parts[1], out var g) ||
                !TryParseChannel(parts[2], out var b))
            {
                return false;
            }

            byte alphaByte = 255;
            if (parts.Length == 4 && !TryParseAlpha(parts[3], out alphaByte))
            {
                return false;
            }

            token = new ColorToken(ToCanonical(r, g, b, alphaByte), r, g, b, alphaByte);
            return true;
        }

        if (!TryParseHue(parts[0], out var hue) ||
            !TryParsePercentValue(parts[1], out var saturation) ||
            !TryParsePercentValue(parts[2], out var lightness))
        {
            return false;
        }

        byte alphaByteHsl = 255;
        if (parts.Length == 4 && !TryParseAlpha(parts[3], out alphaByteHsl))
        {
            return false;
        }

        var (r2, g2, b2) = HslToRgb(hue, saturation / 100.0, lightness / 100.0);
        token = new ColorToken(ToCanonical(r2, g2, b2, alphaByteHsl), r2, g2, b2, alphaByteHsl);
        return true;
    }

    private static bool TryParseChannel(string part, out byte value)
    {
        value = 0;
        if (part.EndsWith('%'))
        {
            if (!TryParsePercent(part, out var percent))
            {
                return false;
            }

            value = percent;
            return true;
        }

        if (!int.TryParse(part, NumberStyles.Integer, CultureInfo.InvariantCulture, out var raw) ||
            raw is < 0 or > 255)
        {
            return false;
        }

        value = (byte)raw;
        return true;
    }

    private static bool TryParsePercent(string part, out byte percentByte)
    {
        percentByte = 0;
        if (!part.EndsWith('%'))
        {
            return false;
        }

        var number = part[..^1];
        if (!double.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ||
            value is < 0 or > 100)
        {
            return false;
        }

        percentByte = (byte)Math.Round(value / 100.0 * 255, MidpointRounding.AwayFromZero);
        return true;
    }

    /// <summary>Percentage expressed as 0–100 (used by hsl saturation/lightness).</summary>
    private static bool TryParsePercentValue(string part, out double value)
    {
        value = 0;
        if (!part.EndsWith('%'))
        {
            return false;
        }

        var number = part[..^1];
        if (!double.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out value) ||
            value is < 0 or > 100)
        {
            return false;
        }

        return true;
    }

    private static bool TryParseAlpha(string part, out byte alpha)
    {
        alpha = 255;
        if (part.EndsWith('%'))
        {
            return TryParsePercent(part, out alpha);
        }

        if (!double.TryParse(part, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ||
            value is < 0 or > 1)
        {
            return false;
        }

        alpha = (byte)Math.Round(value * 255, MidpointRounding.AwayFromZero);
        return true;
    }

    private static bool TryParseHue(string part, out double hue)
    {
        hue = 0;
        if (part.EndsWith("deg", StringComparison.OrdinalIgnoreCase))
        {
            part = part[..^3].TrimEnd();
        }

        if (!double.TryParse(part, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ||
            value is < 0 or > 360)
        {
            return false;
        }

        hue = value;
        return true;
    }

    private static (byte R, byte G, byte B) HslToRgb(double hueDegrees, double saturation, double lightness)
    {
        var c = (1 - Math.Abs(2 * lightness - 1)) * saturation;
        var h = hueDegrees / 60.0;
        var x = c * (1 - Math.Abs(h % 2 - 1));
        double r1 = 0, g1 = 0, b1 = 0;
        (r1, g1, b1) = h switch
        {
            < 1 => (c, x, 0.0),
            < 2 => (x, c, 0.0),
            < 3 => (0.0, c, x),
            < 4 => (0.0, x, c),
            < 5 => (x, 0.0, c),
            _ => (c, 0.0, x),
        };
        var m = lightness - c / 2;
        return (
            (byte)Math.Round((r1 + m) * 255, MidpointRounding.AwayFromZero),
            (byte)Math.Round((g1 + m) * 255, MidpointRounding.AwayFromZero),
            (byte)Math.Round((b1 + m) * 255, MidpointRounding.AwayFromZero));
    }

    private static string ToCanonical(byte r, byte g, byte b, byte a) =>
        a == 255
            ? string.Create(CultureInfo.InvariantCulture, $"#{r:X2}{g:X2}{b:X2}")
            : string.Create(CultureInfo.InvariantCulture, $"#{r:X2}{g:X2}{b:X2}{a:X2}");
}
