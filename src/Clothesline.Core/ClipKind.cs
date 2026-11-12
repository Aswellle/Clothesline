namespace Clothesline.Core;

/// <summary>Card content kinds. Color is a post-MVP kind (docs/01 §5): whole-text colour tokens.</summary>
public enum ClipKind
{
    Text = 0,
    Link = 1,
    Image = 2,
    Files = 3,
    Color = 4,
}
