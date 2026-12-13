# Forest Compost models: Compost Heap (3x2) and Compost Spreader (1x1), both factions.
# Run: blender.exe -b --python compost_model.py -- <out dir> [<preview dir>]
# Conventions: see power_pole_model.py. Footprint x in [-W, 0], y in [-D, 0], front (entrance) at y=0.
import math
import os
import random
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bmesh  # noqa: E402
import bpy  # noqa: E402
from mathutils import Matrix, Vector  # noqa: E402
from tbmodel import (add_object, ball, beam, blob, cuboid, cylinder, export, new_collection,  # noqa: E402
                     reset_scene, setup_preview, shoot, slot)

args = sys.argv[sys.argv.index("--") + 1:]
OUT = args[0]
PREVIEW = args[1] if len(args) > 1 else None

FACTIONS = {
    "Folktails": {"wood": "BaseWood_Brown.Folktails", "light": "BaseWood_LightBrown.Folktails",
                  "planks": "IrregularPlanks_Brown.Folktails", "roof": "IrregularPlanks_LightBrown.Folktails",
                  "metal": "BaseMetal.Folktails", "white": "Plaster_White.Folktails", "water": "Water"},
    "IronTeeth": {"wood": "BaseWood_DarkBrown.IronTeeth", "light": "BaseWood_Grey.IronTeeth",
                  "planks": "IrregularPlanks_DarkBrown.IronTeeth", "roof": "RoofPlanks.IronTeeth",
                  "metal": "BaseMetal.IronTeeth", "white": "Plaster_White.IronTeeth", "water": "BreedingWater"},
}
COMPOST = "Dirt"         # common material: the dark soil of construction sites and fields
DIRT_PIN = (0.5, 0.97)   # Dirt's UV is its dirt/grass mask (v=1 all dirt, v=0 grass): pin to full dirt
LEAVES = "Ivy"           # common material, green leaves
BERRIES = "Blueberry"    # common material of the blueberry bush
WATER_COLOUR = (0.22, 0.42, 0.68)   # water in the barrel and bucket: white plaster tinted blue, like the berries
BERRY = (0.16, 0.2, 0.55)
LEAF = (0.42, 0.55, 0.2)
LEAF_DRY = (0.62, 0.45, 0.18)
BURLAP = (0.7, 0.58, 0.4)


def plank_wall(bm, x0, x1, y0, y1, z0, height, boards=3, gap=0.025):
    """Horizontal boards between two points on the ground plane (axis-aligned)."""
    h = (height - gap * (boards - 1)) / boards
    for i in range(boards):
        z = z0 + i * (h + gap) + h / 2
        if abs(y1 - y0) < 1e-6:
            cuboid(bm, ((x0 + x1) / 2, y0, z), (abs(x1 - x0), 0.05, h))
        else:
            cuboid(bm, (x0, (y0 + y1) / 2, z), (0.05, abs(y1 - y0), h))


def open_tub(bm, centre, r_bottom, r_top, height, wall=0.025, segments=14):
    """An open-topped barrel/bucket: outer wall, inner wall facing inwards, bottom and rim."""
    cx, cy, z0 = centre
    m = Matrix.Translation(Vector((cx, cy, z0 + height / 2)))
    bmesh.ops.create_cone(bm, cap_ends=False, segments=segments, radius1=r_bottom, radius2=r_top, depth=height, matrix=m)
    inner = bmesh.ops.create_cone(bm, cap_ends=False, segments=segments, radius1=r_bottom - wall, radius2=r_top - wall, depth=height, matrix=m)
    bmesh.ops.reverse_faces(bm, faces=list({f for v in inner["verts"] for f in v.link_faces}))
    bmesh.ops.create_circle(bm, cap_ends=True, segments=segments, radius=r_bottom, matrix=Matrix.Translation(Vector((cx, cy, z0 + 0.01))))


def pitchfork(bm_wood, bm_metal, foot, top):
    beam(bm_wood, foot, top, 0.035)
    fx, fy, fz = top
    dx, dy = top[0] - foot[0], top[1] - foot[1]
    # tines at the top end, pointing up
    for o in (-0.05, 0.0, 0.05):
        beam(bm_metal, (fx + o, fy, fz), (fx + o + dx * 0.15, fy + dy * 0.15, fz + 0.18), 0.015)
    beam(bm_metal, (fx - 0.06, fy, fz), (fx + 0.06, fy, fz), 0.02)


