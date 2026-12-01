"""Build the MSIX / Microsoft Store logo images from Assets/icon.png.

Usage: python make_store_icons.py <icon.png> <out_dir>

Writes scale-qualified and targetsize-qualified PNGs (e.g. Square44x44Logo.targetsize-24_altform-unplated.png).
Package.bat runs makepri so Windows picks the right file for each size.
"""
import os
import sys
from PIL import Image

src, out_dir = sys.argv[1:3]
os.makedirs(out_dir, exist_ok=True)
icon = Image.open(src).convert("RGBA")


def place(width, height, fraction):
    """The icon centred on a transparent width x height canvas, sized to `fraction` of the shorter side."""
    side = max(1, round(min(width, height) * fraction))
    art = icon.resize((side, side), Image.LANCZOS)
    canvas = Image.new("RGBA", (width, height), (0, 0, 0, 0))
    canvas.paste(art, ((width - side) // 2, (height - side) // 2), art)
    return canvas


def save(img, name):
    img.save(os.path.join(out_dir, name), optimize=True)
    print(name, img.size)


scales = [100, 125, 150, 200, 400]

# Store logo (package/Store listing): 50x50 at scale 100. Fill the square.
for s in scales:
    n = round(50 * s / 100)
    save(place(n, n, 1.0), "StoreLogo.scale-%d.png" % s)

# App list / taskbar icon: 44x44 at scale 100, a little margin on the plated versions.
for s in scales:
    n = round(44 * s / 100)
    save(place(n, n, 0.92), "Square44x44Logo.scale-%d.png" % s)
# Exact pixel sizes for the taskbar, Start, Explorer and Alt+Tab; unplated = no accent-colour plate behind it.
for t in [16, 20, 24, 30, 32, 36, 40, 48, 60, 64, 72, 80, 96, 256]:
    img = place(t, t, 1.0)
    save(img, "Square44x44Logo.targetsize-%d.png" % t)
    save(img, "Square44x44Logo.targetsize-%d_altform-unplated.png" % t)
    save(img, "Square44x44Logo.targetsize-%d_altform-lightunplated.png" % t)

# Start tiles.
for s in scales:
    n = round(150 * s / 100)
    save(place(n, n, 0.62), "Square150x150Logo.scale-%d.png" % s)
for s in scales:
    n = round(71 * s / 100)
    save(place(n, n, 0.70), "Square71x71Logo.scale-%d.png" % s)
for s in scales:
    w, h = round(310 * s / 100), round(150 * s / 100)
    save(place(w, h, 0.62), "Wide310x150Logo.scale-%d.png" % s)
