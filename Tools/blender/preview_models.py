# Renders a quick preview picture of each exported model, to check that it looks
# right without opening Unity. Usage (from the repository root):
#
#   blender --background --factory-startup --python Tools/blender/preview_models.py -- OUT_DIR name1 name2 ...

import bpy
import math
import os
import sys
from mathutils import Vector

args = sys.argv[sys.argv.index("--") + 1:]
out_dir: str = args[0]
names: list = args[1:]
root: str = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
os.makedirs(out_dir, exist_ok=True)

for spec in names:
    # "name" frames the whole model; "name@z,size" frames a part (for example the head).
    name = spec.split("@")[0]
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=os.path.join(root, "Assets", "Models", name + ".fbx"))
    objs = [o for o in bpy.context.scene.objects if o.type == "MESH"]
    lo = Vector((1e9, 1e9, 1e9))
    hi = Vector((-1e9, -1e9, -1e9))
    for o in objs:
        for c in o.bound_box:
            w = o.matrix_world @ Vector(c)
            lo = Vector((min(lo.x, w.x), min(lo.y, w.y), min(lo.z, w.z)))
            hi = Vector((max(hi.x, w.x), max(hi.y, w.y), max(hi.z, w.z)))
    center = (lo + hi) * 0.5
    size = max((hi - lo).length, 0.1)
    if "@" in spec:
        z, part = spec.split("@")[1].split(",")
        center = Vector((center.x, center.y, float(z)))
        size = float(part)
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_WORKBENCH"
    scene.display.shading.light = "STUDIO"
    scene.display.shading.color_type = "TEXTURE"
    scene.display.shading.show_cavity = True
    scene.render.resolution_x = 640
    scene.render.resolution_y = 480
    cam_data = bpy.data.cameras.new("cam")
    cam = bpy.data.objects.new("cam", cam_data)
    scene.collection.objects.link(cam)
    scene.camera = cam
    # Three views: front three-quarter, side and back three-quarter (front is -Y in Blender).
    for (label, yaw, pitch) in (("a", -35, 15), ("b", 90, 5), ("c", 150, 25)):
        d = Vector((math.sin(math.radians(yaw)), -math.cos(math.radians(yaw)), math.tan(math.radians(pitch))))
        cam.location = center + d.normalized() * size * 1.3
        cam.rotation_euler = (center - cam.location).to_track_quat("-Z", "Y").to_euler()
        scene.render.filepath = os.path.join(out_dir, "%s_%s.png" % (spec.replace("@", "_").replace(",", "_"), label))
        bpy.ops.render.render(write_still=True)
    print("previewed", name, "tris", sum(len(o.data.polygons) for o in objs))
