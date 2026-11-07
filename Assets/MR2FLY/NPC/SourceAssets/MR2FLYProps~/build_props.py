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


# ───────────────────────── 手持道具 ─────────────────────────

def mess_tin():
    body = box("Tin", (0.17, 0.11, 0.045), (0, -0.09, 0.0225), "Tin", 0.012)
    food = box("Stew", (0.15, 0.09, 0.012), (0, -0.09, 0.04), "Food", 0.01)
    handle = box("Handle", (0.02, 0.10, 0.008), (0, 0.0, 0.035), "Tin", 0.003)
    export("MessTin", [body, food, handle])


def spoon():
    stem = box("Stem", (0.012, 0.004, 0.13), (0, 0, 0.0), "Tin", 0.0015)
    bowl = sphere("Bowl", 0.022, (0, -0.004, 0.085), "Tin", (1, 0.35, 1.3), 16)
    export("Spoon", [stem, bowl])


def axe():
    handle = cyl("Haft", 0.016, 0.72, (0, 0, 0.21), "Wood", verts=12)
    head = box("Head", (0.025, 0.16, 0.08), (0, -0.05, 0.53), "SteelDark", 0.006)
    edge = box("Edge", (0.008, 0.03, 0.11), (0, -0.135, 0.53), "Steel", 0.002)
    export("Axe", [handle, head, edge])


def entrenching_tool():
    handle = cyl("Shaft", 0.014, 0.42, (0, 0, 0.12), "Wood", verts=12)
    grip = box("Grip", (0.10, 0.03, 0.03), (0, 0, -0.10), "Wood", 0.008)
    blade = box("Blade", (0.15, 0.012, 0.19), (0, -0.01, 0.42), "SteelDark", 0.01)
    export("EntrenchingTool", [handle, grip, blade])


def jerrycan():
    body = box("Can", (0.16, 0.35, 0.44), (0, 0, -0.27), "OliveDark", 0.02)
    rib = box("Rib", (0.165, 0.30, 0.02), (0, 0, -0.27), "OliveDark", 0.005)
    handle = box("Handle", (0.05, 0.13, 0.025), (0, 0.04, 0.0), "OliveDark", 0.008)
    spout = cyl("Spout", 0.022, 0.06, (0, -0.15, -0.03), "Steel", verts=12)
    export("Jerrycan", [body, rib, handle, spout])


def wrench():
    shaft = box("Shaft", (0.012, 0.022, 0.24), (0, 0, 0.03), "Steel", 0.003)
    jaw = torus("Jaw", 0.026, 0.009, (0, 0, 0.16), "Steel", rot=(0, math.radians(90), 0))
    export("Wrench", [shaft, jaw])


def clipboard():
    board = box("Board", (0.23, 0.006, 0.31), (0, 0, 0.0), "WoodLight", 0.003)
    paper = box("Paper", (0.20, 0.004, 0.26), (0, -0.005, -0.015), "Paper", 0.0)
    clip = box("Clip", (0.07, 0.012, 0.025), (0, -0.006, 0.145), "Steel", 0.003)
    export("Clipboard", [board, paper, clip])


def radio_handset():
    body = box("Body", (0.045, 0.035, 0.20), (0, 0, 0), "OliveDark", 0.01)
    ear = cyl("Ear", 0.027, 0.03, (0, -0.02, 0.09), "OliveDark", rot=(math.radians(90), 0, 0))
    mouth = cyl("Mouth", 0.025, 0.03, (0, -0.02, -0.09), "OliveDark", rot=(math.radians(90), 0, 0))
    cord = torus("Cord", 0.03, 0.004, (0, 0.02, -0.13), "Rubber", rot=(0, math.radians(90), 0))
    export("RadioHandset", [body, ear, mouth, cord])


