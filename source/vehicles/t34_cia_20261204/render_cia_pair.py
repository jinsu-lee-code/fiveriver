# 원본 Varco GLB(왼쪽) 와 정리본 FBX + 최종 텍스처(오른쪽)를 같은 각도로 찍어 붙인다
# blender -b --factory-startup -P render_cia_pair.py -- <raw.glb> <clean.fbx> <final tex dir> <out dir>
import bpy, sys, os, math
import numpy as np
from mathutils import Vector, Matrix
raw, fbx, td, od = sys.argv[sys.argv.index('--') + 1:]
os.makedirs(od, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene
bpy.ops.import_scene.gltf(filepath=raw, merge_vertices=True)
A = [o for o in sc.objects if o.type == 'MESH']
# 원본도 같은 크기 · 자리로 (정리 스크립트와 같은 변환)
import json
log = json.load(open(os.path.join(os.path.dirname(fbx), 'clean_log.json')))
pts = np.array([o.matrix_world @ Vector(c) for o in A for c in o.bound_box])
for o in A:
    o.data.transform(o.matrix_world); o.matrix_world = Matrix.Identity(4)
V = np.array([v.co for o in A for v in o.data.vertices])
S = log['scale']; cx = (V[:, 0].max() + V[:, 0].min()) / 2; z0 = V[:, 2].min()
cy = None
for o in A:
    o.data.transform(Matrix.Scale(S, 4) @ Matrix.Translation((-cx, 0, -z0)))
Vb = np.array([v.co for o in A for v in o.data.vertices])
coll_a = bpy.data.collections.new('A'); sc.collection.children.link(coll_a)
for o in A:
    for c in o.users_collection: c.objects.unlink(o)
    coll_a.objects.link(o)
bpy.ops.import_scene.fbx(filepath=fbx)
B = [o for o in sc.objects if o.type == 'MESH' and o not in A]
coll_b = bpy.data.collections.new('B'); sc.collection.children.link(coll_b)
for o in B:
    for c in o.users_collection: c.objects.unlink(o)
    coll_b.objects.link(o)
# 원본의 y 중심을 정리본에 맞춤
Va = np.array([o.matrix_world @ v.co for o in A for v in o.data.vertices]); Vc = np.array([o.matrix_world @ v.co for o in B if o.name.startswith('Body') for v in o.data.vertices])
dy = (Vc[:, 1].max()) - (Va[:, 1].max())
for o in A: o.location.y += dy
def img(n, cs='sRGB'):
    i = bpy.data.images.load(os.path.join(td, n)); i.colorspace_settings.name = cs; return i
def make_mat(o, base, ms, nrm=None):
    m = bpy.data.materials.new(o.name + '_m'); m.use_nodes = True; nt = m.node_tree; p = nt.nodes['Principled BSDF']
    t = nt.nodes.new('ShaderNodeTexImage'); t.image = img(base); nt.links.new(t.outputs[0], p.inputs['Base Color'])
    t2 = nt.nodes.new('ShaderNodeTexImage'); t2.image = img(ms, 'Non-Color')
    sep = nt.nodes.new('ShaderNodeSeparateColor'); nt.links.new(t2.outputs[0], sep.inputs[0]); nt.links.new(sep.outputs[0], p.inputs['Metallic'])
    inv = nt.nodes.new('ShaderNodeMath'); inv.operation = 'SUBTRACT'; inv.inputs[0].default_value = 1
    nt.links.new(t2.outputs['Alpha'], inv.inputs[1]); nt.links.new(inv.outputs[0], p.inputs['Roughness'])
    if nrm:
        t3 = nt.nodes.new('ShaderNodeTexImage'); t3.image = img(nrm, 'Non-Color')
        nm = nt.nodes.new('ShaderNodeNormalMap'); nt.links.new(t3.outputs[0], nm.inputs['Color']); nt.links.new(nm.outputs[0], p.inputs['Normal'])
    o.data.materials.clear(); o.data.materials.append(m)
for o in B:
    if o.name.startswith('RunningGear'): make_mat(o, 'T_VH_T34_85_CIA_Gear_BaseColor.png', 'T_VH_T34_85_CIA_Gear_MetallicSmoothness.png')
    elif o.name.startswith('Gun'): make_mat(o, 'T_VH_T34_85_CIA_Gun_BaseColor.png', 'T_VH_T34_85_CIA_Gun_MetallicSmoothness.png')
    else: make_mat(o, 'T_VH_T34_85_CIA_BaseColor.png', 'T_VH_T34_85_CIA_MetallicSmoothness.png', 'T_VH_T34_85_CIA_Normal.png')
sc.render.engine = 'BLENDER_EEVEE'
sc.render.resolution_x, sc.render.resolution_y = 1000, 720
w = bpy.data.worlds.new('w'); sc.world = w; w.use_nodes = True
w.node_tree.nodes['Background'].inputs[0].default_value = (.55, .58, .62, 1); w.node_tree.nodes['Background'].inputs[1].default_value = .9
sun = bpy.data.objects.new('sun', bpy.data.lights.new('sun', 'SUN')); sc.collection.objects.link(sun)
sun.data.energy = 4; sun.rotation_euler = (math.radians(48), math.radians(8), math.radians(-35))
gp = bpy.data.objects.new('ground', bpy.data.meshes.new('g')); sc.collection.objects.link(gp)
gp.data.from_pydata([(-30, -30, 0), (30, -30, 0), (30, 30, 0), (-30, 30, 0)], [], [(0, 1, 2, 3)])
gm = bpy.data.materials.new('gm'); gm.use_nodes = True; gm.node_tree.nodes['Principled BSDF'].inputs['Base Color'].default_value = (.32, .30, .27, 1); gp.data.materials.append(gm)
cam = bpy.data.objects.new('c', bpy.data.cameras.new('c')); sc.collection.objects.link(cam); sc.camera = cam; cam.data.lens = 45
ctr = Vector((0, -.6, 1.2))
views = {'front34': (Vector((-1, -1.05, .45)), 11.5), 'side': (Vector((-1, 0, .1)), 11.0), 'rear34': (Vector((1, 1, .55)), 10.5),
         'gunclose': (Vector((-.5, -1, .25)), 5.5), 'wheelclose': (Vector((-1, -.25, .05)), 5.0)}
centers = {'gunclose': Vector((0, -3.0, 1.9)), 'wheelclose': Vector((-1.4, -.5, .7))}
lay = bpy.context.view_layer
for name, (d, dist) in views.items():
    c0 = centers.get(name, ctr)
    cam.location = c0 + d.normalized() * dist
    cam.rotation_euler = (c0 - cam.location).to_track_quat('-Z', 'Y').to_euler()
    shots = []
    for show, hide in ((coll_a, coll_b), (coll_b, coll_a)):
        lay.layer_collection.children[show.name].exclude = False; lay.layer_collection.children[hide.name].exclude = True
        p = os.path.join(od, '_%s_%s.png' % (name, show.name)); sc.render.filepath = p
        bpy.ops.render.render(write_still=True); shots.append(p)
    ims = [bpy.data.images.load(p) for p in shots]
    W, Hh = sc.render.resolution_x, sc.render.resolution_y
    buf = np.zeros((Hh, W * 2, 4), np.float32)
    for k, im in enumerate(ims):
        buf[:, k * W:(k + 1) * W] = np.array(im.pixels[:], np.float32).reshape(Hh, W, 4)
    out = bpy.data.images.new('o_' + name, W * 2, Hh); out.pixels = buf.ravel()
    out.filepath_raw = os.path.join(od, 'cia_%s.png' % name); out.file_format = 'PNG'; out.save()
    for p in shots: os.remove(p)
print('INFO done')
