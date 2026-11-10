# 把 Quantum 貼圖縮到最大 2048（眼睛、睫毛、臂章 1024），減少專案體積
import bpy, os, sys
folder = sys.argv[-1]
for name in sorted(os.listdir(folder)):
    path = os.path.join(folder, name)
    img = bpy.data.images.load(path)
    w, h = img.size
    limit = 1024 if any(k in name for k in ("Eyeball", "Sclera", "Eyelashesh", "Patches")) else 2048
    if max(w, h) > limit:
        s = limit / max(w, h)
        img.scale(int(w * s), int(h * s))
    out = os.path.splitext(path)[0] + ".png"
    img.filepath_raw = out
    img.file_format = 'PNG'
    img.save()
    if out != path: os.remove(path)
    print("TEX", name, (w, h), "->", tuple(img.size))
    bpy.data.images.remove(img)
