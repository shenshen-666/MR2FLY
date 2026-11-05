"""Procedural model of the 'RECON Surveillance UAV' quadcopter (reference image).
Run inside Blender 5.2 (via Blender MCP execute_code, or: blender --python build_drone.py).
Axes: +X = nose (camera), +Z = up. 1 unit ~ 10 cm.
"""
import bpy, bmesh, math, os
from mathutils import Vector, Matrix

scene = bpy.context.scene

# ---------------------------------------------------------------- clean scene
for o in list(bpy.data.objects):
    bpy.data.objects.remove(o, do_unlink=True)
for coll in (bpy.data.meshes, bpy.data.curves, bpy.data.materials, bpy.data.lights, bpy.data.cameras):
    for b in list(coll):
        if b.users == 0:
            coll.remove(b)

col = bpy.data.collections.get("Drone") or bpy.data.collections.new("Drone")
if col.name not in scene.collection.children:
    scene.collection.children.link(col)

root = bpy.data.objects.new("Drone_Root", None)
col.objects.link(root)

# ---------------------------------------------------------------- materials
def mat(name, color, metal=0.0, rough=0.5, coat=0.0, **extra):
    m = bpy.data.materials.new(name)
    try:
        m.use_nodes = True
    except Exception:
        pass
    b = m.node_tree.nodes.get("Principled BSDF")
    b.inputs["Base Color"].default_value = (*color, 1.0)
    b.inputs["Metallic"].default_value = metal
    b.inputs["Roughness"].default_value = rough
    b.inputs["Coat Weight"].default_value = coat
    for k, v in extra.items():
        b.inputs[k].default_value = v
    return m

def carbon_mat():
    m = mat("Carbon", (0.03, 0.03, 0.033), rough=0.35, coat=0.6)
    nt = m.node_tree
    b = nt.nodes["Principled BSDF"]
    tc = nt.nodes.new("ShaderNodeTexCoord")
    chk = nt.nodes.new("ShaderNodeTexChecker")
    chk.inputs["Scale"].default_value = 90.0
    chk.inputs["Color1"].default_value = (0.045, 0.045, 0.05, 1)
    chk.inputs["Color2"].default_value = (0.018, 0.018, 0.02, 1)
    bump = nt.nodes.new("ShaderNodeBump")
    bump.inputs["Strength"].default_value = 0.08
    nt.links.new(tc.outputs["Object"], chk.inputs["Vector"])
    nt.links.new(chk.outputs["Color"], b.inputs["Base Color"])
    nt.links.new(chk.outputs["Fac"], bump.inputs["Height"])
    nt.links.new(bump.outputs["Normal"], b.inputs["Normal"])
    return m

M_CARBON = carbon_mat()
M_SHELL  = mat("Shell_Gunmetal", (0.11, 0.115, 0.12), metal=0.55, rough=0.42, coat=0.2)
M_BLACK  = mat("Black_Plastic", (0.018, 0.018, 0.02), rough=0.45)
M_ANOD   = mat("Black_Anodized", (0.02, 0.02, 0.022), metal=0.85, rough=0.32)
M_PROP   = mat("Prop_Grey", (0.06, 0.062, 0.066), rough=0.3, coat=0.3)
M_COPPER = mat("Copper_Winding", (0.62, 0.26, 0.08), metal=1.0, rough=0.35)
M_RED    = mat("Wire_Red", (0.55, 0.02, 0.02), rough=0.35, coat=0.4)
M_STEEL  = mat("Steel", (0.6, 0.6, 0.62), metal=1.0, rough=0.28)
M_LENS   = mat("Lens_Glass", (0.0, 0.0, 0.0), rough=0.03, coat=1.0,
               **{"Thin Film Thickness": 450.0, "Thin Film IOR": 1.38})
M_BATT   = mat("Battery", (0.035, 0.036, 0.04), rough=0.55)
M_STRAP  = mat("Velcro", (0.012, 0.012, 0.012), rough=0.95)
M_TEXT   = mat("Print_Light", (0.55, 0.56, 0.58), rough=0.5)
M_VENT   = mat("Vent_Dark", (0.005, 0.005, 0.005), rough=0.8)
M_PCB    = mat("PCB", (0.01, 0.03, 0.02), rough=0.4)

# ---------------------------------------------------------------- helpers
def finish(ob, bevel=0.0, segs=3, smooth=True):
    if smooth:
        ob.data.shade_smooth()
    if bevel > 0:
        md = ob.modifiers.new("Bevel", "BEVEL")
        md.width = bevel
        md.segments = segs
        md.limit_method = "ANGLE"
        md.angle_limit = math.radians(30)
        md.harden_normals = True
    return ob