def rifle():
    # 二戰栓動步槍：握把在原點，槍口朝 -Y，總長約 1.1m。
    stock = box("Stock", (0.045, 0.30, 0.09), (0, 0.24, -0.03), "Wood", 0.012)
    wrist = box("Wrist", (0.035, 0.12, 0.05), (0, 0.06, -0.005), "Wood", 0.01)
    fore = box("Forend", (0.045, 0.50, 0.05), (0, -0.30, 0.012), "Wood", 0.01)
    receiver = box("Receiver", (0.032, 0.20, 0.04), (0, -0.04, 0.045), "SteelDark", 0.005)
    barrel = cyl("Barrel", 0.011, 0.72, (0, -0.47, 0.05), "SteelDark", rot=(math.radians(90), 0, 0), verts=12)
    bolt = cyl("Bolt", 0.007, 0.06, (0.03, -0.0, 0.05), "Steel", rot=(0, math.radians(90), 0), verts=8)
    knob = sphere("Knob", 0.011, (0.06, 0.0, 0.05), "Steel", seg=10)
    guard = torus("Guard", 0.022, 0.004, (0, -0.02, -0.01), "SteelDark", rot=(0, math.radians(90), 0))
    mag = box("Magazine", (0.03, 0.07, 0.04), (0, -0.07, -0.01), "SteelDark", 0.004)
    sight = box("Sight", (0.01, 0.015, 0.02), (0, -0.82, 0.07), "SteelDark", 0.002)
    sling = box("Sling", (0.006, 0.62, 0.025), (-0.026, -0.12, -0.05), "Leather", 0.0)
    export("Rifle", [stock, wrist, fore, receiver, barrel, bolt, knob, guard, mag, sight, sling])


# ───────────────────────── 大型道具 ─────────────────────────

def hand_cart():
    # 原點在兩個把手中點（人握的位置），車身往 -Y（前方）延伸。
    parts = []
    parts.append(box("Bed", (0.62, 0.95, 0.04), (0, -0.85, -0.35), "Wood", 0.008))
    for x in (-0.3, 0.3):
        parts.append(box("Side", (0.03, 0.95, 0.18), (x, -0.85, -0.25), "Wood", 0.006))
        parts.append(box("Arm", (0.035, 0.75, 0.035), (x * 0.85, -0.25, -0.18), "Wood", 0.006, rot=(math.radians(-14), 0, 0)))
    parts.append(box("FrontBoard", (0.62, 0.03, 0.18), (0, -1.32, -0.25), "Wood", 0.006))
    parts.append(cyl("Grip", 0.018, 0.62, (0, 0.06, -0.08), "Wood", rot=(0, math.radians(90), 0), verts=10))
    parts.append(cyl("Axle", 0.02, 0.78, (0, -0.9, -0.48), "SteelDark", rot=(0, math.radians(90), 0), verts=10))
    for x in (-0.37, 0.37):
        parts.append(torus("Wheel", 0.21, 0.035, (x, -0.9, -0.48), "Wood", rot=(0, math.radians(90), 0)))
        parts.append(cyl("Hub", 0.05, 0.06, (x, -0.9, -0.48), "SteelDark", rot=(0, math.radians(90), 0), verts=12))
        for s in range(6):
            a = s * math.pi / 3
            parts.append(box("Spoke", (0.02, 0.02, 0.36), (x, -0.9, -0.48), "Wood", 0.0, rot=(a, 0, 0)))
    parts.append(box("CrateA", (0.40, 0.32, 0.26), (-0.07, -0.70, -0.20), "WoodLight", 0.01))
    parts.append(box("CrateB", (0.30, 0.28, 0.22), (0.10, -1.05, -0.22), "OliveDark", 0.01))
    parts.append(box("Sack", (0.30, 0.22, 0.14), (0.0, -0.75, 0.0), "Canvas", 0.04))
    parts.append(cyl("Leg", 0.015, 0.3, (0, -1.28, -0.55), "Wood", verts=8))
    export("HandCart", parts)


