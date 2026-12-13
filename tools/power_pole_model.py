# Builds the Power Pole pole (1x1 tile, 2 blocks high) in Timberborn's model conventions,
# exports .timbermesh for each faction and renders preview images.
# Run: blender.exe -b --factory-startup --python power_pole_model.py -- <out dir> [<preview dir>]
#
# Conventions copied from TimberbornExampleModels.blend:
#   footprint x in [-1, 0], y in [-1, 0], z up, 1 unit = 1 tile; the entrance/front is the y=0 side.
#   Collections: "<Name>.<Faction>.Model" and "<Name>.<Faction>.ConstructionStage0.Model".
#   Material names must equal the game's material names (MaterialCollection.*.blueprint.json).
import math
import os
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector

args = sys.argv[sys.argv.index("--") + 1:]
OUT = args[0]
PREVIEW = args[1] if len(args) > 1 else None
CX, CY = -0.5, -0.5  # tile centre

FACTIONS = {
    "Folktails": {
        "post": "BaseWood_LightBrown.Folktails",
        "beam": "BaseWood_Brown.Folktails",
        "box": "IrregularPlanks_Brown.Folktails",
        "metal": "BaseMetal.Folktails",
        "paint": "PaintedMetal.Folktails",
    },
    "IronTeeth": {
        "post": "BaseWood_Grey.IronTeeth",
        "beam": "BaseWood_DarkBrown.IronTeeth",
        "box": "IrregularPlanks_DarkBrown.IronTeeth",
        "metal": "BaseMetal.IronTeeth",
        "paint": "PaintedMetal.IronTeeth",
    },
}
CABLE = "ZiplineCable"   # common material: the zipline's cable
DIRT = "Dirt"            # common material used by construction sites

# Approximate colours for the preview render only (the game uses its own textures).
PREVIEW_COLOURS = {
    "BaseWood_LightBrown": (0.55, 0.38, 0.22), "BaseWood_Brown": (0.36, 0.22, 0.12),
    "IrregularPlanks_Brown": (0.42, 0.27, 0.15), "BaseMetal": (0.45, 0.45, 0.47),
    "PaintedMetal": (0.62, 0.16, 0.10), "BaseWood_Grey": (0.40, 0.38, 0.36),
    "BaseWood_DarkBrown": (0.24, 0.15, 0.09), "IrregularPlanks_DarkBrown": (0.28, 0.18, 0.11),
    "ZiplineCable": (0.08, 0.07, 0.06), "Dirt": (0.26, 0.18, 0.11),
}


def material(name):
    mat = bpy.data.materials.get(name)
    if mat is None:
        mat = bpy.data.materials.new(name)
        key = name.split(".")[0]
        rgb = PREVIEW_COLOURS.get(key, (0.6, 0.6, 0.6))
        mat.diffuse_color = (*rgb, 1.0)
        mat.use_nodes = True
        bsdf = mat.node_tree.nodes.get("Principled BSDF")
        if bsdf:
            bsdf.inputs["Base Color"].default_value = (*rgb, 1.0)
            bsdf.inputs["Roughness"].default_value = 0.35 if key in ("BaseMetal", "PaintedMetal") else 0.85
            bsdf.inputs["Metallic"].default_value = 0.8 if key == "BaseMetal" else 0.0
    return mat


