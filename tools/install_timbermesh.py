# Installs + enables the Timbermesh Blender plugin and test-exports a cube.
# Run:  blender.exe -b --python install_timbermesh.py -- <plugin.zip> <out folder>
import sys
import addon_utils
import bpy

zip_path, out_dir = sys.argv[sys.argv.index("--") + 1:][:2]
bpy.ops.preferences.addon_install(filepath=zip_path, overwrite=True)
bpy.ops.preferences.addon_enable(module="timbermesh_blender_plugin")
bpy.ops.wm.save_userpref()
print("TIMBERMESH ENABLED:", addon_utils.check("timbermesh_blender_plugin"))

# Test export: one cube in its own collection, same call the plugin's menu uses.
for obj in list(bpy.data.objects):
    bpy.data.objects.remove(obj)
col = bpy.data.collections.new("TestCube.Folktails")
bpy.context.scene.collection.children.link(col)
mesh = bpy.data.meshes.new("Cube")
import bmesh
bm = bmesh.new()
bmesh.ops.create_cube(bm, size=1.0)
bm.to_mesh(mesh)
bm.free()
mesh.materials.append(bpy.data.materials.new("TestMat"))
cube = bpy.data.objects.new("Cube", mesh)
col.objects.link(cube)

from timbermesh_blender_plugin import timbermesh_exporter
settings = timbermesh_exporter.ExportSettings(bpy.context, True, True, False)
path = out_dir + "/TestCube.Folktails.Model.timbermesh"
timbermesh_exporter.Exporter.export_collection(col, path, settings)
print("TIMBERMESH TEST EXPORT OK:", path)
