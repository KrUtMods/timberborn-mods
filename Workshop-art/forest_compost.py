"""Forest Compost Workshop thumbnail. Usage: python forest_compost.py OUT.jpg"""
import sys, math, random
from PIL import Image, ImageDraw, ImageFilter
from tbstyle import *

BERRY = (196, 58, 74)
FERT = (150, 226, 96)


def compost_bin(img, cx, base):
    soft_shadow(img, (cx - 190, base - 8, cx + 190, base + 12))
    d = ImageDraw.Draw(img)
    c, b = cx * S, base * S
    w, h = 165 * S, 120 * S
    # mound of dark earth heaped above the bin
    mound = [(c - w + 10 * S, b - h), (c - 100 * S, b - h - 50 * S), (c - 30 * S, b - h - 100 * S),
             (c + 40 * S, b - h - 82 * S), (c + 110 * S, b - h - 44 * S), (c + w - 10 * S, b - h)]
    outline_poly(d, mound, (84, 58, 40))
    d.polygon([(c - 30 * S, b - h - 100 * S), (c + 40 * S, b - h - 82 * S), (c + 110 * S, b - h - 44 * S),
               (c + w - 10 * S, b - h), (c, b - h)], fill=(64, 44, 32))
    d.polygon([(c - w + 10 * S, b - h), (c - 100 * S, b - h - 50 * S), (c - 30 * S, b - h - 100 * S), (c - 40 * S, b - h - 40 * S)],
              fill=(104, 74, 50))
    d.line(mound + [mound[0]], fill=INK, width=4 * S, joint="curve")
    rnd = random.Random(3)
    for _ in range(9):  # berries and leaves mixed into the heap
        x = c + rnd.randint(-120, 120) * S
        y = b - h - rnd.randint(8, 70) * S
        r = 9 * S
        if abs(x - c) < 150 * S - (h + 0) * 0 and y < b - h - 4 * S:
            col = BERRY if rnd.random() < 0.6 else (110, 150, 64)
            d.ellipse([x - r, y - r, x + r, y + r], fill=col, outline=INK, width=2 * S)
    # wooden bin
    outline_poly(d, [(c - w, b), (c - w, b - h), (c + w, b - h), (c + w, b)], (176, 130, 76))
    d.rectangle([c, b - h + 2 * S, c + w - 2 * S, b - 2 * S], fill=shade((176, 130, 76), 0.84))
    for k in range(1, 3):
        y = b - h + h * k / 3
        d.line([(c - w + 2 * S, y), (c + w - 2 * S, y)], fill=shade((176, 130, 76), 0.62), width=3 * S)
    for x in (c - w, c - w // 3, c + w // 3, c + w):
        d.line([(x, b), (x, b - h)], fill=INK, width=4 * S)
    d.rectangle([c - w - 8 * S, b - h - 10 * S, c + w + 8 * S, b - h + 8 * S], fill=(122, 84, 52), outline=INK, width=3 * S)


def sparkle(d, x, y, r, col=(236, 255, 200)):
    x, y, r = x * S, y * S, r * S
    pts = [(x, y - r), (x + r * .28, y - r * .28), (x + r, y), (x + r * .28, y + r * .28),
           (x, y + r), (x - r * .28, y + r * .28), (x - r, y), (x - r * .28, y - r * .28)]
    d.polygon(pts, fill=col, outline=INK)


img = canvas()
frame(img)
shadow_text(img, (92, 70), "Forest Compost", font("georgiab.ttf", 120))
shadow_text(img, (98, 222), "Berries become compost. Fertilized trees grow 60% faster.", font("Candarab.ttf", 44), MINT, 3)

ground(img, 110, 1490, 690)
compost_bin(img, 330, 692)

# green fertilizer glow behind the trees
glow = Image.new("L", img.size, 0)
ImageDraw.Draw(glow).ellipse([960 * S, 400 * S, 1460 * S, 760 * S], fill=170)
glow = glow.filter(ImageFilter.GaussianBlur(50 * S)).point(lambda v: int(v * 0.5))
img.paste(Image.new("RGB", img.size, FERT), (0, 0), glow)

arrow(img, 600, 560, 860)
oak(img, 1060, 692, 230, light=(150, 204, 84), mid=(116, 172, 70), dark=(80, 136, 58))
oak(img, 1310, 692, 380, light=(150, 204, 84), mid=(116, 172, 70), dark=(80, 136, 58))
d = ImageDraw.Draw(img)
for x, y, r in ((960, 470, 20), (1150, 400, 14), (1200, 560, 12), (1440, 480, 18), (1175, 640, 11)):
    sparkle(d, x, y, r)

lab = font("Candarab.ttf", 40)
plaque(img, (230, 330, 430, 392), "compost", lab, dark=True)
plaque(img, (1150, 272, 1400, 334), "+60% growth", lab)
finish(img, sys.argv[1])