# ---------------------------------------------------------------- Compost Heap 3x2
def heap_finished(f, col):
    rnd = random.Random(3)
    bm = bmesh.new()   # posts and floor beams of the three bins along the back
    for x in (-2.95, -2.0, -1.05, -0.1):
        for y in (-1.92, -0.95):
            cuboid(bm, (x, y, 0.32), (0.08, 0.08, 0.64))
    add_object("BinPosts", bm, [f["wood"]], col)

    bm = bmesh.new()   # back wall, dividers and low front boards
    plank_wall(bm, -2.95, -0.1, -1.92, -1.92, 0.02, 0.58, boards=4)
    for x in (-2.95, -2.0, -1.05, -0.1):
        plank_wall(bm, x, x, -1.92, -0.95, 0.02, 0.5, boards=3)
    for x0, x1 in ((-2.95, -2.0), (-2.0, -1.05), (-1.05, -0.1)):
        plank_wall(bm, x0, x1, -0.95, -0.95, 0.02, 0.2, boards=1)
    add_object("BinWalls", bm, [f["planks"]], col)

    # compost: fresh (left), half done (middle), finished (right, highest)
    mounds = [((-2.48, -1.43, 0.12), (0.8, 0.85, 0.42)),
              ((-1.53, -1.43, 0.14), (0.82, 0.85, 0.55)),
              ((-0.58, -1.43, 0.16), (0.84, 0.88, 0.7))]
    bm = bmesh.new()
    for centre, size in mounds:
        blob(bm, centre, size)
    add_object("Compost", bm, [COMPOST], col, smooth=True, uv_pin=DIRT_PIN)

    def on_mound(i, dx, dy):
        """A point on the surface of mound i, dx/dy from its centre, and the surface tilt there."""
        (cx, cy, cz), (sx, sy, sz) = mounds[i]
        hx, hy, hz = sx / 2, sy / 2, sz / 2
        k = max(0.0, 1 - (dx / hx) ** 2 - (dy / hy) ** 2)
        z = cz + hz * math.sqrt(k)
        # slope of the ellipsoid -> lay the leaf flat on it
        d = max(1e-3, math.sqrt(k))
        tilt_x = math.atan(hz * dy / (hy * hy * d))
        tilt_y = -math.atan(hz * dx / (hx * hx * d))
        return (cx + dx, cy + dy, z - 0.004), (tilt_x, tilt_y)

    def leaves(i, count, spread, size):
        bm = bmesh.new()
        for _ in range(count):
            pos, (tx, ty) = on_mound(i, rnd.uniform(-spread, spread), rnd.uniform(-spread, spread))
            cuboid(bm, pos, size, rot=(tx, ty, rnd.uniform(0, 3.1)))
        return bm

    # leaves and green waste on the fresh bin, a few dry leaves on the middle one

    bm_w, bm_m = bmesh.new(), bmesh.new()   # pitchfork leaning on the middle bin
    # Short, beaver-sized fork pushed into the half-done compost: tines in the heap, handle up.
    (px, py, pz), _ = on_mound(1, 0.14, 0.12)
    grip = (px + 0.1, py + 0.16, pz + 0.45)
    beam(bm_w, (px, py, pz + 0.02), grip, 0.03)
    beam(bm_w, (grip[0] - 0.05, grip[1], grip[2]), (grip[0] + 0.05, grip[1], grip[2]), 0.025)   # T-grip
    beam(bm_m, (px - 0.06, py, pz + 0.02), (px + 0.06, py, pz + 0.02), 0.02)                    # crossbar
    for o in (-0.05, 0.0, 0.05):
        beam(bm_m, (px + o, py, pz + 0.02), (px + o - 0.02, py - 0.03, pz - 0.12), 0.014)       # tines, into the heap
    add_object("ForkHandle", bm_w, [f["light"]], col)
    add_object("ForkTines", bm_m, [f["metal"]], col)

    # Water barrel (front left), open and filled, for the water the recipe uses; a bucket beside it.
    bm = bmesh.new()
    open_tub(bm, (-2.6, -0.42, 0.0), 0.2, 0.22, 0.5)
    open_tub(bm, (-2.28, -0.28, 0.0), 0.08, 0.095, 0.16, wall=0.012, segments=10)
    add_object("Barrel", bm, [f["wood"]], col)
    bm = bmesh.new()
    for z in (0.1, 0.4):
        cylinder(bm, (-2.6, -0.42, z), 0.205 + (z - 0.1) * 0.04 + 0.008, 0.035, segments=14)
    beam(bm, (-2.37, -0.28, 0.17), (-2.19, -0.28, 0.17), 0.012)   # bucket handle
    add_object("BarrelHoops", bm, [f["metal"]], col)
    bm = bmesh.new()
    cylinder(bm, (-2.6, -0.42, 0.44), 0.205, 0.01, segments=14)
    cylinder(bm, (-2.28, -0.28, 0.12), 0.084, 0.01, segments=10)
    add_object("WaterSurface", bm, [f["water"]], col)

    # Crate of stored blueberries (front right) with a few spilled ones.
    bm = bmesh.new()
    cuboid(bm, (-0.5, -0.42, 0.02), (0.46, 0.36, 0.04))
    for dy in (-0.17, 0.17):
        cuboid(bm, (-0.5, -0.42 + dy, 0.12), (0.46, 0.03, 0.2))
    for dx in (-0.22, 0.22):
        cuboid(bm, (-0.5 + dx, -0.42, 0.12), (0.03, 0.36, 0.2))
    cuboid(bm, (-0.95, -0.35, 0.09), (0.36, 0.3, 0.18), rot=(0, 0, 0.3))   # a second, closed crate
    add_object("BerryCrates", bm, [f["planks"]], col)
    bm = bmesh.new()
    for _ in range(46):
        ball(bm, (-0.5 + rnd.uniform(-0.18, 0.18), -0.42 + rnd.uniform(-0.13, 0.13), 0.19 + rnd.uniform(0, 0.05)), 0.035)
    for x, y in ((-0.22, -0.15), (-0.3, -0.1), (-0.78, -0.12)):
        ball(bm, (x, y, 0.03), 0.033)
    add_object("Blueberries", bm, [f["water"]], col, uv_pin=(0.5, 0.5))  # plant material vanished in game; the water material is a solid blue

    # Entrance on the road side: a gate (two posts and a crossbeam) at the front edge, a low
    # fence either side of it closing off the yard, and a plank walkway from the gate to the
    # middle bin, so the road visibly runs into the building like at the game's own buildings.
    bm = bmesh.new()
    for x in (-1.83, -1.17):
        cuboid(bm, (x, -0.05, 0.38), (0.09, 0.09, 0.76))            # gate posts
    cuboid(bm, (-1.5, -0.05, 0.78), (0.82, 0.1, 0.08))               # crossbeam
    for x in (-2.95, -0.05):
        cuboid(bm, (x, -0.05, 0.2), (0.07, 0.07, 0.4))               # corner posts
    for x in (-2.4, -0.6):
        cuboid(bm, (x, -0.05, 0.2), (0.07, 0.07, 0.4))
    add_object("GatePosts", bm, [f["wood"]], col)
    bm = bmesh.new()
    for x0, x1 in ((-2.95, -1.83), (-1.17, -0.05)):                   # low front fence
        for z in (0.14, 0.3):
            cuboid(bm, ((x0 + x1) / 2, -0.05, z), (x1 - x0, 0.035, 0.07))
    for i in range(7):                                               # walkway boards, gate to bin
        y = -0.08 - i * 0.125
        cuboid(bm, (-1.5 + (i % 2) * 0.015, y, 0.015), (0.56, 0.11, 0.03), rot=(0, 0, (i % 3 - 1) * 0.03))
    for x in (-1.76, -1.24):                                         # runners under the boards
        cuboid(bm, (x, -0.46, 0.008), (0.05, 0.86, 0.016))
    add_object("Walkway", bm, [f["light"]], col)
    bm = bmesh.new()                                                 # little sign on the gate: a leaf
    cuboid(bm, (-1.5, -0.002, 0.66), (0.24, 0.025, 0.14))
    add_object("GateSign", bm, [f["planks"]], col)

    slot("Entrance", (-1.5, -0.25, 0.02), col)


