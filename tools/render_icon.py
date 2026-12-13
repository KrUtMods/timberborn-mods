# Renders a building icon in Timberborn's style (gold line drawing on transparent background)
# from a model collection in a .blend made by power_pole_model.py / compost_model.py.
# Run: blender.exe -b <file.blend> --python render_icon.py -- <collection name> <out.png> [size]
import math
import sys

import bpy
from mathutils import Vector

args = sys.argv[sys.argv.index("--") + 1:]
COLLECTION, OUT = args[0], args[1]
SIZE = int(args[2]) if len(args) > 2 else 128
GOLD = (0.42, 0.30, 0.11)   # linear; ~#AE9459 on screen, like the game's icons

scene = bpy.context.scene
target = bpy.data.collections[COLLECTION]
for obj in scene.objects:
    obj.hide_render = obj.name not in target.all_objects

# Flat, slightly transparent gold fill so the shape reads, with gold outlines on top.
fill = bpy.data.materials.new("IconFill")
fill.use_nodes = True
nodes, links = fill.node_tree.nodes, fill.node_tree.links
nodes.clear()
out = nodes.new("ShaderNodeOutputMaterial")
emit = nodes.new("ShaderNodeEmission")
emit.inputs["Color"].default_value = (*[c * 0.4 for c in GOLD], 1)
transp = nodes.new("ShaderNodeBsdfTransparent")
mix = nodes.new("ShaderNodeMixShader")
mix.inputs["Fac"].default_value = 0.5            # 0 = invisible, 1 = solid fill
links.new(transp.outputs[0], mix.inputs[1])
links.new(emit.outputs[0], mix.inputs[2])
links.new(mix.outputs[0], out.inputs["Surface"])
for obj in target.all_objects:
    if obj.type == "MESH":
        obj.data.materials.clear()
        obj.data.materials.append(fill)

scene.render.engine = "BLENDER_EEVEE"
scene.render.film_transparent = True
scene.render.resolution_x = scene.render.resolution_y = 512
scene.render.use_freestyle = True
scene.render.line_thickness_mode = "ABSOLUTE"
scene.render.line_thickness = 4.0
view_layer = scene.view_layers[0]
view_layer.use_freestyle = True
fs = view_layer.freestyle_settings
lineset = fs.linesets[0] if fs.linesets else fs.linesets.new("Lines")
lineset.select_by_visibility = True
lineset.select_by_edge_types = True
lineset.select_silhouette = lineset.select_border = lineset.select_crease = True
fs.crease_angle = math.radians(140)
lineset.linestyle.color = GOLD
lineset.linestyle.thickness = 4.0
scene.view_settings.view_transform = "Standard"

# Orthographic 3/4 view from the front-right, framed around the model.
pts = [o.matrix_world @ Vector(c) for o in target.all_objects if o.type == "MESH" for c in o.bound_box]
lo = Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts)))
hi = Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts)))
centre = (lo + hi) / 2
cam = bpy.data.objects.new("IconCam", bpy.data.cameras.new("IconCam"))
cam.data.type = "ORTHO"
scene.collection.objects.link(cam)
direction = Vector((0.75, 1.0, 0.8)).normalized()
cam.location = centre + direction * 10
cam.rotation_euler = (centre - cam.location).to_track_quat("-Z", "Y").to_euler()
# ortho scale: project the bounding box corners into camera space and fit the larger side
bpy.context.view_layer.update()
inv = cam.matrix_world.inverted()
proj = [inv @ p for p in pts]
w = max(p.x for p in proj) - min(p.x for p in proj)
h = max(p.y for p in proj) - min(p.y for p in proj)
cam.data.ortho_scale = max(w, h) * 1.1
mid = Vector(((max(p.x for p in proj) + min(p.x for p in proj)) / 2, (max(p.y for p in proj) + min(p.y for p in proj)) / 2, 0))
cam.location = cam.matrix_world @ mid + direction * 0  # recentre on the projected middle
scene.camera = cam

scene.render.filepath = OUT
bpy.ops.render.render(write_still=True)
img = bpy.data.images.load(OUT)
img.scale(SIZE, SIZE)
img.filepath_raw = OUT
img.file_format = "PNG"
img.save()
print("ICON", OUT)