def supply_trolley():
    # 推的動作是胸口高度往前推：做成高的物資推車。原點在地面、推車背面中心，車身往 -Y（前方）。
    parts = []
    parts.append(box("Deck", (0.70, 1.00, 0.05), (0, -0.52, 0.22), "Wood", 0.008))
    for x in (-0.33, 0.33):
        parts.append(box("Upright", (0.04, 0.04, 1.15), (x, -0.03, 0.78), "SteelDark", 0.006))
    parts.append(cyl("PushBar", 0.02, 0.70, (0, -0.02, 1.30), "SteelDark", rot=(0, math.radians(90), 0), verts=10))
    parts.append(box("CrateLow", (0.62, 0.55, 0.40), (0, -0.40, 0.45), "OliveDark", 0.012))
    parts.append(box("CrateMid", (0.55, 0.45, 0.35), (0.02, -0.40, 0.83), "WoodLight", 0.012))
    parts.append(box("CrateTop", (0.45, 0.40, 0.28), (-0.03, -0.42, 1.15), "OliveDark", 0.012))
    parts.append(box("SackFront", (0.50, 0.35, 0.30), (0, -0.85, 0.40), "Canvas", 0.05))
    parts.append(box("Strap", (0.66, 0.02, 0.03), (0, -0.62, 0.83), "Canvas", 0.0))
    for x in (-0.38, 0.38):
        for y in (-0.15, -0.88):
            parts.append(cyl("Wheel", 0.11, 0.06, (x, y, 0.11), "Rubber", rot=(0, math.radians(90), 0), verts=16))
            parts.append(cyl("Hub", 0.04, 0.07, (x, y, 0.11), "Steel", rot=(0, math.radians(90), 0), verts=10))
    export("SupplyTrolley", parts)


def weapon_rack():
    # 原點在底部中心，前方 -Y；架上 6 把步槍。
    parts = []
    parts.append(box("Base", (1.6, 0.45, 0.06), (0, 0, 0.03), "Wood", 0.006))
    for x in (-0.78, 0.78):
        parts.append(box("Post", (0.06, 0.06, 1.2), (x, 0.12, 0.6), "Wood", 0.006))
    parts.append(box("TopRail", (1.6, 0.08, 0.06), (0, 0.12, 1.15), "Wood", 0.006))
    parts.append(box("SlotRail", (1.6, 0.14, 0.04), (0, 0.0, 0.25), "Wood", 0.006))
    parts.append(box("Roof", (1.8, 0.7, 0.03), (0, 0.05, 1.45), "Canvas", 0.004, rot=(math.radians(-10), 0, 0)))
    for x in (-0.86, 0.86):
        parts.append(box("RoofPost", (0.05, 0.05, 1.45), (x, -0.25, 0.72), "Wood", 0.004))
    for i in range(6):
        x = -0.62 + i * 0.25
        # 槍托朝下立在架上、槍口朝上（略後傾靠在上橫桿）。
        tilt = (math.radians(-8), 0, 0)
        parts.append(box("RStock", (0.045, 0.09, 0.30), (x, 0.0, 0.25), "Wood", 0.01, rot=tilt))
        parts.append(box("RFore", (0.04, 0.05, 0.55), (x, 0.06, 0.68), "Wood", 0.008, rot=tilt))
        parts.append(cyl("RBarrel", 0.01, 0.28, (x, 0.11, 1.05), "SteelDark", rot=tilt, verts=8))
    parts.append(box("AmmoBox", (0.35, 0.22, 0.2), (0.5, -0.32, 0.1), "OliveDark", 0.01))
    export("WeaponRack", parts)


# ───────────────────────── 服裝配件 ─────────────────────────

def helmet(name, mat):
    # 原點在帽緣（頭圍）中心，+Z 往上；前方 -Y。
    dome = sphere("Dome", 0.135, (0, 0, 0), mat, (1.0, 1.12, 0.92), 32)
    cut_below(dome, 0.0)
    shell(dome, 0.006)
    brim = torus("Brim", 0.15, 0.012, (0, 0, 0.004), mat, scale=(1.0, 1.1, 0.5))
    strap = torus("Strap", 0.10, 0.004, (0, 0.0, -0.09), "Leather", rot=(0, math.radians(90), 0), scale=(1, 1.15, 1.1))
    net = torus("Band", 0.137, 0.008, (0, 0, 0.045), "Canvas", scale=(1.0, 1.12, 1.0))
    export(name, [dome, brim, strap, net])