def heap_construction(f, col):
    bm = bmesh.new()
    for x in (-2.95, -2.0, -1.05, -0.1):
        for y in (-1.92, -0.95):
            cuboid(bm, (x, y, 0.2), (0.08, 0.08, 0.4))
    plank_wall(bm, -2.95, -0.1, -1.92, -1.92, 0.02, 0.2, boards=1)
    cuboid(bm, (-1.5, -0.5, 0.05), (0.8, 0.25, 0.1), rot=(0, 0, 0.2))   # stack of boards
    add_object("Frame", bm, [f["wood"]], col)


# ---------------------------------------------------------------- Compost Spreader 1x1
def spreader_finished(f, col):
    rnd = random.Random(5)
    bm = bmesh.new()   # lean-to: tall posts at the back, short at the front
    for x in (-0.92, -0.08):
        cuboid(bm, (x, -0.9, 0.56), (0.07, 0.07, 1.12))
        cuboid(bm, (x, -0.12, 0.42), (0.07, 0.07, 0.84))
        beam(bm, (x, -0.9, 1.12), (x, -0.06, 0.86), 0.06)
    add_object("ShedFrame", bm, [f["wood"]], col)
    bm = bmesh.new()
    for i in range(6):   # roof boards, overlapping a little
        t = i / 5
        y = -0.95 + t * 0.92
        z = 1.15 - t * 0.27
        cuboid(bm, (-0.5, y, z), (1.04, 0.2, 0.03), rot=(math.radians(-17), 0, 0))
    plank_wall(bm, -0.92, -0.08, -0.93, -0.93, 0.02, 0.75, boards=4)   # back wall
    add_object("Roof", bm, [f["roof"]], col)

    # Wheelbarrow full of compost: the wheel sits on an axle between the two front ends of
    # the frame rails; the rails run back under the tub to the handles, with legs at the back.
    AX, AY, AZ, R = -0.42, -0.1, 0.13, 0.13          # axle position, wheel radius
    def rail_z(y):                                    # height of the rails along their length
        return AZ + (AY - y) / 0.82 * 0.29
    bm = bmesh.new()
    for side in (-1, 1):
        beam(bm, (AX + side * 0.06, AY, AZ), (AX + side * 0.16, AY - 0.82, AZ + 0.29), 0.035)          # rail + handle
        beam(bm, (AX + side * 0.13, AY - 0.6, rail_z(AY - 0.6)), (AX + side * 0.14, AY - 0.62, 0.0), 0.03)  # leg
        beam(bm, (AX + side * 0.08, AY - 0.12, rail_z(AY - 0.12)), (AX + side * 0.09, AY - 0.18, 0.3), 0.025)  # strut to tub
    # tub resting on the rails
    tz = rail_z(-0.42) + 0.02
    cuboid(bm, (AX, -0.42, tz), (0.34, 0.42, 0.035))
    for side in (-1, 1):
        cuboid(bm, (AX + side * 0.19, -0.42, tz + 0.09), (0.03, 0.46, 0.17), rot=(0, math.radians(side * 12), 0))
    cuboid(bm, (AX, -0.18, tz + 0.09), (0.4, 0.03, 0.17), rot=(math.radians(-20), 0, 0))
    cuboid(bm, (AX, -0.66, tz + 0.09), (0.4, 0.03, 0.17), rot=(math.radians(12), 0, 0))
    add_object("Barrow", bm, [f["wood"]], col)
    bm = bmesh.new()
    cylinder(bm, (AX, AY, AZ), R, 0.05, segments=14, axis="X")      # wheel
    cylinder(bm, (AX, AY, AZ), 0.02, 0.15, segments=6, axis="X")    # axle through the rail ends
    add_object("BarrowWheel", bm, [f["metal"]], col)
    bm = bmesh.new()
    blob(bm, (AX, -0.42, tz + 0.16), (0.38, 0.46, 0.24))
    add_object("BarrowCompost", bm, [COMPOST], col, smooth=True, uv_pin=DIRT_PIN)

    # Sacks of compost along the back wall, and a shovel against a post.
    bm = bmesh.new()
    for x, rz in ((-0.8, 0.2), (-0.8, -0.3)):
        pass
    blob(bm, (-0.8, -0.78, 0.13), (0.2, 0.18, 0.28))
    blob(bm, (-0.8, -0.6, 0.11), (0.19, 0.17, 0.24))
    blob(bm, (-0.15, -0.78, 0.12), (0.18, 0.18, 0.25))
    add_object("Sacks", bm, [f["white"]], col, smooth=True, tint=BURLAP)
    bm_w, bm_m = bmesh.new(), bmesh.new()
    beam(bm_w, (-0.12, -0.32, 0.12), (-0.1, -0.2, 0.85), 0.03)
    cuboid(bm_m, (-0.125, -0.335, 0.08), (0.14, 0.02, 0.16), rot=(math.radians(-10), 0, 0))
    add_object("ShovelHandle", bm_w, [f["light"]], col)
    add_object("ShovelBlade", bm_m, [f["metal"]], col)
    bm = bmesh.new()   # a few leaves on the roof, to tie it to the forest
    for _ in range(8):
        cuboid(bm, (rnd.uniform(-0.9, -0.1), rnd.uniform(-0.85, -0.15), 0.0), (0.07, 0.05, 0.01), rot=(0, 0, rnd.uniform(0, 3.1)))
    for v in bm.verts:   # lift onto the roof slope
        t = (v.co.y + 0.95) / 0.92
        v.co.z += 1.17 - t * 0.27
    add_object("RoofLeaves", bm, [f["white"]], col, tint=LEAF_DRY)

    slot("TowerTop", (-0.78, -0.2, 0.02), col)


