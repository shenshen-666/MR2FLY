import bpy, sys, os
root = os.path.dirname(bpy.data.filepath) if bpy.data.filepath else r"D:\UNITY\MR2FLY\Assets\MR2FLY\NPC\SourceAssets\QuantumTarget~"
fbx = os.path.join(r"D:\UNITY\MR2FLY\Assets\MR2FLY\NPC\SourceAssets\QuantumTarget~\fbx", sys.argv[-1])
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=fbx)
for o in bpy.data.objects:
    if o.type == 'MESH':
        me = o.data
        tris = sum(len(p.vertices) - 2 for p in me.polygons)
        mats = [s.material.name for s in o.material_slots if s.material]
        print("MESH", o.name, "tris", tris, "mats", mats, "dims", tuple(round(d,3) for d in o.dimensions), "parent", o.parent.name if o.parent else None, "vgroups", len(o.vertex_groups))
    elif o.type == 'ARMATURE':
        b = o.data.bones
        print("ARM", o.name, "bones", len(b), "scale", tuple(round(s,3) for s in o.scale))
        print("BONES", [x.name for x in b][:90])
    else:
        print("OBJ", o.type, o.name)
