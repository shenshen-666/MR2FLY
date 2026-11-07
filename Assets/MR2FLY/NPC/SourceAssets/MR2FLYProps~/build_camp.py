# MR2FLY 軍營擺件與建築：沿用 build_props.py 的建模工具，逐一匯出 FBX。
# 執行：blender -b --factory-startup --python build_camp.py -- <輸出資料夾>
# 原點一律在地面中心，前方 -Y（Unity +Z），上方 +Z（Unity +Y）。
import bpy, math, os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
sys.argv = [a for a in sys.argv]  # build_props 讀取同一個輸出參數
import importlib.util
spec = importlib.util.spec_from_file_location("props", os.path.join(os.path.dirname(os.path.abspath(__file__)), "props_lib.py"))
lib = importlib.util.module_from_spec(spec)
spec.loader.exec_module(lib)
box, cyl, sphere, torus, export, reset = lib.box, lib.cyl, lib.sphere, lib.torus, lib.export, lib.reset
R = math.radians


def mess_table():
    # 長桌 2.0m × 0.8m、高 0.76m；兩側長凳高 0.45m（對應坐姿大腿高度）。
    p = [box("Top", (2.0, 0.8, 0.05), (0, 0, 0.74), "Wood", 0.006)]
    for x in (-0.85, 0.85):
        p.append(box("LegFrame", (0.06, 0.65, 0.06), (x, 0, 0.35), "Wood", 0.004))
        for y in (-0.3, 0.3):
            p.append(box("Leg", (0.06, 0.06, 0.72), (x, y, 0.36), "Wood", 0.004))
    for y in (-0.62, 0.62):
        p.append(box("Bench", (2.0, 0.28, 0.045), (0, y, 0.43), "WoodLight", 0.005))
        for x in (-0.8, 0.8):
            p.append(box("BenchLeg", (0.05, 0.22, 0.41), (x, y, 0.205), "WoodLight", 0.004))
    # 桌上：飯盒、杯子、水壺
    for i, x in enumerate((-0.6, -0.1, 0.45)):
        p.append(box("Tin", (0.17, 0.11, 0.045), (x, -0.18 if i % 2 else 0.18, 0.79), "Tin", 0.01))
        p.append(cyl("Cup", 0.04, 0.09, (x + 0.2, 0.0, 0.81), "Tin", verts=12))
    p.append(cyl("Kettle", 0.09, 0.2, (0.85, 0.1, 0.87), "SteelDark", verts=14, bevel=0.01))
    export("MessTableSet", p)


def generator():
    p = [box("Skid", (1.3, 0.75, 0.08), (0, 0, 0.04), "SteelDark", 0.006)]
    p.append(box("Engine", (0.7, 0.6, 0.55), (-0.25, 0, 0.36), "Olive", 0.02))
    p.append(box("Alternator", (0.45, 0.5, 0.45), (0.35, 0, 0.31), "OliveDark", 0.02))
    p.append(cyl("Tank", 0.18, 0.6, (-0.2, 0, 0.75), "Olive", rot=(0, R(90), 0), verts=18, bevel=0.01))
    p.append(cyl("Exhaust", 0.035, 0.6, (-0.55, 0.2, 0.9), "SteelDark", verts=10))
    p.append(box("Panel", (0.25, 0.04, 0.2), (0.35, -0.27, 0.45), "SteelDark", 0.004))
    for x in (-0.55, 0.55):
        p.append(box("Frame", (0.04, 0.7, 0.04), (x, 0, 1.0), "SteelDark", 0.0))
        for y in (-0.33, 0.33):
            p.append(box("Post", (0.04, 0.04, 0.95), (x, y, 0.5), "SteelDark", 0.0))
    p.append(box("Cable", (0.03, 1.2, 0.03), (0.6, -0.9, 0.02), "Rubber", 0.0))
    export("Generator", p)


