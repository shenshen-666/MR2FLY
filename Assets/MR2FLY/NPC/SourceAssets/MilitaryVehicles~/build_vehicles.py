# MR2FLY 任務用軍用車輛：在 Blender 5.2 以程式建模，匯出含活動零件的 FBX。
# 執行：D:\blender.exe -b --factory-startup --python build_vehicles.py -- <輸出資料夾> [預覽資料夾]
# 單位公尺；Blender +Z 上、-Y 車頭（匯出 Forward -Z / Up Y，Unity 中車頭 = +Z）。
# 活動零件（車輪、車門、尾門、機槍塔、槍身）各自是獨立物件，原點在轉軸上。
# 座位與下車點是空物件：Seat_*（座面位置）、Exit_*（地面下車點）。左駕：Blender +X（面向 -Y 的左手邊）。
# 材質只當「插槽名稱」，Unity 端以同名 URP 材質重新對應；所有網格都有方盒投影 UV，可直接貼迷彩。
#
# 輪拱：車身零件以布林運算挖出圓弧輪拱（前輪預留轉向 30° 的空間），外側再加一圈外翻輪眉。
# 匯出前自動做穿模檢查（車輪含前輪 ±30° 轉向、車門、尾門、機槍塔對車身與彼此），有交疊就中止。
import bpy, bmesh, math, os, sys
from mathutils import Vector, Matrix
from mathutils.bvhtree import BVHTree

ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
OUT = ARGS[0] if ARGS else os.path.join(os.path.dirname(__file__), "out")
PREVIEW = ARGS[1] if len(ARGS) > 1 else None
os.makedirs(OUT, exist_ok=True)

COLORS = {
    "Olive": (0.17, 0.19, 0.10), "OliveDark": (0.09, 0.10, 0.06), "Camo": (0.25, 0.24, 0.15),
    "Canvas": (0.20, 0.22, 0.13), "Rubber": (0.025, 0.025, 0.025), "Steel": (0.30, 0.30, 0.30),
    "SteelDark": (0.05, 0.05, 0.05), "Glass": (0.05, 0.07, 0.08), "Light": (0.9, 0.88, 0.75),
    "RedLight": (0.6, 0.05, 0.03), "Wood": (0.30, 0.20, 0.10), "Amber": (0.8, 0.45, 0.05),
}
LUG_HEIGHT = 0.03


def reset():
    for o in list(bpy.data.objects):
        bpy.data.objects.remove(o, do_unlink=True)
    for block in (bpy.data.meshes, bpy.data.materials, bpy.data.cameras):
        for item in list(block):
            block.remove(item)


def material(name):
    m = bpy.data.materials.get(name)
    if m is None:
        m = bpy.data.materials.new(name)
        m.diffuse_color = (*COLORS[name], 1)
    return m


def finish(o, mat, bevel=0.0):
    o.data.materials.clear()
    o.data.materials.append(material(mat))
    if bevel > 0:
        mod = o.modifiers.new("Bevel", "BEVEL")
        mod.width = bevel
        mod.segments = 2
        mod.limit_method = "ANGLE"
    return o


def box(name, size, loc, mat, bevel=0.02, rot=(0, 0, 0)):
    bpy.ops.mesh.primitive_cube_add(size=1, location=loc, rotation=rot)
    o = bpy.context.object
    o.name = name
    o.scale = size
    bpy.ops.object.transform_apply(scale=True, rotation=True)
    return finish(o, mat, bevel)


def cyl(name, r, depth, loc, mat, axis="Z", verts=20, bevel=0.0):
    rot = {"X": (0, math.pi / 2, 0), "Y": (math.pi / 2, 0, 0), "Z": (0, 0, 0)}[axis] if isinstance(axis, str) else axis
    bpy.ops.mesh.primitive_cylinder_add(radius=r, depth=depth, location=loc, rotation=rot, vertices=verts)
    o = bpy.context.object
    o.name = name
    bpy.ops.object.transform_apply(rotation=True)
    for p in o.data.polygons:
        p.use_smooth = len(p.vertices) == 4
    return finish(o, mat, bevel)


def mesh_object(name, verts, faces, mat, bevel=0.0, smooth=False):
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(verts, [], faces)
    mesh.validate()
    o = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(o)
    if smooth:
        for p in o.data.polygons:
            p.use_smooth = True
    return finish(o, mat, bevel)


def hull(name, xb, xt, y0, y1, zb, zt0, zt1, mat, bevel=0.03, cx=0.0):
    """斜面箱：底寬 xb、頂寬 xt（半寬），y0（車頭側）到 y1，頂高由 zt0 漸變到 zt1。"""
    verts = [(cx - xb, y0, zb), (cx + xb, y0, zb), (cx + xb, y1, zb), (cx - xb, y1, zb),
             (cx - xt, y0, zt0), (cx + xt, y0, zt0), (cx + xt, y1, zt1), (cx - xt, y1, zt1)]
    faces = [(0, 3, 2, 1), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)]
    return mesh_object(name, verts, faces, mat, bevel)


def arc_tube(name, x0, x1, y, z, r_in, r_out, a0, a1, mat, seg=24):
    """沿 X 軸的弧形厚環（輪眉）：角度 a0→a1（度，0 = 車頭方向 -Y，90 = 正上方）。"""
    verts, faces = [], []
    for i in range(seg + 1):
        a = math.radians(a0 + (a1 - a0) * i / seg)
        dy, dz = -math.cos(a), math.sin(a)
        for x in (x0, x1):
            verts.append((x, y + dy * r_in, z + dz * r_in))
            verts.append((x, y + dy * r_out, z + dz * r_out))
    for i in range(seg):
        a, b = i * 4, (i + 1) * 4
        # 每段 4 點：x0 內、x0 外、x1 內、x1 外
        faces += [(a + 0, a + 1, b + 1, b + 0), (a + 2, b + 2, b + 3, a + 3),
                  (a + 1, a + 3, b + 3, b + 1), (a + 0, b + 0, b + 2, a + 2)]
    faces += [(0, 2, 3, 1), (seg * 4 + 0, seg * 4 + 1, seg * 4 + 3, seg * 4 + 2)]
    return mesh_object(name, verts, faces, mat, 0.01, smooth=True)