def link(ob, material=None):
    col.objects.link(ob)
    ob.parent = root
    if material is not None:
        ob.data.materials.append(material)
    return ob

def mesh_obj(name, bm, material, bevel=0.0, smooth=True):
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    ob = link(bpy.data.objects.new(name, me), material)
    return finish(ob, bevel, smooth=smooth)

def bm_box(bm, size, matrix=Matrix()):
    r = bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.transform(bm, matrix=matrix @ Matrix.Diagonal((*size, 1.0)), verts=r["verts"])

def bm_cyl(bm, r1, depth, matrix=Matrix(), r2=None, segs=48):
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs,
                          radius1=r1, radius2=r1 if r2 is None else r2, depth=depth, matrix=matrix)

def T(x, y, z):
    return Matrix.Translation((x, y, z))

def box(name, center, size, material, bevel=0.0, rot_z=0.0):
    bm = bmesh.new()
    bm_box(bm, size, T(*center) @ Matrix.Rotation(rot_z, 4, "Z"))
    return mesh_obj(name, bm, material, bevel)

def cyl(name, center, r, depth, material, bevel=0.0, axis="Z", r2=None, segs=48):
    rot = {"Z": Matrix(), "X": Matrix.Rotation(math.pi / 2, 4, "Y"), "Y": Matrix.Rotation(math.pi / 2, 4, "X")}[axis]
    bm = bmesh.new()
    bm_cyl(bm, r, depth, T(*center) @ rot, r2=r2, segs=segs)
    return mesh_obj(name, bm, material, bevel)

def fillet(pts, f=0.08, k=6):
    """Round the corners of a polyline with quadratic-bezier arcs."""
    pts = [Vector(p) for p in pts]
    out = [pts[0]]
    for i in range(1, len(pts) - 1):
        A, P, B = pts[i - 1], pts[i], pts[i + 1]
        fa = min(f, (A - P).length * 0.45)
        fb = min(f, (B - P).length * 0.45)
        p1 = P + (A - P).normalized() * fa
        p2 = P + (B - P).normalized() * fb
        for j in range(k + 1):
            t = j / k
            out.append((1 - t) ** 2 * p1 + 2 * (1 - t) * t * P + t ** 2 * p2)
    out.append(pts[-1])
    return out

def tube(name, pts, radius, material, f=0.08):
    cu = bpy.data.curves.new(name, "CURVE")
    cu.dimensions = "3D"
    cu.bevel_depth = radius
    cu.bevel_resolution = 5
    cu.use_fill_caps = True
    pts = fillet(pts, f)
    sp = cu.splines.new("POLY")
    sp.points.add(len(pts) - 1)
    for p, c in zip(sp.points, pts):
        p.co = (c.x, c.y, c.z, 1.0)
    return link(bpy.data.objects.new(name, cu), material)

# ---------------------------------------------------------------- frame
box("Frame_BottomPlate", (0.05, 0, 0.03), (2.3, 0.62, 0.05), M_CARBON, 0.01)
box("Frame_RearTopPlate", (-0.62, 0, 0.30), (1.15, 0.58, 0.04), M_CARBON, 0.008)
box("FC_Stack", (-0.55, 0, 0.16), (0.5, 0.42, 0.07), M_PCB, 0.006)
box("ESC_Board", (0.35, 0, 0.09), (0.55, 0.42, 0.05), M_PCB, 0.006)

bm = bmesh.new()
for x in (-1.12, -0.18):
    for y in (-0.23, 0.23):
        bm_cyl(bm, 0.028, 0.25, T(x, y, 0.175), segs=16)
mesh_obj("Standoffs", bm, M_STEEL, 0.004)

MOTORS = [(1.35, -1.55), (1.35, 1.55), (-1.35, -1.55), (-1.35, 1.55)]

