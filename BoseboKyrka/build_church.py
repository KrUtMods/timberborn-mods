"""Bosebo kyrka: procedural 3D model with one mesh island per wooden shingle.

    pip install bpy shapely numpy pillow
    python build_church.py OUTPUT_DIR

Writes bosebo-kyrka.glb and bosebo-kyrka.blend. All dimensions (metres) were solved from six
photographs by camera calibration; the absolute scale is an estimate.
Axes: x = east (chancel end), y = north, z = up. z = 0 is the underside of the lowest shingle course.
"""
import math, os, sys
import bpy
import numpy as np
from shapely.geometry import LineString, Polygon, box
from shapely.ops import unary_union
from shapely.prepared import prep

OUT = os.path.abspath(sys.argv[1] if len(sys.argv) > 1 else "out")
os.makedirs(OUT, exist_ok=True)
rng = np.random.default_rng(1652)

# ---------------------------------------------------------------- dimensions from the photos
L, W, H = 9.59, 3.50, 3.23            # nave: length, half width, wall height
R, E, EZ = 9.94, 3.95, 3.19           # nave: ridge z, eave half width, eave z
C, CW, CH = 5.38, 2.43, 3.05          # chancel
CR, CE, CEZ = 8.07, 2.85, 3.165
P, PW, PH = 2.59, 1.52, 1.76          # west porch
PR, PE, PEZ = 4.10, 1.82, 1.70
SW, SE, SN = 10.42, 14.46, 5.44       # sacristy: west x, east x, north y
SX, SR, SK, SEZ = (10.42 + 14.46) / 2, 3.14, 0.26, 1.285
X1 = L + C                            # east end
OV = 0.14                             # roof overhang at gables
ROOF = 0.085                          # thickness of shingles and boarding, square to the slope
JET = 0.05                            # the gable triangles stand proud of the walls

# ---------------------------------------------------------------- mesh accumulation
def lin(c):
    c = np.asarray(c, float) / 255
    return np.where(c <= .04045, c / 12.92, ((c + .055) / 1.055) ** 2.4)

class Mesh:
    def __init__(s, name, mat, coll):
        s.name, s.mat, s.coll = name, mat, coll
        s.v, s.f, s.uv, s.col, s.count = [], [], [], [], 0

    def poly(s, pts, uv, col):
        n = len(s.v); s.v.extend(pts); s.f.append(range(n, n + len(pts))); s.uv.extend(uv)
        s.col.extend([col] * len(pts) if np.ndim(col) == 1 else col)

MESHES = {}
def mesh(name, mat, coll="Kyrka"):
    if name not in MESHES: MESHES[name] = Mesh(name, mat, coll)
    return MESHES[name]

def frame(O, U, V):
    O, U, V = (np.array(a, float) for a in (O, U, V))
    U /= np.linalg.norm(U); V -= U * (U @ V); V /= np.linalg.norm(V)
    return O, U, V, np.cross(U, V)

def at(F, u, v, n=0.0): return F[0] + F[1] * u + F[2] * v + F[3] * n

FALU, TAR, TARBLACK, RAKE = (152, 61, 50), (94, 94, 101), (60, 58, 62), (156, 64, 51)
BLUE, BLACK, OAK, IRON = (88, 124, 138), (34, 33, 38), (62, 50, 42), (48, 48, 52)

def tint(base, spread=.10):
    k = 1 + rng.normal(0, spread)
    return np.r_[np.clip(lin(base) * k * (1 + rng.normal(0, .025, 3)), 0, 1), 1]

def prism(M, F, pts, n0, n1, col, grain=(1, 1), back=False):
    """Extrude a polygon (ccw in the frame) from n0 to n1."""
    col = np.asarray(col) if len(col) == 4 else np.r_[lin(col), 1]
    r = rng.random(2)
    uv = [(r[0] + p[0] * grain[0], r[1] + p[1] * grain[1]) for p in pts]
    M.poly([at(F, *p, n1) for p in pts], uv, col)
    if back: M.poly([at(F, *p, n0) for p in pts[::-1]], uv[::-1], col)
    for a, b, ua, ub in zip(pts, pts[1:] + pts[:1], uv, uv[1:] + uv[:1]):
        M.poly([at(F, *a, n1), at(F, *a, n0), at(F, *b, n0), at(F, *b, n1)], [ua, (ua[0] + n1 - n0, ua[1] + n1 - n0), (ub[0] + n1 - n0, ub[1] + n1 - n0), ub], col)

def rect(u0, v0, u1, v1): return [(u0, v0), (u1, v0), (u1, v1), (u0, v1)]

def bar(M, a, b, w, d, col, up=(0, 0, 1)):
    """Rectangular beam between two points."""
    a, b = np.array(a, float), np.array(b, float); ax = b - a; ln = np.linalg.norm(ax)
    up = np.array(up, float)
    if abs(ax @ up) / ln > .98: up = np.array((1., 0, 0))
    F = frame(a, np.cross(ax, up), ax)
    prism(M, F, rect(-w / 2, 0, w / 2, ln), -d / 2, d / 2, col, (2, 1), True)

def tube(M, pts, r, col, n=7):
    pts = [np.array(p, float) for p in pts]; col = np.r_[lin(col), 1]; rings = []
    for i, p in enumerate(pts):
        t = pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]; t /= np.linalg.norm(t)
        ref = np.array((0, 0, 1.)) if abs(t[2]) < .9 else np.array((1., 0, 0))
        a = np.cross(t, ref); a /= np.linalg.norm(a); b = np.cross(t, a)
        rr = r[i] if np.ndim(r) else r
        rings.append([p + rr * (a * math.cos(k * math.tau / n) + b * math.sin(k * math.tau / n)) for k in range(n)])
    for A, B in zip(rings, rings[1:]):
        for k in range(n):
            j = (k + 1) % n; M.poly([A[k], A[j], B[j], B[k]], [(0, 0)] * 4, col)
    M.poly(rings[0][::-1], [(0, 0)] * n, col); M.poly(rings[-1], [(0, 0)] * n, col)

# ---------------------------------------------------------------- shingles
def outline(kind, w, ln, rag):
    """Shingle outline, butt at v=0, centred on u=0."""
    if kind == "round":
        return [(w / 2 * math.sin(a), w * .47 * (1 - math.cos(a))) for a in np.linspace(-math.pi / 2, math.pi / 2, 9)] + [(w / 2, ln), (-w / 2, ln)]
    if kind == "point":
        return [(-w / 2, w * .52), (0, 0), (w / 2, w * .52), (w / 2, ln), (-w / 2, ln)]
    return [(-w / 2, rag[0]), (w / 2, rag[1]), (w / 2, ln), (-w / 2, ln)]

def clip_band(ring, y0, y1):
    """Clip a polygon to y0 <= y <= y1 (Sutherland-Hodgman)."""
    for lim, sgn in ((y0, 1), (y1, -1)):
        out = []
        for a, b in zip(ring, ring[1:] + ring[:1]):
            da, db = (a[1] - lim) * sgn, (b[1] - lim) * sgn
            if da >= 0: out.append(a)
            if (da > 0 and db < 0) or (da < 0 and db > 0):
                t = da / (da - db); out.append((a[0] + (b[0] - a[0]) * t, lim))
        ring = out
        if len(ring) < 3: return []
    return ring

