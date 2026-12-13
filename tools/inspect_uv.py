import bpy
for name in ["Base", "Table", "Chair1", "Lamp", "Sticks", "Rope", "ConstructionSite3x2.001"]:
    o = bpy.data.objects.get(name)
    if not o: continue
    me = o.data
    for uv in me.uv_layers:
        us = [d.uv for d in uv.data]
        print(f"{name} uv[{uv.name}] u=({min(u.x for u in us):.2f},{max(u.x for u in us):.2f}) v=({min(u.y for u in us):.2f},{max(u.y for u in us):.2f})")
    col = me.color_attributes.get("Col")
    if col:
        vals = [tuple(round(c, 2) for c in d.color) for d in col.data]
        print(f"{name} Col domain={col.domain} type={col.data_type} sample={sorted(set(vals))[:6]}")
    ws = [o.matrix_world @ v.co for v in me.vertices]
    print(f"{name} world bbox x=({min(w.x for w in ws):.2f},{max(w.x for w in ws):.2f}) y=({min(w.y for w in ws):.2f},{max(w.y for w in ws):.2f}) z=({min(w.z for w in ws):.2f},{max(w.z for w in ws):.2f}) rot={tuple(round(r,2) for r in o.rotation_euler)} scale={tuple(round(s,2) for s in o.scale)}")
for m in ["BaseWood_Brown.Folktails", "Details.Folktails", "WindowsAtlas.Folktails"]:
    mat = bpy.data.materials.get(m)
    if mat and mat.node_tree:
        print(m, [(n.type, getattr(getattr(n, 'image', None), 'name', '')) for n in mat.node_tree.nodes])
