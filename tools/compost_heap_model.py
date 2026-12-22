# Compost Heap (3x2) for Forest Compost, both factions: three bays under a thatched roof (concept A, 2026-12-22).
# Run: blender.exe -b --factory-startup --python compost_heap_model.py -- <out dir> <plugin parent dir> [<preview dir> <texture dir>]
# Footprint x in [-3, 0], y in [-2, 0], front (entrance) at y=0, everything below z=1 (the building is one block high).
# Unlike compost_model.py, every board gets its own plank of the game's wood texture instead of a box projection.
import math
import os
import random
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
args = sys.argv[sys.argv.index("--") + 1:]
OUT, PLUGIN = args[0], args[1]
PREVIEW, TEX = (args[2], args[3]) if len(args) > 3 else (None, None)
sys.path.insert(0, PLUGIN)
import bmesh  # noqa: E402
import bpy  # noqa: E402
from mathutils import Matrix, Vector, noise  # noqa: E402
import tbmodel  # noqa: E402
from tbmodel import export, new_collection, reset_scene, setup_preview, shoot, slot  # noqa: E402

FACTIONS = {
    "Folktails": {"wood": "BaseWood_Brown.Folktails", "board": "BaseWood_LightBrown.Folktails",
                  "roof": "ThatchedRoof.Folktails", "metal": "BaseMetal.Folktails", "rope": "BaseWood_Yellow.Folktails",
                  "leaf": "Moss.Folktails", "scrap": "BaseWood_Yellow.Folktails", "water": "Water"},
    "IronTeeth": {"wood": "BaseWood_DarkBrown.IronTeeth", "board": "BaseWood_Grey.IronTeeth",
                  "roof": "RoofPlanks.IronTeeth", "metal": "BaseMetal.IronTeeth", "rope": "Plaster_Orange.IronTeeth",
                  "leaf": "Plaster_Orange.IronTeeth", "scrap": "BaseWood_Grey.IronTeeth", "water": "BreedingWater"},
}
# texture file and colour factor per material, only for the previews
LOOK = {"BaseWood_Brown": ("BaseWood_1K_D_Brown.jpg", (1.5, 1.4, 1.3)), "BaseWood_LightBrown": ("BaseWood_1K_D_White.jpg", (.72, .5, .32)),
        "BaseWood_Yellow": ("BaseWood_1K_D_White.jpg", (.95, .72, .35)), "BaseWood_DarkBrown": ("BaseWood_1K_D_Brown.jpg", (1, 1, 1)),
        "BaseWood_Grey": ("BaseWood_1K_D_White.jpg", (.5, .5, .5)), "BaseMetal": ("BaseMetal_D.jpg", (.75, .8, .9)),
        "ThatchedRoof": ("ThatchedRoof_D.jpg", (1, 1, 1)), "RoofPlanks": ("IrregularPlanks_D_Brown.jpg", (1.2, 1.1, 1.1)),
        "Dirt": ("Dirt.jpg", (1, .85, .7)), "Moss": (None, (.2, .33, .07)), "Plaster_Orange": (None, (.55, .22, .07)),
        "Water": (None, (.12, .25, .55)), "BreedingWater": (None, (.12, .4, .45))}