def shingle(M, F, region, u, v, w, expo, kind="flat", t=.0165, base=FALU, spread=.055, lift=0.0, rough=1.0, inner=None, open_=0.0):
    ln = expo * 2.1
    rag = rng.normal(0, .0022 * rough, 2)
    v = v + rng.normal(0, .0028 * rough); a = rng.normal(0, .006 * rough)
    pts = [(u + x - a * y, v + y + a * x) for x, y in outline(kind, w, ln, rag)]
    if inner is None or not inner.contains_properly(Polygon(pts)):
        q = Polygon(pts).intersection(region)
        parts = [g for g in getattr(q, "geoms", [q]) if g.geom_type == "Polygon" and g.area > .0006]
        # Drop pieces whose exposed end is entirely cut away.
        parts = [g for g in parts if g.bounds[1] < v + expo * .97]
    else:
        parts = [Polygon(pts)]
    col = tint(base, spread)
    tw = rng.normal(0, .0016 * rough); dn = lift + abs(rng.normal(0, .0012 * rough))
    g = rng.random(2); T = t * (1 + rng.normal(0, .08))
    nf = lambda x, y: dn + .004 + 2 * T * (1 - (y - v) / ln) + tw * (x - u) / w * 2
    for q in parts:
        ring = [tuple(p) for p in list(q.simplify(.0004).exterior.coords)[:-1]]
        if len(ring) < 3: continue
        if Polygon(ring).exterior.is_ccw is False: ring = ring[::-1]
        uv = [(g[0] + (x - u) * 1.6, g[1] + (y - v) * 1.0) for x, y in ring]
        # Exposed face, contact shadow just below the next course, and the hidden part.
        shade = lambda y: col * np.r_[[float(np.interp((y - v) / expo - (open_ if y > v + .3 * expo else 0), (0, .70, .90, 1.0), (1.06, .97, .70, .30)))] * 3, 1]
        lo = [min(y for _, y in ring), v + expo * (.72 + open_), v + expo * (.98 + open_)]; hi = lo[1:] + [max(y for _, y in ring)]
        for y0, y1 in zip(lo, hi):
            if y1 - y0 < .001: continue
            cut = clip_band(ring, y0, y1)
            if len(cut) < 3: continue
            M.poly([at(F, x, y, nf(x, y)) for x, y in cut], [(g[0] + (x - u) * 1.6, g[1] + (y - v)) for x, y in cut], [shade(y) for x, y in cut])
        top = max(y for _, y in ring)
        for (p0, p1, a0, a1) in zip(ring, ring[1:] + ring[:1], uv, uv[1:] + uv[:1]):
            if p0[1] > top - .004 and p1[1] > top - .004: continue
            n0, n1 = nf(*p0), nf(*p1); k = .45 + .35 * abs(p0[1] - p1[1]) / (math.dist(p0, p1) + 1e-9); edge = col * (k, k, k, 1)
            M.poly([at(F, *p0, n0), at(F, *p0, n0 - T * 1.15), at(F, *p1, n1 - T * 1.15), at(F, *p1, n1)], [a0, a0, a1, a1], edge)
        M.count += 1

def courses(M, F, region, expo, width, v0=None, kinds=None, special=None, wave=.004, **kw):
    """Lay courses over a shapely region (local u, v). kinds: course index -> outline.
    special(u, v, i) -> outline for single shingles (the rhombus)."""
    if region.is_empty: return
    u0, vb, u1, v1 = region.bounds
    v0 = vb if v0 is None else v0
    inner = prep(region); i = 0; ph = rng.random() * 9
    n = max(1, round((v1 - v0) / expo)) if v1 - v0 > expo else 1
    expo = (v1 - v0) / n if kw.pop("fit", False) else expo
    while v0 + i * expo < v1 - .01:
        v = v0 + i * expo; kind = (kinds or {}).get(i, "flat")
        reg = kind != "flat"
        u = u0 - rng.random() * width * (1 if not reg else 0) - (width / 2 if reg and i % 2 else 0)
        while u < u1:
            k = kind; w = width if reg else width * float(np.clip(rng.normal(1, .17), .62, 1.5))
            if special and special(u + width / 2, v): k, w = "point", width * .98
            gap = .003 if k == "flat" else .005
            nk = (kinds or {}).get(i + 1, "flat"); op = .36 if k != "flat" or nk != "flat" else 0
            shingle(M, F, region, u + w / 2, v + wave * math.sin(u * 1.3 + ph + i * .4), w - gap, expo, k, inner=inner, open_=op, **kw)
            u += w
        i += 1

def rake(M, F, apex, tip, side, clip, w=.185, expo=.165, base=RAKE):
    """Rounded shingles running up along a gable edge."""
    a, b = np.array(tip, float), np.array(apex, float); ln = np.linalg.norm(b - a); d = (b - a) / ln
    G = frame(at(F, *a), F[1] * d[0] + F[2] * d[1], F[3]); up = G[1]
    G = (G[0], np.cross(up, F[3]), up, F[3])          # u across the rake, v up along it
    # Which way is inwards?
    inward = 1 if (G[1] @ F[1]) * side < 0 else -1
    c2 = Polygon([((at(F, *p) - G[0]) @ G[1], (at(F, *p) - G[0]) @ G[2]) for p in clip.exterior.coords])
    n = round(ln / expo); expo = ln / n
    for i in range(n):
        shingle(M, G, c2, inward * (w / 2 - .005), i * expo - .01, w, expo, "round", t=.017, base=base, lift=.018, open_=.36)

def roof(name, F, region, expo, width, base, spread=.07, rough=1.0):
    M = mesh(name, "Tjarspan")
    courses(M, F, region, expo, width, base=base, spread=spread, t=.021, rough=rough, fit=True)

def slab(name, F, pts, th, col, mat="Tra"):
    prism(mesh(name, mat), F, pts, -th, 0, col, back=True)

# ---------------------------------------------------------------- building parts
def gable(tag, x, d, hw_t, ztip, zbase, zr, expo, width, hole=None, rhomb=None):
    """Jettied gable triangle facing d (-1 west, +1 east) with board band, round and pointed courses."""
    F = frame((x + d * JET, 0, 0), (0, d, 0), (0, 0, 1))
    slope = (zr - ztip) / hw_t; zr = zr - ROOF * math.hypot(1, slope) + .05; hw_t = (zr - .05 - zbase) / slope
    tri = Polygon([(-hw_t, zbase), (hw_t, zbase), (0, zr - .05)])
    reg = tri if hole is None else tri.difference(hole)
    M = mesh(f"{tag}_gavel_span", "Rodspan")
    # bottom: one plain course, one round, one pointed, then plain courses to the ridge
    kinds = {1: "round", 2: "point"}
    v = zbase
    courses(M, F, reg.intersection(box(-9, v, 9, v + expo * 2.6)), expo, width * 1.12, v0=v, kinds=kinds, wave=0, base=FALU)
    # The regular field starts so that it overlaps the pointed course.
    def special(u, vv):
        if not rhomb: return False
        cz, hh, hw = rhomb
        return abs(u) / hw + abs(vv + expo / 2 - cz) / hh < 1
    top = Polygon([(-hw_t, zbase), (hw_t, zbase), (0, zr - .05)]).intersection(box(-9, v + expo * 3, 9, 99))
    if hole is not None: top = top.difference(hole)
    courses(M, F, top, expo, width, v0=v + expo * 3, special=special, base=FALU)
    for s in (-1, 1):
        half = tri.intersection(box(*((0, -9, 9, 99) if s > 0 else (-9, -9, 0, 99))))
        rake(M, F, (0, zr - .05), (s * hw_t, zbase), s, half)
    prism(mesh("Stomme", "Karna"), F, [(-hw_t, zbase), (hw_t, zbase), (0, zr - .06)], -JET - .06, -.001, FALU, back=True)
    return F

