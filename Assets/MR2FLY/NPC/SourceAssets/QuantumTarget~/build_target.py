# MR2FLY 任務目標：Quantum 角色減面與整理（Blender 無介面執行）
import bpy, os
SRC = r"D:\UNITY\MR2FLY\Assets\MR2FLY\NPC\SourceAssets\QuantumTarget~\fbx\SKM_Character.fbx"
OUT = r"D:\UNITY\MR2FLY\Assets\MR2FLY\NPC\Quantum\QuantumTarget.fbx"
BLEND = r"D:\UNITY\MR2FLY\Assets\MR2FLY\NPC\SourceAssets\QuantumTarget~\quantum_target.blend"
# 各部件目標三角面數（看不到的牙齒刪除；臉、眼睛保留原精度）
TARGET = {"Bulletproof": 9000, "Drops_1": 5000, "Jeans_Tactic": 8000, "Holster_Hard": 3500, "Quantum_Arms": 15000, "Shirt_RolledUp": 7016}
REMOVE = {"Teeth_Down", "Teeth_UP"}
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=SRC, ignore_leaf_bones=False)  # head 等末端骨骼要保留
for name in REMOVE:
    o = bpy.data.objects.get(name)
    if o: bpy.data.objects.remove(o, do_unlink=True)
# 網格物件「Head」與骨骼「head」在 FBX 中同名會讓頭部骨骼消失，網格改名
if bpy.data.objects.get("Head"): bpy.data.objects["Head"].name = "HeadMesh"
# 沒有用到的空物件（插槽）刪除
for o in list(bpy.data.objects):
    if o.type == 'EMPTY': bpy.data.objects.remove(o, do_unlink=True)
total = 0
for o in bpy.data.objects:
    if o.type != 'MESH': continue
    tris = sum(len(p.vertices) - 2 for p in o.data.polygons)
    want = TARGET.get(o.name)
    if want and tris > want * 1.05:
        m = o.modifiers.new("Decimate", 'DECIMATE')
        m.ratio = want / tris
        m.use_collapse_triangulate = True
        bpy.context.view_layer.objects.active = o
        # 套用前把骨架變形修改器移到後面，減面在原始網格上進行
        while o.modifiers[0].name != "Decimate":
            bpy.ops.object.modifier_move_up(modifier="Decimate")
        bpy.ops.object.modifier_apply(modifier="Decimate")
    tris = sum(len(p.vertices) - 2 for p in o.data.polygons)
    total += tris
    print("PART", o.name, tris)
print("TOTAL", total)
arm = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
# 把 0.01 縮放烘進骨架與網格，Unity 端比例 = 1
bpy.ops.object.select_all(action='SELECT')
bpy.context.view_layer.objects.active = arm
bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
mins = [min((o.matrix_world @ v.co)[2] for v in o.data.vertices) for o in bpy.data.objects if o.type == 'MESH']
maxs = [max((o.matrix_world @ v.co)[2] for v in o.data.vertices) for o in bpy.data.objects if o.type == 'MESH']
print("HEIGHT", round(max(maxs) - min(mins), 3))
os.makedirs(os.path.dirname(OUT), exist_ok=True)
bpy.ops.wm.save_as_mainfile(filepath=BLEND)
bpy.ops.export_scene.fbx(filepath=OUT, use_selection=False, object_types={'ARMATURE', 'MESH'}, add_leaf_bones=False,
                         bake_anim=False, apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL', mesh_smooth_type='FACE',
                         axis_forward='-Z', axis_up='Y', path_mode='STRIP')
print("EXPORTED", OUT)
