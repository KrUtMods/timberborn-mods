# Clean line icons in the game's style (gold strokes, transparent, no fill) for:
#   compost  - the Compost good (crate of compost)
#   pole     - the Power Pole building
# Run: python -I draw_icons.py <compost|pole> <out.png> [size]
import math
import sys

from PIL import Image, ImageDraw

KIND, OUT = sys.argv[1], sys.argv[2]
SIZE = int(sys.argv[3]) if len(sys.argv) > 3 else 128
K = 8
W = 112 * K
GOLD = (188, 162, 108, 255)
LINE = 5.0 * K

img = Image.new("RGBA", (W, W), (0, 0, 0, 0))
d = ImageDraw.Draw(img)


def line(points, width=1.0):
    pts = [(x * K, y * K) for x, y in points]
    w = int(LINE * width)
    d.line(pts, fill=GOLD, width=w, joint="curve")
    r = w / 2
    for x, y in (pts[0], pts[-1]):
        d.ellipse((x - r, y - r, x + r, y + r), fill=GOLD)


def arc(cx, cy, rx, ry, a0, a1, width=1.0, steps=48):
    line([(cx + rx * math.cos(math.radians(a0 + (a1 - a0) * i / steps)),
           cy + ry * math.sin(math.radians(a0 + (a1 - a0) * i / steps))) for i in range(steps + 1)], width)


def dot(x, y, r):
    d.ellipse(((x - r) * K, (y - r) * K, (x + r) * K, (y + r) * K), fill=GOLD)


def curve(p0, p1, sag, width=1.0, steps=30):
    (x0, y0), (x1, y1) = p0, p1
    line([(x0 + (x1 - x0) * t, y0 + (y1 - y0) * t + sag * 4 * t * (1 - t)) for t in (i / steps for i in range(steps + 1))], width)


if KIND == "compost":
    # A wooden crate with a mound of compost and a leaf on top.
    L, R, TOP, BOT = 16, 96, 62, 92
    for x in (L, R):
        line([(x, TOP - 8), (x, BOT)])
    line([(L, BOT), (R, BOT)])
    line([(L, TOP), (R, TOP)])
    line([(L, TOP + 15), (R, TOP + 15)], 0.75)
    arc((L + R) / 2, TOP, (R - L) / 2 - 6, 26, 180, 360)
    # leaf
    cx, cy = 66, 30
    line([(cx - 9, cy + 6), (cx - 2, cy - 4), (cx + 9, cy - 7), (cx + 4, cy + 4), (cx - 9, cy + 6)], 0.8)
    line([(cx - 9, cy + 6), (cx + 3, cy - 2)], 0.6)
    dot(44, 48, 2.6)
    dot(54, 42, 2.2)
elif KIND == "pole":
    # A wooden pole with a cross-arm, two insulators, wires curving away, and a gear box at the foot.
    px = 56
    line([(px, 14), (px, 84)])                       # pole
    line([(px - 28, 26), (px + 28, 26)])             # cross-arm
    for x in (px - 22, px + 22):                     # insulators
        line([(x, 26), (x, 18)], 0.9)
        dot(x, 16, 3.2)
    curve((px - 22, 17), (6, 44), 6, 0.8)            # wires
    curve((px + 22, 17), (106, 44), 6, 0.8)
    # gear box at the foot
    line([(px - 18, 84), (px + 18, 84), (px + 18, 100), (px - 18, 100), (px - 18, 84)])
    arc(px, 92, 4.5, 4.5, 0, 360, 0.8)
    line([(px - 34, 100), (px + 34, 100)], 0.8)      # ground
else:
    raise SystemExit("unknown icon " + KIND)

box = img.getbbox()
cw, ch = box[2] - box[0], box[3] - box[1]
scale = (W * 0.90) / max(cw, ch)
crop = img.crop(box).resize((int(cw * scale), int(ch * scale)), Image.LANCZOS)
img = Image.new("RGBA", (W, W), (0, 0, 0, 0))
img.alpha_composite(crop, ((W - crop.width) // 2, (W - crop.height) // 2))
img.resize((SIZE, SIZE), Image.LANCZOS).save(OUT)
print("ICON", OUT)
