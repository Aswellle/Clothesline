using Clothesline.Core;
using Xunit;

namespace Clothesline.Core.Tests;

public class ClipKindTests
{
    [Fact]
    public void ClipKind_has_the_four_MVP_kinds_plus_color()
    {
        var values = Enum.GetValues<ClipKind>();

        Assert.Equal(5, values.Length);
        Assert.Contains(ClipKind.Text, values);
        Assert.Contains(ClipKind.Link, values);
        Assert.Contains(ClipKind.Image, values);
        Assert.Contains(ClipKind.Files, values);
        Assert.Contains(ClipKind.Color, values);
    }
}
