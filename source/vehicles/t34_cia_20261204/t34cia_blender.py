# Varco 로 만든 CIA 문서 기반 T-34/85 를 게임용으로 정리 (AI 그림체 지우기 2단계)
# blender -b --factory-startup -P t34cia_blender.py -- <raw.glb> <tex dir> <out dir>
#  1) 크기 · 방향: 폭 3.0 m (게임 전차 차체 길이 5.3 m 와 맞음), 바닥 z=0, 앞 = -Y (Unity +Z)
#  2) 휘고 틀어진 포신을 지우고 곧은 85 mm 포신(포구 · 포방패 고리 포함)을 새로 만든다 → 'Gun' 물체
#  3) 떠 있는 작은 조각 제거, 겹친 점 합치기, 장갑판이 평평하게 보이도록 면적 가중 노멀
#  4) 실제 형상으로 마스크를 굽는다(2K): R=그늘(AO) G=바닥 흙 B=모서리 닳음 / R=윗면 먼지 G=얼룩 B=움푹한 곳
#  5) FBX 내보내기 (마스크 합성은 tex_compose.py)
import bpy, bmesh, sys, os, math
import numpy as np
from mathutils import Vector, Matrix
argv = sys.argv[sys.argv.index('--') + 1:]
src, texdir, outdir = argv
os.makedirs(outdir, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=src, merge_vertices=True)   # UV 경계에서 나뉜 점을 합쳐 가져옴
body = [o for o in bpy.data.objects if o.type == 'MESH'][0]
body.name = body.data.name = 'Body'
log = {}

# ── 1) 크기 · 방향 ──
me = body.data
me.transform(body.matrix_world); body.matrix_world = Matrix.Identity(4)
V = np.array([v.co for v in me.vertices])
# 옛 포신 구간 (원본 좌표에서 판단): 포방패 앞(y < -0.20), 높이 z > 0.085
mant = V[(V[:, 1] > -.20) & (V[:, 1] < -.15) & (V[:, 2] > .09)]
tur = V[(V[:, 1] > -.05) & (V[:, 1] < .20) & (V[:, 2] > .10)]       # 포탑 몸통
mx_raw = float(tur[:, 0].max() + tur[:, 0].min()) / 2                # 포신은 포탑 중심선 위
mz_raw = float(np.median(mant[:, 2]))
barrel_old = (V[:, 1] < -.20) & (V[:, 2] > .085)
hull_front_raw = float(V[~barrel_old][:, 1].min())
S = 3.0 / float(V[:, 0].max() - V[:, 0].min())
cx = float(V[:, 0].max() + V[:, 0].min()) / 2; cy = float(V[~barrel_old][:, 1].max() + hull_front_raw) / 2; z0 = float(V[:, 2].min())
me.transform(Matrix.Scale(S, 4) @ Matrix.Translation((-cx, -cy, -z0)))
log.update(scale=S, mantlet_raw=(mx_raw, mz_raw), old_barrel_verts=int(barrel_old.sum()))

# ── 2) 옛 포신 지우기 ──
bm = bmesh.new(); bm.from_mesh(me); bm.verts.ensure_lookup_table()
kill = [bm.verts[i] for i in np.where(barrel_old)[0]]
bmesh.ops.delete(bm, geom=kill, context='VERTS')
n0 = len(bm.verts)
bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=0.002)
log['merged_verts'] = n0 - len(bm.verts)
# 떠 있는 작은 조각 제거 (40면 미만)
bm.faces.ensure_lookup_table()
seen = set(); small = []
for f in bm.faces:
    if f.index in seen: continue
    stack = [f]; comp = []; seen.add(f.index)
    while stack:
        g = stack.pop(); comp.append(g)
        for e in g.edges:
            for h in e.link_faces:
                if h.index not in seen: seen.add(h.index); stack.append(h)
    if len(comp) < 40: small += comp
bmesh.ops.delete(bm, geom=small, context='FACES')
log['small_faces_removed'] = len(small)
bm.to_mesh(me); bm.free()

# 새 포신: 포방패 중심에서 앞(-Y)으로 수평. 길이 = 차체 앞보다 2.0 m 더 나가게
mx = (mx_raw - cx) * S; mz = (mz_raw - z0) * S
y_m = (-.175 - cy) * S                      # 포방패 앞면 근처
hull_front = (hull_front_raw - cy) * S
y_end = hull_front - 2.0
L = y_m - y_end
prof = [(0.0, .118), (.30, .118), (.30, .082), (.55, .078), (L - .32, .062), (L - .32, .070), (L - .05, .070), (L, .066)]
seg = 32
gm = bpy.data.meshes.new('Gun'); gun = bpy.data.objects.new('Gun', gm); bpy.context.scene.collection.objects.link(gun)
bm = bmesh.new(); uvl = bm.loops.layers.uv.new('UVMap')
rings = []
for d, r in prof:
    rings.append([bm.verts.new((mx + r * math.cos(2 * math.pi * k / seg), y_m - d, mz + r * math.sin(2 * math.pi * k / seg))) for k in range(seg)])