def box_uv_and_colour(bm, uv_scale=1.0, ao_height=0.25):
    """Box-projected UVs (1 unit = uv_scale) and a soft ground-contact darkening in 'Col'."""
    uv = bm.loops.layers.uv.verify()
    col = bm.loops.layers.float_color.new("Col") if "Col" not in bm.loops.layers.float_color else bm.loops.layers.float_color["Col"]
    for face in bm.faces:
        n = face.normal
        ax = max(range(3), key=lambda i: abs(n[i]))
        for loop in face.loops:
            co = loop.vert.co
            if ax == 0:
                u, v = co.y, co.z
            elif ax == 1:
                u, v = co.x, co.z
            else:
                u, v = co.x, co.y
            loop[uv].uv = (u * uv_scale, v * uv_scale)
            shade = 0.72 + 0.28 * min(1.0, max(0.0, co.z / ao_height))
            loop[col] = (shade, shade, shade, 1.0)
        # The game's texture atlas: UVs outside 0..1 sample other textures (black, straw...). Keep each face inside.
        us = [l[uv].uv[0] for l in face.loops]
        vs = [l[uv].uv[1] for l in face.loops]
        u0, v0 = min(us), min(vs)
        k = min(1.0, 0.94 / max(max(us) - u0, max(vs) - v0, 1e-6))
        for l in face.loops:
            uu, vv = l[uv].uv
            l[uv].uv = (0.03 + (uu - u0) * k, 0.03 + (vv - v0) * k)


def add_object(name, bm, mat_names, collection, uv_scale=1.0, smooth=False):
    box_uv_and_colour(bm, uv_scale)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    for m in mat_names:
        mesh.materials.append(material(m))
    if smooth:
        mesh.shade_smooth()
    obj = bpy.data.objects.new(name, mesh)
    collection.objects.link(obj)
    return obj


def cuboid(bm, centre, size, rot_z=0.0, mat_index=0):
    m = Matrix.Translation(Vector(centre)) @ Matrix.Rotation(rot_z, 4, "Z") @ Matrix.Diagonal((*size, 1.0))
    res = bmesh.ops.create_cube(bm, size=1.0, matrix=m)
    for v in res["verts"]:
        for f in v.link_faces:
            f.material_index = mat_index


def cylinder(bm, centre, radius, depth, segments=10, axis="Z", radius2=None, mat_index=0):
    rot = {"Z": Matrix.Identity(4), "X": Matrix.Rotation(math.pi / 2, 4, "Y"), "Y": Matrix.Rotation(math.pi / 2, 4, "X")}[axis]
    m = Matrix.Translation(Vector(centre)) @ rot
    res = bmesh.ops.create_cone(bm, cap_ends=True, segments=segments, radius1=radius,
                                radius2=radius if radius2 is None else radius2, depth=depth, matrix=m)
    for v in res["verts"]:
        for f in v.link_faces:
            f.material_index = mat_index


def gear(bm, centre, radius, thickness, teeth=10, axis="Y", mat_index=0):
    cylinder(bm, centre, radius, thickness, segments=teeth * 2, axis=axis, mat_index=mat_index)
    for i in range(teeth):
        a = 2 * math.pi * i / teeth
        off = Vector((math.cos(a), 0, math.sin(a))) if axis == "Y" else Vector((0, math.cos(a), math.sin(a)))
        c = Vector(centre) + off * (radius + 0.02)
        size = (0.045, thickness, 0.045) if axis == "Y" else (thickness, 0.045, 0.045)
        m = Matrix.Translation(c) @ Matrix.Rotation(-a if axis == "Y" else a, 4, "Y" if axis == "Y" else "X") @ Matrix.Diagonal((*size, 1.0))
        res = bmesh.ops.create_cube(bm, size=1.0, matrix=m)
        for v in res["verts"]:
            for f in v.link_faces:
                f.material_index = mat_index


def cable(bm, start, end, sag, radius=0.012, steps=10, mat_index=0):
    s, e = Vector(start), Vector(end)
    pts = []
    for i in range(steps + 1):
        t = i / steps
        p = s.lerp(e, t)
        p.z -= sag * 4 * t * (1 - t)
        pts.append(p)
    for a, b in zip(pts, pts[1:]):
        d = b - a
        mid = (a + b) / 2
        q = d.to_track_quat("Z", "Y")
        m = Matrix.Translation(mid) @ q.to_matrix().to_4x4()
        res = bmesh.ops.create_cone(bm, cap_ends=False, segments=5, radius1=radius, radius2=radius, depth=d.length * 1.08, matrix=m)
        for v in res["verts"]:
            for f in v.link_faces:
                f.material_index = mat_index


