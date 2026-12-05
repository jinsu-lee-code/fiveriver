# 새벽 트럭 검수용 렌더 세트 (차례마다 같은 조명 · 각도 · 이름)
# blender -b --factory-startup -P truck_polish_render.py -- <GMC_Truck_Open.fbx> <텍스처 폴더> <출력 폴더> [clay] [뷰 이름…]
#   텍스처 폴더에 T_GMC_Truck_Occlusion.png · T_GMC_Truck_MetallicSmoothness.png · T_DawnTruck_Wood_Normal.png 가 있으면 함께 쓴다(없으면 Unity 재질 기본값 흉내: 금속 0.1 · 매끈함 0.28)
import bpy, sys, os, math
from mathutils import Vector
argv = sys.argv[sys.argv.index('--') + 1:]
FBX, TEX, OD = [os.path.abspath(p) for p in argv[:3]]; os.makedirs(OD, exist_ok=True)
clay = 'clay' in argv[3:]; only = [a for a in argv[3:] if a != 'clay']
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=FBX)
sc = bpy.context.scene


def flat_mat(name, rgb, rough):
    m = bpy.data.materials.new(name); m.use_nodes = True; nt = m.node_tree
    for n in list(nt.nodes): nt.nodes.remove(n)
    o = nt.nodes.new('ShaderNodeOutputMaterial'); p = nt.nodes.new('ShaderNodeBsdfPrincipled'); nt.links.new(p.outputs[0], o.inputs['Surface'])
    p.inputs['Base Color'].default_value = (*rgb, 1); p.inputs['Roughness'].default_value = rough
    return m


def tex_mat(name, base, nrm, occ, ms, metal, smooth):
    m = bpy.data.materials.new(name); m.use_nodes = True; nt = m.node_tree
    for n in list(nt.nodes): nt.nodes.remove(n)
    out = nt.nodes.new('ShaderNodeOutputMaterial'); p = nt.nodes.new('ShaderNodeBsdfPrincipled'); nt.links.new(p.outputs[0], out.inputs['Surface'])
    P = lambda f: os.path.join(TEX, f)

    def tex(f, cs):
        t = nt.nodes.new('ShaderNodeTexImage'); t.image = bpy.data.images.load(P(f), check_existing=True); t.image.colorspace_settings.name = cs; return t
    tb = tex(base, 'sRGB')
    if occ and os.path.exists(P(occ)):
        mul = nt.nodes.new('ShaderNodeMix'); mul.data_type = 'RGBA'; mul.blend_type = 'MULTIPLY'; mul.inputs['Factor'].default_value = .6
        ci = [s for s in mul.inputs if s.type == 'RGBA']; co = [s for s in mul.outputs if s.type == 'RGBA'][0]
        nt.links.new(tb.outputs[0], ci[0]); nt.links.new(tex(occ, 'Non-Color').outputs[0], ci[1]); nt.links.new(co, p.inputs['Base Color'])
    else: nt.links.new(tb.outputs[0], p.inputs['Base Color'])
    if ms and os.path.exists(P(ms)):
        t2 = tex(ms, 'Non-Color'); sep = nt.nodes.new('ShaderNodeSeparateColor'); nt.links.new(t2.outputs[0], sep.inputs[0]); nt.links.new(sep.outputs[0], p.inputs['Metallic'])
        inv = nt.nodes.new('ShaderNodeMath'); inv.operation = 'SUBTRACT'; inv.inputs[0].default_value = 1
        nt.links.new(t2.outputs['Alpha'], inv.inputs[1]); nt.links.new(inv.outputs[0], p.inputs['Roughness'])
    else:
        p.inputs['Metallic'].default_value = metal; p.inputs['Roughness'].default_value = 1 - smooth
    if nrm and os.path.exists(P(nrm)):
        nm = nt.nodes.new('ShaderNodeNormalMap'); nt.links.new(tex(nrm, 'Non-Color').outputs[0], nm.inputs['Color']); nt.links.new(nm.outputs[0], p.inputs['Normal'])
    return m


objs = [o for o in sc.objects if o.type == 'MESH']
if clay:
    m = flat_mat('clay', (.42, .42, .38), .75)
    for o in objs:
        o.data.materials.clear(); o.data.materials.append(m)
else:
    mb = tex_mat('body', 'T_GMC_Truck_BaseColor.jpg', 'T_GMC_Truck_Normal.jpg', 'T_GMC_Truck_Occlusion.png', 'T_GMC_Truck_MetallicSmoothness.png', .1, .28)
    mw = tex_mat('wood', 'T_DawnTruck_Wood.png', 'T_DawnTruck_Wood_Normal.png', 'T_DawnTruck_Wood_Occlusion.png', None, 0, .15)
    mg = flat_mat('glass', (.55, .62, .60), .06); mg.node_tree.nodes['Principled BSDF'].inputs['Alpha'].default_value = .22
    try: mg.surface_render_method = 'BLENDED'
    except Exception: pass
    for o in objs:
        for s in o.material_slots: s.material = mw if s.material and s.material.name.startswith('Wood') else mg if s.material and s.material.name.startswith('Glass') else mb
for m in bpy.data.materials: m.use_backface_culling = True
sc.render.engine = 'BLENDER_EEVEE'; sc.render.resolution_x, sc.render.resolution_y = 1600, 900; sc.render.resolution_percentage = 100
sc.view_settings.view_transform = 'Standard'; sc.view_settings.look = 'None'
sc.render.image_settings.file_format = 'PNG'; sc.render.image_settings.color_mode = 'RGB'
try:
    sc.eevee.use_raytracing = True; sc.eevee.use_shadows = True; sc.eevee.taa_render_samples = 48