class Part:
    """One mesh with one material; UVs are written as the pieces are made."""

    def __init__(self, name, mat):
        self.name, self.mat, self.bm = name, mat, bmesh.new()
        self.uv = self.bm.loops.layers.uv.verify()

    def _merge(self, tmp, matrix):
        tmp.transform(matrix)
        mesh = bpy.data.meshes.new("tmp")
        tmp.to_mesh(mesh)
        tmp.free()
        self.bm.from_mesh(mesh)
        self.uv = self.bm.loops.layers.uv.verify()
        bpy.data.meshes.remove(mesh)

    def board(self, centre, size, rot=(0, 0, 0), bevel=0.012, wobble=0.006, region=None):
        """A bevelled, slightly uneven board. Its longest side follows the wood grain of one plank."""
        tmp = bmesh.new()
        uv = tmp.loops.layers.uv.verify()
        bmesh.ops.create_cube(tmp, size=1.0, matrix=Matrix.Diagonal((*size, 1)))
        for v in tmp.verts:
            v.co += Vector([RND.uniform(-wobble, wobble) for _ in range(3)])
        if bevel:
            bmesh.ops.bevel(tmp, geom=tmp.edges[:], offset=min(bevel, min(size) * 0.3), segments=1, affect="EDGES", profile=0.5)
        order = sorted(range(3), key=lambda i: size[i])
        thin, wide, long = order
        strip = RND.randrange(8)
        for f in tmp.faces:
            f.normal_update()
            end = abs(f.normal[long]) > 0.75
            for l in f.loops:
                c = l.vert.co
                s, t = c[long] / size[long] + 0.5, c[wide] / size[wide] + 0.5
                if abs(f.normal[wide]) > 0.75:
                    t = c[thin] / size[thin] + 0.5
                if region:                       # a plain patch of the texture: metal, moss, rope
                    u0, v0, u1, v1 = region
                    l[uv].uv = (u0 + (u1 - u0) * min(1, max(0, t)), v0 + (v1 - v0) * min(1, max(0, s)))
                elif end:                        # sawn end: the growth rings
                    a, b = c[thin] / size[thin], c[wide] / size[wide]
                    l[uv].uv = (0.686 + 0.075 * a, 0.19 + 0.075 * b)
                else:
                    l[uv].uv = ((strip + min(1, max(0, t))) / 16, 0.02 + 0.46 * min(1, max(0, s)))
        r = Matrix.Rotation(rot[2], 4, "Z") @ Matrix.Rotation(rot[1], 4, "Y") @ Matrix.Rotation(rot[0], 4, "X")
        self._merge(tmp, Matrix.Translation(Vector(centre)) @ r)

    def stick(self, a, b, thick, **kw):
        a, b = Vector(a), Vector(b)
        d = b - a
        e = d.to_track_quat("Z", "Y").to_euler("XYZ")
        self.board((a + b) / 2, (thick, thick, d.length), (e.x, e.y, e.z), bevel=thick * 0.25, wobble=thick * 0.08, **kw)

    def quad(self, pts, uvs):
        f = self.bm.faces.new([self.bm.verts.new(p) for p in pts])
        for l, t in zip(f.loops, uvs):
            l[self.uv].uv = t
        return f

    def done(self, col, smooth=False, shade=None):
        bm = self.bm
        bm.normal_update()
        layer = bm.loops.layers.float_color.new("Col")
        for f in bm.faces:
            f.smooth = smooth
            for l in f.loops:
                s = (shade or ground_shade)(l.vert.co)
                l[layer] = (s, s, s, 1)
        mesh = bpy.data.meshes.new(self.name)
        bm.to_mesh(mesh)
        bm.free()
        mesh.materials.append(material(self.mat))
        obj = bpy.data.objects.new(self.name, mesh)
        col.objects.link(obj)


def ground_shade(co):
    s = 0.7 + 0.3 * min(1.0, max(0.0, co.z / 0.3))
    inside = -1.88 < co.y < -0.68 and co.z < 0.42 and min(abs(co.x - x) for x in POST_X) > 0.03
    return s * (0.8 if inside else 1.0)