for i in range(len(rings) - 1):
    for k in range(seg):
        a, b = rings[i][k], rings[i][(k + 1) % seg]; c, e = rings[i + 1][(k + 1) % seg], rings[i + 1][k]
        f = bm.faces.new((a, b, c, e))
        for lp, (kk, ii) in zip(f.loops, ((k, i), (k + 1, i), (k + 1, i + 1), (k, i + 1))):
            lp[uvl].uv = (kk / seg, prof[ii][0] / L)
# 포구 안쪽 (구멍) + 뒤 마개
inner = [bm.verts.new((mx + .043 * math.cos(2 * math.pi * k / seg), y_end + .001, mz + .043 * math.sin(2 * math.pi * k / seg))) for k in range(seg)]
deep = [bm.verts.new((mx + .043 * math.cos(2 * math.pi * k / seg), y_end + .35, mz + .043 * math.sin(2 * math.pi * k / seg))) for k in range(seg)]
for k in range(seg):
    f = bm.faces.new((rings[-1][k], rings[-1][(k + 1) % seg], inner[(k + 1) % seg], inner[k]))
    for lp in f.loops: lp[uvl].uv = (.5, .995)
    f = bm.faces.new((inner[k], inner[(k + 1) % seg], deep[(k + 1) % seg], deep[k]))
    for lp in f.loops: lp[uvl].uv = (.5, .999)
f = bm.faces.new(list(reversed(rings[0])))
for lp in f.loops: lp[uvl].uv = (.5, .001)
bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
bm.to_mesh(gm); bm.free()
for p in gm.polygons: p.use_smooth = True
gm.set_sharp_from_angle(angle=math.radians(50))
log.update(gun=dict(center_x=mx, center_z=mz, y_mantlet=y_m, y_muzzle=y_end, length=L))

# ── 3) 장갑판 음영: 면적 가중 노멀 ──
for p in me.polygons: p.use_smooth = True
me.set_sharp_from_angle(angle=math.radians(42))
bpy.context.view_layer.objects.active = body; body.select_set(True)
wn = body.modifiers.new('wn', 'WEIGHTED_NORMAL'); wn.mode = 'FACE_AREA'; wn.weight = 60; wn.keep_sharp = True
bpy.ops.object.modifier_apply(modifier='wn')

# ── 4) 마스크 굽기 ──
sc = bpy.context.scene; sc.render.engine = 'CYCLES'
try:
    pref = bpy.context.preferences.addons['cycles'].preferences
    for t in ('OPTIX', 'CUDA', 'HIP'):
        try:
            pref.compute_device_type = t; pref.get_devices()
            if any(d.type == t for d in pref.devices):
                for d in pref.devices: d.use = True
                sc.cycles.device = 'GPU'; break
        except Exception: pass
except Exception: pass
log['bake_device'] = sc.cycles.device
sc.cycles.samples = 16
mat = body.data.materials[0]
nt = mat.node_tree
def bake_mask(name, build):
    img = bpy.data.images.new(name, 2048, 2048, alpha=False, float_buffer=True); img.colorspace_settings.name = 'Non-Color'
    for n in [n for n in nt.nodes if n.name.startswith('bk_')]: nt.nodes.remove(n)
    out = [n for n in nt.nodes if n.type == 'OUTPUT_MATERIAL'][0]
    keep = out.inputs['Surface'].links[0].from_socket if out.inputs['Surface'].links else None
    em = nt.nodes.new('ShaderNodeEmission'); em.name = 'bk_em'
    nt.links.new(build(nt).outputs[0], em.inputs['Color'])
    nt.links.new(em.outputs[0], out.inputs['Surface'])
    tex = nt.nodes.new('ShaderNodeTexImage'); tex.name = 'bk_tex'; tex.image = img
    for n in nt.nodes: n.select = False
    tex.select = True; nt.nodes.active = tex
    bpy.ops.object.select_all(action='DESELECT'); body.select_set(True); bpy.context.view_layer.objects.active = body
    bpy.ops.object.bake(type='EMIT', margin=24, margin_type='EXTEND')
    img.filepath_raw = os.path.join(texdir, name + '.exr'); img.file_format = 'OPEN_EXR'; img.save()
    if keep: nt.links.new(keep, out.inputs['Surface'])