def beanie():
    dome = sphere("Dome", 0.112, (0, 0, 0), "KnitGrey", (1.0, 1.1, 0.95), 24)
    cut_below(dome, -0.005)
    shell(dome, 0.008)
    cuff = torus("Cuff", 0.112, 0.016, (0, 0, 0.012), "KnitGrey", scale=(1.0, 1.1, 1.0))
    export("Beanie", [dome, cuff])


def glasses():
    parts = []
    for x in (-0.032, 0.032):
        parts.append(torus("Rim", 0.022, 0.0025, (x, 0, 0), "SteelDark", rot=(math.radians(90), 0, 0)))
        parts.append(cyl("Lens", 0.021, 0.002, (x, 0, 0), "Lens", rot=(math.radians(90), 0, 0), verts=16))
        parts.append(box("Arm", (0.003, 0.11, 0.004), (x * 2.15, 0.055, 0.006), "SteelDark", 0.0))
    parts.append(box("Bridge", (0.022, 0.003, 0.003), (0, 0, 0.008), "SteelDark", 0.0))
    export("Glasses", parts)


def scarf():
    ring = torus("Wrap", 0.075, 0.028, (0, 0, 0), "Scarf", scale=(1.05, 1.0, 0.9))
    knot = sphere("Knot", 0.03, (0.0, -0.085, -0.02), "Scarf")
    tail = box("Tail", (0.07, 0.02, 0.16), (0.02, -0.09, -0.11), "Scarf", 0.008, rot=(math.radians(8), 0, math.radians(10)))
    export("Scarf", [ring, knot, tail])


def bedroll():
    roll = cyl("Roll", 0.075, 0.48, (0, 0, 0), "Blanket", rot=(0, math.radians(90), 0), verts=20, bevel=0.01)
    s = [torus("Strap", 0.078, 0.006, (x, 0, 0), "Leather", rot=(0, math.radians(90), 0)) for x in (-0.15, 0.15)]
    export("Bedroll", [roll] + s)


def radio_pack():
    # 原點在背面（貼背處）中心，往 +Y（身後）延伸。
    body = box("Radio", (0.28, 0.13, 0.36), (0, 0.065, 0), "OliveDark", 0.012)
    face = box("Panel", (0.24, 0.01, 0.12), (0, 0.13, 0.1), "SteelDark", 0.003)
    knobs = [cyl("Knob", 0.012, 0.02, (x, 0.14, 0.12), "Rubber", rot=(math.radians(90), 0, 0), verts=10) for x in (-0.07, 0.0, 0.07)]
    antenna = cyl("Antenna", 0.004, 0.75, (0.11, 0.1, 0.55), "SteelDark", verts=6)
    base = cyl("AntennaBase", 0.012, 0.04, (0.11, 0.1, 0.19), "Rubber", verts=8)
    straps = [box("Strap", (0.035, 0.01, 0.40), (x, -0.003, 0), "Canvas", 0.0) for x in (-0.09, 0.09)]
    export("RadioPack", [body, face, antenna, base] + knobs + straps)


def canteen():
    body = cyl("Canteen", 0.065, 0.045, (0, 0.03, -0.09), "Olive", rot=(math.radians(90), 0, 0), verts=20, bevel=0.01)
    cap = cyl("Cap", 0.014, 0.02, (0, 0.03, -0.015), "SteelDark", verts=10)
    clip = box("Clip", (0.04, 0.012, 0.05), (0, 0.003, -0.03), "Canvas", 0.002)
    pouch = box("Pouch", (0.09, 0.05, 0.08), (0.11, 0.025, -0.05), "Canvas", 0.008)
    export("CanteenKit", [body, cap, clip, pouch])


reset()
for build in (mess_tin, spoon, axe, entrenching_tool, jerrycan, wrench, clipboard, radio_handset, rifle,
              hand_cart, supply_trolley, weapon_rack, beanie, glasses, scarf, bedroll, radio_pack, canteen):
    build()
helmet("HelmetOlive", "Olive")
helmet("HelmetSand", "Sand")
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(os.path.dirname(os.path.abspath(__file__)), "mr2fly_props.blend"))
print("[props] done")
