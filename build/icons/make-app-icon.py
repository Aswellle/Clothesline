#!/usr/bin/env python3
"""Generate the Clothesline app icon from the brand artwork.

The source sheet has two variants side by side; the left one (the blue rounded
square with the rope, clip and note) is the application icon. This script:

1. isolates the blue rounded-square silhouette (fill holes, erode 1px so the
   white anti-aliasing fringe is cut away),
2. makes everything outside it transparent (the source is drawn on white with
   a faint drop shadow that would read as a grey halo on a dark taskbar),
3. emits a multi-resolution .ico (16..256) plus a 512 PNG for previews.

Run:  python build/icons/make-app-icon.py [source.png]
"""
from pathlib import Path
import sys

from PIL import Image, ImageDraw, ImageFilter

REPO = Path(__file__).resolve().parents[2]
SOURCE = Path(sys.argv[1]) if len(sys.argv) > 1 else REPO / "assets" / "brand" / "app-icon-source.png"
ICO_OUT = REPO / "src" / "Clothesline.App" / "Assets" / "Clothesline.ico"
PNG_OUT = REPO / "assets" / "brand" / "clothesline-icon-512.png"

# The left icon occupies the left third of the sheet; the right variant is a
# lighter outline version. Search only this slice so the right icon's blue
# text bars cannot widen the bounding box.
LEFT_LIMIT = 900


def blue_points(im: Image.Image) -> list[tuple[int, int]]:
    """Boundary-ish samples of the blue rounded square.

    The white rope and note touch the square edge, so a hole-fill approach
    leaks outside; the shape is convex, so its convex hull is the true
    silhouette regardless of those interior gaps.
    """
    px = im.load()
    w, h = im.size
    points = []
    for y in range(h):
        for x in range(min(w, LEFT_LIMIT)):
            r, g, b = px[x, y]
            if b > 140 and b - r > 50 and b - g > 15:
                points.append((x, y))
    return points


def convex_hull(points: list[tuple[int, int]]) -> list[tuple[int, int]]:
    """Andrew's monotone chain; returns the hull in counter-clockwise order."""
    pts = sorted(set(points))
    if len(pts) <= 2:
        return pts

    def cross(o, a, b):
        return (a[0] - o[0]) * (b[1] - o[1]) - (a[1] - o[1]) * (b[0] - o[0])

    lower = []
    for p in pts:
        while len(lower) >= 2 and cross(lower[-2], lower[-1], p) <= 0:
            lower.pop()
        lower.append(p)

    upper = []
    for p in reversed(pts):
        while len(upper) >= 2 and cross(upper[-2], upper[-1], p) <= 0:
            upper.pop()
        upper.append(p)

    return lower[:-1] + upper[:-1]


def main() -> None:
    if not SOURCE.exists():
        raise SystemExit(f"source image not found: {SOURCE}")

    im = Image.open(SOURCE).convert("RGB")
    hull = convex_hull(blue_points(im))
    if len(hull) < 3:
        raise SystemExit("could not isolate the icon silhouette")

    mask = Image.new("L", im.size, 0)
    ImageDraw.Draw(mask).polygon(hull, fill=255)
    # Erode one pixel so the light anti-aliased fringe of the original
    # blue-on-white edge is excluded (otherwise it reads as a halo on dark
    # backgrounds).
    mask = mask.filter(ImageFilter.MinFilter(3))

    bbox = mask.getbbox()
    if bbox is None:
        raise SystemExit("could not isolate the icon silhouette")
    # Square canvas with 3% breathing room, centred on the silhouette.
    left, top, right, bottom = bbox
    side = max(right - left, bottom - top)
    pad = int(side * 0.03)
    side += pad * 2
    cx, cy = (left + right) // 2, (top + bottom) // 2
    canvas_box = (cx - side // 2, cy - side // 2, cx + side // 2, cy + side // 2)

    rgba = im.convert("RGBA")
    rgba.putalpha(mask)
    icon = rgba.crop(canvas_box)

    # Supersample once with LANCZOS onto a 1024 master for clean downscales.
    master = icon.resize((1024, 1024), Image.Resampling.LANCZOS)

    ICO_OUT.parent.mkdir(parents=True, exist_ok=True)
    PNG_OUT.parent.mkdir(parents=True, exist_ok=True)
    master.resize((512, 512), Image.Resampling.LANCZOS).save(PNG_OUT, optimize=True)
    master.save(
        ICO_OUT,
        format="ICO",
        sizes=[(16, 16), (20, 20), (24, 24), (32, 32), (40, 40), (48, 48),
               (64, 64), (96, 96), (128, 128), (256, 256)],
    )
    print(f"icon: {ICO_OUT} ({ICO_OUT.stat().st_size} bytes)")
    print(f"preview: {PNG_OUT} ({PNG_OUT.stat().st_size} bytes)")
    print(f"source bbox: {bbox}, canvas: {canvas_box}")


if __name__ == "__main__":
    main()