def material(name):
    mat = bpy.data.materials.get(name)
    if mat:
        return mat
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    tex, tint = LOOK.get(name.split(".")[0], (None, (.6, .6, .6)))
    n, k = mat.node_tree.nodes, mat.node_tree.links
    bsdf = n["Principled BSDF"]
    bsdf.inputs["Roughness"].default_value = 0.85
    attr = n.new("ShaderNodeAttribute")
    attr.attribute_name = "Col"
    mix = n.new("ShaderNodeVectorMath")
    mix.operation = "MULTIPLY"
    k.new(attr.outputs["Color"], mix.inputs[0])
    mix.inputs[1].default_value = tint
    out = mix
    if tex and TEX:
        img = n.new("ShaderNodeTexImage")
        img.image = bpy.data.images.load(os.path.join(TEX, tex), check_existing=True)
        if name == "Dirt":                       # the game colours dirt from world position, not from the UV
            geo = n.new("ShaderNodeNewGeometry")
            k.new(geo.outputs["Position"], img.inputs["Vector"])
        out = n.new("ShaderNodeVectorMath")
        out.operation = "MULTIPLY"
        k.new(img.outputs["Color"], out.inputs[0])
        k.new(mix.outputs[0], out.inputs[1])
    k.new(out.outputs[0], bsdf.inputs["Base Color"])
    return mat


RND = random.Random(11)
POST_X = (-2.88, -1.96, -1.04, -0.12)
BACK, FRONT = -1.88, -0.66
PLAIN = (0.05, 0.6, 0.4, 0.95)       # a plain corner of the metal texture
FLAT = (0.45, 0.45, 0.55, 0.55)
STRAW = (0.64, 0.14, 0.72, 0.24)


