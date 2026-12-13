# Builds the Power Priority Switch (1x1 tile, 1 block high), exports .timbermesh per faction
# and renders previews. Conventions: see power_pole_model.py / tbmodel.py.
# Run: blender.exe -b --factory-startup --python switch_model.py -- <out dir> [<preview dir>]
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bmesh  # noqa: E402
import bpy  # noqa: E402
from tbmodel import (add_object, ball, beam, cuboid, cylinder, export, new_collection,  # noqa: E402
                     reset_scene, setup_preview, shoot)

args = sys.argv[sys.argv.index("--") + 1:]
OUT = args[0]
PREVIEW = args[1] if len(args) > 1 else None
CX, CY = -0.5, -0.5

FACTIONS = {
    "Folktails": {"wood": "BaseWood_Brown.Folktails", "light": "BaseWood_LightBrown.Folktails",
                  "planks": "IrregularPlanks_Brown.Folktails", "metal": "BaseMetal.Folktails",
                  "paint": "PaintedMetal.Folktails", "white": "Plaster_White.Folktails"},
    "IronTeeth": {"wood": "BaseWood_DarkBrown.IronTeeth", "light": "BaseWood_Grey.IronTeeth",
                  "planks": "IrregularPlanks_DarkBrown.IronTeeth", "metal": "BaseMetal.IronTeeth",
                  "paint": "PaintedMetal.IronTeeth", "white": "Plaster_White.IronTeeth"},
}
# Five priority steps on the front, lowest to highest (white plaster, tinted).
STEPS = [(0.45, 0.45, 0.45), (0.55, 0.62, 0.35), (0.5, 0.72, 0.25), (0.85, 0.7, 0.15), (0.85, 0.3, 0.12)]
YELLOW = (0.9, 0.75, 0.1)


def finished(f, col):
    # base plate
    bm = bmesh.new()
    cuboid(bm, (CX, CY, 0.035), (0.78, 0.78, 0.07))
    add_object("Base", bm, [f["planks"]], col)
    # cabinet: wooden box with corner posts and a slanted roof board
    bm = bmesh.new()
    cuboid(bm, (CX, CY - 0.02, 0.33), (0.44, 0.3, 0.5))
    for x in (CX - 0.23, CX + 0.23):
        for y in (CY - 0.18, CY + 0.14):
            cuboid(bm, (x, y, 0.33), (0.05, 0.05, 0.54))
    cuboid(bm, (CX, CY - 0.02, 0.61), (0.54, 0.4, 0.04), rot=(0.18, 0, 0))
    add_object("Cabinet", bm, [f["wood"]], col)
    # metal front panel and bands
    bm = bmesh.new()
    cuboid(bm, (CX, CY + 0.135, 0.34), (0.36, 0.012, 0.4))
    for z in (0.14, 0.54):
        cuboid(bm, (CX, CY - 0.02, z), (0.46, 0.32, 0.025))
    add_object("FrontPanel", bm, [f["metal"]], col)
    # five priority steps, rising left to right as seen from the front (+x is on the left)
    for i, tint in enumerate(STEPS):
        bm = bmesh.new()
        h = 0.05 + i * 0.04
        cuboid(bm, (CX + 0.13 - i * 0.065, CY + 0.145, 0.19 + h / 2), (0.045, 0.012, h))
        add_object(f"Step{i}", bm, [f["white"]], col, tint=tint)
    # pointer above the steps
    bm = bmesh.new()
    beam(bm, (CX - 0.13, CY + 0.15, 0.47), (CX + 0.13, CY + 0.15, 0.47), 0.012)
    add_object("PointerRail", bm, [f["metal"]], col)
    bm = bmesh.new()
    cuboid(bm, (CX - 0.065, CY + 0.158, 0.455), (0.03, 0.012, 0.05))
    add_object("Pointer", bm, [f["paint"]], col)
    # big lever on the right side, with a red knob
    bm = bmesh.new()
    cylinder(bm, (CX + 0.25, CY - 0.02, 0.38), 0.045, 0.04, segments=12, axis="X")
    beam(bm, (CX + 0.27, CY - 0.02, 0.38), (CX + 0.29, CY + 0.12, 0.62), 0.03)
    add_object("Lever", bm, [f["metal"]], col)
    bm = bmesh.new()
    cylinder(bm, (CX + 0.295, CY + 0.13, 0.64), 0.035, 0.08, segments=10, axis="Z")
    add_object("LeverKnob", bm, [f["paint"]], col)
    # lightning sign on top
    bm = bmesh.new()
    pts = [(-0.03, 0.08), (0.02, 0.02), (-0.005, 0.01), (0.03, -0.06), (-0.025, 0.0), (0.0, 0.005)]
    for a, b in zip(pts, pts[1:]):
        beam(bm, (CX + a[0], CY + 0.03, 0.74 + a[1]), (CX + b[0], CY + 0.03, 0.74 + b[1]), 0.018)
    add_object("Lightning", bm, [f["white"]], col, tint=YELLOW)
    bm = bmesh.new()
    cuboid(bm, (CX, CY + 0.02, 0.74), (0.14, 0.012, 0.2))
    beam(bm, (CX, CY, 0.63), (CX, CY + 0.02, 0.66), 0.02)
    add_object("SignBoard", bm, [f["light"]], col)
    # signal cable from the back into the ground, with the pole's red collar
    bm = bmesh.new()
    # one continuous cable: out of the back wall, a smooth bend, then straight down
    r, yc, zc = 0.11, CY - 0.19, 0.19
    pts = [(CY - 0.16, 0.3), (yc, 0.3)]
    for k in range(1, 9):
        a = math.pi / 2 * (1 - k / 8)
        pts.append((yc - r * math.cos(a), zc + r * math.sin(a)))
    pts.append((yc - r, 0.0))
    for (y0, z0), (y1, z1) in zip(pts, pts[1:]):
        beam(bm, (CX - 0.12, y0, z0), (CX - 0.12, y1, z1), 0.03)
    for y, z in pts[1:-1]:
        ball(bm, (CX - 0.12, y, z), 0.018)
    add_object("Cable", bm, ["ZiplineCable"], col)
    bm = bmesh.new()
    cylinder(bm, (CX - 0.12, CY - 0.3, 0.06), 0.04, 0.035, segments=10)
    add_object("Collar", bm, [f["paint"]], col)


