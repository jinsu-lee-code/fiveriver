# 고치기 전후 같은 각도 비교 렌더 (2026-12-04 임시)
# blender -b --factory-startup -P render_pair.py -- <before> <after> <out dir> <name> [texture.png] [views=a,b,..] [clay]
# before · after: .obj(빌드에서 뽑은 것, Unity 좌표) 또는 .fbx. 카메라 틀은 before 기준으로 고정한다.
# 결과: <name>_<view>.png = 왼쪽 고치기 전 | 오른쪽 고친 뒤
import bpy, sys, os, math
import numpy as np
from mathutils import Vector

argv = sys.argv[sys.argv.index('--') + 1:]
before, after, out, name = argv[:4]
tex = next((a for a in argv[4:] if a.lower().endswith(('.png', '.jpg')) and '=' not in a), None)
obj_tex = dict(a[4:].split('=', 1) for a in argv[4:] if a.startswith('tex:'))   # tex:물체이름=텍스처 (물체마다 따로)
views = next((a[6:].split(',') for a in argv[4:] if a.startswith('views=')), None)
clay_mode = 'clay' in argv[4:]
os.makedirs(out, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene

def imp(path, tag):
    beforeset = set(bpy.data.objects)
    if path.lower().endswith('.obj'):
        bpy.ops.wm.obj_import(filepath=path, forward_axis='NEGATIVE_Z', up_axis='Y')
    else:
        bpy.ops.import_scene.fbx(filepath=path)
    objs = [o for o in bpy.data.objects if o not in beforeset and o.type == 'MESH']
    col = bpy.data.collections.new(tag); scene.collection.children.link(col)
    for o in objs:
        for c in list(o.users_collection): c.objects.unlink(o)
        col.objects.link(o)
    if tex and not path.lower().endswith('.obj'):
        mat = bpy.data.materials.new(tag + '_tex'); mat.use_nodes = True
        nt = mat.node_tree; pb = nt.nodes['Principled BSDF']
        it = nt.nodes.new('ShaderNodeTexImage'); it.image = bpy.data.images.load(tex, check_existing=True)
        nt.links.new(it.outputs[0], pb.inputs['Base Color']); pb.inputs['Roughness'].default_value = .7
        for o in objs:
            m = mat
            if o.name.split('.')[0] in obj_tex:
                m = bpy.data.materials.new(tag + o.name); m.use_nodes = True; n2 = m.node_tree
                i2 = n2.nodes.new('ShaderNodeTexImage'); i2.image = bpy.data.images.load(obj_tex[o.name.split('.')[0]], check_existing=True)
                n2.links.new(i2.outputs[0], n2.nodes['Principled BSDF'].inputs['Base Color']); n2.nodes['Principled BSDF'].inputs['Roughness'].default_value = .7
            o.data.materials.clear(); o.data.materials.append(m)
    return col, objs

cb, ob = imp(before, 'before')
ca, oa = imp(after, 'after')
pts = [o.matrix_world @ Vector(c) for o in ob for c in o.bound_box]
lo = Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts)))
hi = Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts)))
center, size = (lo + hi) / 2, (hi - lo).length

engines = bpy.types.RenderSettings.bl_rna.properties['engine'].enum_items.keys()
scene.render.engine = 'BLENDER_EEVEE_NEXT' if 'BLENDER_EEVEE_NEXT' in engines else 'BLENDER_EEVEE'
scene.render.resolution_x, scene.render.resolution_y = 1200, 800
world = bpy.data.worlds.new('w'); scene.world = world; world.use_nodes = True
nt = world.node_tree
bg = nt.nodes.get('Background'); bg.inputs[0].default_value = (.42, .44, .47, 1); bg.inputs[1].default_value = .7
for nm, energy, rot in (('sun', 3.5, (50, 0, 35)), ('rim', 1.5, (70, 0, 200))):
    l = bpy.data.objects.new(nm, bpy.data.lights.new(nm, 'SUN')); scene.collection.objects.link(l)
    l.data.energy = energy; l.rotation_euler = tuple(math.radians(a) for a in rot)
cam = bpy.data.objects.new('cam', bpy.data.cameras.new('cam')); scene.collection.objects.link(cam); scene.camera = cam
cam.data.lens = 50
clay = bpy.data.materials.new('clay'); clay.use_nodes = True
pc = clay.node_tree.nodes['Principled BSDF']; pc.inputs['Base Color'].default_value = (.62, .62, .6, 1); pc.inputs['Roughness'].default_value = .45
orig = {o.name: [s.material for s in o.material_slots] for o in ob + oa}

L = hi - lo
VIEWS = {
    'front34': ((1.0, -1.2, .55), 1.0, center),
    'side': ((1.0, 0, .18), 1.0, center),
    'rear34': ((-1.0, 1.1, .5), 1.0, center),
    'topclose': ((.4, -.5, 1.0), .55, center + Vector((0, 0, L.z * .25))),
    'front': ((0, -1.0, .15), 1.0, center),
    'wheelclose': ((1.0, -.25, .05), .42, Vector((hi.x, center.y - L.y * .18, lo.z + L.z * .25))),
    'wheelrear': ((1.0, .35, .1), .4, Vector((hi.x, center.y + L.y * .4, lo.z + L.z * .25))),
    'frontlow': ((.35, -1.0, 0), .45, Vector((center.x, lo.y, lo.z + L.z * .3))),
    'trackclose': ((.8, -.35, .45), .3, Vector((hi.x - L.x * .12, center.y - L.y * .3, lo.z + L.z * .28))),
    'under': ((.6, -.6, -.35), .8, center),
}
def shoot(tag):
    d, k, target = VIEWS[tag]; d = Vector(d).normalized()
    cam.location = target + d * size * 1.05 * k
    cam.rotation_euler = (target - cam.location).to_track_quat('-Z', 'Y').to_euler()
    imgs = []
    for col, show in ((cb, True), (ca, False)):
        cb.hide_render = not show; ca.hide_render = show
        for o in ob + oa:
            for i, s in enumerate(o.material_slots): s.material = clay if clay_mode else orig[o.name][i]
        p = os.path.join(out, f'_{name}_{tag}_{"b" if show else "a"}.png')
        scene.render.filepath = p; bpy.ops.render.render(write_still=True)
        im = bpy.data.images.load(p); a = np.empty(im.size[0] * im.size[1] * 4, np.float32); im.pixels.foreach_get(a)
        imgs.append(a.reshape(im.size[1], im.size[0], 4)); bpy.data.images.remove(im); os.remove(p)
    sep = np.ones((imgs[0].shape[0], 6, 4), np.float32)
    both = np.concatenate([imgs[0], sep, imgs[1]], 1)
    o = bpy.data.images.new('pair', both.shape[1], both.shape[0]); o.pixels.foreach_set(both.ravel())
    o.filepath_raw = os.path.join(out, f'{name}_{tag}{"_clay" if clay_mode else ""}.png'); o.file_format = 'PNG'; o.save()
    bpy.data.images.remove(o)
for v in views or ['front34', 'side', 'rear34', 'topclose', 'wheelclose', 'frontlow']:
    shoot(v)
print('PAIR DONE', name)