def spreader_construction(f, col):
    bm = bmesh.new()
    for x in (-0.92, -0.08):
        cuboid(bm, (x, -0.9, 0.35), (0.07, 0.07, 0.7))
        cuboid(bm, (x, -0.12, 0.25), (0.07, 0.07, 0.5))
    cuboid(bm, (-0.5, -0.5, 0.04), (0.6, 0.3, 0.08), rot=(0, 0, 0.3))
    add_object("Frame", bm, [f["wood"]], col)


reset_scene()
scene = bpy.context.scene
built = {}
for building, fin_fn, con_fn in (("CompostHeap", heap_finished, heap_construction),
                                 ("CompostSpreader", spreader_finished, spreader_construction)):
    root = new_collection(building, scene.collection)
    for faction, mats in FACTIONS.items():
        fin = new_collection(f"{building}.{faction}.Model", root)
        con = new_collection(f"{building}.{faction}.ConstructionStage0.Model", root)
        fin_fn(mats, fin)
        con_fn(mats, con)
        built[(building, faction)] = (fin, con)

all_cols = [c for pair in built.values() for c in pair]
export(all_cols, OUT, "ForestCompost.blend")

if PREVIEW:
    os.makedirs(PREVIEW, exist_ok=True)
    # Place the spreader beside the heap for the previews only (the exported files are unaffected).
    for faction in FACTIONS:
        for c in built[("CompostSpreader", faction)]:
            for o in c.objects:
                o.location.x += 1.6
    cam = setup_preview((-1.0, -1.0), ground_size=4)
    p = lambda name: os.path.join(PREVIEW, name + ".png")
    shoot(cam, p("heap_folktails_front"), (1.2, 3.2, 2.6), (-1.5, -1.0, 0.25), all_cols, {"CompostHeap.Folktails.Model"})
    shoot(cam, p("heap_folktails_closeup"), (-0.2, 1.2, 1.0), (-1.2, -0.6, 0.2), all_cols, {"CompostHeap.Folktails.Model"})
    shoot(cam, p("spreader_folktails_front"), (2.6, 1.6, 1.4), (1.1, -0.5, 0.45), all_cols, {"CompostSpreader.Folktails.Model"})
    shoot(cam, p("both_ironteeth"), (2.4, 3.4, 2.8), (-0.6, -1.0, 0.3), all_cols, {"CompostHeap.IronTeeth.Model", "CompostSpreader.IronTeeth.Model"})
    shoot(cam, p("both_folktails"), (2.4, 3.4, 2.8), (-0.6, -1.0, 0.3), all_cols, {"CompostHeap.Folktails.Model", "CompostSpreader.Folktails.Model"})