def arc_ring(name, y, z, r, minor, a0, a1, xs, mat):
    """沿 X 軸的細弧（帆布篷繫帶）：在 x = xs 的 YZ 平面上。"""
    o = arc_tube(name, xs - minor, xs + minor, y, z, r - minor, r + minor, a0, a1, mat, 32)
    return o


# ───────────────────────── 車輪與輪拱 ─────────────────────────

class W:
    """車輪規格：中心 (x, y)、半徑 r、胎寬 w；front = 會轉向；dual = 後輪雙胎（往內再一顆）。"""

    def __init__(self, tag, x, y, r, w, front=False, dual=False):
        self.tag, self.x, self.y, self.r, self.w, self.front, self.dual = tag, x, y, r, w, front, dual

    @property
    def side(self):
        return 1 if self.x > 0 else -1

    @property
    def clear(self):
        return 0.13 if self.front else 0.085   # 輪拱與胎面距離（含胎紋）；前輪多留轉向空間

    @property
    def inner(self):
        """車輪（含雙胎、轉向掃過範圍）最靠車身中心的 |x|。"""
        inner = abs(self.x) - self.w / 2 - (self.w * 0.95 if self.dual else 0)
        return inner - (0.32 if self.front else 0.06)


def wheel(spec):
    x, y, r, w = spec.x, spec.y, spec.r, spec.w
    side = spec.side
    parts = [cyl("Tire", r - 0.01, w, (x, y, r), "Rubber", "X", 32, 0.06),
             cyl("Rim", r * 0.58, w + 0.02, (x, y, r), "OliveDark", "X", 20, 0.015),
             cyl("RimDish", r * 0.42, w + 0.05, (x, y, r), "Olive", "X", 16, 0.01),
             cyl("Hub", r * 0.16, w + 0.12, (x, y, r), "Steel", "X", 12, 0.01)]
    # 輪轂螺帽
    for i in range(8):
        a = i / 8 * math.tau
        parts.append(cyl("LugNut", 0.022, w + 0.08, (x, y + math.cos(a) * r * 0.27, r + math.sin(a) * r * 0.27), "SteelDark", "X", 6))
    # 越野胎紋：兩排錯開的斜塊（人字紋）
    lugs = 22
    for i in range(lugs):
        a = i / lugs * math.tau
        for half in (-1, 1):
            off = half * w * 0.24
            ang = a + (half * 0.5 / lugs) * math.tau
            o = box("Lug", (w * 0.42, 0.07, LUG_HEIGHT * 2), (x + off, y + math.cos(ang) * (r - 0.01), r + math.sin(ang) * (r - 0.01)),
                    "Rubber", 0.0, (ang, 0, half * 0.25))
            parts.append(o)
    if spec.dual:
        dx = x - side * w * 0.95
        parts.append(cyl("DualTire", r - 0.01, w * 0.9, (dx, y, r), "Rubber", "X", 32, 0.06))
        for i in range(lugs):
            a = i / lugs * math.tau
            parts.append(box("Lug", (w * 0.8, 0.07, LUG_HEIGHT * 2), (dx, y + math.cos(a) * (r - 0.01), r + math.sin(a) * (r - 0.01)), "Rubber", 0.0, (a, 0, 0)))
    pivot_x = x - (side * w * 0.47 if spec.dual else 0)
    return part("Wheel_" + spec.tag, parts, (pivot_x, y, r))


def cutters(wheels):
    """每個車輪一支沿 X 軸的圓柱，用來在車身零件上挖出輪拱。"""
    result = []
    for s in wheels:
        outer = abs(s.x) + s.w / 2 + 0.4
        inner = s.inner
        bpy.ops.mesh.primitive_cylinder_add(radius=s.r + s.clear, depth=outer - inner, vertices=48,
                                            location=(s.side * (outer + inner) / 2, s.y, s.r), rotation=(0, math.pi / 2, 0))
        c = bpy.context.object
        c.name = "ArchCutter_" + s.tag
        bpy.ops.object.transform_apply(rotation=True)
        c.hide_render = True
        result.append(c)
    return result


def arch_cut(parts, cut_objs):
    """對與輪拱圓柱相交的車身零件套用布林差集（各零件都是封閉網格）。"""
    for p in parts:
        pmin, pmax = bounds(p)
        for c in cut_objs:
            cmin, cmax = bounds(c)
            if all(pmin[i] < cmax[i] and pmax[i] > cmin[i] for i in range(3)):
                mod = p.modifiers.new("Arch", "BOOLEAN")
                mod.operation = "DIFFERENCE"
                mod.solver = "EXACT"
                mod.object = c


def flares(wheels, mat, thickness=0.07, a0=-8, a1=188, extra=0.1):
    """外翻輪眉：沿輪拱外緣的一圈弧形厚邊。"""
    out = []
    for s in wheels:
        x_out = abs(s.x) + s.w / 2 + extra
        x_in = abs(s.x) - s.w / 2 - 0.02
        r_in = s.r + s.clear + 0.005
        out.append(arc_tube("Flare", s.side * x_in, s.side * x_out, s.y, s.r, r_in, r_in + thickness, a0, a1, mat))
    return out


def bounds(o):
    pts = [o.matrix_world @ Vector(c) for c in o.bound_box]
    return [min(p[i] for p in pts) for i in range(3)], [max(p[i] for p in pts) for i in range(3)]


