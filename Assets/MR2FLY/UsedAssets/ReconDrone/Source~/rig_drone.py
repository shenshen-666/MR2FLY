"""Rig the procedural drone (run build_drone.py first) for Unity.

Result:
  Drone_Rig (armature)  bones: Root > Propeller_1_FL, Propeller_2_FR, Propeller_3_RR, Propeller_4_RL
                        (in Unity the Root bone is Y-up, so rotating a prop about its parent Y spins it in place)
  ReconDrone_Body       skinned 100% to Root
  ReconProp_FL/FR/RR/RL skinned 100% to their Propeller_* bone
  Actions (loopable):   Props_Stop, Props_Idle, Props_Fly
Orientation: nose on Blender -Y  ->  Unity +Z forward.  Scale: real size (~0.5 m wide).
"""
import bpy, bmesh, math
from mathutils import Matrix, Vector

scene = bpy.context.scene
FPS = 30
scene.render.fps = FPS
SCALE = 0.1                                    # build units (10 cm) -> metres
FIX = Matrix.Rotation(math.radians(-90), 4, "Z") @ Matrix.Scale(SCALE, 4)  # nose +X -> -Y

src = bpy.data.collections["Drone"]
dg = bpy.context.evaluated_depsgraph_get()

# motor index -> position name (build: nose +X, left +Y) and spin sign (+1 = CCW from above)
# bone name sorts FL, FR, RR, RL so MR2FLY controller (even index CW, odd CCW) matches blade pitch
PROPS = {0: ("2_FR", 1), 1: ("1_FL", -1), 2: ("3_RR", -1), 3: ("4_RL", 1)}
MOTOR_XY = {0: (1.35, -1.55), 1: (1.35, 1.55), 2: (-1.35, -1.55), 3: (-1.35, 1.55)}
PROP_Z = 0.0875 + 0.38                          # prop hub height in build units

def group_of(name):
    for i in PROPS:
        if name in (f"Prop_{i}", f"Motor_{i}_Hub", f"Motor_{i}_Nut", f"Motor_{i}_NutTop"):
            return i
    return None

# ---------------------------------------------------------------- bake every part to a mesh, merge by group
groups = {}
for ob in src.objects:
    if ob.type not in {"MESH", "CURVE", "FONT"}:
        continue
    me = bpy.data.meshes.new_from_object(ob.evaluated_get(dg), preserve_all_data_layers=True, depsgraph=dg)
    me.transform(FIX @ ob.matrix_world)
    groups.setdefault(group_of(ob.name), []).append(me)

def merge(name, meshes):
    """Merge meshes into one, keeping per-face materials."""
    out = bpy.data.meshes.new(name)
    bm = bmesh.new()
    mats = []
    for me in meshes:
        remap = []
        for m in me.materials:
            if m not in mats:
                mats.append(m)
            remap.append(mats.index(m))
        n0 = len(bm.faces)
        bm.from_mesh(me)
        bm.faces.ensure_lookup_table()
        for f in bm.faces[n0:]:
            f.material_index = remap[f.material_index] if remap else 0
        bpy.data.meshes.remove(me)
    bm.to_mesh(out)
    bm.free()
    for m in mats:
        out.materials.append(m)
    return out

# remove the procedural parts (the un-rigged model stays in recon_drone.blend)
for ob in list(src.objects):
    bpy.data.objects.remove(ob, do_unlink=True)
for name in ("Drone_Rig",):
    if name in bpy.data.objects:
        bpy.data.objects.remove(bpy.data.objects[name], do_unlink=True)
for a in list(bpy.data.actions):
    bpy.data.actions.remove(a)

# ---------------------------------------------------------------- armature
arm_data = bpy.data.armatures.new("Drone_Rig")
arm_data.display_type = "STICK"
rig = bpy.data.objects.new("Drone_Rig", arm_data)
src.objects.link(rig)
rig.show_in_front = True

with bpy.context.temp_override(active_object=rig, object=rig, selected_objects=[rig], selected_editable_objects=[rig]):
    bpy.context.view_layer.objects.active = rig
    bpy.ops.object.mode_set(mode="EDIT")
    eb = arm_data.edit_bones
    root = eb.new("Root")
    root.head, root.tail = (0, 0, 0), (0, 0, 0.1)
    for i, (pos, _) in PROPS.items():
        x, y = MOTOR_XY[i]
        head = FIX @ Vector((x, y, PROP_Z))
        b = eb.new(f"Propeller_{pos}")
        b.head, b.tail = head, head + Vector((0, 0, 0.04))   # bone Y axis = world up = spin axis
        b.roll = 0.0
        b.parent = root   # Root bone is Y-up in Unity -> MR2FLY controller spins props about it
    bpy.ops.object.mode_set(mode="OBJECT")

def skinned(name, mesh, bone):
    ob = bpy.data.objects.new(name, mesh)
    src.objects.link(ob)
    mesh.set_sharp_from_angle(angle=math.radians(35))   # smooth by angle (custom normals don't survive merge)
    vg = ob.vertex_groups.new(name=bone)
    vg.add(range(len(mesh.vertices)), 1.0, "REPLACE")
    ob.parent = rig
    md = ob.modifiers.new("Armature", "ARMATURE")
    md.object = rig
    return ob

skinned("ReconDrone_Body", merge("ReconDrone_Body", groups[None]), "Root")
for i, (pos, _) in PROPS.items():
    skinned(f"ReconProp_{pos[2:]}", merge(f"ReconProp_{pos[2:]}", groups[i]), f"Propeller_{pos}")

# ---------------------------------------------------------------- animation (one full turn per loop)
rig.animation_data_create()
for pb in rig.pose.bones:
    pb.rotation_mode = "XYZ"

def make_action(name, frames):
    act = bpy.data.actions.new(name)
    act.use_fake_user = True
    rig.animation_data.action = act
    for i, (pos, spin) in PROPS.items():
        pb = rig.pose.bones[f"Propeller_{pos}"]
        for f, turns in ((0, 0.0), (frames, 1.0 if frames > 1 else 0.0)):
            pb.rotation_euler = (0, spin * turns * 2 * math.pi, 0)
            pb.keyframe_insert("rotation_euler", frame=f, group=pb.name)
    root = rig.pose.bones["Root"]
    root.rotation_euler = (0, 0, 0)
    for f in (0, frames):
        root.keyframe_insert("rotation_euler", frame=f, group="Root")
    # linear + cyclic so it spins at constant speed and loops in Blender too
    fcurves = []
    try:
        for layer in act.layers:
            for strip in layer.strips:
                for cb in strip.channelbags:
                    fcurves.extend(cb.fcurves)
    except AttributeError:
        fcurves = list(act.fcurves)
    for fc in fcurves:
        for kp in fc.keyframe_points:
            kp.interpolation = "LINEAR"
        if not any(m.type == "CYCLES" for m in fc.modifiers):
            fc.modifiers.new("CYCLES")
    act.use_frame_range = True
    act.frame_start, act.frame_end = 0, frames
    act.use_cyclic = True
    return act

make_action("Props_Stop", 1)    # props parked
make_action("Props_Idle", 15)   # 1 rev / 0.5 s  (2 rps)
fly = make_action("Props_Fly", 6)  # 1 rev / 0.2 s (5 rps); raise Animator speed for faster
rig.animation_data.action = fly
scene.frame_start, scene.frame_end = 0, 5
scene.frame_set(0)
print("rigged:", [o.name for o in src.objects], [a.name for a in bpy.data.actions])