def construction(f, col):
    bm = bmesh.new()
    cuboid(bm, (CX, CY, 0.035), (0.78, 0.78, 0.07))
    add_object("Base", bm, [f["planks"]], col)
    bm = bmesh.new()
    for x in (CX - 0.23, CX + 0.23):
        for y in (CY - 0.18, CY + 0.14):
            cuboid(bm, (x, y, 0.22), (0.05, 0.05, 0.32))
    cuboid(bm, (CX, CY - 0.02, 0.1), (0.44, 0.3, 0.06))
    add_object("Frame", bm, [f["wood"]], col)


reset_scene()
scene = bpy.context.scene
root = new_collection("PowerPrioritySwitch", scene.collection)
cols = {}
for faction, mats in FACTIONS.items():
    fin = new_collection(f"PowerPrioritySwitch.{faction}.Model", root)
    con = new_collection(f"PowerPrioritySwitch.{faction}.ConstructionStage0.Model", root)
    finished(mats, fin)
    construction(mats, con)
    cols[faction] = (fin, con)
all_cols = [c for pair in cols.values() for c in pair]
export(all_cols, OUT, "PowerPrioritySwitch.blend")

if PREVIEW:
    os.makedirs(PREVIEW, exist_ok=True)
    cam = setup_preview((CX, CY), ground_size=2.5)
    p = lambda name: os.path.join(PREVIEW, name + ".png")
    shoot(cam, p("switch_folktails_front"), (CX + 1.2, 1.5, 1.2), (CX, CY, 0.35), all_cols, {"PowerPrioritySwitch.Folktails.Model"})
    shoot(cam, p("switch_folktails_back"), (CX - 1.3, CY - 1.6, 1.1), (CX, CY, 0.3), all_cols, {"PowerPrioritySwitch.Folktails.Model"})
    shoot(cam, p("switch_ironteeth_front"), (CX + 1.2, 1.5, 1.2), (CX, CY, 0.35), all_cols, {"PowerPrioritySwitch.IronTeeth.Model"})
    shoot(cam, p("switch_construction"), (CX + 1.2, 1.5, 1.2), (CX, CY, 0.2), all_cols, {"PowerPrioritySwitch.Folktails.ConstructionStage0.Model"})
