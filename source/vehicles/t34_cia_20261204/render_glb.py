# GLB 한 개를 네 방향으로 찍어 한 장으로 붙인다
# blender -b --factory-startup -P render_glb.py -- <in.glb> <out.png>
import bpy, sys, math
from mathutils import Vector
argv = sys.argv[sys.argv.index('--') + 1:]
src, out = argv[0], argv[1]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=src)
meshes = [o for o in bpy.context.scene.objects if o.type == 'MESH']
pts = [o.matrix_world @ Vector(c) for o in meshes for c in o.bound_box]
lo = Vector([min(p[i] for p in pts) for i in range(3)]); hi = Vector([max(p[i] for p in pts) for i in range(3)])
ctr = (lo + hi) / 2; size = (hi - lo).length
tris = sum(len(p.vertices) - 2 for o in meshes for p in o.data.polygons)
print('INFO meshes', len(meshes), 'tris', tris, 'size', tuple(round(v, 3) for v in (hi - lo)))
sc = bpy.context.scene
sc.render.engine = 'BLENDER_EEVEE'
sc.render.resolution_x, sc.render.resolution_y = 960, 720
sc.render.film_transparent = False
w = bpy.data.worlds.new('w'); sc.world = w; w.use_nodes = True
w.node_tree.nodes['Background'].inputs[0].default_value = (.82, .83, .85, 1)
w.node_tree.nodes['Background'].inputs[1].default_value = 1.0
sun = bpy.data.objects.new('sun', bpy.data.lights.new('sun', 'SUN')); sc.collection.objects.link(sun)
sun.data.energy = 3.5; sun.rotation_euler = (math.radians(50), 0, math.radians(30))
cam = bpy.data.objects.new('c', bpy.data.cameras.new('c')); sc.collection.objects.link(cam); sc.camera = cam
cam.data.lens = 50
views = [('front34', (1, -1, .55)), ('side', (1, 0, .12)), ('rear34', (-1, 1, .6)), ('top', (.25, -.35, 1))]
import os
tmp = []
for name, d in views:
    d = Vector(d).normalized()
    cam.location = ctr + d * size * 1.35
    cam.rotation_euler = (ctr - cam.location).to_track_quat('-Z', 'Y').to_euler()
    p = out.replace('.png', '_%s.png' % name); sc.render.filepath = p
    bpy.ops.render.render(write_still=True); tmp.append(p)
# 2x2 로 붙이기
imgs = [bpy.data.images.load(p) for p in tmp]
W, H = 960, 720
sheet = bpy.data.images.new('sheet', W * 2, H * 2)
import numpy as np
buf = np.zeros((H * 2, W * 2, 4), np.float32)
for k, im in enumerate(imgs):
    a = np.array(im.pixels[:], np.float32).reshape(H, W, 4)
    r, c = 1 - k // 2, k % 2
    buf[r * H:(r + 1) * H, c * W:(c + 1) * W] = a
sheet.pixels = buf.ravel(); sheet.filepath_raw = out; sheet.file_format = 'PNG'; sheet.save()
print('INFO saved', out)
