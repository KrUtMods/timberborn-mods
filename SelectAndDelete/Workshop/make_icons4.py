"""Select & Delete tool icon in the game's bottom-bar style: golden tan strokes with a slight top-to-bottom shading,
a thin dark outline and a soft drop shadow (like the game's and Custom Tools' icons). Usage: make_icons4.py OUTDIR"""
import sys
from pathlib import Path
from PIL import Image, ImageDraw, ImageFilter, ImageChops

OUT = Path(sys.argv[1]); OUT.mkdir(parents=True, exist_ok=True)
S = 4; N = 112 * S
TOP = (222, 190, 128); BOTTOM = (172, 138, 82)          # golden tan, lighter at the top
OUTLINE = (26, 18, 10, 255)
RED_TOP = (178, 76, 56); RED_BOTTOM = (128, 50, 38)     # muted brick red badge
W = 5 * S                                               # frame stroke width
WO = int(3.5 * S)                                       # stroke width of the house, tree and paths

def dashed_rect(d, box, width, dash, gap):
    x0, y0, x1, y1 = box
    def line(p, q):
        (ax, ay), (bx, by) = p, q
        L = ((bx-ax)**2 + (by-ay)**2) ** 0.5; ux, uy = (bx-ax)/L, (by-ay)/L; t = 0
        while t < L:
            e = min(t + dash, L); d.line([(ax+ux*t, ay+uy*t), (ax+ux*e, ay+uy*e)], fill=255, width=width); t = e + gap
    line((x0,y0),(x1,y0)); line((x1,y0),(x1,y1)); line((x1,y1),(x0,y1)); line((x0,y1),(x0,y0))

def house(d, x0, y0, s):
    d.line([(x0, y0+s*0.45), (x0, y0+s), (x0+s, y0+s), (x0+s, y0+s*0.45)], fill=255, width=WO, joint="curve")
    d.line([(x0-s*0.12, y0+s*0.5), (x0+s/2, y0), (x0+s*1.12, y0+s*0.5)], fill=255, width=WO, joint="curve")
    d.line([(x0+s*0.38, y0+s), (x0+s*0.38, y0+s*0.66), (x0+s*0.62, y0+s*0.66), (x0+s*0.62, y0+s)], fill=255, width=WO)

def conifer(d, cx, top, h):
    d.line([(cx, top), (cx-h*0.32, top+h*0.42), (cx+h*0.32, top+h*0.42), (cx, top)], fill=255, width=WO, joint="curve")
    d.line([(cx, top+h*0.22), (cx-h*0.42, top+h*0.75), (cx+h*0.42, top+h*0.75), (cx, top+h*0.22)], fill=255, width=WO, joint="curve")
    d.line([(cx, top+h*0.75), (cx, top+h)], fill=255, width=WO)

def gradient(c0, c1):
    g = Image.new("RGBA", (N, N))
    for y in range(N):
        t = y / (N - 1)
        g.paste(tuple(int(c0[i] + (c1[i]-c0[i]) * t) for i in range(3)) + (255,), (0, y, N, y+1))
    return g

def layer(mask, c0, c1):
    img = gradient(c0, c1); img.putalpha(mask); return img

# masks
strokes = Image.new("L", (N, N), 0); d = ImageDraw.Draw(strokes)
dashed_rect(d, (10*S, 10*S, 102*S, 102*S), W, 11*S, 7*S)
house(d, 22*S, 22*S, 28*S)
conifer(d, 72*S, 20*S, 38*S)
d.rectangle((24*S, 70*S, 38*S, 84*S), outline=255, width=WO); d.rectangle((42*S, 70*S, 56*S, 84*S), outline=255, width=WO)

cx, cy, r = 82*S, 82*S, 17*S
disc = Image.new("L", (N, N), 0); ImageDraw.Draw(disc).ellipse((cx-r, cy-r, cx+r, cy+r), fill=255)
ring = Image.new("L", (N, N), 0); ImageDraw.Draw(ring).ellipse((cx-r, cy-r, cx+r, cy+r), outline=255, width=4*S)
cross = Image.new("L", (N, N), 0); dc = ImageDraw.Draw(cross); k = r * 0.43
dc.line([(cx-k, cy-k), (cx+k, cy+k)], fill=255, width=4*S); dc.line([(cx-k, cy+k), (cx+k, cy-k)], fill=255, width=4*S)
# the badge covers the frame corner: cut it out of the strokes, with a small gap
gap = disc.filter(ImageFilter.MaxFilter(3*S+1))
strokes = ImageChops.subtract(strokes, gap)

shape = ImageChops.lighter(strokes, disc)
outline = shape.filter(ImageFilter.MaxFilter(2*S-1))          # ~1 px dark edge at 112 px
shadow = outline.filter(ImageFilter.GaussianBlur(2.5*S)).point(lambda v: int(v * 0.55))

img = Image.new("RGBA", (N, N), (0, 0, 0, 0))
sh = Image.new("RGBA", (N, N), (10, 6, 2, 255)); sh.putalpha(shadow)
img.alpha_composite(sh, (0, 2*S))                              # soft shadow, a little below
ol = Image.new("RGBA", (N, N), OUTLINE); ol.putalpha(outline); img.alpha_composite(ol)
img.alpha_composite(layer(strokes, TOP, BOTTOM))
img.alpha_composite(layer(disc, RED_TOP, RED_BOTTOM))
img.alpha_composite(layer(ring, TOP, BOTTOM))
img.alpha_composite(layer(cross, TOP, BOTTOM))
icon = img.resize((112, 112), Image.LANCZOS)
icon.save(OUT / "tool-select-delete.png")

# preview next to Custom Tools' icons, on the bottom bar's brown
ws = Path(r"C:/Program Files (x86)/Steam/steamapps/workshop/content/1062090/3619414212/version-1.0/Sprites/BottomBar/IgorZ.CustomTools")
others = [Image.open(ws / f).convert("RGBA") for f in ("tool-debug-finish-all.png", "tool-path-plus.png", "tool-pause.png")] if ws.exists() else []
old = Path(sys.argv[2]) if len(sys.argv) > 2 else None
row = others + ([Image.open(old).convert("RGBA")] if old and old.exists() else []) + [icon]
t = 136; sheet = Image.new("RGBA", (t * len(row), t), (62, 50, 36, 255))
for i, im in enumerate(row): sheet.alpha_composite(im.resize((112, 112)), (i*t + 12, 12))
sheet.convert("RGB").save(OUT / "preview4.png"); print("ok")