def N(t, **kw):
    n = nt.nodes.new(t); n.name = 'bk_' + t + str(len(nt.nodes))
    for k, v in kw.items():
        if k.startswith('in_'): n.inputs[int(k[3:])].default_value = v
        else: setattr(n, k, v)
    return n
def link(a, i, b, j): nt.links.new(a.outputs[i], b.inputs[j])
def mask1(nt):
    ao = N('ShaderNodeAmbientOcclusion', samples=24, only_local=True); ao.inputs['Distance'].default_value = .45
    geo = N('ShaderNodeNewGeometry')
    sep = N('ShaderNodeSeparateXYZ'); link(geo, 'Position', sep, 0)
    mud = N('ShaderNodeMapRange', interpolation_type='SMOOTHERSTEP'); mud.inputs[1].default_value = 1.05; mud.inputs[2].default_value = .10
    link(sep, 2, mud, 0)
    nz = N('ShaderNodeTexNoise'); nz.inputs['Scale'].default_value = 2.2; nz.inputs['Detail'].default_value = 6; nz.inputs['Roughness'].default_value = .62
    nzr = N('ShaderNodeMapRange'); nzr.inputs[1].default_value = .38; nzr.inputs[2].default_value = .64; link(nz, 0, nzr, 0)
    mm = N('ShaderNodeMath', operation='MULTIPLY'); link(mud, 0, mm, 0); link(nzr, 0, mm, 1)
    pt = N('ShaderNodeMapRange'); pt.inputs[1].default_value = .53; pt.inputs[2].default_value = .62; link(geo, 'Pointiness', pt, 0)
    wn_ = N('ShaderNodeTexNoise'); wn_.inputs['Scale'].default_value = 14; wn_.inputs['Detail'].default_value = 4
    wr = N('ShaderNodeMapRange'); wr.inputs[1].default_value = .45; wr.inputs[2].default_value = .62; link(wn_, 0, wr, 0)
    wm = N('ShaderNodeMath', operation='MULTIPLY'); link(pt, 0, wm, 0); link(wr, 0, wm, 1)
    cmb = N('ShaderNodeCombineColor'); link(ao, 'AO', cmb, 0); link(mm, 0, cmb, 1); link(wm, 0, cmb, 2)
    return cmb
def mask2(nt):
    geo = N('ShaderNodeNewGeometry')
    sep = N('ShaderNodeSeparateXYZ'); link(geo, 'Normal', sep, 0)
    up = N('ShaderNodeMapRange'); up.inputs[1].default_value = .55; up.inputs[2].default_value = .95; link(sep, 2, up, 0)
    mo = N('ShaderNodeTexNoise'); mo.inputs['Scale'].default_value = .9; mo.inputs['Detail'].default_value = 8; mo.inputs['Roughness'].default_value = .58
    cav = N('ShaderNodeMapRange'); cav.inputs[1].default_value = .47; cav.inputs[2].default_value = .38; link(geo, 'Pointiness', cav, 0)
    cmb = N('ShaderNodeCombineColor'); link(up, 0, cmb, 0); link(mo, 0, cmb, 1); link(cav, 0, cmb, 2)
    return cmb
bake_mask('mask1', mask1)
bake_mask('mask2', mask2)
for n in [n for n in nt.nodes if n.name.startswith('bk_')]: nt.nodes.remove(n)

# ── 5) 내보내기 ──
gun.data.materials.append(bpy.data.materials.new('M_VH_T34_85_CIA_Gun'))
mat.name = 'M_VH_T34_85_CIA'
bpy.ops.object.select_all(action='DESELECT'); body.select_set(True); gun.select_set(True)
fbx = os.path.join(outdir, 'SM_VH_T34_85_CIA.fbx')
bpy.ops.export_scene.fbx(filepath=fbx, use_selection=True, apply_unit_scale=True, axis_forward='-Z', axis_up='Y',
                         add_leaf_bones=False, bake_anim=False, use_mesh_modifiers=False, path_mode='STRIP', mesh_smooth_type='OFF')
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(outdir, 't34_cia_clean.blend'))
Vb = np.array([v.co for v in me.vertices])
log.update(body_tris=sum(len(p.vertices) - 2 for p in me.polygons), gun_tris=sum(len(p.vertices) - 2 for p in gm.polygons),
           bounds_min=Vb.min(0).round(3).tolist(), bounds_max=Vb.max(0).round(3).tolist())
import json
json.dump(log, open(os.path.join(outdir, 'clean_log.json'), 'w'), indent=1, default=str)
print('LOG', json.dumps(log, default=str))
