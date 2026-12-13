# Hand-drawn style icon for the Compost Heap, matching the game's building icons:
# gold outlines (~4 px at 112 px) on a transparent background, no fill.
# Run: python -I draw_heap_icon.py <out.png> [size]
import math
import random
import sys

from PIL import Image, ImageDraw

OUT = sys.argv[1]
SIZE = int(sys.argv[2]) if len(sys.argv) > 2 else 112
K = 8                      # supersampling
W = 112 * K
GOLD = (188, 162, 108, 255)
LINE = 5.0 * K
rng = random.Random(7)

img = Image.new("RGBA", (W, W), (0, 0, 0, 0))
d = ImageDraw.Draw(img)


def jitter(points, amount=0.5):
    """Subdivide and wobble a polyline slightly so it looks drawn by hand."""
    out = []
    for (x0, y0), (x1, y1) in zip(points, points[1:]):
        n = max(2, int(math.hypot(x1 - x0, y1 - y0) / 6))
        for i in range(n):
            t = i / n
            out.append((x0 + (x1 - x0) * t + rng.uniform(-amount, amount),
                        y0 + (y1 - y0) * t + rng.uniform(-amount, amount)))
    out.append(points[-1])
    return out


def line(points, width=1.0, wobble=0.45):
    pts = [(x * K, y * K) for x, y in jitter(points, wobble)]
    w = int(LINE * width)
    d.line(pts, fill=GOLD, width=w, joint="curve")
    r = w / 2
    for x, y in (pts[0], pts[-1]):
        d.ellipse((x - r, y - r, x + r, y + r), fill=GOLD)


def arc(cx, cy, rx, ry, a0, a1, width=1.0, steps=40):
    pts = [(cx + rx * math.cos(math.radians(a0 + (a1 - a0) * i / steps)),
            cy + ry * math.sin(math.radians(a0 + (a1 - a0) * i / steps))) for i in range(steps + 1)]
    line(pts, width, wobble=0)


# Clean, few strokes: bin with two bays, two mounds, a fork, a barrel.
L, R, TOP, BOT = 12, 74, 56, 96
MID = (L + R) / 2

# bin: posts sticking up a little like fence posts, top/bottom boards and two slats
for x in (L, MID, R):
    line([(x, TOP - 6), (x, BOT)], wobble=0)
line([(L, BOT), (R, BOT)], wobble=0)
line([(L, TOP), (R, TOP)], wobble=0)
for y in (TOP + 13, TOP + 27):
    line([(L, y), (R, y)], 0.7, wobble=0)

# mounds
arc((L + MID) / 2, TOP, (MID - L) / 2 - 1, 12, 180, 360)
arc((MID + R) / 2, TOP, (R - MID) / 2 - 1, 16, 180, 360)

# fork in the right mound: handle and T-grip
fx, fy = MID + 20, TOP - 11
line([(fx, fy), (fx + 13, fy - 28)], wobble=0)
line([(fx + 8, fy - 30.5), (fx + 18, fy - 25.5)], wobble=0)

# barrel
bx, bw, by0, by1 = 84, 22, 72, 96
arc(bx + bw / 2, by0, bw / 2, 3.5, 0, 360)
line([(bx, by0), (bx, by1)], wobble=0)
line([(bx + bw, by0), (bx + bw, by1)], wobble=0)
arc(bx + bw / 2, by1, bw / 2, 3, 0, 180)
arc(bx + bw / 2, (by0 + by1) / 2 + 1, bw / 2, 3, 0, 180, 0.8)

# Fit the drawing to the icon like the game's icons (small even margin, centred).
box = img.getbbox()
cw, ch = box[2] - box[0], box[3] - box[1]
scale = (W * 0.90) / max(cw, ch)
crop = img.crop(box).resize((int(cw * scale), int(ch * scale)), Image.LANCZOS)
img = Image.new("RGBA", (W, W), (0, 0, 0, 0))
img.alpha_composite(crop, ((W - crop.width) // 2, (W - crop.height) // 2))
img = img.resize((SIZE, SIZE), Image.LANCZOS)
img.save(OUT)
print("ICON", OUT)