def build_finished(faction, mats, collection):
    # Base: a low plank platform with a gearbox where the shafts connect.
    bm = bmesh.new()
    # No plank plate under it any more: the gearbox stands straight on the ground (grass, dirt...).
    cuboid(bm, (CX, CY, 0.04), (0.56, 0.56, 0.08))
    cuboid(bm, (CX, CY, 0.25), (0.52, 0.52, 0.34), mat_index=1)
    add_object("Base", bm, [mats["beam"], mats["box"]], collection)

    bm = bmesh.new()   # metal bands around the gearbox and the gear wheel facing the front
    cuboid(bm, (CX, CY, 0.14), (0.54, 0.54, 0.04))
    cuboid(bm, (CX, CY, 0.36), (0.54, 0.54, 0.04))
    gear(bm, (CX, CY + 0.28, 0.25), 0.11, 0.04, teeth=8, axis="Y")
    cylinder(bm, (CX, CY + 0.31, 0.25), 0.03, 0.06, segments=8, axis="Y")
    for sx, sy in ((-1, 0), (1, 0), (0, -1)):  # shaft stubs on the other three sides
        if sx:
            cylinder(bm, (CX + sx * 0.3, CY, 0.25), 0.045, 0.1, segments=8, axis="X")
        else:
            cylinder(bm, (CX, CY + sy * 0.3, 0.25), 0.045, 0.1, segments=8, axis="Y")
    add_object("GearboxMetal", bm, [mats["metal"]], collection)

    # The pole: a slightly tapered log.
    bm = bmesh.new()
    cylinder(bm, (CX, CY, 1.08), 0.085, 1.5, segments=10, radius2=0.07)
    add_object("Pole", bm, [mats["post"]], collection, uv_scale=0.6, smooth=True)

    # Crossbar with braces, insulators and a copper coil on the pole.
    bm = bmesh.new()
    cuboid(bm, (CX, CY, 1.66), (0.8, 0.1, 0.08))
    for sx in (-1, 1):
        m = Matrix.Translation(Vector((CX + sx * 0.14, CY, 1.53))) @ Matrix.Rotation(sx * math.radians(50), 4, "Y") @ Matrix.Diagonal((0.04, 0.05, 0.3, 1.0))
        bmesh.ops.create_cube(bm, size=1.0, matrix=m)
    add_object("Crossbar", bm, [mats["beam"]], collection)

    bm = bmesh.new()
    for x in (-0.33, 0.0, 0.33):
        cylinder(bm, (CX + x, CY, 1.75), 0.035, 0.1, segments=8, radius2=0.025)
        cylinder(bm, (CX + x, CY, 1.80), 0.045, 0.02, segments=8)
    cylinder(bm, (CX, CY, 0.62), 0.12, 0.14, segments=12)            # coil
    cylinder(bm, (CX, CY, 0.70), 0.14, 0.02, segments=12)
    cylinder(bm, (CX, CY, 0.54), 0.14, 0.02, segments=12)
    add_object("Insulators", bm, [mats["paint"]], collection)

    bm = bmesh.new()   # cap on top of the pole
    cylinder(bm, (CX, CY, 1.86), 0.1, 0.04, segments=10)
    cylinder(bm, (CX, CY, 1.9), 0.05, 0.05, segments=10, radius2=0.01)
    add_object("Cap", bm, [mats["metal"]], collection)

    # Road connection at the front (y=0 side, where the road is): the cables come down into a
    # small junction box; from there an armoured conduit bends into the ground and a low,
    # freshly filled cable trench runs out under the road.
    JX, JY = CX, -0.1
    bm = bmesh.new()
    cuboid(bm, (JX, JY, 0.11), (0.22, 0.12, 0.16))
    add_object("JunctionBox", bm, [mats["box"]], collection)

    bm = bmesh.new()
    cuboid(bm, (JX, JY, 0.205), (0.26, 0.15, 0.03))               # metal lid
    cuboid(bm, (JX - 0.112, JY, 0.11), (0.012, 0.13, 0.17))        # corner bands
    cuboid(bm, (JX + 0.112, JY, 0.11), (0.012, 0.13, 0.17))
    # Conduit: out of the box front and straight down into the ground.
    cylinder(bm, (JX, JY + 0.08, 0.075), 0.03, 0.06, segments=8, axis="Y")
    cylinder(bm, (JX, JY + 0.11, 0.04), 0.03, 0.1, segments=8)
    add_object("ConduitMetal", bm, [mats["metal"]], collection)

    bm = bmesh.new()
    cuboid(bm, (JX, JY + 0.062, 0.12), (0.1, 0.005, 0.06))           # warning plate on the box
    cylinder(bm, (JX, JY + 0.11, 0.03), 0.042, 0.025, segments=10)   # red collar where the pipe enters the ground
    cylinder(bm, (JX, JY + 0.11, 0.004), 0.08, 0.008, segments=14)   # red marker plate on the ground
    add_object("BoxPlate", bm, [mats["paint"]], collection)

    # A lightning warning sign on the pole, facing the road.
    bm = bmesh.new()
    m = Matrix.Translation(Vector((CX, CY + 0.09, 1.15))) @ Matrix.Rotation(math.radians(45), 4, "Y") @ Matrix.Diagonal((0.14, 0.01, 0.14, 1.0))
    bmesh.ops.create_cube(bm, size=1.0, matrix=m)
    add_object("Sign", bm, [mats["paint"]], collection)
    bm = bmesh.new()
    for (x0, z0), (x1, z1) in (((0.025, 0.045), (-0.012, 0.0)), ((-0.012, 0.0), (0.012, 0.0)), ((0.012, 0.0), (-0.025, -0.045))):
        a, b = Vector((CX + x0, CY + 0.098, 1.15 + z0)), Vector((CX + x1, CY + 0.098, 1.15 + z1))
        d = b - a
        mm = Matrix.Translation((a + b) / 2) @ d.to_track_quat("Z", "Y").to_matrix().to_4x4() @ Matrix.Diagonal((0.012, 0.004, d.length + 0.01, 1.0))
        bmesh.ops.create_cube(bm, size=1.0, matrix=mm)
    add_object("SignBolt", bm, [mats["metal"]], collection)

    # Cables: from the outer insulators down into the junction box,
    # and from the middle insulator down the pole to the coil.
    bm = bmesh.new()
    cable(bm, (CX - 0.33, CY, 1.78), (JX - 0.07, JY, 0.21), 0.05)
    cable(bm, (CX + 0.33, CY, 1.78), (JX + 0.07, JY, 0.21), 0.05)
    cable(bm, (CX, CY, 1.78), (CX + 0.09, CY + 0.06, 0.70), 0.0)
    add_object("Cables", bm, [CABLE], collection)


