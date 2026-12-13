# Shared helpers for building Timberborn models in Blender (see power_pole_model.py for conventions).
# Footprint: x in [-W, 0], y in [-D, 0], z up; the front/entrance is the y=0 side.
import math
import os

import bmesh
import bpy
from mathutils import Matrix, Vector

PREVIEW_COLOURS = {
    "BaseWood_LightBrown": (0.55, 0.38, 0.22), "BaseWood_Brown": (0.36, 0.22, 0.12),
    "IrregularPlanks_Brown": (0.42, 0.27, 0.15), "IrregularPlanks_LightBrown": (0.6, 0.45, 0.28),
    "BaseMetal": (0.45, 0.45, 0.47), "PaintedMetal": (0.62, 0.16, 0.10),
    "BaseWood_Grey": (0.40, 0.38, 0.36), "BaseWood_DarkBrown": (0.24, 0.15, 0.09),
    "IrregularPlanks_DarkBrown": (0.28, 0.18, 0.11), "RoofPlanks": (0.3, 0.2, 0.14),
    "Plaster_White": (0.92, 0.9, 0.86), "ZiplineCable": (0.08, 0.07, 0.06),
    "Dirt": (0.26, 0.18, 0.11), "Mud": (0.17, 0.11, 0.07),
}

# Vertex colour ('Col') is multiplied with the texture in the preview, as the game's shader
# is assumed to do: a white material + a coloured 'Col' gives coloured details (berries, leaves).
_current_tint = [None]


def material(name):
    mat = bpy.data.materials.get(name)
    if mat is None:
        mat = bpy.data.materials.new(name)
        key = name.split(".")[0]
        rgb = PREVIEW_COLOURS.get(key, (0.6, 0.6, 0.6))
        mat.diffuse_color = (*rgb, 1.0)
        mat.use_nodes = True
        nodes, links = mat.node_tree.nodes, mat.node_tree.links
        bsdf = nodes.get("Principled BSDF")
        bsdf.inputs["Roughness"].default_value = 0.35 if key in ("BaseMetal", "PaintedMetal") else 0.85
        bsdf.inputs["Metallic"].default_value = 0.8 if key == "BaseMetal" else 0.0
        attr = nodes.new("ShaderNodeAttribute")
        attr.attribute_name = "Col"
        mix = nodes.new("ShaderNodeMix")
        mix.data_type = "RGBA"
        mix.blend_type = "MULTIPLY"
        mix.inputs["Factor"].default_value = 1.0
        mix.inputs[6].default_value = (*rgb, 1.0)
        links.new(attr.outputs["Color"], mix.inputs[7])
        links.new(mix.outputs[2], bsdf.inputs["Base Color"])
    return mat


def finish_mesh(bm, uv_scale=1.0, ao_height=0.25, tint=None, uv_pin=None):
    """Box-projected UVs and 'Col': ground-contact darkening, optionally times a tint colour."""
    uv = bm.loops.layers.uv.verify()
    col = bm.loops.layers.float_color.get("Col") or bm.loops.layers.float_color.new("Col")
    for face in bm.faces:
        n = face.normal
        ax = max(range(3), key=lambda i: abs(n[i]))
        for loop in face.loops:
            co = loop.vert.co
            u, v = ((co.y, co.z), (co.x, co.z), (co.x, co.y))[ax]
            loop[uv].uv = (u * uv_scale, v * uv_scale)
            shade = 0.72 + 0.28 * min(1.0, max(0.0, co.z / ao_height))
            t = tint or (1.0, 1.0, 1.0)
            loop[col] = (shade * t[0], shade * t[1], shade * t[2], 1.0)
        # The game packs its textures into one atlas ("UberAtlas"): UVs outside 0..1 sample
        # the neighbouring textures (straw, moss, white planks...). Keep every face inside.
        us = [l[uv].uv[0] for l in face.loops]
        vs = [l[uv].uv[1] for l in face.loops]
        u0, v0 = min(us), min(vs)
        k = min(1.0, 0.94 / max(max(us) - u0, max(vs) - v0, 1e-6))
        for l in face.loops:
            uu, vv = l[uv].uv
            l[uv].uv = (0.03 + (uu - u0) * k, 0.03 + (vv - v0) * k)
        if uv_pin is not None:
            # Some game materials take colour from world space and use the UV for something else (Dirt: how much
            # dirt vs. grass). Pin every UV to one spot of the texture.
            for l in face.loops:
                l[uv].uv = uv_pin


def add_object(name, bm, mat_names, collection, uv_scale=1.0, smooth=False, tint=None, uv_pin=None):
    finish_mesh(bm, uv_scale, tint=tint, uv_pin=uv_pin)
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


def _tag(res, mat_index):
    for v in res["verts"]:
        for f in v.link_faces:
            f.material_index = mat_index