def heap(f, col):
    RND.seed(11)
    wood, board, metal, rope = Part("Posts", f["wood"]), Part("Boards", f["board"]), Part("Metal", f["metal"]), Part("Rope", f["rope"])

    # base: heavy beams all round, a boarded deck in front of the bays
    for y in (-1.95, -0.56):
        wood.board((-1.5, y, 0.05), (2.96, 0.09, 0.1), bevel=0.02)
    wood.board((-1.5, -0.06, 0.04), (2.96, 0.1, 0.08), bevel=0.02)
    for x in (-2.94, -0.06):
        wood.board((x, -1.0, 0.045), (0.09, 1.9, 0.09), bevel=0.02)
    for i in range(15):
        board.board((-2.8 + i * 0.186, -0.31, 0.045 + RND.uniform(-.004, .004)), (0.168, 0.42, 0.035), rot=(0, 0, RND.uniform(-.02, .02)))

    # posts, with a rope lashing and an iron shoe on the front ones
    for i, x in enumerate(POST_X):
        for y in (BACK, FRONT):
            tall = 0.62 if y == BACK else 0.53
            wood.board((x, y, tall / 2), (0.135, 0.135, tall), rot=(0, 0, RND.uniform(-.08, .08)), bevel=0.022, wobble=0.01)
        metal.board((x, FRONT, 0.15), (0.16, 0.16, 0.05), bevel=0.008, wobble=0, region=PLAIN)
        for z in (0.385, 0.408, 0.431):
            rope.board((x, FRONT, z), (0.158, 0.158, 0.022), rot=(RND.uniform(-.04, .04), RND.uniform(-.04, .04), 0), bevel=0.008, wobble=0, region=STRAW)

    # walls: uneven boards, lower in front so the compost shows
    def wall(a, b, heights, z0=0.03):
        a, b = Vector(a), Vector(b)
        d = b - a
        z = z0
        for h in heights:
            board.board(((a.x + b.x) / 2, (a.y + b.y) / 2, z + h / 2), (d.length, 0.05, h - 0.018),
                        rot=(RND.uniform(-.05, .05), RND.uniform(-.012, .012), math.atan2(d.y, d.x)), bevel=0.012, wobble=0.008)
            z += h
    for x0, x1 in zip(POST_X, POST_X[1:]):
        wall((x0 + .05, BACK), (x1 - .05, BACK), (0.14, 0.13, 0.14, 0.13))
        wall((x0 + .05, FRONT), (x1 - .05, FRONT), (0.14, 0.12, 0.13))
    for x in POST_X:
        wall((x, BACK + .05), (x, FRONT - .05), (0.15, 0.13, 0.14))

    # compost: a bumpy surface in each bay, from fresh (screen left) to finished
    dirt = Part("Compost", "Dirt")
    surfaces = []
    for i, (x0, x1) in enumerate(zip(POST_X, POST_X[1:])):
        peak = (0.27, 0.13, 0.11)[i]
        base = (0.33, 0.3, 0.31)[i]

        def z(x, y, i=i, x0=x0, x1=x1, peak=peak, base=base):
            u, v = (x - x0) / (x1 - x0) * 2 - 1, (y - BACK) / (FRONT - BACK) * 2 - 1
            return base + peak * max(0, 1 - u * u) * max(0, 1 - v * v) + 0.035 * noise.noise(Vector((x * 7, y * 7, i * 5)))
        surfaces.append((x0, x1, z))
        n, m = 10, 13
        pts = [[Vector((x0 + (x1 - x0) * a / n, BACK + (FRONT - BACK) * b / m, 0)) for a in range(n + 1)] for b in range(m + 1)]
        vs = [[dirt.bm.verts.new((p.x, p.y, z(p.x, p.y))) for p in row] for row in pts]
        for b in range(m):
            for a in range(n):
                face = dirt.bm.faces.new((vs[b][a], vs[b][a + 1], vs[b + 1][a + 1], vs[b + 1][a]))
                for l in face.loops:
                    l[dirt.uv].uv = (0.5, 0.97)      # Dirt's UV is its dirt/grass mask: all dirt
    # bare ground under the bays, so no grass shows between the boards. It stops behind the front deck:
    # the game's driveway runs in under the deck there and must not be covered.
    ground = Part("Ground", "Dirt")
    ground.quad([(-2.95, -1.95, .012), (-.05, -1.95, .012), (-.05, -.55, .012), (-2.95, -.55, .012)], [(.5, .97)] * 4)
    ground.done(col, shade=lambda c: 0.55)
    dirt.done(col, smooth=True, shade=lambda c: 0.75 + 0.6 * min(0.4, max(0, c.z - 0.3)))

    def on(i, margin=0.12):
        x0, x1, z = surfaces[i]
        x, y = RND.uniform(x0 + margin, x1 - margin), RND.uniform(BACK + margin, FRONT - margin)
        return Vector((x, y, z(x, y)))

    # green leaves and berries on the fresh bay, a mix of old leaves and scraps on the middle one
    leaf, scrap, berry = Part("Leaves", f["leaf"]), Part("Scraps", f["scrap"]), Part("Berries", f["water"])

    def add_leaf(part, i, length, region):
        p = on(i)
        a = RND.uniform(0, math.tau)
        d, s = Vector((math.cos(a), math.sin(a), RND.uniform(-.25, .35))) * length, Vector((-math.sin(a), math.cos(a), 0)) * length * 0.27
        tip, tail, up = p + d * .5, p - d * .5, Vector((0, 0, 0.022))
        lift = Vector((0, 0, length * 0.16))
        u0, v0, u1, v1 = region
        for side in (1, -1):
            pts = [tail + up, tip + up, p + d * .18 + s * side + lift + up, p - d * .22 + s * side + lift + up]
            uvs = [(u0, v0), (u1, v0), (u0 * .3 + u1 * .7, v1), (u0 * .7 + u1 * .3, v1)]
            if side < 0:
                pts, uvs = pts[::-1], uvs[::-1]
            part.quad(pts, uvs)
    for _ in range(85):
        add_leaf(leaf, 2, RND.uniform(.13, .21), FLAT)
    for _ in range(14):
        add_leaf(scrap, 2, RND.uniform(.09, .14), STRAW)
    for _ in range(24):
        add_leaf(leaf, 1, RND.uniform(.08, .14), FLAT)
    for _ in range(34):
        add_leaf(scrap, 1, RND.uniform(.08, .15), STRAW)
    crate = (-0.62, -0.32)
    spots = [on(2) + Vector((0, 0, 0.03)) for _ in range(16)]
    spots += [Vector((crate[0] + RND.uniform(-.14, .14), crate[1] + RND.uniform(-.09, .09), 0.235 + RND.uniform(0, .03))) for _ in range(34)]
    for p in spots:
        bmesh.ops.create_icosphere(berry.bm, subdivisions=1, radius=RND.uniform(.024, .032), matrix=Matrix.Translation(p))
    for face in berry.bm.faces:
        for l in face.loops:
            l[berry.uv].uv = (0.5, 0.5)
    leaf.done(col, shade=lambda c: 0.85 + 0.15 * noise.noise(c * 9))
    scrap.done(col, shade=lambda c: 0.75 + 0.25 * noise.noise(c * 9))
    berry.done(col, smooth=True, shade=lambda c: 1)

    # clods on the finished compost
    clod = Part("Clods", "Dirt")
    for _ in range(26):
        s = RND.uniform(.03, .06)
        clod.board(on(0) + Vector((0, 0, .008)), (s, s * .8, s * .7), rot=[RND.uniform(0, 3) for _ in range(3)], bevel=.01, wobble=.006, region=(0.5, 0.97, 0.5, 0.97))
    clod.done(col, shade=lambda c: 0.8)

    # roof over the middle bay
    rx0, rx1 = POST_X[1], POST_X[2]
    for x in (rx0, rx1):
        for y, h in ((BACK + .13, 0.9), (FRONT - .13, 0.8)):
            wood.board((x + (.02 if x == rx0 else -.02), y, h / 2 + .03), (0.085, 0.085, h - .06), rot=(0, 0, RND.uniform(-.1, .1)), bevel=.018, wobble=.012)
    slope = math.atan2(0.1, FRONT - BACK - .26)
    for x in (rx0, rx1):
        wood.stick((x, BACK - .02, 0.9), (x, FRONT - .02, 0.79), 0.065)
    roof = Part("Roof", f["roof"])
    left, right = rx0 - .1, rx1 + .1
    yb, yf = BACK - .06, FRONT + .0
    if f["roof"].startswith("Thatched"):
        rows, teeth = 4, 15
        top = lambda y: 0.935 - math.tan(slope) * (y - yb)
        for r in range(rows):                                    # front row first, each row overlaps the one below it
            y1 = yf - (yf - yb) * r / rows
            y0 = y1 - (yf - yb) / rows - .05
            y0 = max(y0, yb)
            lift = 0.012 + 0.012 * (r % 2)
            v1, v0 = 1 - r * 0.25 - 0.01, 1 - (r + 1) * 0.25 + 0.015
            for t in range(teeth):
                xa, xb = left + (right - left) * t / teeth, left + (right - left) * (t + 1) / teeth
                ua, ub = 0.02 + 0.96 * t / teeth, 0.02 + 0.96 * (t + 1) / teeth
                xm, um = (xa + xb) / 2 + RND.uniform(-.015, .015), (ua + ub) / 2
                j = RND.uniform(.03, .07)
                a, b = Vector((xa, y0, top(y0) + lift)), Vector((xb, y0, top(y0) + lift))
                c, d = Vector((xb, y1, top(y1) + lift + .02)), Vector((xa, y1, top(y1) + lift + .02))
                tip = Vector((xm, y1 + j, top(y1) - .012))
                roof.quad([a, b, c, d], [(ua, v1), (ub, v1), (ub, v0 + .03), (ua, v0 + .03)])
                roof.quad([d, c, tip], [(ua, v0 + .03), (ub, v0 + .03), (um, v0)])
                dn = Vector((0, -.02, -.05))
                roof.quad([d + dn, tip, c + dn], [(ua, v0 + .03), (um, v0), (ub, v0 + .03)])
        z = lambda y, k: top(y) - k
        c4 = [(left, yb), (right, yb), (right, yf), (left, yf)]
        roof.quad([(x, y, z(y, .035)) for x, y in c4[::-1]], [(.02, .52), (.98, .52), (.98, .73), (.02, .73)])   # underside
        for (xa, ya), (xb, yb2) in ((c4[0], c4[3]), (c4[2], c4[1]), (c4[1], c4[0])):                                # edges
            roof.quad([(xa, ya, z(ya, .035)), (xb, yb2, z(yb2, .035)), (xb, yb2, z(yb2, -.03)), (xa, ya, z(ya, -.03))],
                      [(.02, .51), (.98, .51), (.98, .56), (.02, .56)])
        for y in (yb + .3, yf - .33):                            # sticks holding the straw down
            wood.stick((left - .03, y, top(y) + .043), (right + .03, y + .04, top(y) + .043), .026)
        for x, tilt in ((left + .2, .1), (left + .68, -.12), (right - .22, .09)):
            wood.stick((x, yb + .12, top(yb + .12) + .05), (x + tilt, yf - .12, top(yf - .12) + .05), .022)
    else:
        for i in range(8):
            x = left + (right - left) * (i + .5) / 8
            roof.board((x, (yb + yf) / 2, 0.875 + .012 * (i % 2)), ((right - left) / 8 + .012, yf - yb, .035),
                       rot=(-slope, 0, RND.uniform(-.012, .012)), bevel=.008, region=((i + .06) / 8, .02, (i + .94) / 8, .98))
        for y in (yb + .2, yf - .2):
            metal.board((-1.5, y, 0.915 - math.tan(slope) * (y - (yb + yf) / 2)), (right - left, .05, .02), rot=(-slope, 0, 0), bevel=.005, wobble=0, region=PLAIN)
    roof.done(col, shade=lambda c: 0.8 if c.z < .8 else 1)

    # berry crate and fork at the left, water barrel at the right
    cx, cy = crate
    for z in (0.1, 0.165, 0.23):
        for dy in (-.13, .13):
            board.board((cx, cy + dy, z), (.4, .025, .055), bevel=.006, wobble=.003)
        for dx in (-.19, .19):
            board.board((cx + dx, cy, z), (.025, .24, .055), bevel=.006, wobble=.003)
    board.board((cx, cy, .19), (.36, .24, .03), bevel=0)
    foot, top_ = Vector((-.3, -.36, .1)), Vector((-.26, -.6, .74))
    wood.stick(foot + (top_ - foot) * .28, top_, .042)
    ax = (top_ - foot).normalized()
    neck = foot + (top_ - foot) * .3
    metal.stick(neck + Vector((-.085, 0, 0)), neck + Vector((.085, 0, 0)), .03, region=PLAIN)
    for o in (-.075, 0, .075):
        metal.stick(neck + Vector((o, 0, 0)), neck + Vector((o * 1.15, .03, 0)) - ax * .17, .022, region=PLAIN)

    bx, by, br, bh, seg = -2.68, -.3, .19, .4, 12
    prof = [(0, .86), (.3, 1.04), (.7, 1.04), (1, .88)]
    ring = lambda t, k, r=1: Vector((bx + br * k * r * math.cos(t), by + br * k * r * math.sin(t), 0))
    for s in range(seg):
        a, b = math.tau * s / seg, math.tau * (s + 1) / seg
        u0, u1 = (s % 8 + .08) / 16, (s % 8 + .92) / 16
        for (h0, k0), (h1, k1) in zip(prof, prof[1:]):
            wood.quad([ring(a, k0) + Vector((0, 0, .06 + h0 * bh)), ring(b, k0) + Vector((0, 0, .06 + h0 * bh)),
                       ring(b, k1) + Vector((0, 0, .06 + h1 * bh)), ring(a, k1) + Vector((0, 0, .06 + h1 * bh))],
                      [(u0, .02 + .46 * h0), (u1, .02 + .46 * h0), (u1, .02 + .46 * h1), (u0, .02 + .46 * h1)])
        zt = Vector((0, 0, .06 + bh))
        wood.quad([ring(a, .88) + zt, ring(b, .88) + zt, ring(b, .74) + zt, ring(a, .74) + zt], [(u0, .1), (u1, .1), (u1, .13), (u0, .13)])
        zi = Vector((0, 0, .06 + bh - .06))
        wood.quad([ring(a, .74) + zt, ring(b, .74) + zt, ring(b, .74) + zi, ring(a, .74) + zi], [(u0, .13), (u1, .13), (u1, .2), (u0, .2)])
        for h, k in ((.2, 1.01), (.8, 1.0)):
            z0, z1 = Vector((0, 0, .06 + (h - .055) * bh)), Vector((0, 0, .06 + (h + .055) * bh))
            k += .035
            metal.quad([ring(a, k) + z0, ring(b, k) + z0, ring(b, k) + z1, ring(a, k) + z1], [(.05, .6), (.12, .6), (.12, .65), (.05, .65)])
            metal.quad([ring(a, k) + z1, ring(b, k) + z1, ring(b, .95) + z1, ring(a, .95) + z1], [(.05, .6), (.12, .6), (.12, .62), (.05, .62)])
    water = Part("BarrelWater", f["water"])
    water.quad([ring(math.tau * s / seg, .75) + Vector((0, 0, .06 + bh - .05)) for s in range(seg)],
               [(.5 + .4 * math.cos(math.tau * s / seg), .5 + .4 * math.sin(math.tau * s / seg)) for s in range(seg)])
    water.done(col, shade=lambda c: 1)

    for part in (wood, board, metal, rope):
        part.done(col)
    slot("Entrance", (-1.5, -0.3, 0.065), col)