def build_construction(faction, mats, collection):
    # The dirt patch comes from the game's ConstructionBase1x1, nested in the blueprint.
    bm = bmesh.new()
    cuboid(bm, (CX, CY, 0.04), (0.86, 0.86, 0.08))
    cylinder(bm, (CX, CY, 0.4), 0.085, 0.65, segments=10)
    for sx in (-1, 1):
        m = Matrix.Translation(Vector((CX + sx * 0.25, CY + 0.25, 0.35))) @ Matrix.Rotation(sx * math.radians(25), 4, "Y") @ Matrix.Diagonal((0.04, 0.04, 0.6, 1.0))
        bmesh.ops.create_cube(bm, size=1.0, matrix=m)
    add_object("Scaffold", bm, [mats["beam"]], collection)


def new_collection(name, parent):
    col = bpy.data.collections.new(name)
    parent.children.link(col)
    return col


for obj in list(bpy.data.objects):
    bpy.data.objects.remove(obj)
scene = bpy.context.scene
root = new_collection("PowerPole", scene.collection)
collections = {}
for faction, mats in FACTIONS.items():
    fin = new_collection(f"PowerPole.{faction}.Model", root)
    con = new_collection(f"PowerPole.{faction}.ConstructionStage0.Model", root)
    build_finished(faction, mats, fin)
    build_construction(faction, mats, con)
    collections[faction] = (fin, con)