def empty(name, loc, parent):
    e = bpy.data.objects.new(name, None)
    e.empty_display_size = 0.2
    e.location = loc
    bpy.context.collection.objects.link(e)
    e.parent = parent
    return e


def join(name, parts):
    for p in parts:
        bpy.context.view_layer.objects.active = p
        for mod in list(p.modifiers):
            try:
                bpy.ops.object.modifier_apply(modifier=mod.name)
            except RuntimeError:
                p.modifiers.remove(mod)
    bpy.ops.object.select_all(action="DESELECT")
    for p in parts:
        p.select_set(True)
    bpy.context.view_layer.objects.active = parts[0]
    if len(parts) > 1:
        bpy.ops.object.join()
    o = bpy.context.object
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    o.name = name
    o.data.name = name
    return o


def part(name, parts, pivot):
    """把零件合成一個物件，原點移到 pivot（轉軸）。"""
    o = join(name, parts)
    pivot = Vector(pivot)
    o.data.transform(Matrix.Translation(-pivot))
    o.location = pivot
    return o


def box_uv(o, scale=0.5):
    bm = bmesh.new()
    bm.from_mesh(o.data)
    uv = bm.loops.layers.uv.verify()
    m = o.matrix_world
    for f in bm.faces:
        n = f.normal
        ax = max(range(3), key=lambda i: abs(n[i]))
        for loop in f.loops:
            p = m @ loop.vert.co
            u, v = [(p.y, p.z), (p.x, p.z), (p.x, p.y)][ax]
            loop[uv].uv = (u * scale, v * scale)
    bm.to_mesh(o.data)
    bm.free()


def assemble(name, body_parts, movers, seats, exits, wheel_specs):
    cut_objs = cutters(wheel_specs)
    arch_cut(body_parts, cut_objs)
    root = bpy.data.objects.new(name, None)
    bpy.context.collection.objects.link(root)
    body = join("Body", body_parts)
    for c in cut_objs:
        bpy.data.objects.remove(c, do_unlink=True)
    for o in [body] + movers:
        box_uv(o)
        if o.parent is None:
            o.parent = root
    for k, v in seats.items():
        empty("Seat_" + k, v, root)
    for k, v in exits.items():
        empty("Exit_" + k, v, root)
    return root


# ───────────────────────── 穿模檢查 ─────────────────────────

def world_bvh(o, steer=0.0, pitch=None):
    deps = bpy.context.evaluated_depsgraph_get()
    ev = o.evaluated_get(deps)
    mesh = ev.to_mesh()
    m = o.matrix_world.copy()
    if steer:
        m = m @ Matrix.Rotation(math.radians(steer), 4, "Z")
    if pitch is not None:
        m = m @ Matrix.Rotation(math.radians(pitch), 4, "X")
    verts = [m @ v.co for v in mesh.vertices]
    polys = [list(p.vertices) for p in mesh.polygons]
    ev.to_mesh_clear()
    return BVHTree.FromPolygons(verts, polys)


def check_overlaps(root):
    objs = [o for o in root.children_recursive if o.type == "MESH"]
    body = next(o for o in objs if o.name == "Body")
    movers = [o for o in objs if o is not body]
    bad = []
    for o in movers:
        if o.name == "Gun":
            # 繞 X 軸：負值＝槍口（-Y）上仰，正值＝下俯；實際範圍上仰 70°、下俯 10°
            poses = [("俯仰", p) for p in (10, 0, -35, -70)]
        elif o.name in ("Wheel_FL", "Wheel_FR"):
            poses = [("轉向", st) for st in (0, -30, 30)]
        else:
            poses = [("", 0)]
        related = {o, o.parent} | set(o.children)
        others = [body] + [x for x in movers if x not in related]
        if o.name == "Gun":
            others = [x for x in others if x.name != "Turret"]
        for label, value in poses:
            a = world_bvh(o, value if label == "轉向" else 0, value if label == "俯仰" else None)
            for x in others:
                if a.overlap(world_bvh(x)):
                    bad.append(f"{o.name}{('(' + label + str(value) + ')') if label else ''} x {x.name}")
    bad = sorted(set(bad))
    print(f"[vehicles] {root.name} 穿模檢查：{'無交疊' if not bad else '；'.join(bad)}")
    return bad


def export(root, name):
    bad = check_overlaps(root)
    if bad:
        raise RuntimeError(f"{name} 仍有穿模：{bad}")
    # 巢狀子物件（槍身掛在機槍塔下）經 bake_space_transform 匯出後位置會錯（槍身跑到車外地上）：
    # 匯出前一律改掛到根物件、保持世界位置；Unity 建置時再把槍身掛回機槍塔
    for o in list(root.children_recursive):
        if o.parent is not None and o.parent != root:
            world = o.matrix_world.copy()
            o.parent = root
            o.matrix_world = world
    bpy.ops.object.select_all(action="DESELECT")
    objs = [root] + list(root.children_recursive)
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = root
    path = os.path.join(OUT, name + ".fbx")
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={"EMPTY", "MESH"},
                             axis_forward="-Z", axis_up="Y", apply_scale_options="FBX_SCALE_ALL",
                             apply_unit_scale=True, bake_space_transform=True, mesh_smooth_type="FACE",
                             add_leaf_bones=False, bake_anim=False)
    tris = sum(len(p.vertices) - 2 for o in objs if o.type == "MESH" for p in o.data.polygons)
    print(f"[vehicles] {name}: {tris} tris, {len(objs)} nodes -> {path}")


