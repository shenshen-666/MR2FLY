import bpy, math
from mathutils import Vector
s = bpy.context.scene
s.render.engine = 'BLENDER_WORKBENCH'
s.display.shading.light = 'STUDIO'
s.display.shading.color_type = 'MATERIAL'
s.render.resolution_x, s.render.resolution_y = 900, 900
cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam")); s.collection.objects.link(cam); s.camera = cam
cam.data.lens = 50
for i, (ang, tag) in enumerate([(0, "front"), (140, "back34")]):
    a = math.radians(ang)
    cam.location = Vector((math.sin(a) * 3.2, -math.cos(a) * 3.2, 1.1))
    cam.rotation_euler = (Vector((0, 0, 0.95)) - cam.location).to_track_quat('-Z', 'Y').to_euler()
    s.render.filepath = r"D:\UNITY\MR2FLY\.scratch\npc-utility-ai\quantum_" + tag + ".png"
    bpy.ops.render.render(write_still=True)