def saddle(tag, x0, x1, zr, he, ez, expo, width, base, rough=1.0, sides=(1, -1)):
    """Two pitched roof planes, ridge along x."""
    sl = math.hypot(he, zr - ez)
    for s in sides:
        F = frame((x1 if s > 0 else x0, s * he, ez), (-s, 0, 0), (0, -s * he, zr - ez))
        F = (F[0] - F[3] * .035, *F[1:])
        roof(f"{tag}_tak_{'N' if s > 0 else 'S'}_span", F, box(0, 0, x1 - x0, sl), expo, width, base, rough=rough)
        slab(f"{tag}_taktro", F, rect(.015, .02, x1 - x0 - .015, sl), .035, (74, 62, 54))

def ridge(x0, x1, z, slope, axis=0, y=0.0, col=(104, 103, 106)):
    """Two boards capping the ridge."""
    M = mesh("Nockbrador", "Tra")
    for s in (1, -1):
        if axis == 0: F = frame((x0 if s < 0 else x1, 0, z + .025), (-s, 0, 0), (0, s * -math.cos(slope), math.sin(slope)))
        else: F = frame((y + 0, x0 if s > 0 else x1, z + .025), (0, s, 0), (-s * math.cos(slope), 0, math.sin(slope)))
        prism(M, F, rect(0, -.15, x1 - x0, .012), -.004, .022, col, back=True)

def wall(tag, O, U, region, expo=.142, width=.115, rough=1.0, base=FALU):
    F = frame(O, U, (0, 0, 1))
    courses(mesh(f"{tag}_span", "Rodspan"), F, region, expo, width, base=base, rough=rough, v0=0)
    return F

def arch(u, u0, u1, spring, rise):
    """Height of a segmental arch at u."""
    t = min(1, abs(2 * u - u0 - u1) / (u1 - u0))
    return spring + max(rise, 0) * (1 - t ** 2.3) ** .72

def opening(u0, v0, u1, spring, rise, g=0.0):
    """Outline of a rectangular or arched opening, grown by g."""
    a, b = u0 - g, u1 + g
    top = [(u, arch(min(max(u, u0), u1), u0, u1, spring, rise) + g) for u in ((a + b) / 2 + (b - a) / 2 * np.cos(np.linspace(0, math.pi, 21)) if rise else (b, a))]
    return [(a, v0 - g), (b, v0 - g)] + top

def window(F, u0, v0, u1, spring, rise, cols, rows, glass=(40, 44, 48), bars=(104, 112, 114), fw=.055, sill=False, post=False, proud=.045):
    M = mesh("Fonster_karmar", "Farg"); G = mesh("Fonster_glas", "Glas"); B = mesh("Fonster_sprojs", "Farg")
    out, inn = opening(u0, v0, u1, spring, rise), opening(u0 + fw, v0 + fw, u1 - fw, spring - fw, rise)
    col = np.r_[lin(BLUE), 1]
    for i in range(len(out)):
        j = (i + 1) % len(out); a, b, c, d = out[i], out[j], inn[j], inn[i]
        M.poly([at(F, *a, proud), at(F, *b, proud), at(F, *c, proud), at(F, *d, proud)], [a, b, c, d], col)
        M.poly([at(F, *a, 0), at(F, *b, 0), at(F, *b, proud), at(F, *a, proud)], [a, b, b, a], col)
        M.poly([at(F, *d, proud), at(F, *c, proud), at(F, *c, 0), at(F, *d, 0)], [d, c, c, d], col)
    G.poly([at(F, *p, .008) for p in inn], inn, np.r_[lin(glass), 1])
    iu0, iu1, iv0 = u0 + fw, u1 - fw, v0 + fw
    th = .008 if cols > 3 else .017
    top = lambda u: arch(u, iu0, iu1, spring - fw, rise)
    for k in range(1, cols):
        u = iu0 + (iu1 - iu0) * k / cols; w = .055 if post and k == cols // 2 else th
        prism(B, F, rect(u - w / 2, iv0, u + w / 2, top(u)), .008, .04 if w > .05 else .026, BLUE if w > .012 else bars)
    full = spring - fw + rise - iv0
    for k in range(1, rows):
        v = iv0 + full * k / rows; us = [u for u in np.linspace(iu0, iu1, 60) if top(u) > v]
        if us: prism(B, F, rect(us[0], v - th / 2, us[-1], v + th / 2), .008, .024, BLUE if th > .012 else bars)
    if sill: prism(M, F, rect(u0 - .05, v0 - .035, u1 + .03, v0), 0, .10, (112, 116, 84), back=True)

def hole(u0, v0, u1, spring, rise): return Polygon(opening(u0, v0, u1, spring, rise, .008))

# ----- solid cores behind the shingles
def solid(pts_yz, x0, x1, col=FALU):
    F = frame((x0, 0, 0), (0, 1, 0), (0, 0, 1)); prism(mesh("Stomme", "Karna"), F, pts_yz, 0, x1 - x0, col, back=True)

g = .004
solid(rect(-W + g, -.05, W - g, H), g, L - g)
solid(rect(-CW + g, -.05, CW - g, CH), L, X1 - g)
solid(rect(-PW + g, -.05, PW - g, PH), -P + g, 0)
Fs = frame((SW + g, 0, 0), (1, 0, 0), (0, 0, 1))
SSL = (SR - SEZ) / (SX - SW + SK); SA = SR - ROOF * math.hypot(1, SSL)   # slope, apex under the roof
sacw = SA - (SX - SW) * SSL           # wall height below the sacristy roof
def yprism(pts_xz, y0, y1, col=FALU):
    F = frame((0, y1, 0), (-1, 0, 0), (0, 0, 1)); prism(mesh("Stomme", "Karna"), F, [(-x, z) for x, z in pts_xz][::-1], y0 - y1, 0, col, back=True)
yprism([(SW + g, -.05), (SE - g, -.05), (SE - g, sacw - .06), (SX, SA - .06), (SW + g, sacw - .06)], CW - .1, SN - g)
# infill between nave corner and sacristy, with its little counter-sloping roof
KX, KZ, KT = 10.69, 1.71, 2.78
yprism([(L - .1, -.05), (SW + .1, -.05), (SW + .1, sacw), (KX, KZ - .06), (L - .1, KT - .0)], CW - .1, W - g)

