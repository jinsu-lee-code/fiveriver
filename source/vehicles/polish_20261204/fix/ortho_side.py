# 정사영 옆모습 (1 m = 200 px, 가로 y -3.6..3.6, 세로 z -0.2..3.4) — 바퀴 중심 재기용 (임시)
# blender -b --factory-startup -P ortho_side.py -- <fbx> <out.png> <side +1|-1> [xmin]
import bpy, sys, math
argv = sys.argv[sys.argv.index('--') + 1:]
fbx, out, side = argv[0], argv[1], float(argv[2])
xmin = float(argv[3]) if len(argv) > 3 else None
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=fbx)
sc = bpy.context.scene
sc.render.engine = 'BLENDER_WORKBENCH'
sc.display.shading.light = 'STUDIO'; sc.display.shading.color_type = 'SINGLE'
sc.display.shading.show_cavity = True
sc.render.resolution_x, sc.render.resolution_y = 1440, 720
cam = bpy.data.objects.new('c', bpy.data.cameras.new('c')); sc.collection.objects.link(cam); sc.camera = cam
cam.data.type = 'ORTHO'; cam.data.ortho_scale = 7.2
cam.location = (side * 10, 0, 1.6); cam.rotation_euler = (math.radians(90), 0, math.radians(90 if side > 0 else -90))
if xmin is not None:   # 이 x 보다 안쪽(차체 쪽)을 잘라 바퀴만 보이게
    cam.data.clip_start = 10 - xmin if side > 0 else 10 - xmin
    cam.data.clip_end = 30
sc.render.filepath = out
bpy.ops.render.render(write_still=True)