def arm(i, root2, tip2):
    d = Vector((tip2[0] - root2[0], tip2[1] - root2[1], 0.0))
    L = d.length
    M = T(root2[0], root2[1], 0.05) @ Matrix.Rotation(math.atan2(d.y, d.x), 4, "Z")
    bm = bmesh.new()
    W, H = 0.24, 0.075
    def B(u0, u1, v0, v1):
        bm_box(bm, (u1 - u0, v1 - v0, H), M @ T((u0 + u1) / 2, (v0 + v1) / 2, 0))
    B(0, L, -W / 2, -W / 2 + 0.055)          # rails
    B(0, L, W / 2 - 0.055, W / 2)
    B(0, 0.28, -W / 2, W / 2)                 # solid root
    B(L - 0.22, L, -W / 2, W / 2)             # solid tip
    span0, span1, n = 0.28, L - 0.22, 3
    for k in range(1, n):                     # cross bars -> ladder cut-outs
        u = span0 + (span1 - span0) * k / n
        B(u - 0.035, u + 0.035, -W / 2, W / 2)
    mesh_obj(f"Arm_{i}", bm, M_CARBON, 0.008)
    cyl(f"MotorPad_{i}", (tip2[0], tip2[1], 0.05), 0.2, H, M_CARBON, 0.008)

for i, (mx, my) in enumerate(MOTORS):
    arm(i, (math.copysign(0.42, mx), math.copysign(0.14, my)), (mx, my))

# ---------------------------------------------------------------- motors + props
def prop_blades(name, cx, cy, z, ang, spin):
    bm = bmesh.new()
    R, r0, N = 0.95, 0.07, 24
    for s in (1, -1):
        rings = []
        for i in range(N + 1):
            t = i / N
            r = r0 + (R - r0) * t
            chord = (0.08 + 0.17 * math.sin(math.pi * t ** 0.6)) * (1 - 0.7 * t ** 4)
            th = 0.022 * (1 - 0.6 * t)
            pitch = math.radians(14 - 8 * t) * spin
            sweep = -0.07 * t ** 2
            sec = [(0.5 * chord, 0.0), (0.0, th), (-0.5 * chord, 0.0), (0.05 * chord, -th * 0.4)]
            ring = []
            for (yc, zc) in sec:
                yy = yc * math.cos(pitch) - zc * math.sin(pitch) + sweep
                zz = yc * math.sin(pitch) + zc * math.cos(pitch)
                ring.append(bm.verts.new((s * r, s * yy, zz)))
            rings.append(ring)
        for a, b in zip(rings[:-1], rings[1:]):
            for j in range(4):
                k = (j + 1) % 4
                bm.faces.new((a[j], a[k], b[k], b[j]) if s > 0 else (a[j], b[j], b[k], a[k]))
        bm.faces.new(rings[-1] if s > 0 else list(reversed(rings[-1])))
        bm.faces.new(list(reversed(rings[0])) if s > 0 else rings[0])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bmesh.ops.transform(bm, matrix=T(cx, cy, z) @ Matrix.Rotation(ang, 4, "Z"), verts=bm.verts)
    ob = mesh_obj(name, bm, M_PROP)
    sub = ob.modifiers.new("Subsurf", "SUBSURF")
    sub.levels = 2
    sub.render_levels = 2
    return ob

PROP_ANGLES = [math.radians(a) for a in (28, -35, 150, -12)]
for i, (mx, my) in enumerate(MOTORS):
    z0 = 0.0875
    cyl(f"Motor_{i}_Base", (mx, my, z0 + 0.03), 0.19, 0.06, M_ANOD, 0.012)
    cyl(f"Motor_{i}_Stator", (mx, my, z0 + 0.12), 0.165, 0.13, M_COPPER, 0.004)
    bm = bmesh.new()
    for k in range(12):
        a = 2 * math.pi * k / 12
        bm_box(bm, (0.035, 0.06, 0.13),
               T(mx + 0.17 * math.cos(a), my + 0.17 * math.sin(a), z0 + 0.12) @ Matrix.Rotation(a, 4, "Z"))
    mesh_obj(f"Motor_{i}_Ribs", bm, M_ANOD, 0.006)
    cyl(f"Motor_{i}_Bell", (mx, my, z0 + 0.255), 0.19, 0.14, M_ANOD, 0.015)
    cyl(f"Motor_{i}_Cap", (mx, my, z0 + 0.34), 0.12, 0.03, M_ANOD, 0.008)
    cyl(f"Motor_{i}_Hub", (mx, my, z0 + 0.38), 0.085, 0.05, M_PROP, 0.01)
    spin = 1 if (i in (0, 3)) else -1
    prop_blades(f"Prop_{i}", mx, my, z0 + 0.38, PROP_ANGLES[i], spin)
    cyl(f"Motor_{i}_Nut", (mx, my, z0 + 0.43), 0.06, 0.06, M_ANOD, 0.01, segs=6)
    cyl(f"Motor_{i}_NutTop", (mx, my, z0 + 0.475), 0.05, 0.03, M_ANOD, 0.012, r2=0.03)