def preview(name, views=(((-1.0, -1.15, 0.55), "front"), ((1.2, 1.0, 0.7), "back"), ((-1.0, 0.0, 0.12), "side"))):
    if not PREVIEW:
        return
    os.makedirs(PREVIEW, exist_ok=True)
    scene = bpy.context.scene
    try:
        scene.render.engine = "BLENDER_WORKBENCH"
    except TypeError:
        pass
    scene.display.shading.light = "STUDIO"
    scene.display.shading.color_type = "MATERIAL"
    scene.display.shading.show_cavity = True
    scene.render.resolution_x, scene.render.resolution_y = 900, 600
    cam = bpy.data.objects.new("PreviewCam", bpy.data.cameras.new("PreviewCam"))
    bpy.context.collection.objects.link(cam)
    scene.camera = cam
    for d, tag in views:
        target = Vector((0, 0, 1.2))
        cam.location = target + Vector(d).normalized() * 11
        cam.rotation_euler = (target - cam.location).to_track_quat("-Z", "Y").to_euler()
        scene.render.filepath = os.path.join(PREVIEW, f"{name}_{tag}.png")
        bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(cam, do_unlink=True)


# ───────────────────────── 1. 輕型戰術車（含車頂機槍塔） ─────────────────────────
def build_ltv():
    reset()
    R, WD = 0.47, 0.38
    specs = [W("FL", -0.98, -1.62, R, WD, front=True), W("FR", 0.98, -1.62, R, WD, front=True),
             W("RL", -0.98, 1.62, R, WD), W("RR", 0.98, 1.62, R, WD)]
    b = []
    b.append(box("Frame", (0.9, 4.5, 0.22), (0, 0.05, 0.6), "OliveDark", 0.01))
    b.append(hull("Tub", 1.08, 1.08, -1.05, 2.35, 0.62, 1.32, 1.32, "Olive", 0.03))
    b.append(hull("Hood", 1.1, 1.0, -2.4, -1.0, 0.66, 1.24, 1.42, "Olive", 0.04))
    # 引擎蓋細節：中央隆起、散熱百葉
    b.append(hull("HoodBulge", 0.42, 0.36, -2.2, -1.15, 1.25, 1.3, 1.44, "Olive", 0.02))
    for i in range(6):
        b.append(box("Louver", (0.5, 0.03, 0.02), (0, -1.95 + i * 0.1, 1.33 + i * 0.019), "OliveDark", 0.0))
    b.append(box("Grille", (1.25, 0.06, 0.4), (0, -2.42, 0.98), "OliveDark", 0.01))
    for i in range(9):
        b.append(box("Slot", (0.06, 0.04, 0.28), (-0.48 + i * 0.12, -2.45, 1.0), "SteelDark", 0.0))
    for s in (-1, 1):
        b.append(cyl("HeadlightBezel", 0.135, 0.05, (s * 0.8, -2.43, 1.02), "OliveDark", "Y", 20))
        b.append(cyl("Headlight", 0.11, 0.06, (s * 0.8, -2.45, 1.02), "Light", "Y", 20))
        b.append(box("Blackout", (0.1, 0.04, 0.06), (s * 0.55, -2.45, 1.22), "Amber", 0.0))
        b.append(box("Mirror", (0.08, 0.12, 0.2), (s * 1.25, -1.05, 1.68), "SteelDark", 0.01))
        b.append(box("MirrorArm", (0.12, 0.03, 0.03), (s * 1.17, -1.05, 1.6), "SteelDark", 0.0))
        b.append(box("Taillight", (0.14, 0.04, 0.1), (s * 0.85, 2.37, 1.05), "RedLight", 0.0))
        b.append(cyl("AntennaBase", 0.04, 0.12, (s * 0.95, 2.2, 1.38), "SteelDark", "Z", 8))
        b.append(cyl("Antenna", 0.012, 1.6, (s * 0.95, 2.2, 2.2), "SteelDark", "Z", 6))
        b.append(box("Step", (0.12, 0.9, 0.05), (s * 1.12, -0.05, 0.6), "SteelDark", 0.0))
        b.append(box("TowHook", (0.08, 0.12, 0.12), (s * 0.6, -2.62, 0.68), "SteelDark", 0.0))
        b.append(box("Wiper", (0.4, 0.02, 0.02), (s * 0.45, -1.02, 1.5), "SteelDark", 0.0, (0, 0, 0)))
        b.append(box("RoofRail", (0.05, 1.9, 0.05), (s * 0.92, 0.03, 2.11), "OliveDark", 0.0))
        # 車尾油桶
        b.append(box("JerryCan", (0.18, 0.36, 0.48), (s * 0.55, 2.47, 1.6), "OliveDark", 0.02))
        b.append(box("JerryCap", (0.06, 0.06, 0.05), (s * 0.55, 2.4, 1.86), "SteelDark", 0.0))
    b.append(box("Bumper", (2.2, 0.18, 0.22), (0, -2.5, 0.68), "OliveDark", 0.02))
    b.append(box("Pintle", (0.12, 0.2, 0.1), (0, 2.45, 0.7), "SteelDark", 0.0))
    b.append(hull("Cabin", 1.08, 1.08, -0.98, 1.05, 1.32, 2.08, 2.08, "Olive", 0.03))
    b.append(hull("Windshield", 0.94, 0.9, -1.0, -0.96, 1.48, 2.0, 2.0, "Glass", 0.0))
    b.append(box("WindshieldBar", (0.06, 0.06, 0.55), (0, -1.0, 1.74), "Olive", 0.0))
    b.append(hull("CargoDeck", 1.05, 1.0, 1.05, 2.4, 1.32, 1.62, 1.62, "Olive", 0.03))
    b.append(box("RearHatch", (1.9, 0.05, 0.28), (0, 2.41, 1.45), "OliveDark", 0.01))
    b.append(cyl("TurretRing", 0.58, 0.12, (0, 0.1, 2.13), "OliveDark", "Z", 32, 0.01))
    b += flares(specs, "OliveDark")
    movers = []
    for s, y, tag in ((-1, -0.42, "FL"), (1, -0.42, "FR"), (-1, 0.5, "RL"), (1, 0.5, "RR")):
        x = s * 1.125   # 門板內面貼在車身外側，不嵌進車身
        door = [box("Panel", (0.07, 0.86, 0.62), (x, y, 1.66), "Olive", 0.015),
                box("Glass", (0.02, 0.62, 0.3), (x + s * 0.035, y + 0.04, 1.78), "Glass", 0.0),
                box("Handle", (0.04, 0.12, 0.04), (x + s * 0.05, y + 0.25, 1.52), "SteelDark", 0.0),
                cyl("Hinge", 0.02, 0.12, (x + s * 0.04, y - 0.4, 1.86), "SteelDark", "Z", 8),
                cyl("Hinge", 0.02, 0.12, (x + s * 0.04, y - 0.4, 1.46), "SteelDark", "Z", 8)]
        movers.append(part("Door_" + tag, door, (x, y - 0.43, 1.66)))
    # 機槍架在護盾上方的槍座：槍身在護盾開口之上，俯仰 -10°~70° 都不碰護盾與車頂
    gun = [cyl("Barrel", 0.035, 1.1, (0, -0.95, 2.86), "SteelDark", "Y", 10),
           cyl("Shroud", 0.06, 0.4, (0, -0.55, 2.86), "SteelDark", "Y", 12),
           box("Receiver", (0.16, 0.5, 0.18), (0, -0.15, 2.86), "SteelDark", 0.01),
           box("AmmoCan", (0.14, 0.24, 0.16), (0.2, -0.15, 2.84), "Olive", 0.01),
           box("Grips", (0.14, 0.06, 0.12), (0, 0.12, 2.82), "SteelDark", 0.0)]
    turret = [box("Shield", (1.0, 0.06, 0.5), (0, -0.42, 2.5), "Olive", 0.015),
              box("ShieldWindow", (0.3, 0.07, 0.14), (0, -0.42, 2.6), "Glass", 0.0),
              box("ShieldL", (0.06, 0.4, 0.42), (-0.5, -0.17, 2.47), "Olive", 0.015),
              box("ShieldR", (0.06, 0.4, 0.42), (0.5, -0.17, 2.47), "Olive", 0.015),
              cyl("Pintle", 0.05, 0.52, (0, -0.15, 2.48), "SteelDark", "Z", 10)]
    turret_obj = part("Turret", turret, (0, 0.1, 2.22))
    gun_obj = part("Gun", gun, (0, -0.15, 2.78))
    gun_obj.parent = turret_obj
    gun_obj.location = gun_obj.location - turret_obj.location
    for spec in specs:
        movers.append(wheel(spec))
    movers.append(turret_obj)
    seats = {"Driver": (0.45, -0.25, 1.15), "Front": (-0.45, -0.25, 1.15),
             "RearL": (-0.45, 0.65, 1.15), "RearR": (0.45, 0.65, 1.15), "Gunner": (0, 0.1, 0.92)}
    exits = {"FL": (-2.0, -0.4, 0), "FR": (2.0, -0.4, 0), "RL": (-2.0, 0.55, 0), "RR": (2.0, 0.55, 0)}
    root = assemble("MR2FLY_LTV", b, movers, seats, exits, specs)
    export(root, "MR2FLY_LTV")
    preview("MR2FLY_LTV")