# ----- nave
nw = [(9.59 - 7.75, 9.59 - 6.73), (9.59 - 4.58, 9.59 - 3.54)]   # north windows, u measured from the east corner
warg = (1.53, 2.72, .21)
reg = box(-.02, 0, L + .02, H)
holes = [hole(a, warg[0], b, warg[1], warg[2]) for a, b in nw]
F = wall("Langhus_vagg_N", (L, W, 0), (-1, 0, 0), reg.difference(unary_union(holes)), .145, .12)
for a, b in nw: window(F, a, warg[0], b, warg[1], warg[2], 5, 6)
# South side is not visible in any photo: mirrored from the north side.
F = wall("Langhus_vagg_S", (0, -W, 0), (1, 0, 0), reg.difference(unary_union([hole(L - b, warg[0], L - a, warg[1], warg[2]) for a, b in nw])), .145, .12)
for a, b in nw: window(F, L - b, warg[0], L - a, warg[1], warg[2], 5, 6)

porch_sec = Polygon([(-PW + .06, -1), (PW - .06, -1), (PW - .06, PEZ + .25), (0, PR - .1), (-PW + .06, PEZ + .25)])
wall("Langhus_vagg_V", (0, 0, 0), (0, -1, 0), box(-W - .02, 0, W + .02, H - .01).difference(porch_sec), .142, .11)
wall("Langhus_vagg_O", (L, 0, 0), (0, 1, 0), box(-W - .02, 0, W + .02, H - .01).difference(box(-CW + .05, -1, CW - .05, 9)).difference(box(CW - .1, -1, W + .1, KT - .1)), .142, .11)

ww = [(-1.446, 4.16, -.838, 4.78, 0), (.838, 4.16, 1.446, 4.78, 0)]  # small west gable windows
F = gable("Langhus_V", 0, -1, E, EZ, H - .02, R, .127, .100,
          unary_union([hole(*w) for w in ww] + [Polygon([(-PE + .1, PEZ), (PE - .1, PEZ), (0, PR - .1)])]), (5.80, .62, .44))
window(F, *ww[0], 3, 2, (188, 190, 178), fw=.045); window(F, *ww[1], 3, 3, (196, 200, 200), fw=.045)
gable("Langhus_O", L, 1, E, EZ, H - .02, R, .127, .100, Polygon([(-CE + .12, CEZ - 1), (CE - .12, CEZ - 1), (CE - .12, CEZ), (0, CR - .12), (-CE + .12, CEZ)]))
saddle("Langhus", -OV, L + OV, R, E, EZ, .139, .105, TAR)
ridge(-OV - .01, L + OV + .01, R, math.atan2(R - EZ, E))

# ----- chancel
F = wall("Kor_vagg_O", (X1, 0, 0), (0, 1, 0), box(-CW - .02, 0, CW + .02, CH - .01), .145, .118)
gable("Kor_O", X1, 1, CE, CEZ, CH - .02, CR, .131, .105)
wall("Kor_vagg_N", (X1, CW, 0), (-1, 0, 0), box(-.02, 0, C, CH).difference(
    Polygon([(X1 - x, z) for x, z in [(SE - .06, -1), (SE - .06, sacw - .02), (SX, SR - .1), (SW + .06, sacw), (SW, -1)]])), .145, .115)
cwn = (C / 2 - .6, 1.25, C / 2 + .6, 2.45, .24)       # assumption: large chancel window on the south side
F = wall("Kor_vagg_S", (L, -CW, 0), (1, 0, 0), box(0, 0, C + .02, CH).difference(hole(*cwn)), .145, .115)
window(F, *cwn, 6, 6)
saddle("Kor", L + .03, X1 + OV, CR, CE, CEZ, .143, .105, TAR)
ridge(L + .04, X1 + OV + .01, CR, math.atan2(CR - CEZ, CE))

# ----- west porch
dl, dr, dspr, drise = -.55, .63, 1.56, .14            # door opening in u (= -y)
F = frame((-P, 0, 0), (0, -1, 0), (0, 0, 1))
door = hole(dl, -.05, dr, dspr, drise)
wall("Vapenhus_vagg_V", (-P, 0, 0), (0, -1, 0), box(-PW - .02, 0, PW + .02, PH - .01).difference(door), .128, .092, 1.7)
pwn = (P - 1.608, 1.068, P - .784, 1.692, 0)          # u from the west corner
FN = wall("Vapenhus_vagg_N", (0, PW, 0), (-1, 0, 0), box(0, 0, P + .02, PH).difference(hole(P - pwn[2], *pwn[1:2], P - pwn[0], pwn[3], 0)), .135, .098, 1.7)
window(FN, P - pwn[2], pwn[1], P - pwn[0], pwn[3], 0, 6, 3, post=True)
wall("Vapenhus_vagg_S", (-P, -PW, 0), (1, 0, 0), box(-.02, 0, P, PH), .135, .095, 1.9)
gable("Vapenhus_V", -P, -1, PE, PEZ, PH - .02, PR, .134, .100, None, (2.97, .26, .24))
saddle("Vapenhus", -P - OV, -.02, PR, PE, PEZ, .150, .085, TARBLACK, 1.6)
ridge(-P - OV - .01, 0, PR, math.atan2(PR - PEZ, PE), col=(58, 57, 62))
# door: recess, blue glazed inner leaf, closed right plank leaf, open left leaf
Dm = mesh("Port_plank", "Tra"); Db = mesh("Port_inre", "Farg")
prism(mesh("Port_morker", "Karna"), F, opening(dl, -.05, dr, dspr, drise), 0, .006, (20, 19, 20))
for a, b in ((dl - .02, dl + .05), (dr - .05, dr + .02)): prism(Dm, F, rect(a, -.05, b, dspr + .06), 0, .05, BLACK)
def leaf_top(u): return arch(u, dl, dr, dspr, drise)
bl, br = -.50, .02
inn = lambda u: leaf_top(u) - .06
DOORBLUE = (70, 98, 113)
def blue(u0, v0, u1, v1, d=.035): prism(Db, F, rect(u0, v0, u1, v1), .006, d, DOORBLUE)
blue(bl, -.02, bl + .075, inn(bl + .03)); blue(br - .075, -.02, br, inn(br) - .01)
blue(bl, -.02, br, .10, .031); blue(bl, .56, br, .64, .031); blue(bl + .07, .10, br - .07, .56, .02)
prism(Db, F, [(bl, inn(bl) - .07), (br, inn(br) - .08)] + [(u, inn(u)) for u in np.linspace(br, bl, 9)], .006, .032, DOORBLUE)
mesh("Fonster_glas", "Glas").poly([at(F, *p, .014) for p in rect(bl + .07, .6, br - .07, inn(br) - .05)], rect(0, 0, 1, 1), np.r_[lin((26, 27, 30)), 1])
blue((bl + br) / 2 - .012, .6, (bl + br) / 2 + .012, inn(br) - .05, .03)
for v in (.95, 1.27): blue(bl + .06, v, br - .06, v + .022, .027)
for k in range(4):                                     # closed right leaf of upright planks
    a, b = .035 + k * .142, .035 + (k + 1) * .142 - .004
    prism(Dm, F, [(a, -.03), (b, -.03), (b, leaf_top(b) - .01), (a, leaf_top(a) - .01)], .02, .055, tint((98, 70, 50) if k < 2 else (72, 57, 47), .1), (2, 1))