# ---------------------------------------------------------------- top cover (angular shell)
def profile(x, w, z0, z1, c):
    return [(x, -w, z0), (x, -w, z1 - c), (x, -w + c, z1), (x, w - c, z1), (x, w, z1 - c), (x, w, z0)]

profiles = [
    profile(-0.20, 0.42, 0.06, 0.50, 0.14),
    profile(0.72, 0.44, 0.06, 0.52, 0.15),
    profile(1.10, 0.36, 0.30, 0.47, 0.09),
]
bm = bmesh.new()
rings = [[bm.verts.new(v) for v in p] for p in profiles]
for a, b in zip(rings[:-1], rings[1:]):
    for j in range(6):
        k = (j + 1) % 6
        bm.faces.new((a[j], a[k], b[k], b[j]))
bm.faces.new(list(reversed(rings[0])))
bm.faces.new(rings[-1])
bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
mesh_obj("Shell_TopCover", bm, M_SHELL, 0.018)

# vents (3 slanted slots)
for k, x in enumerate((-0.02, 0.06, 0.14)):
    box(f"Vent_{k}", (x, -0.14, 0.505), (0.035, 0.17, 0.03), M_VENT, 0.008, rot_z=math.radians(-25))

# light accent stripe along the top edge
box("Shell_Stripe", (0.55, -0.285, 0.517), (0.6, 0.012, 0.012), M_TEXT, 0.0, rot_z=math.radians(3))

# cover screws
bm = bmesh.new()
for (x, y, z) in ((-0.1, -0.33, 0.505), (-0.1, 0.33, 0.505), (0.85, -0.3, 0.505), (0.85, 0.3, 0.505)):
    bm_cyl(bm, 0.032, 0.03, T(x, y, z), segs=24)
mesh_obj("Shell_Screws", bm, M_STEEL, 0.01)

# printed label (text along +Y, readable from the front-left like the reference)
font = None
for fp in ("C:/Windows/Fonts/arialbd.ttf", "C:/Windows/Fonts/segoeuib.ttf"):
    if os.path.exists(fp):
        font = bpy.data.fonts.load(fp, check_existing=True)
        break

def label(name, body, size, x, y):
    cu = bpy.data.curves.new(name, "FONT")
    cu.body = body
    cu.size = size
    cu.extrude = 0.002
    if font:
        cu.font = font
    ob = link(bpy.data.objects.new(name, cu), M_TEXT)
    ob.location = (x, y, 0.522)
    ob.rotation_euler = (0, 0, math.radians(90))
    return ob

label("Label_RECON", "// RECON", 0.13, 0.58, -0.25)
label("Label_Sub", "SURVEILLANCE UAV", 0.052, 0.68, -0.25)

# ---------------------------------------------------------------- front camera
box("Camera_Housing", (1.18, 0, 0.23), (0.4, 0.42, 0.38), M_BLACK, 0.025)
cyl("Camera_LensBarrel", (1.40, 0, 0.23), 0.165, 0.06, M_ANOD, 0.01, axis="X")
cyl("Camera_LensRing", (1.435, 0, 0.23), 0.14, 0.02, M_STEEL, 0.004, axis="X")
bm = bmesh.new()
bmesh.ops.create_uvsphere(bm, u_segments=48, v_segments=24, radius=1.0,
                          matrix=T(1.44, 0, 0.23) @ Matrix.Diagonal((0.045, 0.125, 0.125, 1)))
mesh_obj("Camera_Glass", bm, M_LENS)
for s in (-1, 1):
    cyl(f"Camera_Bolt_{'L' if s < 0 else 'R'}", (1.0, s * 0.215, 0.23), 0.03, 0.02, M_STEEL, 0.006, axis="Y")

# ---------------------------------------------------------------- battery + strap + wires
box("Battery", (-0.66, 0, 0.50), (1.15, 0.56, 0.36), M_BATT, 0.045)
box("Battery_Strap", (-0.38, 0, 0.40), (0.24, 0.6, 0.61), M_STRAP, 0.03)
box("Battery_Strap_Buckle", (-0.38, -0.25, 0.705), (0.26, 0.12, 0.02), M_STRAP, 0.008)