os.makedirs(OUT, exist_ok=True)
from timbermesh_blender_plugin import timbermesh_exporter
settings = timbermesh_exporter.ExportSettings(bpy.context, True, True, False)
for faction, (fin, con) in collections.items():
    for col in (fin, con):
        path = os.path.join(OUT, col.name + ".timbermesh")
        timbermesh_exporter.Exporter.export_collection(col, path, settings)
        print("EXPORTED", path)
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, "PowerPole.blend"))

if PREVIEW:
    os.makedirs(PREVIEW, exist_ok=True)
    scene.render.engine = "BLENDER_EEVEE"
    scene.render.resolution_x, scene.render.resolution_y = 900, 900
    scene.render.film_transparent = False
    world = bpy.data.worlds.new("Sky")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs[0].default_value = (0.62, 0.72, 0.82, 1)
    world.node_tree.nodes["Background"].inputs[1].default_value = 0.9
    scene.world = world
    # ground with a road tile in front of the relay
    bm = bmesh.new()
    bmesh.ops.create_grid(bm, x_segments=1, y_segments=1, size=2.5, matrix=Matrix.Translation((CX, CY, -0.001)))
    ground = bpy.data.meshes.new("Ground"); bm.to_mesh(ground); bm.free()
    ground.materials.append(material("PreviewGrass"))
    bpy.data.materials["PreviewGrass"].node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.25, 0.4, 0.15, 1)
    g = bpy.data.objects.new("Ground", ground); scene.collection.objects.link(g)
    bm = bmesh.new()
    bmesh.ops.create_grid(bm, x_segments=1, y_segments=1, size=0.5, matrix=Matrix.Translation((CX, 0.5, 0.0005)) @ Matrix.Diagonal((3, 1, 1, 1)))
    road = bpy.data.meshes.new("Road"); bm.to_mesh(road); bm.free()
    road.materials.append(material("PreviewRoad"))
    bpy.data.materials["PreviewRoad"].node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.55, 0.45, 0.32, 1)
    r = bpy.data.objects.new("Road", road); scene.collection.objects.link(r)

    sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", "SUN"))
    sun.data.energy = 3.5
    sun.rotation_euler = (math.radians(50), 0, math.radians(35))
    scene.collection.objects.link(sun)
    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam"))
    cam.data.lens = 50
    scene.collection.objects.link(cam)
    scene.camera = cam
    target = Vector((CX, CY, 0.9))

    def shoot(name, pos, visible):
        for f, (fin, con) in collections.items():
            for col in (fin, con):
                col.hide_render = col.name not in visible
        cam.location = Vector(pos)
        cam.rotation_euler = (target - cam.location).to_track_quat("-Z", "Y").to_euler()
        scene.render.filepath = os.path.join(PREVIEW, name + ".png")
        bpy.ops.render.render(write_still=True)
        print("RENDERED", scene.render.filepath)

    shoot("powerpole_folktails_front", (CX + 2.2, 3.4, 2.2), {"PowerPole.Folktails.Model"})
    shoot("powerpole_folktails_back", (CX - 2.6, CY - 3.0, 2.0), {"PowerPole.Folktails.Model"})
    shoot("powerpole_ironteeth_front", (CX + 2.2, 3.4, 2.2), {"PowerPole.IronTeeth.Model"})
    target = Vector((CX, -0.15, 0.15))
    shoot("powerpole_road_connection", (CX + 0.9, 1.3, 0.75), {"PowerPole.Folktails.Model"})
    target = Vector((CX, CY, 0.9))
    shoot("powerpole_construction", (CX + 2.0, 2.6, 1.6), {"PowerPole.Folktails.ConstructionStage0.Model"})