def fuel_drums():
    p = []
    for x, y in ((0, 0), (0.62, 0), (0.31, 0.53), (-0.62, 0.1)):
        p.append(cyl("Drum", 0.29, 0.88, (x, y, 0.44), "RedPaint" if x > 0.5 else "OliveDark", verts=20, bevel=0.01))
        for z in (0.29, 0.59):
            p.append(torus("Rib", 0.292, 0.012, (x, y, z), "SteelDark"))
        p.append(cyl("Bung", 0.03, 0.02, (x + 0.15, y, 0.89), "Steel", verts=8))
    p.append(cyl("Lying", 0.29, 0.88, (0.1, -0.75, 0.29), "OliveDark", rot=(0, R(90), R(20)), verts=20, bevel=0.01))
    p.append(box("Pallet", (1.6, 1.2, 0.12), (0, 0.25, -0.06), "Wood", 0.004))
    export("FuelDrums", p)


def radio_mast():
    p = [cyl("Pole", 0.05, 7.0, (0, 0, 3.5), "Wood", verts=10)]
    p.append(cyl("Whip", 0.012, 2.0, (0, 0, 8.0), "SteelDark", verts=6))
    p.append(box("Crossbar", (1.4, 0.05, 0.05), (0, 0, 6.6), "Wood", 0.0))
    for x in (-0.65, 0.65):
        p.append(cyl("Dipole", 0.01, 0.6, (x, 0, 6.35), "SteelDark", verts=6))
    for a in range(3):
        ang = a * 2 * math.pi / 3
        dx, dy = math.cos(ang) * 2.6, math.sin(ang) * 2.6
        length = math.sqrt(2.6 ** 2 + 5.5 ** 2)
        tilt = math.atan2(2.6, 5.5)
        p.append(cyl("Guy", 0.006, length, (dx / 2, dy / 2, 2.75), "Rubber", rot=(0, -tilt, ang), verts=4))
        p.append(box("Stake", (0.06, 0.06, 0.3), (dx, dy, 0.1), "Wood", 0.0))
    p.append(box("RadioBox", (0.6, 0.45, 0.5), (0.5, -0.5, 0.25), "OliveDark", 0.015))
    p.append(cyl("Coax", 0.012, 6.3, (0.06, 0, 3.15), "Rubber", verts=6))
    export("RadioMast", p)


def notice_board():
    p = []
    for x in (-0.6, 0.6):
        p.append(box("Post", (0.08, 0.08, 1.9), (x, 0, 0.95), "Wood", 0.005))
    p.append(box("Board", (1.3, 0.04, 0.8), (0, 0, 1.4), "WoodLight", 0.005))
    p.append(box("Roof", (1.45, 0.3, 0.03), (0, 0.05, 1.86), "Wood", 0.003, rot=(R(-12), 0, 0)))
    for i, (x, z) in enumerate(((-0.4, 1.55), (-0.05, 1.5), (0.35, 1.58), (-0.3, 1.22), (0.2, 1.25))):
        p.append(box("Paper", (0.21, 0.006, 0.28), (x, -0.025, z), "Paper", 0.0, rot=(0, R((i - 2) * 3), 0)))
    p.append(box("Map", (0.42, 0.006, 0.3), (0.35, -0.025, 1.25), "Sand", 0.0))
    export("NoticeBoard", p)


def clothesline():
    p = []
    for x in (-2.0, 2.0):
        p.append(cyl("Post", 0.04, 1.9, (x, 0, 0.95), "Wood", verts=8))
    p.append(cyl("Rope", 0.006, 4.0, (0, 0, 1.8), "Canvas", rot=(0, R(90), 0), verts=6))
    for i, (x, mat, w, h) in enumerate(((-1.3, "Olive", 0.5, 0.6), (-0.6, "Sand", 0.35, 0.45), (0.2, "Blanket", 0.9, 0.7), (1.2, "OliveDark", 0.45, 0.55))):
        p.append(box("Cloth", (w, 0.015, h), (x, 0, 1.8 - h / 2), mat, 0.0, rot=(R(4 * (i % 2)), 0, 0)))
    export("Clothesline", p)


