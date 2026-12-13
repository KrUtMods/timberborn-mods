"""Power Pole Workshop thumbnail. Usage: python power_pole.py OUT.jpg"""
import sys
from PIL import Image, ImageDraw, ImageFilter
from tbstyle import *

POWER = (255, 214, 102)
BLUE = (96, 170, 236)


def lodge(img, cx, base, wood=(176, 130, 76), roof=(122, 84, 52)):
    soft_shadow(img, (cx - 110, base - 8, cx + 110, base + 10))
    d = ImageDraw.Draw(img)
    c, b = cx * S, base * S
    w, wall_h, roof_h = 88 * S, 120 * S, 108 * S
    top = b - wall_h
    outline_poly(d, [(c - w, b), (c - w, top), (c + w, top), (c + w, b)], wood)
    d.rectangle([c, top + 2 * S, c + w - 2 * S, b - 2 * S], fill=shade(wood, 0.84))
    for k in range(1, 5):
        y = top + wall_h * k / 5
        d.line([(c - w + 2 * S, y), (c + w - 2 * S, y)], fill=shade(wood, 0.66), width=3 * S)
    for x in (c - w, c + w):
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


def glow_rect(img, box, col, alpha, blur):
    g = Image.new("L", img.size, 0)
    ImageDraw.Draw(g).rectangle([v * S for v in box], fill=alpha)
    g = g.filter(ImageFilter.GaussianBlur(blur * S))
    img.paste(Image.new("RGB", img.size, col), (0, 0), g)


img = canvas()
frame(img)
shadow_text(img, (92, 70), "Power Pole", font("georgiab.ttf", 120))
shadow_text(img, (98, 222), "The road is the wire. Workplaces by the road work faster.", font("Candarab.ttf", 44), MINT, 3)

ground(img, 110, 1490, 690)

# road tiles along the ground, glowing with power
glow_rect(img, (300, 640, 1000, 730), POWER, 150, 26)
d = ImageDraw.Draw(img)
n = 8
x0, x1 = 300, 1000
tw = (x1 - x0) / n
for i in range(n):
    a, b = (x0 + i * tw) * S, (x0 + (i + 1) * tw) * S
    d.rectangle([a, 690 * S, b, 716 * S], fill=(214, 182, 112) if i % 2 else (200, 168, 100), outline=INK, width=3 * S)
    d.line([(a + 6 * S, 696 * S), (b - 6 * S, 696 * S)], fill=(250, 232, 160), width=3 * S)

# power pole with crossarm, insulators, cable and junction box
soft_shadow(img, (170, 682, 290, 704))
d = ImageDraw.Draw(img)
wood, wd = (140, 98, 58), (100, 68, 40)
px = 230 * S
d.polygon([(px - 15 * S, 692 * S), (px - 11 * S, 340 * S), (px + 11 * S, 340 * S), (px + 15 * S, 692 * S)], fill=wood)
d.polygon([(px, 692 * S), (px, 340 * S), (px + 11 * S, 340 * S), (px + 15 * S, 692 * S)], fill=wd)
d.line([(px - 15 * S, 692 * S), (px - 11 * S, 340 * S)], fill=INK, width=4 * S)
d.line([(px + 15 * S, 692 * S), (px + 11 * S, 340 * S)], fill=INK, width=4 * S)
d.rectangle([px - 90 * S, 360 * S, px + 90 * S, 388 * S], fill=wood, outline=INK, width=4 * S)
d.rectangle([px, 362 * S, px + 88 * S, 386 * S], fill=wd)
d.polygon([(px - 40 * S, 450 * S), (px, 392 * S), (px, 410 * S), (px - 40 * S, 468 * S)], fill=wood, outline=INK)
for ix in (-72, 0, 72):
    d.rectangle([px + ix * S - 7 * S, 336 * S, px + ix * S + 7 * S, 360 * S], fill=(236, 226, 200), outline=INK, width=3 * S)
# junction box
bx0, by0, bx1, by1 = px + 16 * S, 560 * S, px + 96 * S, 640 * S
d.rectangle([bx0 + 5 * S, by0 + 6 * S, bx1 + 5 * S, by1 + 6 * S], fill=(8, 16, 14))
d.rectangle([bx0, by0, bx1, by1], fill=GOLD_DARK, outline=INK, width=4 * S)
d.rectangle([bx0 + 6 * S, by0 + 6 * S, bx1 - 6 * S, by1 - 6 * S], fill=(52, 70, 66))
pts = [(bx0 + 46 * S, by0 + 10 * S), (bx0 + 22 * S, by0 + 42 * S), (bx0 + 38 * S, by0 + 42 * S),
       (bx0 + 30 * S, by0 + 68 * S), (bx0 + 58 * S, by0 + 34 * S), (bx0 + 42 * S, by0 + 34 * S)]
d.polygon(pts, fill=POWER, outline=INK)
d.line([(bx0 + 40 * S, by1), (bx0 + 40 * S, 690 * S)], fill=INK, width=5 * S)

# workplace outlined in blue
glow_rect(img, (1100, 420, 1440, 700), BLUE, 120, 36)
lodge(img, 1270, 692, wood=(176, 130, 76))
d = ImageDraw.Draw(img)
x0b, y0b, x1b, y1b = 1130 * S, 430 * S, 1410 * S, 700 * S
def dashes(a, b, fixed, horiz):
    p = a
    while p < b:
        q = min(p + 40 * S, b)
        seg = [(p, fixed), (q, fixed)] if horiz else [(fixed, p), (fixed, q)]
        d.line([(u + 3 * S, v + 4 * S) for u, v in seg], fill=(8, 16, 14), width=8 * S)
        d.line(seg, fill=BLUE, width=8 * S)
        p += 66 * S
dashes(x0b, x1b, y0b, True); dashes(x0b, x1b, y1b, True); dashes(y0b, y1b, x0b, False); dashes(y0b, y1b, x1b, False)

lab = font("Candarab.ttf", 40)
plaque(img, (1090, 330, 1450, 392), "+50% work speed", lab)
plaque(img, (440, 560, 700, 622), "powered road", lab, dark=True)
finish(img, sys.argv[1])
