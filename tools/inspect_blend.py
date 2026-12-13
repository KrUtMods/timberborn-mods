import bpy
def walk(col, depth=0):
    print("  "*depth + f"[C] {col.name}  objects={len(col.objects)}")
    for o in col.objects:
        dims = tuple(round(v, 2) for v in o.dimensions)
        mats = [m.name for m in getattr(o.data, "materials", [])] if o.data else []
        extra = ""
        if o.type == "MESH":
            extra = f" verts={len(o.data.vertices)} uv={len(o.data.uv_layers)} attrs={[a.name for a in o.data.attributes if not a.name.startswith('.')][:6]}"
        print("  "*depth + f"   - {o.type} {o.name} loc={tuple(round(v,2) for v in o.location)} dims={dims} parent={o.parent.name if o.parent else None} mats={mats}{extra}")
    for c in col.children:
        walk(c, depth + 1)
walk(bpy.context.scene.collection)
print("MATERIALS:", [(m.name, m.users) for m in bpy.data.materials][:40])
print("IMAGES:", [(i.name, i.filepath) for i in bpy.data.images][:20])
print("SCENE UNIT:", bpy.context.scene.unit_settings.system, bpy.context.scene.unit_settings.scale_length)