def gable(name, width, height, thickness, loc, mat):
    """三角形山牆（沿 X 方向有厚度）。"""
    import bmesh
    mesh = bpy.data.meshes.new(name)
    bm = bmesh.new()
    pts = [(-width / 2, 0), (width / 2, 0), (0, height)]
    verts = [bm.verts.new((dx, y, z)) for dx in (-thickness / 2, thickness / 2) for (y, z) in pts]
    bm.faces.new(verts[0:3][::-1]); bm.faces.new(verts[3:6])
    for i in range(3):
        j = (i + 1) % 3
        bm.faces.new((verts[i], verts[j], verts[3 + j], verts[3 + i]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(mesh); bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = loc
    obj.data.materials.append(lib.material(mat))
    return obj


def barracks_hut():
    # 木造營房 6m × 4m，門在前（-Y）。
    p = [box("Floor", (6.2, 4.2, 0.25), (0, 0, 0.12), "Wood", 0.01)]
    for y in (-2.0, 2.0):
        p.append(box("WallLong", (6.0, 0.12, 2.3), (0, y, 1.4), "WoodLight", 0.008))
    for x in (-3.0, 3.0):
        p.append(box("WallEnd", (0.12, 4.0, 2.3), (x, 0, 1.4), "WoodLight", 0.008))
    # 斜屋頂：兩片在屋脊相接（坡度 25°），山牆為三角形。
    pitch, half, eave = R(25), 2.25, 2.55
    ridge = eave + half * math.tan(pitch)
    slope = half / math.cos(pitch)
    for side in (-1, 1):
        p.append(box("Roof", (6.6, slope + 0.1, 0.08), (0, side * half / 2, (eave + ridge) / 2 + 0.05), "OliveDark", 0.006, rot=(R(-side * 25), 0, 0)))
    for x in (-3.0, 3.0):
        p.append(gable("Gable", 4.0, ridge - eave, 0.1, (x, 0, eave), "WoodLight"))
    p.append(box("Door", (0.95, 0.05, 1.95), (0.8, -2.07, 1.22), "Wood", 0.006))
    p.append(box("Step", (1.4, 0.5, 0.18), (0.8, -2.35, 0.09), "Wood", 0.006))
    for x in (-1.8, -0.5, 2.2):
        p.append(box("Window", (0.8, 0.05, 0.6), (x, -2.07, 1.65), "Lens", 0.0))
        p.append(box("Shutter", (0.9, 0.06, 0.07), (x, -2.08, 2.0), "Wood", 0.0))
    for x in (-2.95, 2.95):
        for y in (-1.95, 1.95):
            p.append(box("Corner", (0.15, 0.15, 2.4), (x, y, 1.4), "Wood", 0.005))
    p.append(cyl("Stovepipe", 0.07, 1.2, (-2.2, 1.2, 3.4), "SteelDark", verts=10))
    p.append(box("Sandbags", (2.0, 0.5, 0.5), (-1.6, -2.45, 0.25), "Canvas", 0.12))
    export("BarracksHut", p)


def field_stove():
    p = [box("Stove", (0.9, 0.6, 0.75), (0, 0, 0.375), "SteelDark", 0.015)]
    p.append(cyl("Pot", 0.22, 0.32, (-0.2, 0, 0.91), "Tin", verts=18, bevel=0.01))
    p.append(cyl("Kettle", 0.12, 0.22, (0.25, 0, 0.86), "SteelDark", verts=14, bevel=0.01))
    p.append(cyl("Pipe", 0.05, 0.9, (0.38, 0.22, 1.2), "SteelDark", verts=10))
    p.append(box("Table", (1.2, 0.6, 0.05), (1.2, 0, 0.8), "Wood", 0.004))
    for x in (0.7, 1.7):
        for y in (-0.25, 0.25):
            p.append(box("Leg", (0.05, 0.05, 0.78), (x, y, 0.39), "Wood", 0.0))
    p.append(box("Crate", (0.5, 0.4, 0.35), (1.2, 0, 0.175), "WoodLight", 0.01))
    p.append(box("Sack", (0.45, 0.3, 0.25), (1.0, -0.05, 0.95), "Canvas", 0.06))
    p.append(cyl("Ladle", 0.012, 0.4, (-0.2, 0.05, 1.15), "Tin", rot=(R(20), 0, 0), verts=6))
    export("FieldStove", p)


reset()
for build in (mess_table, generator, fuel_drums, radio_mast, notice_board, clothesline, barracks_hut, field_stove):
    build()
print("[camp] done")