prism(Dm, F, rect(.05, .16, .60, .20), .055, .068, IRON); prism(Dm, F, rect(.05, 1.49, .60, 1.53), .055, .068, IRON)
prism(Dm, F, rect(.03, -.04, .60, .155), .02, .06, BLACK)
ang = math.radians(145)                                # open left leaf, hinged at dl
G = frame(at(F, dl, 0, .05), F[1] * math.cos(ang) + F[3] * math.sin(ang), (0, 0, 1))
lw = .60; ltop = lambda u: 1.60 + .14 * (u / lw)
face = Polygon([(0, -.04), (lw, -.04)] + [(u, ltop(u)) for u in np.linspace(lw, 0, 7)])
prism(Dm, G, list(face.exterior.coords)[:-1], -.02, .02, (52, 43, 37), back=True)
for k in range(-6, 16):                                # herringbone planking on the visible back
    v = k * .15; q = Polygon([(-.1, v - .1), (.8, v + .8 * 1.05), (.8, v + .8 * 1.05 + .2), (-.1, v + .1)]).buffer(-.003).intersection(face.buffer(-.03))
    if q.is_empty or q.geom_type != "Polygon": continue
    pts = list(q.exterior.coords)[:-1]; pts = pts if q.exterior.is_ccw else pts[::-1]; c = tint((66, 55, 48), .13)
    prism(Dm, G, pts, -.036, -.018, c, back=True); prism(Dm, G, pts, .018, .034, c)
prism(Dm, G, rect(lw - .05, -.04, lw, ltop(lw)), -.045, .04, BLACK, back=True)
# arched cornice over the door
Lm = mesh("Port_list", "Tra")
for lo, hi, dep in ((0, .045, .09), (.045, .085, .14), (.085, .115, .19)):
    us = np.linspace(-.76, .82, 33); z = lambda u: 1.655 + .13 * max(0, math.cos((u - .03) / .66 * math.pi / 2) if abs(u - .03) < .66 else 0) ** .8
    for a, b in zip(us, us[1:]): prism(Lm, F, [(a, z(a) + lo), (b, z(b) + lo), (b, z(b) + hi), (a, z(a) + hi)], 0, dep, BLACK, back=True)

# ----- sacristy
sw = (-.62, 1.178, .50, 1.70, .222)                    # u (= -(x-SX)) of the window
F = frame((SX, SN, 0), (-1, 0, 0), (0, 0, 1)); hs = (SE - SW) / 2; he = hs + SK
house = Polygon([(-hs - .02, 0), (hs + .02, 0), (hs + .02, sacw), (0, SA), (-hs - .02, sacw)])
ht = (SA - SEZ) / SSL; tri = Polygon([(-ht, SEZ), (ht, SEZ), (0, SA)])
SACRED = (166, 71, 51)
wall("Sakristia_gavel", (SX, SN, 0), (-1, 0, 0), house.difference(hole(*sw)), .146, .108, base=SACRED)
for s in (-1, 1): rake(mesh("Sakristia_gavel_span", "Rodspan"), F, (0, SA), (s * ht, SEZ), s, tri.intersection(box(*((0, 0, 9, 9) if s > 0 else (-9, 0, 0, 9)))), base=(168, 74, 53))
window(F, *sw, 8, 4, (62, 66, 66), (150, 158, 160), sill=True)
FE = wall("Sakristia_vagg_O", (SE, CW, 0), (0, 1, 0), box(.92, 0, SN - CW + .02, sacw).union(box(.0, 1.31, 1, sacw)), .146, .115)
FW = wall("Sakristia_vagg_V", (SW, SN, 0), (0, -1, 0), box(-.02, 0, SN - W, sacw), .146, .115)
for k in range(5):                                     # black plank door on the east side
    prism(Dm, FE, rect(.22 + k * .135, -.03, .22 + (k + 1) * .135 - .004, 1.26), 0, .045, tint(BLACK, .12), (2, 1))
prism(Dm, FE, rect(.12, -.04, .22, 1.27), 0, .055, BLACK); prism(Dm, FE, rect(.895, -.04, .95, 1.27), 0, .055, BLACK)
prism(Dm, FE, rect(.12, 1.255, .95, 1.31), 0, .06, BLACK)
sl = math.hypot(he, SR - SEZ)
for s in (1, -1):                                      # ridge runs north-south
    F = frame((SX + s * he, CW - .0 if s > 0 else SN + OV, SEZ), (0, s, 0), (-s * he, 0, SR - SEZ))
    F = (F[0] - F[3] * .035, *F[1:])
    roof(f"Sakristia_tak_{'O' if s > 0 else 'V'}_span", F, box(0, 0, SN + OV - CW, sl), .163, .085, TARBLACK, rough=1.6)
    slab("Sakristia_taktro", F, rect(.0, .02, SN + OV - CW - .015, sl), .035, (74, 62, 54))
ridge(CW, SN + OV + .01, SR, math.atan2(SR - SEZ, he), 1, SX, col=(70, 69, 74))

# ----- infill between nave corner and sacristy
wall("Kil_vagg_N", (L, W, 0), (-1, 0, 0), Polygon([(.02, 0), (-(SW - L) - .02, 0), (-(SW - L) - .02, sacw - .05), (-(KX - L), KZ - .03), (.02, KT)]), .145, .12)
# The infill roof falls both east (to the valley) and north, starting below the chancel eave.
F = frame((KX, W + .05, KZ - .035), (0, 1, -.70), (L - KX, 0, KT - KZ))
kq = [((np.array(q) - F[0]) @ F[1], (np.array(q) - F[0]) @ F[2]) for q in
      [(KX, W + .05, KZ - .035), (L, W + .05, KT - .035), (L, CW, KT - .035 + .70 * (W + .05 - CW)), (11.09, CW, 2.05 - .035)]]
kp = Polygon(kq); kq = kq if kp.exterior.is_ccw else kq[::-1]
roof("Kil_tak_span", F, kp, .15, .095, TARBLACK, rough=1.3)
slab("Kil_taktro", F, kq, .03, (74, 62, 54))
bar(mesh("Plat", "Metall"), (KX - .02, W + .065, KZ - .01), (L - .01, W + .065, KT), .02, .07, (96, 124, 114))

# ----- soffit boards closing the eaves from below
def soffit(x0, x1, y0, y1, z): prism(mesh("Takfot", "Tra"), frame((0, 0, z), (1, 0, 0), (0, 1, 0)), rect(x0, y0, x1, y1), 0, .03, (56, 50, 49), back=True)
for s in (1, -1):
    for x0, x1, a, b, z in ((-JET, L + JET, W - .1, E - .035, EZ - .055), (L + JET, X1 + JET, CW - .1, CE - .035, CEZ - .05), (-P - JET, 0, PW - .1, PE - .035, PEZ - .055)):
        soffit(x0, x1, *((a, b) if s > 0 else (-b, -a)), z)
soffit(SW - SK + .03, SW + .1, W, SN, SEZ - .055); soffit(SE - .1, SE + SK - .03, CW, SN, SEZ - .055)

# ----- roof safety rail near the ridge on the north side
def rail(x0, x1, zr, he, ez, n):
    M = mesh("Takstegar", "Tra"); s = np.array((0, he, ez - zr)); s = s / np.linalg.norm(s); nrm = np.array((0, -s[2], s[1]))
    for x in np.linspace(x0, x1, n):
        a = np.array((x, 0, zr)) + s * .32; bar(M, a + nrm * .045, a + s * .34 + nrm * .06, .055, .05, (52, 51, 55), nrm)
    a = np.array((0, 0, zr)) + s * .38 + nrm * .09
    tube(M, [a + (x0 - .15, 0, 0), a + (x1 + .15, 0, 0)], .013, (60, 60, 64))
