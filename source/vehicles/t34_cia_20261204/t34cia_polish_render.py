# 검수용 렌더 세트 (차례마다 같은 조건): blender -b <blend> -P t34cia_polish_render.py -- <out dir> [clay] [뷰 이름들…]
import bpy, sys, os, math
from mathutils import Vector, Matrix
argv = sys.argv[sys.argv.index('--') + 1:]; od = os.path.abspath(argv[0]); os.makedirs(od, exist_ok=True)
clay = 'clay' in argv; only = [a for a in argv[1:] if a != 'clay']
sc = bpy.context.scene


def flat_mat(name, rgb, rough):
    m = bpy.data.materials.new(name); m.use_nodes = True; nt = m.node_tree
    for n in list(nt.nodes): nt.nodes.remove(n)
    o = nt.nodes.new('ShaderNodeOutputMaterial'); p = nt.nodes.new('ShaderNodeBsdfPrincipled'); nt.links.new(p.outputs[0], o.inputs['Surface'])
    p.inputs['Base Color'].default_value = (*rgb, 1); p.inputs['Roughness'].default_value = rough
    return m


for o in list(sc.objects):
    if o.name not in ('Hull', 'Turret', 'Gun', 'TrackL', 'TrackR'): bpy.data.objects.remove(o)
if clay:
    m = flat_mat('clay', (.36, .36, .30), .8)
    for o in sc.objects:
        o.data.materials.clear(); o.data.materials.append(m)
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
sun.data.energy = 2.3; sun.data.angle = math.radians(2); sun.rotation_euler = (math.radians(50), math.radians(6), math.radians(-38))
gp = bpy.data.objects.new('ground', bpy.data.meshes.new('g')); sc.collection.objects.link(gp)
gp.data.from_pydata([(-40, -40, 0), (40, -40, 0), (40, 40, 0), (-40, 40, 0)], [], [(0, 1, 2, 3)])
gp.data.materials.append(flat_mat('gm', (.30, .27, .235), 1))
cam = bpy.data.objects.new('c', bpy.data.cameras.new('c')); sc.collection.objects.link(cam); sc.camera = cam
T, G = sc.objects['Turret'], sc.objects['Gun']; t0, g0 = T.matrix_world.copy(), G.matrix_local.copy()
# 이름: (카메라 방향, 거리, 보는 점, 렌즈)
views = {'front34': ((-1, -1.05, .5), 10.0, (0, -.7, 1.2), 50), 'side_left': ((1, 0, .07), 10.5, (0, -.75, 1.2), 50), 'rear34': ((1, 1, .6), 9.5, (0, -.1, 1.3), 50),
         'top': ((0, -.001, 1), 12.0, (0, -.97, 1.2), 50), 'close_glacis_fender': ((-.75, -1, .45), 4.3, (-.55, -1.9, 1.2), 50),
         'close_turret': ((.75, .7, .8), 3.8, (.05, -.1, 2.25), 50), 'close_side_rear': ((1, .95, .4), 4.6, (.55, 1.9, 1.2), 50),
         'close_wheels': ((1, -.3, .1), 4.2, (1.45, -1.0, .55), 50), 'close_glacis_fender_mirror': ((.75, -1, .45), 4.3, (.55, -1.9, 1.2), 50), 'close_side_front': ((-1, -.45, .35), 3.4, (-1.2, -1.5, 1.35), 50), 'close_sprocket': ((1, -.35, .06), 2.6, (1.45, 2.15, .58), 50), 'turret_turned': ((-1, -1.05, .5), 10.0, (0, -.7, 1.2), 50)}
for name, (d, dist, c0, lens) in views.items():
    if only and name not in only: continue
    if name == 'turret_turned':
        o = t0.translation
        G.matrix_local = g0 @ (g0.to_3x3().inverted().to_4x4() @ Matrix.Rotation(math.radians(-5), 4, 'X') @ g0.to_3x3().to_4x4())
        T.matrix_world = Matrix.Translation(o) @ Matrix.Rotation(math.radians(45), 4, 'Z') @ Matrix.Translation(-o) @ t0
    else:
        T.matrix_world = t0; G.matrix_local = g0
    bpy.context.view_layer.update()
    d = Vector(d).normalized(); c0 = Vector(c0); cam.data.lens = lens
    cam.location = c0 + d * dist; cam.rotation_euler = (c0 - cam.location).to_track_quat('-Z', 'Y').to_euler()
    if name == 'top': cam.rotation_euler = (0, 0, math.radians(90))                     # 전차 길이를 화면 가로로 (왼쪽 = 앞)
    sc.render.filepath = os.path.join(od, name + '.png'); bpy.ops.render.render(write_still=True)
# 앞 흙받기를 아래 · 앞에서 올려다본 확인용 (판 밑면이 꽉 차 있는지)
if not only or 'fender_low' in only:
    c0 = Vector((1.1, -2.2, 1.0)); cam.data.lens = 50; cam.location = Vector((3.4, -4.6, .45)); cam.rotation_euler = (c0 - cam.location).to_track_quat('-Z', 'Y').to_euler(); bpy.context.view_layer.update()
    sc.render.filepath = os.path.join(od, 'fender_low.png'); bpy.ops.render.render(write_still=True)
# 밤 장면 비슷하게: 어두운 푸른 하늘빛 + 위에서 내려오는 조명탄 같은 따뜻한 점광, 측면 3/4, 15 m
if not only or 'night_flare' in only:
    T.matrix_world = t0; G.matrix_local = g0
    bg.inputs[0].default_value = (.05, .09, .2, 1); bg.inputs[1].default_value = .12
    sun.data.energy = .12; sun.data.color = (.55, .68, 1)
    fl = bpy.data.objects.new('flare', bpy.data.lights.new('flare', 'POINT')); sc.collection.objects.link(fl)
    fl.data.energy = 11000; fl.data.color = (1, .74, .48); fl.data.shadow_soft_size = .4; fl.location = (-5, -7, 17)
    c0 = Vector((0, -.6, 1.2)); d = Vector((-1, -.75, .22)).normalized(); cam.data.lens = 50
    cam.location = c0 + d * 15; cam.rotation_euler = (c0 - cam.location).to_track_quat('-Z', 'Y').to_euler(); bpy.context.view_layer.update()
    sc.render.filepath = os.path.join(od, 'night_flare.png'); bpy.ops.render.render(write_still=True)
# 게임 등장 장면 흉내: 옆 낮은 데서 3 m, 화각 40°, 어두운 달빛(조명탄 없음)
if not only or 'cine_low_side' in only:
    T.matrix_world = t0; G.matrix_local = g0
    bg.inputs[0].default_value = (.05, .09, .2, 1); bg.inputs[1].default_value = .10
    sun.data.energy = 1.1; sun.data.color = (.62, .72, 1); sun.rotation_euler = (Vector((1.3, .9, .85)) - Vector((7.5, 4.5, 6.0))).to_track_quat('-Z', 'Y').to_euler()   # 달이 카메라 뒤 위쪽
    if 'flare' in bpy.data.objects: bpy.data.objects['flare'].hide_render = True
    c0 = Vector((1.3, .9, .85)); cam.data.sensor_width = 36; cam.data.lens = 18 / math.tan(math.radians(20)); cam.location = Vector((4.45, 1.9, .5))
    cam.rotation_euler = (c0 - cam.location).to_track_quat('-Z', 'Y').to_euler(); bpy.context.view_layer.update()
    sc.render.filepath = os.path.join(od, 'cine_low_side.png'); bpy.ops.render.render(write_still=True)
