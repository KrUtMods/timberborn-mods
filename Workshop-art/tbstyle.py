"""Shared drawing helpers for the Workshop thumbnails, in Timberborn's look: the dark teal panels with a golden wooden
frame and a plank-like title tab from the game's menus, cream text, and flat-shaded low-poly trees and voxel ground."""
import random
from PIL import Image, ImageDraw, ImageFont, ImageFilter

W, H = 1600, 900
S = 2                      # supersampling; everything is drawn at 2x and scaled down
FONTS = "C:/Windows/Fonts/"

PANEL_TOP = (36, 62, 53)
PANEL_BOTTOM = (17, 34, 30)
GOLD = (176, 150, 92)
GOLD_LIGHT = (214, 190, 128)
GOLD_DARK = (102, 84, 48)
CREAM = (246, 239, 222)
MINT = (160, 194, 182)
INK = (14, 26, 23)


def font(name, size):
    return ImageFont.truetype(FONTS + name, size * S)


def shade(c, f):
    return tuple(max(0, min(255, int(v * f))) for v in c[:3])


def canvas():
    img = Image.new("RGB", (W * S, H * S))
    d = ImageDraw.Draw(img)
    for y in range(H * S):
        t = y / (H * S)
        d.line([(0, y), (W * S, y)], fill=tuple(int(PANEL_TOP[i] + (PANEL_BOTTOM[i] - PANEL_TOP[i]) * t) for i in range(3)))
    # soft light from the upper left, like the sunlit menu backdrop seen through the panel
    glow = Image.new("L", img.size, 0)
    ImageDraw.Draw(glow).ellipse([-400 * S, -500 * S, 900 * S, 500 * S], fill=60)
    glow = glow.filter(ImageFilter.GaussianBlur(160 * S))
    img.paste(Image.new("RGB", img.size, (120, 150, 90)), (0, 0), glow)
    # faint grain so it reads as painted wood/cloth rather than a flat fill
    rnd = random.Random(7)
    noise = Image.new("L", (W // 4, H // 4))
    noise.putdata([rnd.randint(0, 255) for _ in range((W // 4) * (H // 4))])
    noise = noise.resize(img.size, Image.BICUBIC).point(lambda v: int(abs(v - 128) * 0.12))
    img.paste(Image.new("RGB", img.size, (0, 0, 0)), (0, 0), noise)
    return img


def frame(img, title_tab=None):
    """The golden wooden border of the game's panels, with an optional title tab on top."""
    d = ImageDraw.Draw(img)
    m = 20 * S
    w = 20 * S
    d.rectangle([m, m, W * S - m, H * S - m], outline=GOLD_DARK, width=w + 4 * S)
    d.rectangle([m + 2 * S, m + 2 * S, W * S - m - 2 * S, H * S - m - 2 * S], outline=GOLD, width=w)
    d.line([(m + 2 * S, m + 2 * S), (W * S - m - 2 * S, m + 2 * S)], fill=GOLD_LIGHT, width=3 * S)
    inner = m + w + 2 * S
    d.rectangle([inner, inner, W * S - inner, H * S - inner], outline=INK, width=4 * S)
    # small corner studs
    for cx in (m + w // 2 + 2 * S, W * S - m - w // 2 - 2 * S):
        for cy in (m + w // 2 + 2 * S, H * S - m - w // 2 - 2 * S):
            r = 9 * S
            d.ellipse([cx - r, cy - r, cx + r, cy + r], fill=GOLD_DARK)
            d.ellipse([cx - r + 3 * S, cy - r + 3 * S, cx + r - 3 * S, cy + r - 3 * S], fill=GOLD_LIGHT)


def plaque(img, box, text, fnt, fill=CREAM, dark=False):
    """A plank tab like the game's panel headers (gold), or a dark label with a gold rim."""
    d = ImageDraw.Draw(img)
    x0, y0, x1, y1 = [v * S for v in box]
    d.rounded_rectangle([x0 + 5 * S, y0 + 7 * S, x1 + 5 * S, y1 + 7 * S], 8 * S, fill=(8, 16, 14))
    if dark:
        d.rounded_rectangle([x0, y0, x1, y1], 8 * S, fill=GOLD_DARK)
        d.rounded_rectangle([x0 + 4 * S, y0 + 4 * S, x1 - 4 * S, y1 - 4 * S], 6 * S, fill=(22, 40, 35))
    else:
        d.rounded_rectangle([x0, y0, x1, y1], 8 * S, fill=GOLD_DARK)
        d.rounded_rectangle([x0 + 3 * S, y0 + 3 * S, x1 - 3 * S, y1 - 3 * S], 6 * S, fill=GOLD)
        d.rectangle([x0 + 10 * S, y0 + 5 * S, x1 - 10 * S, y0 + 9 * S], fill=GOLD_LIGHT)
        for gy in (0.45, 0.7):  # plank grain
            yy = y0 + (y1 - y0) * gy
            d.line([(x0 + 14 * S, yy), (x1 - 14 * S, yy)], fill=shade(GOLD, 0.9), width=2 * S)
    tw = d.textlength(text, font=fnt)
    bb = d.textbbox((0, 0), text, font=fnt)
    tx = (x0 + x1 - tw) / 2
    ty = (y0 + y1) / 2 - (bb[1] + bb[3]) / 2
    if not dark:
        d.text((tx + 2 * S, ty + 3 * S), text, font=fnt, fill=shade(GOLD_DARK, 0.6))
    d.text((tx, ty), text, font=fnt, fill=fill)


def shadow_text(img, xy, text, fnt, fill=CREAM, off=4):
    d = ImageDraw.Draw(img)
    x, y = xy[0] * S, xy[1] * S
    d.text((x + off * S, y + off * S + S), text, font=fnt, fill=INK)
    d.text((x, y), text, font=fnt, fill=fill)


def ground(img, x0, x1, top, blocks=None):
    """A row of voxel blocks: grass on top, earth below, seams between the blocks."""
    d = ImageDraw.Draw(img)
    x0, x1, top = x0 * S, x1 * S, top * S
    bw = 85 * S
    grass, grass_dark, earth, earth_dark = (120, 164, 72), (88, 130, 56), (128, 96, 62), (96, 70, 46)
    n = round((x1 - x0) / bw)
    bw = (x1 - x0) / n
    for i in range(n):
        a, b = x0 + i * bw, x0 + (i + 1) * bw
        tint = 1.0 + (0.04 if i % 2 else -0.02)
        d.rectangle([a, top, b, top + 26 * S], fill=shade(grass, tint))
        d.rectangle([a, top + 26 * S, b, top + 40 * S], fill=shade(grass_dark, tint))
        d.rectangle([a, top + 40 * S, b, top + 150 * S], fill=shade(earth, tint))
        d.rectangle([a, top + 95 * S, b, top + 150 * S], fill=shade(earth_dark, tint))
        d.line([(a, top + 40 * S), (a, top + 150 * S)], fill=shade(earth_dark, 0.75), width=3 * S)
        d.line([(a + 4 * S, top + 2 * S), (b - 4 * S, top + 2 * S)], fill=shade(grass, 1.18), width=3 * S)
    d.rectangle([x0, top, x1, top + 150 * S], outline=INK, width=4 * S)


def soft_shadow(img, box, strength=110):
    m = Image.new("L", img.size, 0)
    ImageDraw.Draw(m).ellipse([v * S for v in box], fill=strength)
    m = m.filter(ImageFilter.GaussianBlur(10 * S))
    img.paste(Image.new("RGB", img.size, (10, 20, 12)), (0, 0), m)


def outline_poly(d, pts, fill, width=4):
    d.polygon(pts, fill=fill)
    d.line(pts + [pts[0]], fill=INK, width=width * S, joint="curve")


def pine(img, cx, base, h, light=(84, 140, 78), dark=(46, 96, 58)):
    """Low-poly conifer: three stacked tiers, sunlit left half and shaded right half."""
    soft_shadow(img, (cx - h * 0.3, base - 8, cx + h * 0.3, base + 10))
    d = ImageDraw.Draw(img)
    cx, base, h = cx * S, base * S, h * S
    trunk = (110, 76, 46)
    d.rectangle([cx - h * 0.05, base - h * 0.18, cx + h * 0.05, base], fill=trunk, outline=INK, width=3 * S)
    tiers = [(0.18, 0.62, 0.36), (0.42, 0.82, 0.28), (0.64, 1.0, 0.20)]  # (bottom, top, half width) as parts of h
    for bot, tp, hw in tiers:
        yb, yt, w = base - h * bot, base - h * tp, h * hw
        outline_poly(d, [(cx, yt), (cx + w, yb), (cx - w, yb)], dark)
        d.polygon([(cx, yt + 3 * S), (cx, yb - 2 * S), (cx - w + 7 * S, yb - 2 * S)], fill=light)
        d.line([(cx, yt), (cx + w, yb), (cx - w, yb), (cx, yt)], fill=INK, width=4 * S, joint="curve")


def oak(img, cx, base, h, light=(132, 176, 74), mid=(100, 148, 62), dark=(70, 116, 52)):
    """Low-poly broadleaf: an octagonal canopy built from a few faceted lobes."""
    soft_shadow(img, (cx - h * 0.38, base - 10, cx + h * 0.38, base + 12))
    d = ImageDraw.Draw(img)
    cx, base, h = cx * S, base * S, h * S
    trunk = (118, 82, 50)
    d.polygon([(cx - h * 0.06, base), (cx - h * 0.04, base - h * 0.45), (cx + h * 0.04, base - h * 0.45),
               (cx + h * 0.06, base)], fill=trunk)
    d.polygon([(cx + 0.0, base), (cx + 0.0, base - h * 0.45), (cx + h * 0.04, base - h * 0.45), (cx + h * 0.06, base)],
              fill=shade(trunk, 0.75))
    d.line([(cx - h * 0.06, base), (cx - h * 0.04, base - h * 0.45)], fill=INK, width=3 * S)
    d.line([(cx + h * 0.06, base), (cx + h * 0.04, base - h * 0.45)], fill=INK, width=3 * S)

    def octagon(ox, oy, r):
        import math
        return [(ox + r * math.cos(math.radians(22.5 + 45 * k)), oy + r * math.sin(math.radians(22.5 + 45 * k)))
                for k in range(8)]

    # lobes back to front, each with its own outline, so the canopy reads as chunky low-poly clumps
    lobes = [(0.0, -0.80, 0.22), (-0.22, -0.62, 0.21), (0.22, -0.63, 0.22), (-0.08, -0.48, 0.20), (0.14, -0.46, 0.19)]
    for dx, dy, r in lobes:  # one dark outline around the whole canopy
        p = octagon(cx + dx * h, base + dy * h, r * h)
        d.polygon(p, fill=INK)
        d.line(p + [p[0]], fill=INK, width=9 * S, joint="curve")
    for dx, dy, r in lobes:
        ox, oy, rr = cx + dx * h, base + dy * h, r * h
        p = octagon(ox, oy, rr)
        d.polygon(p, fill=mid)
        d.polygon([(ox, oy), p[4], p[5], p[6]], fill=light)
        d.polygon([(ox, oy), p[3], p[4]], fill=shade(light, 0.94))
        d.polygon([(ox, oy), p[0], p[1], p[2]], fill=dark)
        d.polygon([(ox, oy), p[7], p[0]], fill=shade(mid, 0.92))
        d.line(p[1:5], fill=shade(dark, 0.7), width=3 * S, joint="curve")


def arrow(img, x0, y, x1, color=GOLD_LIGHT):
    d = ImageDraw.Draw(img)
    x0, y, x1 = x0 * S, y * S, x1 * S
    t = 26 * S
    head = 70 * S
    pts = [(x0, y - t), (x1 - head, y - t), (x1 - head, y - 2.4 * t), (x1, y), (x1 - head, y + 2.4 * t),
           (x1 - head, y + t), (x0, y + t)]
    d.polygon([(px + 6 * S, py + 8 * S) for px, py in pts], fill=(8, 16, 14))
    d.polygon(pts, fill=color)
    d.polygon([(x0, y - t), (x1 - head, y - t), (x1 - head, y - 2.4 * t), (x1, y), (x0, y)], fill=shade(color, 1.08))
    d.line(pts + [pts[0]], fill=INK, width=5 * S, joint="curve")


def finish(img, path):
    img.resize((W, H), Image.LANCZOS).save(path, quality=92)