# ───────────────────────── 2. 帆布運兵卡車（長車頭、雙後軸、林地迷彩） ─────────────────────────
def build_troop_truck():
    reset()
    specs = [W("FL", -1.0, -2.85, 0.55, 0.4, front=True), W("FR", 1.0, -2.85, 0.55, 0.4, front=True),
             W("M1L", -1.07, 1.75, 0.55, 0.36, dual=True), W("M1R", 1.07, 1.75, 0.55, 0.36, dual=True),
             W("M2L", -1.07, 2.95, 0.55, 0.36, dual=True), W("M2R", 1.07, 2.95, 0.55, 0.36, dual=True)]
    b = []
    for s in (-1, 1):
        b.append(box("Rail", (0.14, 7.0, 0.22), (s * 0.3, 0.1, 0.85), "OliveDark", 0.0))
    b.append(hull("Hood", 0.78, 0.7, -3.7, -2.15, 0.95, 1.72, 1.8, "Camo", 0.04))
    for i in range(5):
        b.append(box("HoodVent", (0.04, 0.5, 0.02), (-0.2 + i * 0.1, -2.6, 1.785), "OliveDark", 0.0))
    b.append(box("Radiator", (1.3, 0.08, 0.75), (0, -3.72, 1.3), "SteelDark", 0.01))
    for i in range(7):
        b.append(box("GrilleBar", (1.2, 0.05, 0.035), (0, -3.77, 0.98 + i * 0.105), "OliveDark", 0.0))
    b.append(box("Bumper", (2.45, 0.2, 0.22), (0, -3.85, 0.78), "OliveDark", 0.02))
    for s in (-1, 1):
        b.append(hull("Fender", 0.32, 0.3, -3.5, -2.2, 0.98, 1.36, 1.44, "Camo", 0.02, cx=s * 0.98))
        b.append(cyl("HeadlightBezel", 0.145, 0.06, (s * 0.98, -3.44, 1.5), "OliveDark", "Y", 20))
        b.append(cyl("Headlight", 0.12, 0.08, (s * 0.98, -3.48, 1.5), "Light", "Y", 20))
        b.append(box("LightGuard", (0.03, 0.03, 0.3), (s * 0.98, -3.56, 1.5), "SteelDark", 0.0))
        b.append(box("Mirror", (0.05, 0.08, 0.32), (s * 1.34, -2.26, 2.1), "SteelDark", 0.0))
        b.append(box("MirrorArm", (0.22, 0.03, 0.03), (s * 1.23, -2.26, 2.1), "SteelDark", 0.0))
        b.append(box("Taillight", (0.16, 0.04, 0.1), (s * 1.0, 3.75, 1.12), "RedLight", 0.0))
        b.append(box("MudFlap", (0.5, 0.03, 0.4), (s * 1.0, 3.62, 0.62), "Rubber", 0.0))
        b.append(box("CabStep", (0.25, 0.35, 0.04), (s * 1.05, -1.6, 0.75), "SteelDark", 0.0))
        b.append(box("TowHook", (0.1, 0.14, 0.14), (s * 0.7, -3.98, 0.78), "SteelDark", 0.0))
    b.append(cyl("FuelTank", 0.25, 1.0, (-0.95, -0.55, 0.95), "Olive", "Y", 18, 0.02))
    for y in (-0.85, -0.25):
        b.append(cyl("TankStrap", 0.26, 0.04, (-0.95, y, 0.95), "SteelDark", "Y", 18))
    b.append(cyl("AirTank", 0.16, 0.9, (0.95, -0.55, 0.95), "SteelDark", "Y", 14))
    b.append(cyl("Exhaust", 0.06, 1.4, (1.02, -0.88, 2.2), "SteelDark", "Z", 10))
    b.append(hull("Cab", 1.12, 1.12, -2.15, -0.95, 0.95, 2.55, 2.6, "Camo", 0.03))
    b.append(box("CabRoofLip", (2.28, 1.25, 0.05), (0, -1.55, 2.6), "OliveDark", 0.01))
    b.append(hull("Windshield", 0.98, 0.95, -2.19, -2.12, 1.85, 2.45, 2.45, "Glass", 0.0))
    b.append(box("WindshieldBar", (0.06, 0.06, 0.6), (0, -2.19, 2.15), "Camo", 0.0))
    b.append(box("CabRearGlass", (1.2, 0.04, 0.35), (0, -0.93, 2.2), "Glass", 0.0))
    b.append(box("BedFloor", (2.45, 4.45, 0.16), (0, 1.45, 1.32), "OliveDark", 0.01))
    for s in (-1, 1):
        b.append(box("SideBoard", (0.06, 4.45, 0.5), (s * 1.2, 1.45, 1.65), "Camo", 0.01))
        for i in range(5):
            b.append(box("Stake", (0.08, 0.08, 0.45), (s * 1.24, -0.6 + i * 1.02, 1.62), "OliveDark", 0.0))
        b.append(box("Bench", (0.4, 3.6, 0.08), (s * 0.95, 1.5, 1.82), "Wood", 0.01))
        b.append(box("BenchBack", (0.05, 3.6, 0.4), (s * 1.13, 1.5, 2.1), "Wood", 0.01))
        for i in range(9):
            b.append(box("TieLoop", (0.04, 0.05, 0.08), (s * 1.255, -0.65 + i * 0.5, 1.95), "SteelDark", 0.0))
    b.append(box("FrontBoard", (2.45, 0.06, 0.5), (0, -0.75, 1.65), "Camo", 0.01))
    # 帆布頂篷：前面封閉，後方開口，有拱形頂
    b.append(hull("CanvasL", 0.03, 0.03, -0.78, 3.66, 1.9, 2.95, 2.95, "Canvas", 0.0, cx=-1.22))
    b.append(hull("CanvasR", 0.03, 0.03, -0.78, 3.66, 1.9, 2.95, 2.95, "Canvas", 0.0, cx=1.22))
    b.append(hull("CanvasFront", 1.22, 1.22, -0.8, -0.74, 1.9, 2.95, 2.95, "Canvas", 0.0))
    bpy.ops.mesh.primitive_cylinder_add(radius=1.24, depth=4.46, location=(0, 1.44, 2.92), rotation=(math.pi / 2, 0, 0), vertices=32)
    roof = bpy.context.object
    roof.name = "CanvasRoof"
    roof.scale = (1, 0.42, 1)
    bpy.ops.object.transform_apply(scale=True, rotation=True)
    bm = bmesh.new(); bm.from_mesh(roof.data)
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if v.co.z < 2.9], context="VERTS")
    bm.to_mesh(roof.data); bm.free()
    for p in roof.data.polygons:
        p.use_smooth = True
    sol = roof.modifiers.new("Shell", "SOLIDIFY"); sol.thickness = 0.04
    b.append(finish(roof, "Canvas"))
    bpy.ops.mesh.primitive_circle_add(radius=1.24, vertices=32, fill_type="NGON", location=(0, -0.77, 2.92), rotation=(math.pi / 2, 0, 0))
    cap = bpy.context.object
    cap.name = "CanvasCap"
    cap.scale = (1, 0.42, 1)
    bpy.ops.object.transform_apply(scale=True, rotation=True)
    bm = bmesh.new(); bm.from_mesh(cap.data)
    bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:], plane_co=(0, 0, 2.92), plane_no=(0, 0, 1), clear_inner=True)
    bm.to_mesh(cap.data); bm.free()
    sol = cap.modifiers.new("Shell", "SOLIDIFY"); sol.thickness = 0.04
    b.append(finish(cap, "Canvas"))
    # 篷頂繫帶：沿拱形外緣的細弧（貼在帆布外，不穿出篷側）
    for i in range(5):
        y = -0.6 + i * 1.02
        verts, faces = [], []
        seg = 24
        for k in range(seg + 1):
            a = math.pi * k / seg
            x, z = math.cos(a) * 1.265, 2.92 + math.sin(a) * 1.265 * 0.42 + 0.02
            for dy in (-0.03, 0.03):
                verts.append((x, y + dy, z))
                verts.append((x * 0.985, y + dy, z - 0.025))
        for k in range(seg):
            a0, a1 = k * 4, (k + 1) * 4
            faces += [(a0, a1, a1 + 2, a0 + 2), (a0 + 1, a0 + 3, a1 + 3, a1 + 1), (a0, a0 + 1, a1 + 1, a1), (a0 + 2, a1 + 2, a1 + 3, a0 + 3)]
        b.append(mesh_object("Strap", verts, faces, "OliveDark"))
    b += flares(specs[:2], "OliveDark", 0.06, a0=-5, a1=185)
    # 後輪：車斗下的直邊擋泥板（後軸上方）
    for s in (-1, 1):
        b.append(box("RearGuard", (0.62, 2.35, 0.04), (s * 0.9, 2.35, 1.215), "OliveDark", 0.0))
    movers = []
    for s, tag in ((-1, "L"), (1, "R")):
        x = s * 1.165
        door = [box("Panel", (0.07, 0.9, 1.15), (x, -1.6, 1.85), "Camo", 0.015),
                box("Glass", (0.02, 0.7, 0.45), (x + s * 0.035, -1.58, 2.15), "Glass", 0.0),
                box("Handle", (0.04, 0.12, 0.04), (x + s * 0.05, -1.3, 1.8), "SteelDark", 0.0),
                cyl("Hinge", 0.022, 0.14, (x + s * 0.04, -2.02, 2.2), "SteelDark", "Z", 8),
                cyl("Hinge", 0.022, 0.14, (x + s * 0.04, -2.02, 1.5), "SteelDark", "Z", 8)]
        movers.append(part("Door_" + tag, door, (x, -2.05, 1.85)))
    tail = [box("Gate", (2.3, 0.06, 0.48), (0, 3.72, 1.66), "Camo", 0.01)]
    for i in range(4):
        tail.append(box("GateRib", (0.06, 0.08, 0.44), (-0.9 + i * 0.6, 3.75, 1.66), "OliveDark", 0.0))
    movers.append(part("Tailgate", tail, (0, 3.72, 1.42)))
    for spec in specs:
        movers.append(wheel(spec))
    seats = {"Driver": (0.5, -1.55, 1.42), "Front": (-0.5, -1.55, 1.42)}
    for i in range(4):
        seats[f"BenchL{i}"] = (-0.95, 0.15 + i * 0.85, 1.86)
        seats[f"BenchR{i}"] = (0.95, 0.15 + i * 0.85, 1.86)
    exits = {"L": (-2.1, -1.6, 0), "R": (2.1, -1.6, 0), "Rear": (0, 4.7, 0)}
    root = assemble("MR2FLY_TroopTruck", b, movers, seats, exits, specs)
    export(root, "MR2FLY_TroopTruck")
    preview("MR2FLY_TroopTruck")