def construction(f, col):
    RND.seed(4)
    wood, board = Part("Frame", f["wood"]), Part("Stack", f["board"])
    for y in (-1.95, -0.56):
        wood.board((-1.5, y, 0.05), (2.96, 0.09, 0.1), bevel=0.02)
    for x in POST_X:
        for y in (BACK, FRONT):
            wood.board((x, y, .24), (0.135, 0.135, .48), rot=(0, 0, RND.uniform(-.08, .08)), bevel=0.022, wobble=0.01)
    for i in range(2):
        board.board((-1.5, BACK, .15 + i * .12), (2.7, .05, .11), bevel=.012)
    for i in range(6):
        board.board((-1.5 + RND.uniform(-.03, .03), -.36 + (i % 3) * .13, .03 + (i // 3) * .045), (.85, .11, .035), rot=(0, 0, RND.uniform(-.05, .05)))
    wood.done(col)
    board.done(col)


reset_scene()
root = new_collection("CompostHeap", bpy.context.scene.collection)
cols = []
for faction, mats in FACTIONS.items():
    for suffix, fn in (("Model", heap), ("ConstructionStage0.Model", construction)):
        c = new_collection(f"CompostHeap.{faction}.{suffix}", root)
        fn(mats, c)
        cols.append(c)
        co = [v.co for o in c.objects if o.type == "MESH" for v in o.data.vertices]
        tris = sum(len(p.vertices) - 2 for o in c.objects if o.type == "MESH" for p in o.data.polygons)
        print("SIZE", c.name, "tris", tris, "x", round(min(v.x for v in co), 2), round(max(v.x for v in co), 2), "y", round(min(v.y for v in co), 2),
              round(max(v.y for v in co), 2), "z", round(min(v.z for v in co), 2), round(max(v.z for v in co), 2))
export(cols, OUT, "CompostHeap.blend")

if PREVIEW:
    os.makedirs(PREVIEW, exist_ok=True)
    cam = setup_preview((-1.5, -1.0), ground_size=5)
    bpy.context.scene.view_settings.view_transform = "Standard"
    bpy.context.scene.eevee.taa_render_samples = 32
    shots = [("heap_folktails", (0.3, 2.6, 2.5), "Folktails.Model"), ("heap_ironteeth", (0.3, 2.6, 2.5), "IronTeeth.Model"),
             ("heap_folktails_side", (-4.6, 1.5, 2.0), "Folktails.Model"), ("heap_construction", (0.3, 2.6, 2.5), "Folktails.ConstructionStage0.Model")]
    for name, pos, which in shots:
        shoot(cam, os.path.join(PREVIEW, name + ".png"), pos, (-1.5, -0.95, 0.35), cols, {"CompostHeap." + which})