def cuboid(bm, centre, size, rot=(0.0, 0.0, 0.0), mat_index=0):
    r = Matrix.Rotation(rot[2], 4, "Z") @ Matrix.Rotation(rot[1], 4, "Y") @ Matrix.Rotation(rot[0], 4, "X")
    m = Matrix.Translation(Vector(centre)) @ r @ Matrix.Diagonal((*size, 1.0))
    _tag(bmesh.ops.create_cube(bm, size=1.0, matrix=m), mat_index)


def cylinder(bm, centre, radius, depth, segments=10, axis="Z", radius2=None, mat_index=0, rot=None):
    base = {"Z": Matrix.Identity(4), "X": Matrix.Rotation(math.pi / 2, 4, "Y"), "Y": Matrix.Rotation(math.pi / 2, 4, "X")}[axis]
    if rot is not None:
        base = Matrix.Rotation(rot[2], 4, "Z") @ Matrix.Rotation(rot[1], 4, "Y") @ Matrix.Rotation(rot[0], 4, "X") @ base
    m = Matrix.Translation(Vector(centre)) @ base
    _tag(bmesh.ops.create_cone(bm, cap_ends=True, segments=segments, radius1=radius,
                               radius2=radius if radius2 is None else radius2, depth=depth, matrix=m), mat_index)


def blob(bm, centre, size, segments=12, rings=6, mat_index=0):
    m = Matrix.Translation(Vector(centre)) @ Matrix.Diagonal((*size, 1.0))
    _tag(bmesh.ops.create_uvsphere(bm, u_segments=segments, v_segments=rings, radius=0.5, matrix=m), mat_index)


def ball(bm, centre, radius, mat_index=0):
    _tag(bmesh.ops.create_icosphere(bm, subdivisions=1, radius=radius, matrix=Matrix.Translation(Vector(centre))), mat_index)


def beam(bm, a, b, thickness, mat_index=0):
    """A square beam from point a to point b."""
    a, b = Vector(a), Vector(b)
    d = b - a
    m = Matrix.Translation((a + b) / 2) @ d.to_track_quat("Z", "Y").to_matrix().to_4x4() @ Matrix.Diagonal((thickness, thickness, d.length, 1.0))
    _tag(bmesh.ops.create_cube(bm, size=1.0, matrix=m), mat_index)


def slot(name, location, collection):
    """An empty named '#Slot#<name>': where the game puts a beaver (e.g. Entrance, TowerTop)."""
    obj = bpy.data.objects.new(f"#Slot#{name}", None)
    obj.location = location
    collection.objects.link(obj)
    return obj


def new_collection(name, parent):
    col = bpy.data.collections.new(name)
    parent.children.link(col)
    return col


def reset_scene():
    for obj in list(bpy.data.objects):
        bpy.data.objects.remove(obj)


def export(collections, out_dir, blend_name):
    os.makedirs(out_dir, exist_ok=True)
    from timbermesh_blender_plugin import timbermesh_exporter
    settings = timbermesh_exporter.ExportSettings(bpy.context, True, True, False)
    for col in collections:
        path = os.path.join(out_dir, col.name + ".timbermesh")
        timbermesh_exporter.Exporter.export_collection(col, path, settings)
        print("EXPORTED", path)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(out_dir, blend_name))


def setup_preview(centre, ground_size=3.5):
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_EEVEE"
    scene.render.resolution_x, scene.render.resolution_y = 900, 900
    world = bpy.data.worlds.new("Sky")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs[0].default_value = (0.62, 0.72, 0.82, 1)
    world.node_tree.nodes["Background"].inputs[1].default_value = 0.9
    scene.world = world
    bm = bmesh.new()
    bmesh.ops.create_grid(bm, x_segments=1, y_segments=1, size=ground_size, matrix=Matrix.Translation((centre[0], centre[1], -0.001)))
    ground = bpy.data.meshes.new("Ground"); bm.to_mesh(ground); bm.free()
    gm = bpy.data.materials.new("PreviewGrass"); gm.diffuse_color = (0.25, 0.4, 0.15, 1)
    gm.use_nodes = True
    gm.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.25, 0.4, 0.15, 1)
    ground.materials.append(gm)
    scene.collection.objects.link(bpy.data.objects.new("Ground", ground))
    sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", "SUN"))
    sun.data.energy = 3.5
    sun.rotation_euler = (math.radians(50), 0, math.radians(35))
    scene.collection.objects.link(sun)
    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam"))
    cam.data.lens = 45
    scene.collection.objects.link(cam)
    scene.camera = cam
    return cam


def shoot(cam, path, position, target, all_collections, visible):
    scene = bpy.context.scene
    for col in all_collections:
        col.hide_render = col.name not in visible
    cam.location = Vector(position)
    cam.rotation_euler = (Vector(target) - cam.location).to_track_quat("-Z", "Y").to_euler()
    scene.render.filepath = path
    bpy.ops.render.render(write_still=True)
    print("RENDERED", path)