# ───────────────────────── 3. 現代平頭迷彩貨卡（柵欄車斗） ─────────────────────────
def build_cargo_truck():
    reset()
    specs = [W("FL", -1.02, -2.6, 0.6, 0.45, front=True), W("FR", 1.02, -2.6, 0.6, 0.45, front=True),
             W("RL", -1.02, 2.2, 0.6, 0.45), W("RR", 1.02, 2.2, 0.6, 0.45)]
    b = []
    for s in (-1, 1):
        b.append(box("Rail", (0.14, 6.6, 0.24), (s * 0.32, 0.1, 0.9), "OliveDark", 0.0))
    b.append(hull("Cab", 1.22, 1.2, -3.45, -1.6, 1.0, 2.95, 3.05, "Camo", 0.05))
    b.append(hull("CabNose", 1.22, 1.2, -3.55, -3.4, 1.0, 2.0, 2.0, "Camo", 0.03))
    b.append(hull("Windshield", 1.08, 1.06, -3.5, -3.43, 2.1, 2.82, 2.82, "Glass", 0.0))
    b.append(box("WindshieldBar", (0.06, 0.06, 0.72), (0, -3.5, 2.46), "Camo", 0.0))
    b.append(box("Visor", (2.3, 0.35, 0.06), (0, -3.5, 2.95), "Camo", 0.01))
    b.append(box("RoofHatch", (0.7, 0.7, 0.06), (0, -2.4, 3.1), "OliveDark", 0.01))
    b.append(box("GrillePlate", (1.6, 0.05, 0.75), (0, -3.58, 1.55), "SteelDark", 0.01))
    for r in range(3):
        for c in range(6):
            bpy.ops.mesh.primitive_cylinder_add(radius=0.11, depth=0.05, vertices=6, location=(-0.65 + c * 0.26 + (r % 2) * 0.13, -3.61, 1.3 + r * 0.24), rotation=(math.pi / 2, 0, 0))
            h = bpy.context.object
            h.name = "Hex"
            bpy.ops.object.transform_apply(rotation=True)
            b.append(finish(h, "Camo", 0.01))
    b.append(box("Bumper", (2.5, 0.3, 0.32), (0, -3.6, 0.9), "OliveDark", 0.02))
    for s in (-1, 1):
        b.append(box("Headlight", (0.32, 0.05, 0.14), (s * 0.95, -3.76, 1.0), "Light", 0.0))
        b.append(box("Indicator", (0.12, 0.05, 0.08), (s * 1.15, -3.76, 1.0), "Amber", 0.0))
        b.append(box("Mirror", (0.06, 0.12, 0.42), (s * 1.44, -3.2, 2.35), "SteelDark", 0.0))
        b.append(box("MirrorArm", (0.25, 0.03, 0.03), (s * 1.33, -3.2, 2.35), "SteelDark", 0.0))
        b.append(box("GrabHandle", (0.03, 0.03, 0.6), (s * 1.24, -1.67, 2.1), "SteelDark", 0.0))
        b.append(box("StepBox", (0.22, 0.45, 0.3), (s * 1.08, -1.5, 0.92), "SteelDark", 0.01))
        b.append(box("Taillight", (0.18, 0.04, 0.1), (s * 1.0, 3.42, 1.15), "RedLight", 0.0))
        b.append(box("MudFlap", (0.55, 0.03, 0.45), (s * 1.02, 3.0, 0.7), "Rubber", 0.0))
    b.append(cyl("FuelTank", 0.28, 1.0, (-1.0, -0.9, 1.0), "SteelDark", "Y", 18, 0.02))
    b.append(box("ToolBox", (0.4, 0.8, 0.4), (1.0, -0.6, 1.0), "OliveDark", 0.01))
    b.append(cyl("Exhaust", 0.07, 1.6, (1.15, -1.55, 2.35), "SteelDark", "Z", 10))
    b.append(box("BedFloor", (2.45, 4.9, 0.18), (0, 0.95, 1.4), "OliveDark", 0.01))
    for s in (-1, 1):
        b.append(box("SidePanel", (0.06, 4.9, 0.55), (s * 1.22, 0.95, 1.76), "Camo", 0.01))
        for i in range(6):
            b.append(box("Rib", (0.07, 0.06, 0.5), (s * 1.26, -1.25 + i * 0.88, 1.76), "OliveDark", 0.0))
        for i in range(5):
            b.append(cyl("Post", 0.03, 0.75, (s * 1.2, -1.4 + i * 1.18, 2.4), "OliveDark", "Z", 8))
        for z in (2.45, 2.75):
            b.append(cyl("RailBar", 0.025, 4.8, (s * 1.2, 0.95, z), "OliveDark", "Y", 8))
        b.append(box("Bench", (0.38, 4.2, 0.08), (s * 0.97, 1.0, 1.9), "OliveDark", 0.01))
    b.append(box("Headboard", (2.45, 0.08, 1.4), (0, -1.5, 2.15), "Camo", 0.01))
    b += flares(specs, "OliveDark", 0.08, a0=-6, a1=186, extra=0.06)
    movers = []
    for s, tag in ((-1, "L"), (1, "R")):
        x = s * 1.265
        door = [box("Panel", (0.07, 1.05, 1.42), (x, -2.65, 2.17), "Camo", 0.015),
                box("Glass", (0.02, 0.8, 0.5), (x + s * 0.035, -2.6, 2.5), "Glass", 0.0),
                box("Handle", (0.04, 0.14, 0.04), (x + s * 0.05, -2.25, 2.05), "SteelDark", 0.0)]
        movers.append(part("Door_" + tag, door, (x, -3.17, 2.17)))
    gate = [box("Gate", (2.36, 0.06, 0.52), (0, 3.45, 1.79), "Camo", 0.01)]
    for i in range(4):
        gate.append(box("GateRib", (0.06, 0.08, 0.48), (-0.9 + i * 0.6, 3.49, 1.79), "OliveDark", 0.0))
    movers.append(part("Tailgate", gate, (0, 3.45, 1.53)))
    for spec in specs:
        movers.append(wheel(spec))
    seats = {"Driver": (0.55, -2.65, 1.75), "Front": (-0.55, -2.65, 1.75)}
    for i in range(4):
        seats[f"BenchL{i}"] = (-0.97, -0.4 + i * 0.95, 1.94)
        seats[f"BenchR{i}"] = (0.97, -0.4 + i * 0.95, 1.94)
    exits = {"L": (-2.2, -2.6, 0), "R": (2.2, -2.6, 0), "Rear": (0, 4.5, 0)}
    root = assemble("MR2FLY_CargoTruck", b, movers, seats, exits, specs)
    export(root, "MR2FLY_CargoTruck")
    preview("MR2FLY_CargoTruck")