except Exception as e: print('eevee opt', e)
w = bpy.data.worlds.new('w'); sc.world = w; w.use_nodes = True; nt = w.node_tree
for n in list(nt.nodes): nt.nodes.remove(n)
wo = nt.nodes.new('ShaderNodeOutputWorld'); bg = nt.nodes.new('ShaderNodeBackground'); nt.links.new(bg.outputs[0], wo.inputs[0])
bg.inputs[0].default_value = (.55, .60, .68, 1); bg.inputs[1].default_value = .5
sun = bpy.data.objects.new('sun', bpy.data.lights.new('sun', 'SUN')); sc.collection.objects.link(sun)
sun.data.energy = 2.3; sun.data.angle = math.radians(2); sun.rotation_euler = (math.radians(50), 0, math.radians(40))   # 왼쪽(+x) 앞 위에서
fill = bpy.data.objects.new('fill', bpy.data.lights.new('fill', 'SUN')); sc.collection.objects.link(fill)
fill.data.energy = .7; fill.data.angle = math.radians(20); fill.rotation_euler = (math.radians(60), 0, math.radians(-130))   # 오른쪽 뒤 보조광
gp = bpy.data.objects.new('ground', bpy.data.meshes.new('g')); sc.collection.objects.link(gp)
gp.data.from_pydata([(-40, -40, 0), (40, -40, 0), (40, 40, 0), (-40, 40, 0)], [], [(0, 1, 2, 3)])
gp.data.materials.append(flat_mat('gm', (.30, .27, .235), 1))
cam = bpy.data.objects.new('c', bpy.data.cameras.new('c')); sc.collection.objects.link(cam); sc.camera = cam
cam.data.clip_start = .05; cam.data.sensor_fit = 'VERTICAL'
EYE = (.72, 1.95, 2.50)                                    # 왼쪽 벤치(x 0.87~1.17, 윗면 1.84)에 앉은 눈높이
# 이름: (카메라 위치, 보는 점, 수직 화각°)
views = {'front34': ((7.6, -8.6, 4.4), (0, -.2, 1.45), 22), 'side_left': ((12.5, 0, 2.2), (0, 0, 1.5), 22), 'rear34': ((-7.0, 8.3, 4.6), (0, .5, 1.45), 27),
         'top': ((0, 0, 15), (0, 0, 1.5), 28),
         'close_cab': ((2.15, -.55, 2.75), (.25, -1.25, 1.85), 42), 'close_hood_fender': ((2.9, -5.0, 2.45), (.55, -2.55, 1.45), 30),
         'close_wheels': ((3.9, .1, 1.0), (1.2, 1.55, .75), 36)}


def shoot(name, loc, tgt, fov):
    cam.data.sensor_height = 24; cam.data.lens = 12 / math.tan(math.radians(fov) / 2)
    cam.location = loc; cam.rotation_euler = (Vector(tgt) - Vector(loc)).to_track_quat('-Z', 'Y').to_euler()
    if name == 'top': cam.rotation_euler = (0, 0, math.radians(90))            # 길이를 화면 가로로 (왼쪽 = 앞)
    bpy.context.view_layer.update()
    sc.render.filepath = os.path.join(OD, name + '.png'); bpy.ops.render.render(write_still=True)


for name, (loc, tgt, fov) in views.items():
    if only and name not in only: continue
    shoot(name, loc, tgt, fov)
for name, loc, tgt, fov in (('x_under', (3.2, -4.2, .35), (0, -.6, .9), 40), ('x_rear', (0, 9.5, 1.9), (0, 0, 1.5), 26), ('x_front', (0, -10, 1.9), (0, 0, 1.5), 26),
                            ('x_bed', (.72, 1.95, 2.50), (-.05, -1.1, 2.25), 70), ('x_rack_close', (3.2, 3.6, 2.3), (1.0, 1.6, 1.6), 40), ('x_rear_low', (2.6, 6.2, 1.1), (0, 2.6, .9), 40), ('x_mirror', (2.6, .3, 2.6), (1.3, -1.5, 2.4), 30)):   # 지시 밖 점검용
    if name in only: shoot(name, loc, tgt, fov)
# 낮은 새벽 빛: 해 고도 7°, 따뜻한 빛 + 푸른 하늘빛, 옆 · 뒤 3/4 눈높이
if not only or 'dawn_light' in only or 'cine_rear34_left' in only:
    bg.inputs[0].default_value = (.20, .27, .42, 1); bg.inputs[1].default_value = .32
    sun.data.energy = 1.6; sun.data.color = (1, .62, .38); sun.data.angle = math.radians(3); sun.rotation_euler = (math.radians(83), 0, math.radians(118)); fill.data.energy = 0
    if not only or 'dawn_light' in only: shoot('dawn_light', (6.6, 6.2, 1.75), (0, .3, 1.45), 30)
    # 게임 새벽 연출 장면과 같은 구도: 왼쪽 뒤 3/4, 눈높이 1.6 m, 9 m, 수직 화각 40°
    if not only or 'cine_rear34_left' in only: shoot('cine_rear34_left', (7.0, 5.9, 1.6), (0, .25, 1.6), 40)