rail(.35, L - .3, R, E, EZ, 10); rail(L + .5, X1 - .75, CR, CE, CEZ, 5)

# ----- weather vanes
def vane(x, y, z, h, kind, inward, turn, fly):
    M = mesh("Vindflojlar", "Metall"); o = np.array((x, y, z), float)
    tube(M, [o - (0, 0, .15), o + (0, 0, h)], .011, IRON)
    zc, r = z + h * .245, .135
    for k in range(3):                                  # wire globe
        t = turn + k * math.pi / 3
        tube(M, [(x + r * math.sin(a) * math.cos(t), y + r * math.sin(a) * math.sin(t), zc + r * math.cos(a) * 1.05) for a in np.linspace(0, math.tau, 25)], .0045, IRON, 5)
    d = np.array(inward, float); tube(M, [o + d * .24 * math.sin(a) + np.array((0, 0, .21 * math.cos(a) - .02)) for a in np.linspace(0, math.pi / 2, 9)], .010, IRON)
    u = np.array((math.cos(turn), math.sin(turn), 0)); zx = z + h * .66
    for s in (-1, 1):                                   # cross arm with forked ends
        tube(M, [(x, y, zx), o * (1, 1, 0) + u * s * .17 + (0, 0, zx)], .009, IRON)
        e = o * (1, 1, 0) + u * s * .125 + (0, 0, zx); tube(M, [e - (0, 0, .038), e + (0, 0, .038)], .008, IRON)
        e = o * (1, 1, 0) + u * s * .17 + (0, 0, zx)
        for q in (-1, 1): tube(M, [e, e + u * s * .03 + (0, 0, q * .025)], .007, IRON)
    G = frame((x, y, z + h * .80), (*fly, 0), (0, 0, 1))
    if kind == "tupp":
        pts = [(-.165, .115), (-.14, .135), (-.125, .165), (-.10, .175), (-.085, .15), (-.07, .10), (-.03, .075), (.03, .085), (.075, .13), (.10, .185),
               (.145, .215), (.195, .20), (.17, .175), (.20, .155), (.165, .14), (.18, .11), (.145, .115), (.13, .06), (.09, .01), (.03, -.02), (-.05, -.02), (-.10, .01), (-.115, .06), (-.12, .105)]
    elif kind == "vimpel":
        pts = [(0, .0), (0, .19), (.20, .20), (.13, .14), (.21, .10), (.11, .06)]
    else:
        pts = [(0, .02), (0, .14), (.19, .14), (.16, .08), (.19, .02)]
    pts = pts if Polygon(pts).exterior.is_ccw else pts[::-1]
    prism(M, G, [(a, b - .04) for a, b in pts], -.004, .004, IRON, back=True)
vane(.12, 0, R, 1.58, "tupp", (1, 0, 0), 1.6, (-1, .1)); vane(L - .08, 0, R, 1.55, "tupp", (-1, 0, 0), 2.6, (-.3, 1))
vane(X1 - .06, 0, CR, 1.42, "vimpel", (-1, 0, 0), 2.7, (.38, .92)); vane(SX, SN - .06, SR, 1.12, "flagga", (0, -1, 0), 0.25, (-.9, -.4))

# ----- gutters and downpipes
Pm = mesh("Stupror", "Metall"); ZINC = (74, 79, 78)
ge = CE + .035
tube(Pm, [(SX + .9, ge, CEZ - .02), (X1 + .1, ge, CEZ - .05)], .042, ZINC, 9)
tube(Pm, [(L + .15, ge, CEZ - .04), (SX - .25, ge, CEZ - .02)], .042, ZINC, 9)
tube(Pm, [(X1 - .02, ge, CEZ - .05), (X1 - .02, ge, CEZ - .17), (X1 + .10, CW - .02, CEZ - .55), (X1 + .10, CW - .02, .02)], .038, ZINC, 9)
tube(Pm, [(L + .85, ge, CEZ - .03), (L + .85, ge, CEZ - .14), (L + .85, CW + .09, CEZ - .45), (L + .85, CW + .09, 2.05)], .036, ZINC, 9)
hx = SW - .13
tube(Pm, [(10.62, W + .09, 1.70), (hx - .02, W + .12, 1.36)], .042, (84, 98, 92), 9)
tube(Pm, [(hx - .05, W + .12, 1.40), (hx - .05, W + .12, 1.36), (hx - .05, W + .12, 1.12), (hx - .05, W + .12, 1.0)], [.095, .09, .055, .04], ZINC, 10)
tube(Pm, [(hx - .05, W + .12, 1.02), (hx + .03, W + .09, .88), (hx + .03, W + .09, .05), (hx - .08, W + .28, -.18)], .038, (44, 42, 42), 9)

# ----- sill boards and stone foundation
Sy = mesh("Syll", "Tra"); St = mesh("Grundstenar", "Sten"); Mo = mesh("Grundmur", "Sten")
def ground(x, y=0): return -.60 + max(0, min(1, (x + 1) / 14)) * .24
def stone(c, r, col, n=0):
    """Irregular boulder: convex hull of jittered points on an ellipsoid."""
    import bmesh
    bm = bmesh.new(); d = rng.normal(size=(46, 3)); d /= np.linalg.norm(d, axis=1)[:, None]
    d = np.sign(d) * np.abs(d) ** .75 * rng.uniform(.92, 1.05, (46, 1)); a = rng.normal(0, .15); ca, sa = math.cos(a), math.sin(a)
    for q in d: bm.verts.new(q)
    h = bmesh.ops.convex_hull(bm, input=bm.verts[:]); bm.normal_update()
    M = St; c = np.array(c)
    for f in bm.faces:
        pts = [np.array(v.co) for v in f.verts]; M.poly([c + p * r for p in pts], [tuple(np.delete(c + p * r, int(np.argmax(np.abs(np.array(f.normal) / r)))) * .9) for p in pts], np.r_[np.clip(col[:3] * rng.uniform(.9, 1.1), 0, 1), 1])
    bm.free()
SG = [(118, 108, 98), (134, 120, 98), (98, 94, 92), (150, 132, 100), (110, 100, 94), (88, 84, 82)]
SEG = [0]
def plinth(a, b):
    """Sill board, black fascia and foundation along the wall line a->b (outside to the left of travel)."""
    a, b = np.array((*a, 0.)), np.array((*b, 0.)); ln = np.linalg.norm(b - a); F = frame(a, b - a, (0, 0, 1))
    SEG[0] += 1; e = .003 * (SEG[0] % 4)
    prism(Sy, F, rect(-.12, -.055 - e, ln + .12, -.02 - e), -.1, .125 - e, (58, 50, 50), back=True)
    prism(Sy, F, rect(-.07, -.27 - e, ln + .07, -.05), -.1, .075 - e, BLACK, back=True)
    prism(Mo, F, rect(-.02, -1.0, ln + .02, -.25), -.2, .02, (104, 96, 88), back=True)
    u = 0
    while u < ln:
        w = rng.uniform(.18, .46); p = at(F, u + w / 2, 0); z0 = ground(p[0]); h = -.27 - z0
        zs = [-.27 - h / 2] if h < .24 else [-.27 - h * .27, -.27 - h * .78]
        for z in zs:
            r = np.abs(F[1]) * w * .50 + np.abs(F[3]) * .11 + np.array((0, 0, h / len(zs) * .56))
            stone(at(F, u + w / 2, 0, -.005) + (0, 0, z), r, tint(SG[rng.integers(6)], .12))
        u += w
