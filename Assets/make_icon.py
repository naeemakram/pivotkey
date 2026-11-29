"""Remove the fake checkerboard background from the Gemini JPG and build the app icon.

Usage: python make_icon.py <source.jpg> <out_png> <out_ico> <preview_png>
"""
import sys
from PIL import Image, ImageDraw, ImageFilter, ImageChops

src, out_png, out_ico, preview = sys.argv[1:5]
img = Image.open(src).convert("RGB")
w, h = img.size

# Background candidates: light, unsaturated pixels (the white/grey checker squares).
r, g, b = img.split()
mx = ImageChops.lighter(ImageChops.lighter(r, g), b)
mn = ImageChops.darker(ImageChops.darker(r, g), b)
sat = ImageChops.subtract(mx, mn)
light = mn.point(lambda v: 255 if v > 150 else 0)
grey = sat.point(lambda v: 255 if v < 45 else 0)
cand = ImageChops.multiply(light, grey)  # 255 = candidate

# Flood fill from the border so only background connected to the edge is removed.
px = cand.load()
for x in range(w):
    for y in (0, h - 1):
        if px[x, y] == 255:
            ImageDraw.floodfill(cand, (x, y), 128)
for y in range(h):
    for x in (0, w - 1):
        if px[x, y] == 255:
            ImageDraw.floodfill(cand, (x, y), 128)

# Also remove enclosed background (e.g. inside the arrow's arch): the artwork has no light grey parts.
alpha = cand.point(lambda v: 0 if v in (128, 255) else 255)
# Drop the light JPEG fringe next to the outline, then soften the edge.
alpha = alpha.filter(ImageFilter.MinFilter(5)).filter(ImageFilter.GaussianBlur(1.5))

rgba = img.copy()
rgba.putalpha(alpha)

# Crop to the artwork and centre it on a square canvas with a small margin.
bbox = alpha.point(lambda v: 255 if v > 20 else 0).getbbox()
art = rgba.crop(bbox)
side = int(max(art.size) * 1.06)
canvas = Image.new("RGBA", (side, side), (0, 0, 0, 0))
canvas.paste(art, ((side - art.width) // 2, (side - art.height) // 2), art)
master = canvas.resize((1024, 1024), Image.LANCZOS)
master.save(out_png)

sizes = [256, 128, 64, 48, 32, 24, 16]
frames = [master.resize((s, s), Image.LANCZOS) for s in sizes]
frames[0].save(out_ico, format="ICO", sizes=[(s, s) for s in sizes],
               append_images=frames[1:], bitmap_format="bmp")

# Preview on light and dark backgrounds at several sizes.
pv = Image.new("RGB", (2 * (sum(sizes) + 10 * len(sizes)) , 280), "white")
x = 0
for bg in ("#f3f3f3", "#202020"):
    for f in frames:
        tile = Image.new("RGBA", (f.width + 10, 280), bg)
        tile.alpha_composite(f, (5, (280 - f.height) // 2))
        pv.paste(tile.convert("RGB"), (x, 0))
        x += tile.width
pv.save(preview)
print("bbox", bbox, "master", master.size)
