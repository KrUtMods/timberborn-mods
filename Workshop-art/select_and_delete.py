"""Select & Delete Workshop thumbnail. Usage: python select_and_delete.py OUT.jpg"""
import sys
from PIL import Image, ImageDraw, ImageFilter
from tbstyle import *

BRICK = (178, 76, 56)
SELECT = (255, 214, 102)


def lodge(img, cx, base, wood=(176, 130, 76), roof=(122, 84, 52), lit=False):
    """A Timberborn-like log lodge: plank walls, steep dark roof, round door."""
    soft_shadow(img, (cx - 110, base - 8, cx + 110, base + 10))
    d = ImageDraw.Draw(img)
    c, b = cx * S, base * S
    w, wall_h, roof_h = 88 * S, 120 * S, 108 * S
    top = b - wall_h
    outline_poly(d, [(c - w, b), (c - w, top), (c + w, top), (c + w, b)], wood)
    d.rectangle([c, top + 2 * S, c + w - 2 * S, b - 2 * S], fill=shade(wood, 0.84))
    for k in range(1, 5):  # logs
        y = top + wall_h * k / 5
        d.line([(c - w + 2 * S, y), (c + w - 2 * S, y)], fill=shade(wood, 0.66), width=3 * S)
    for x in (c - w, c + w):  # log ends at the corners
        for k in range(5):
            y = top + wall_h * (k + 0.5) / 5
            d.ellipse([x - 9 * S, y - 9 * S, x + 9 * S, y + 9 * S], fill=shade(wood, 1.15), outline=INK, width=2 * S)
    d.chord([c - 26 * S, b - 86 * S, c + 26 * S, b - 34 * S], 180, 360, fill=(70, 46, 30))
    d.rectangle([c - 26 * S, b - 60 * S, c + 26 * S, b], fill=(70, 46, 30))
    d.line([(c - 26 * S, b), (c - 26 * S, b - 60 * S)], fill=INK, width=3 * S)
    d.line([(c + 26 * S, b), (c + 26 * S, b - 60 * S)], fill=INK, width=3 * S)
    d.arc([c - 26 * S, b - 86 * S, c + 26 * S, b - 34 * S], 180, 360, fill=INK, width=3 * S)
    rp = [(c - w - 26 * S, top + 6 * S), (c, top - roof_h), (c + w + 26 * S, top + 6 * S)]
    outline_poly(d, rp, roof)
    d.polygon([(c, top - roof_h + 6 * S), (c + w + 18 * S, top + 2 * S), (c, top + 2 * S)], fill=shade(roof, 0.8))
    d.line(rp, fill=INK, width=5 * S, joint="curve")
    d.line([(c - w - 26 * S, top + 6 * S), (c + w + 26 * S, top + 6 * S)], fill=INK, width=5 * S)


def keycap(img, x, y, w, text, fnt):
    d = ImageDraw.Draw(img)
    x, y, w = x * S, y * S, w * S
    h = 118 * S
    d.rounded_rectangle([x + 5 * S, y + 10 * S, x + w + 5 * S, y + h + 10 * S], 18 * S, fill=(8, 16, 14))
    d.rounded_rectangle([x, y, x + w, y + h], 18 * S, fill=GOLD_DARK)
    d.rounded_rectangle([x + 4 * S, y + 4 * S, x + w - 4 * S, y + h - 4 * S], 15 * S, fill=GOLD)
    d.rounded_rectangle([x + 13 * S, y + 9 * S, x + w - 13 * S, y + h - 22 * S], 12 * S, fill=CREAM)
    bb = d.textbbox((0, 0), text, font=fnt)
    d.text((x + (w - (bb[2] - bb[0])) / 2 - bb[0], y + (h - 22 * S + 9 * S) / 2 - (bb[1] + bb[3]) / 2), text,
           font=fnt, fill=INK)


img = canvas()
frame(img)
shadow_text(img, (92, 70), "Select & Delete", font("georgiab.ttf", 120))
shadow_text(img, (98, 222), "Box-select buildings. Ctrl+D tears them down, one panel sets them all.",
            font("Candarab.ttf", 44), MINT, 3)

ground(img, 110, 1490, 690)
lodge(img, 280, 692, wood=(132, 128, 116), roof=(92, 86, 80))

# soft glow behind the selected lodges, as the mod lights them in game
glow = Image.new("L", img.size, 0)
ImageDraw.Draw(glow).rectangle([700 * S, 470 * S, 1290 * S, 700 * S], fill=160)
glow = glow.filter(ImageFilter.GaussianBlur(40 * S)).point(lambda v: int(v * 0.5))
img.paste(Image.new("RGB", img.size, SELECT), (0, 0), glow)
for x in (790, 995, 1200):
    lodge(img, x, 692, lit=True)

d = ImageDraw.Draw(img)
x0, y0, x1, y1 = 660 * S, 400 * S, 1330 * S, 722 * S
def dashes(a, b, fixed, horiz):
    p = a
    while p < b:
        q = min(p + 40 * S, b)
        seg = [(p, fixed), (q, fixed)] if horiz else [(fixed, p), (fixed, q)]
        d.line([(u + 3 * S, v + 4 * S) for u, v in seg], fill=(8, 16, 14), width=9 * S)
        d.line(seg, fill=SELECT, width=9 * S)
        p += 66 * S
dashes(x0, x1, y0, True); dashes(x0, x1, y1, True); dashes(y0, y1, x0, False); dashes(y0, y1, x1, False)

keyf = font("Candarab.ttf", 58)
keycap(img, 120, 300, 160, "Ctrl", keyf)
shadow_text(img, (296, 318), "+", font("Candarab.ttf", 64), CREAM, 3)
keycap(img, 340, 300, 130, "D", keyf)
plaque(img, (496, 314, 716, 384), "tear down", font("Candarab.ttf", 38), dark=True)

# demolish badge in the game's brick red with a gold rim
cx, cy, r = 1330 * S, 400 * S, 78 * S
d.ellipse([cx - r + 6 * S, cy - r + 9 * S, cx + r + 6 * S, cy + r + 9 * S], fill=(8, 16, 14))
d.ellipse([cx - r, cy - r, cx + r, cy + r], fill=GOLD_DARK)
d.ellipse([cx - r + 6 * S, cy - r + 6 * S, cx + r - 6 * S, cy + r - 6 * S], fill=GOLD)
d.ellipse([cx - r + 14 * S, cy - r + 14 * S, cx + r - 14 * S, cy + r - 14 * S], fill=BRICK)
d.pieslice([cx - r + 14 * S, cy - r + 14 * S, cx + r - 14 * S, cy + r - 14 * S], 135, 315, fill=shade(BRICK, 1.12))
k = 30 * S
cross = (((cx - k, cy - k), (cx + k, cy + k)), ((cx + k, cy - k), (cx - k, cy + k)))
for a, b in cross:
    d.line([a, b], fill=INK, width=24 * S)
for a, b in cross:
    d.line([a, b], fill=CREAM, width=16 * S)
finish(img, sys.argv[1])