plinth((L + .0, W), (0, W)); plinth((0, W), (0, PW)); plinth((0, PW), (-P, PW)); plinth((-P, PW), (-P, -PW)); plinth((-P, -PW), (0, -PW))
plinth((0, -PW), (0, -W)); plinth((0, -W), (L, -W)); plinth((L, -W), (L, -CW)); plinth((L, -CW), (X1, -CW)); plinth((X1, -CW), (X1, CW))
plinth((X1, CW), (SE, CW)); plinth((SE, CW), (SE, SN)); plinth((SE, SN), (SW, SN)); plinth((SW, SN), (SW, W)); plinth((SW, W), (L, W))

# ---------------------------------------------------------------- surroundings (separate collection)
def env(n, m): return mesh(n, m, "Omgivning")
Fz = frame((0, 0, 0), (1, 0, 0), (0, 1, 0))
def flat(M, pts, z0, z1, col): prism(M, Fz, pts, z0, z1, col, back=True)
steps = env("Trappstenar", "Sten")
flat(steps, [(-3.55, -.95), (-3.45, -1.0), (-2.72, -.9), (-2.72, .92), (-3.35, .98), (-3.62, .7)][::1], -.55, -.33, (112, 104, 100))
flat(steps, [(-4.05, -.35), (-3.62, -.38), (-3.60, .55), (-4.02, .6)], -.62, -.555, (92, 88, 86))
# alms post with its little roof and text board
Al = env("Fattigstock", "Tra"); ax, ay = -3.68, -1.14
flat(Al, [(ax - .09, ay - .09), (ax + .09, ay - .09), (ax + .09, ay + .09), (ax - .09, ay + .09)], -.75, .92, (44, 38, 36))
flat(Al, [(ax - .13, ay - .085), (ax + .1, ay - .085), (ax + .1, ay + .085), (ax - .13, ay + .085)], .55, .80, (56, 47, 42))
F = frame((ax - .10, ay, 0), (0, -1, 0), (0, 0, 1))
prism(Al, F, [(-.33, .88), (.33, .88), (.33, 1.10), (0, 1.32), (-.33, 1.10)], -.18, .0, (44, 38, 36), back=True)
Tx = env("Fattigstock_text", "Text"); q = [(-.29, .92), (.29, .92), (.29, 1.09), (0, 1.27), (-.29, 1.09)]
Tx.poly([at(F, *p, .004) for p in q], [((u + .29) / .58, (v - .92) / .36) for u, v in q], np.ones(4))
for s in (-1, 1): bar(Al, at(F, s * .42, 1.03, -.08), at(F, 0, 1.375, -.08), .34, .03, (40, 35, 34), F[3] * 0 + (0, 0, 1))
# raised stone on a cairn, north-east of the sacristy
cx, cy = 17.0, 5.7
for r0, z, n in ((1.0, -.25, 15), (.88, .02, 13), (.72, .28, 11), (.45, .42, 7)):
    for k in range(n):
        a = k * math.tau / n + rng.normal(0, .08); rr = r0 * rng.uniform(.9, 1.05); M0 = St; St = env("Rose_stenar", "Sten")
        stone((cx + rr * math.cos(a), cy + rr * math.sin(a), z), rng.uniform((.18, .18, .13), (.29, .29, .20)), tint(SG[rng.integers(6)], .18)); St = M0
G = frame((cx, cy, .3), (-.35, .94, 0), (0, 0, 1))
prism(env("Rest_sten", "Sten"), G, opening(-.23, 0, .23, .74, .16), -.11, .11, (104, 112, 92), back=True)
# bench beside the sacristy
Bn = env("Bank", "Tra"); GREY = (84, 80, 78)
for k in range(4): bar(Bn, (13.15, 6.72 + k * .1, .08), (11.15, 6.72 + k * .1, .08), .085, .03, tint(GREY, .08), (0, 0, 1))
for k in range(4): bar(Bn, (13.15, 6.66 - k * .035, .18 + k * .1), (11.15, 6.66 - k * .035, .18 + k * .1), .085, .025, tint(GREY, .08), (0, 1, .3))
for x in (12.95, 11.35):
    for y in (6.7, 7.05): bar(Bn, (x, y, -.5), (x, y, .07), .05, .05, IRON)
    bar(Bn, (x, 6.68, .05), (x, 6.53, .52), .05, .04, IRON); bar(Bn, (x, 6.65, .04), (x, 7.1, .04), .05, .04, IRON)
# two cut spruces by the entrance
Gr = env("Granar", "Lov")
def spruce(x, y, h, rad):
    z0 = ground(x); tube(Gr, [(x, y, z0), (x, y, z0 + h)], [.035, .006], (70, 54, 42), 6)
    for i in range(int(h * 520)):
        t = rng.random() ** 1.5; z = z0 + .10 + (h - .15) * t; r = rad * (1 - t) ** .85 * rng.uniform(.75, 1.05) + .05; a = rng.random() * math.tau
        o = np.array((x, y, z)); d = np.array((math.cos(a), math.sin(a), rng.uniform(-.12, .28))); s = np.array((-math.sin(a), math.cos(a), 0)); col = tint((84, 108, 66), .22)
        for j in range(7):                               # twigs along each branch
            f = .25 + .75 * j / 6; b = o + d * r * f + (0, 0, -.10 * f * f * r)
            for q in (-1, 1):
                e = b + d * .10 + s * q * (.03 + .09 * (1 - f)); w = d * .022 + (0, 0, .012)
                Gr.poly([b - w, e, b + w], [(0, 0), (1, 0), (0, 1)], col)
spruce(-3.0, 2.35, 1.55, .72); spruce(-3.2, -2.0, 1.65, .70)
# ground
gx, gy = np.linspace(-14, 26, 81), np.linspace(-15, 17, 65); Gm = env("Mark", "Mark")
def gcol(x, y):
    path = (-9 < x < -2.4 and abs(y) < 4.5) or (abs(y - 8.6 - .02 * x * math.sin(x * .4)) < 1.25 and x > -9) or (-9 < x < -4.5 and 0 < y < 9)
    path = path or (abs(x - max(-3.2, min(x, X1 + .7))) < .01 and -W - .55 < y < W + .7)
    return lin((146, 124, 112) if path else (108, 122, 56)) * rng.uniform(.88, 1.1)
cols = {(i, j): np.r_[np.clip(gcol(x, y), 0, 1), 1] for i, x in enumerate(gx) for j, y in enumerate(gy)}
for i in range(80):
    for j in range(64):
        ids = [(i, j), (i + 1, j), (i + 1, j + 1), (i, j + 1)]
        Gm.poly([(gx[a], gy[b], ground(gx[a])) for a, b in ids], [(gx[a] * .5, gy[b] * .5) for a, b in ids], [cols[k] for k in ids])