# ───────────────────────── 4. 迫擊砲（任務 8 的摧毀目標） ─────────────────────────
def build_mortar():
    reset()
    parts = [cyl("Baseplate", 0.32, 0.06, (0, 0, 0.03), "OliveDark", "Z", 20, 0.01),
             cyl("Tube", 0.05, 1.05, (0, 0, 0), "Olive", "Z", 14)]
    tube = parts[1]
    tube.rotation_euler = (math.radians(-40), 0, 0)
    tube.location = (0, -0.3, 0.45)
    for s in (-1, 1):
        leg = cyl("Leg", 0.018, 0.75, (0, 0, 0), "SteelDark", "Z", 8)
        leg.rotation_euler = (math.radians(15), math.radians(s * 20), 0)
        leg.location = (s * 0.14, -0.55, 0.35)
        parts.append(leg)
    parts.append(box("Sight", (0.06, 0.1, 0.1), (0.08, -0.45, 0.65), "SteelDark", 0.0))
    root = bpy.data.objects.new("MR2FLY_Mortar", None)
    bpy.context.collection.objects.link(root)
    body = join("Body", parts)
    box_uv(body)
    body.parent = root
    bpy.ops.object.select_all(action="DESELECT")
    for o in (root, body):
        o.select_set(True)
    bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, "MR2FLY_Mortar.fbx"), use_selection=True, object_types={"EMPTY", "MESH"},
                             axis_forward="-Z", axis_up="Y", apply_scale_options="FBX_SCALE_ALL", apply_unit_scale=True,
                             bake_space_transform=True, mesh_smooth_type="FACE", add_leaf_bones=False, bake_anim=False)
    print("[vehicles] MR2FLY_Mortar exported")


build_ltv()
build_troop_truck()
build_cargo_truck()
build_mortar()
print("[vehicles] done")
