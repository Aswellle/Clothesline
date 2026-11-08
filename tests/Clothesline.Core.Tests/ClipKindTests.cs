using Clothesline.Core;
using Xunit;

namespace Clothesline.Core.Tests;

public class ClipKindTests
{
    [Fact]
    public void ClipKind_has_the_four_MVP_kinds()
    {
        var values = Enum.GetValues<ClipKind>();

        Assert.Equal(4, values.Length);
        Assert.Contains(ClipKind.Text, values);
        Assert.Contains(ClipKind.Link, values);
        Assert.Contains(ClipKind.Image, values);
        Assert.Contains(ClipKind.Files, values);
    }
}