# ---------------------------------------------------------------- textures
def fft_noise(n, sx, sy, seed):
    r = np.random.default_rng(seed); f = np.fft.fft2(r.normal(size=(n, n))); ky, kx = np.meshgrid(np.fft.fftfreq(n), np.fft.fftfreq(n), indexing="ij")
    a = np.real(np.fft.ifft2(f * np.exp(-((kx * sx) ** 2 + (ky * sy) ** 2) * 20))); return (a - a.mean()) / a.std()
from PIL import Image, ImageDraw, ImageFont
def save(name, a): Image.fromarray(np.uint8(np.clip(a, 0, 1) * 255)).save(f"{OUT}/{name}"); return f"{OUT}/{name}"
N = 512
grain = .55 * fft_noise(N, .5, 26, 1) + .45 * fft_noise(N, 2, 60, 2) + .25 * fft_noise(N, 8, 14, 3)
g3 = np.repeat((.86 + .085 * grain)[..., None], 3, 2); T_GRAIN = save("tex_span.png", g3)
dx = np.roll(grain, -1, 1) - np.roll(grain, 1, 1); dy = np.roll(grain, -1, 0) - np.roll(grain, 1, 0)
nm = np.dstack([-dx * .35, dy * .35, np.ones_like(dx)]); nm /= np.linalg.norm(nm, axis=2)[..., None]; T_NORM = save("tex_span_normal.png", nm * .5 + .5)
st = .5 * fft_noise(N, 1, 1, 5) + .5 * fft_noise(N, 7, 7, 6); T_STONE = save("tex_sten.png", np.repeat((.85 + .10 * st)[..., None], 3, 2))
im = Image.new("RGB", (870, 540), (222, 220, 214)); d = ImageDraw.Draw(im)
try: ft = ImageFont.truetype("/usr/share/fonts/truetype/liberation/LiberationSerif-Italic.ttf", 52)
except OSError: ft = ImageFont.load_default(47)
for y, s in ((200, "Säll är den"), (268, "Som Låter sig vårda om"), (336, "Den Fattiga. Honom skall Herran"), (404, "hjelpa I Den onda Tiden. Ps 41 v 2")): d.text((435, y), s, (30, 26, 28), ft, "mm")
im.save(f"{OUT}/tex_text.png")

# ---------------------------------------------------------------- hand over to Blender
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
def material(name, tex=None, normal=None, rough=.8, metal=0.0, vcol=True, ns=.8, double=False):
    m = bpy.data.materials.new(name); m.use_nodes = True; m.use_backface_culling = not double
    nt = m.node_tree; b = nt.nodes["Principled BSDF"]; b.inputs["Roughness"].default_value = rough; b.inputs["Metallic"].default_value = metal
    src = None
    if tex:
        t = nt.nodes.new("ShaderNodeTexImage"); t.image = bpy.data.images.load(tex); src = t.outputs[0]
    if vcol:
        a = nt.nodes.new("ShaderNodeVertexColor"); a.layer_name = "Col"
        if src:
            x = nt.nodes.new("ShaderNodeMix"); x.data_type = "RGBA"; x.blend_type = "MULTIPLY"; x.inputs[0].default_value = 1
            nt.links.new(src, x.inputs[6]); nt.links.new(a.outputs[0], x.inputs[7]); src = x.outputs[2]
        else: src = a.outputs[0]
    nt.links.new(src, b.inputs["Base Color"])
    if normal:
        t = nt.nodes.new("ShaderNodeTexImage"); t.image = bpy.data.images.load(normal); t.image.colorspace_settings.name = "Non-Color"
        n = nt.nodes.new("ShaderNodeNormalMap"); n.inputs[0].default_value = ns; nt.links.new(t.outputs[0], n.inputs[1]); nt.links.new(n.outputs[0], b.inputs["Normal"])
    return m
MAT = dict(Rodspan=material("Rödfärgade spån", T_GRAIN, T_NORM, .88), Tjarspan=material("Tjärade takspån", T_GRAIN, T_NORM, .50, ns=1.1),
           Tra=material("Trä", T_GRAIN, T_NORM, .75), Karna=material("Stomme", rough=.95, double=True), Farg=material("Målat trä", rough=.55, double=True), Glas=material("Glas", rough=.12, double=True),
           Metall=material("Smide och plåt", rough=.5, metal=.35, double=True), Sten=material("Sten", T_STONE, None, .92), Lov=material("Gran", rough=.9, double=True),
           Mark=material("Mark", T_STONE, None, .97), Text=material("Texttavla", f"{OUT}/tex_text.png", None, .8, vcol=False))
COLL = {}
for n in ("Kyrka", "Omgivning"): COLL[n] = bpy.data.collections.new(n); scene.collection.children.link(COLL[n])
total = 0
for M in MESHES.values():
    if not M.f: continue
    me = bpy.data.meshes.new(M.name); ln = np.array([len(f) for f in M.f]); nl = int(ln.sum())
    me.vertices.add(nl); me.vertices.foreach_set("co", np.asarray(M.v, np.float32).ravel())
    me.loops.add(nl); me.loops.foreach_set("vertex_index", np.arange(nl, dtype=np.int32))
    me.polygons.add(len(ln)); me.polygons.foreach_set("loop_start", np.r_[0, np.cumsum(ln)[:-1]].astype(np.int32))
    me.uv_layers.new(name="UVMap").data.foreach_set("uv", np.asarray(M.uv, np.float32).ravel())
    me.color_attributes.new("Col", "FLOAT_COLOR", "CORNER").data.foreach_set("color", np.asarray(M.col, np.float32).ravel())
    me.materials.append(MAT[M.mat]); me.update(calc_edges=True); me.validate()
    ob = bpy.data.objects.new(M.name, me); COLL[M.coll].objects.link(ob)
    if M.count: ob["antal_span"] = M.count
    total += M.count
tris = sum(len(f) - 2 for M in MESHES.values() for f in M.f)
print(f"SHINGLES {total}  TRIANGLES {tris}")
for M in MESHES.values():
    if M.count: print(f"  {M.name}: {M.count}")
scene["antal_span"] = total
bpy.ops.export_scene.gltf(filepath=f"{OUT}/bosebo-kyrka.glb", export_format="GLB", export_vertex_color="ACTIVE", export_all_vertex_colors=False, export_extras=True, export_yup=True)

# ---------------------------------------------------------------- overcast light for the .blend file
wd = bpy.data.worlds.new("Dimma"); scene.world = wd; wd.use_nodes = True
wd.node_tree.nodes["Background"].inputs[0].default_value = (.80, .85, .92, 1); wd.node_tree.nodes["Background"].inputs[1].default_value = 1.0
sun = bpy.data.lights.new("Mulet ljus", "SUN"); sun.energy = 1.1; sun.angle = 1.2
so = bpy.data.objects.new("Mulet ljus", sun); so.rotation_euler = (.55, .1, 2.6); scene.collection.objects.link(so)
cam = bpy.data.objects.new("Kamera", bpy.data.cameras.new("Kamera")); scene.collection.objects.link(cam); scene.camera = cam
cam.location = (-9.9, 6.5, 1.1); cam.rotation_euler = (math.radians(100), 0, math.radians(-118)); cam.data.lens = 26
scene.view_settings.view_transform = "Standard"
bpy.ops.file.pack_all()
bpy.ops.wm.save_as_mainfile(filepath=f"{OUT}/bosebo-kyrka.blend", compress=True)