tube("Wire_Main_A", [(-0.1, -0.2, 0.40), (0.0, -0.33, 0.40), (0.05, -0.36, 0.20), (0.25, -0.28, 0.10)], 0.02, M_RED)
tube("Wire_Main_B", [(-0.1, -0.12, 0.38), (0.02, -0.25, 0.36), (0.1, -0.3, 0.16), (0.35, -0.2, 0.10)], 0.018, M_RED)
tube("Wire_Motor_FR", [(0.5, -0.15, 0.08), (0.85, -0.45, 0.1), (1.2, -1.35, 0.1)], 0.012, M_RED, f=0.12)
tube("Wire_Rear", [(-1.2, -0.25, 0.32), (-1.25, -0.32, 0.2), (-1.0, -0.3, 0.1)], 0.015, M_RED)

# ---------------------------------------------------------------- antenna
cyl("Antenna_Base", (-1.05, 0.2, 0.36), 0.065, 0.12, M_ANOD, 0.01)
bm = bmesh.new()
bm_cyl(bm, 0.048, 1.5, T(0, 0, 0.75), r2=0.04, segs=32)
bmesh.ops.create_uvsphere(bm, u_segments=32, v_segments=12, radius=0.04, matrix=T(0, 0, 1.5))
for z in (0.08, 0.2):  # rubber ribs near the base
    bm_cyl(bm, 0.056, 0.03, T(0, 0, z), segs=32)
ant = mesh_obj("Antenna_Whip", bm, M_BLACK)
ant.location = (-1.05, 0.2, 0.42)
ant.rotation_euler = (math.radians(-3), math.radians(-4), 0)

# ---------------------------------------------------------------- landing gear
for s, side in ((-1, "L"), (1, "R")):
    tube(f"Gear_{side}", [(0.5, s * 0.27, 0.0), (0.78, s * 0.66, -0.94),
                          (-0.78, s * 0.66, -0.94), (-0.5, s * 0.27, 0.0)], 0.038, M_BLACK, f=0.14)
    for x in (0.5, -0.5):
        box(f"Gear_Mount_{side}{'F' if x > 0 else 'B'}", (x, s * 0.27, -0.02), (0.13, 0.13, 0.07), M_BLACK, 0.015)

# ---------------------------------------------------------------- studio: world, floor, lights, camera
world = scene.world or bpy.data.worlds.new("World")
scene.world = world
try:
    world.use_nodes = True
except Exception:
    pass
bg = world.node_tree.nodes.get("Background")
bg.inputs["Color"].default_value = (1, 1, 1, 1)
bg.inputs["Strength"].default_value = 0.9

bm = bmesh.new()
bmesh.ops.create_grid(bm, x_segments=1, y_segments=1, size=30)
floor = bpy.data.objects.new("Floor_ShadowCatcher", bpy.data.meshes.new("Floor"))
bm.to_mesh(floor.data); bm.free()
floor.location = (0, 0, -0.98)
floor.is_shadow_catcher = True
scene.collection.objects.link(floor)

def aim(ob, target=(0, 0, 0)):
    d = Vector(target) - ob.location
    ob.rotation_euler = d.to_track_quat("-Z", "Y").to_euler()

for name, loc, energy, size in (("Key", (-3.0, -4.0, 7.0), 900, 6.0),
                                 ("Fill", (6.0, -1.5, 3.0), 250, 4.0),
                                 ("Rim", (1.0, 6.0, 5.0), 450, 4.0)):
    ld = bpy.data.lights.new(name, "AREA")
    ld.energy = energy
    ld.size = size
    lo = bpy.data.objects.new(name, ld)
    lo.location = loc
    scene.collection.objects.link(lo)
    aim(lo)

cd = bpy.data.cameras.new("Camera")
cd.lens = 60
cam = bpy.data.objects.new("Camera", cd)
cam.location = (6.2, -7.4, 5.0)
scene.collection.objects.link(cam)
aim(cam, (0.05, 0.0, 0.3))
scene.camera = cam

# ---------------------------------------------------------------- render settings
scene.render.engine = "CYCLES"
try:
    prefs = bpy.context.preferences.addons["cycles"].preferences
    for dev in ("OPTIX", "CUDA"):
        try:
            prefs.compute_device_type = dev
            prefs.get_devices()
            if any(d.type == dev for d in prefs.devices):
                for d in prefs.devices:
                    d.use = d.type == dev
                scene.cycles.device = "GPU"
                break
        except Exception:
            continue
except Exception:
    pass
scene.cycles.samples = 128
scene.cycles.use_denoising = True
scene.render.resolution_x = 1440
scene.render.resolution_y = 1080
scene.render.film_transparent = False
scene.view_settings.view_transform = "Standard"

print("Drone built:", len([o for o in col.objects]), "objects")
