# MR2FLY NPC 道具與配件：在 Blender 5.2 以程式建模並逐一匯出 FBX。
# 執行：blender -b --factory-startup --python build_props.py -- <輸出資料夾>
# 單位：公尺。軸向約定（Blender）：+Z＝握把／上方；-Y＝工具前端（刀刃、槍口、車頭）。
# 匯出設定：Forward -Z、Up Y、Apply Transform、FBX All，Unity 中 +Y 為上。
# 材質只當「插槽名稱」，Unity 端以同名 URP 材質重新對應。
import bpy, bmesh, math, os, sys
from mathutils import Vector, Matrix

OUT = sys.argv[sys.argv.index("--") + 1] if "--" in sys.argv else os.path.join(os.path.dirname(__file__), "out")
os.makedirs(OUT, exist_ok=True)

COLORS = {
    "Olive": (0.20, 0.23, 0.12), "OliveDark": (0.12, 0.14, 0.08), "Sand": (0.55, 0.47, 0.32),
    "Wood": (0.36, 0.22, 0.11), "WoodLight": (0.55, 0.40, 0.24), "SteelDark": (0.06, 0.06, 0.06),
    "Steel": (0.35, 0.35, 0.36), "Canvas": (0.33, 0.30, 0.20), "Leather": (0.24, 0.14, 0.07),
    "Tin": (0.55, 0.56, 0.55), "Food": (0.55, 0.38, 0.17), "Rubber": (0.03, 0.03, 0.03),
    "RedPaint": (0.35, 0.05, 0.04), "Paper": (0.80, 0.78, 0.70), "KnitGrey": (0.28, 0.28, 0.27),
    "Lens": (0.05, 0.07, 0.08), "Scarf": (0.42, 0.36, 0.25), "Blanket": (0.30, 0.25, 0.18),
}


def reset():
    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.object.delete()
    for block in (bpy.data.meshes, bpy.data.materials):
        for item in list(block):
            block.remove(item)


def material(name):
    m = bpy.data.materials.get(name)
    if m is None:
        m = bpy.data.materials.new(name)
        m.diffuse_color = (*COLORS[name], 1)
    return m


def finish(obj, mat, bevel=0.0, smooth=True):
    obj.data.materials.clear()
    obj.data.materials.append(material(mat))
    if bevel > 0:
        mod = obj.modifiers.new("Bevel", "BEVEL")
        mod.width = bevel
        mod.segments = 2
        mod.limit_method = "ANGLE"
    if smooth:
        for p in obj.data.polygons:
            p.use_smooth = True
    return obj


def box(name, size, loc, mat, bevel=0.004, rot=(0, 0, 0)):
    bpy.ops.mesh.primitive_cube_add(size=1, location=loc, rotation=rot)
    o = bpy.context.object
    o.name = name
    o.scale = size
    bpy.ops.object.transform_apply(scale=True)
    return finish(o, mat, bevel, smooth=False)


def cyl(name, r, depth, loc, mat, rot=(0, 0, 0), verts=16, bevel=0.0):
    bpy.ops.mesh.primitive_cylinder_add(radius=r, depth=depth, location=loc, rotation=rot, vertices=verts)
    o = bpy.context.object
    o.name = name
    return finish(o, mat, bevel)


def sphere(name, r, loc, mat, scale=(1, 1, 1), seg=24):
    bpy.ops.mesh.primitive_uv_sphere_add(radius=r, location=loc, segments=seg, ring_count=seg // 2)
    o = bpy.context.object
    o.name = name
    o.scale = scale
    bpy.ops.object.transform_apply(scale=True)
    return finish(o, mat)


def torus(name, major, minor, loc, mat, rot=(0, 0, 0), scale=(1, 1, 1)):
    bpy.ops.mesh.primitive_torus_add(major_radius=major, minor_radius=minor, location=loc, rotation=rot,
                                     major_segments=32, minor_segments=10)
    o = bpy.context.object
    o.name = name
    o.scale = scale
    bpy.ops.object.transform_apply(scale=True)
    return finish(o, mat)


def cut_below(obj, z):
    """刪除 z 以下的面（做出半球殼）。"""
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if v.co.z < z - 1e-5], context="VERTS")
    bm.to_mesh(obj.data)
    bm.free()


def shell(obj, thickness):
    mod = obj.modifiers.new("Shell", "SOLIDIFY")
    mod.thickness = thickness
    mod.offset = -1


def export(name, parts):
    bpy.ops.object.select_all(action="DESELECT")
    for p in parts:
        p.select_set(True)
    bpy.context.view_layer.objects.active = parts[0]
    for p in parts:
        bpy.context.view_layer.objects.active = p
        for mod in list(p.modifiers):
            try:
                bpy.ops.object.modifier_apply(modifier=mod.name)
            except RuntimeError:
                p.modifiers.remove(mod)
    bpy.context.view_layer.objects.active = parts[0]
    bpy.ops.object.join()
    obj = bpy.context.object
    obj.name = name
    obj.data.name = name
    # join 會把原點移到第一個零件；把幾何烘進世界座標，讓原點回到設計的握把／掛點。
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    path = os.path.join(OUT, name + ".fbx")
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, axis_forward="-Z", axis_up="Y",
                             apply_scale_options="FBX_SCALE_ALL", apply_unit_scale=True, bake_space_transform=True,
                             mesh_smooth_type="FACE", add_leaf_bones=False, bake_anim=False)
    tris = sum(len(p.vertices) - 2 for p in obj.data.polygons)
    print(f"[props] {name}: {tris} tris -> {path}")
    obj.select_set(False)
    obj.hide_set(True)


