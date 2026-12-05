# CIA T-34/85 정리 3단계: 녹아내린 바퀴 · 궤도를 지우고 실제 T-34 배치로 새로 만든다
# blender -b --factory-startup -P t34cia_gear.py -- <t34_cia_clean.blend> <out dir> <final tex dir>
#  - 지우기: Body 에서 |x| > 0.92, z < 0.97 (흙받기 아래 바퀴 · 궤도)
#  - 새로: 이중 큰 바퀴 5개(r 0.40, 살 8개 + 고무), 앞 유도륜(r 0.30), 뒤 기동륜(롤러 6개), 차체 아랫옆판
#          궤도 72마디(폭 0.50, 두께 0.05, 바닥 돌기, 한 마디 걸러 가운데 안내 뿔) — 위쪽은 귀환 롤러 없이 바퀴 위에 처짐
#  - 'RunningGear' 물체: 자체 UV(스마트 펼침) + 실제 형상으로 색 · 흙 · 그늘 · 금속/거칠기를 2K 로 굽는다
import bpy, bmesh, sys, os, math, json
import numpy as np
from mathutils import Vector, Matrix
blend, outdir, fdir = sys.argv[sys.argv.index('--') + 1:]
bpy.ops.wm.open_mainfile(filepath=blend)
sc = bpy.context.scene
body = bpy.data.objects['Body']; gun = bpy.data.objects['Gun']
log = {}

# ── 지우기 ──
bm = bmesh.new(); bm.from_mesh(body.data)
dead = [f for f in bm.faces if any(abs(v.co.x) > .92 and v.co.z < .97 for v in f.verts)]
bmesh.ops.delete(bm, geom=dead, context='FACES')
bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context='VERTS')
bm.faces.ensure_lookup_table()
seen = set(); small = []
for f in bm.faces:
    if f.index in seen: continue
    st = [f]; comp = []; seen.add(f.index)
    while st:
        g = st.pop(); comp.append(g)
        for e in g.edges:
            for h in e.link_faces:
                if h.index not in seen: seen.add(h.index); st.append(h)
    if len(comp) < 60: small += comp
bmesh.ops.delete(bm, geom=small, context='FACES')
log.update(gear_faces_removed=len(dead), small_after=len(small))
bm.to_mesh(body.data); bm.free()

# ── 배치 ──
TRK_IN, TRK_OUT = .955, 1.455           # 궤도 |x| 범위 (폭 0.50)
XC = (TRK_IN + TRK_OUT) / 2
T = .05                                  # 궤도 두께
WR, WZ = .40, T + .40                    # 큰 바퀴 반지름 · 중심 높이 (궤도 바닥판 위)
WY = [-1.56, -.735, .09, .915, 1.74]     # 큰 바퀴 5개 (앞 → 뒤), 간격 0.825
IDL = (-2.30, .60, .30)                  # 앞 유도륜 (y, z, r)
SPR = (2.38, .60, .31)                   # 뒤 기동륜
N_LINK = 72
log.update(wheels=WY, idler=IDL, sprocket=SPR, links=N_LINK)

gm = bpy.data.meshes.new('RunningGear'); gear = bpy.data.objects.new('RunningGear', gm); sc.collection.objects.link(gear)
bm = bmesh.new()
PART = bm.faces.layers.int.new('part')   # 0 칠 1 고무 2 궤도 쇠 3 닳은 쇠 4 어두운 칠(안쪽)
def ring_verts(cy, cz, r, x, n):
    return [bm.verts.new((x, cy + r * math.cos(2 * math.pi * k / n), cz + r * math.sin(2 * math.pi * k / n))) for k in range(n)]
def bridge(a, b, part, flip=False):
    n = len(a)
    for k in range(n):
        q = (a[k], a[(k + 1) % n], b[(k + 1) % n], b[k])
        f = bm.faces.new(q[::-1] if flip else q); f[PART] = part
def cap(a, part, flip=False):
    f = bm.faces.new(a[::-1] if flip else a); f[PART] = part
def lathe(cy, cz, prof, part_of, n, side):
    # prof: [(x 바깥쪽 거리, r)] → x = side * prof.x
    rings = [ring_verts(cy, cz, r, side * px, n) for px, r in prof]
    for i in range(len(rings) - 1):
        bridge(rings[i], rings[i + 1], part_of(i), flip=(side < 0))
    return rings
def box(c, hx, hy, hz, part, rot=None):
    cs = [Vector((sx * hx, sy * hy, sz * hz)) for sx in (-1, 1) for sy in (-1, 1) for sz in (-1, 1)]
    if rot is not None: cs = [rot @ p for p in cs]
    vs = [bm.verts.new(Vector(c) + p) for p in cs]
    for q in ((0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)):
        f = bm.faces.new([vs[i] for i in q]); f[PART] = part
def spoked_wheel(cy, cz, r, x0, x1, side, tyre=True, spokes=8):
    # 한 원판: x0(안) ~ x1(바깥), 고무 테 + 쇠 테 + 살 + 바퀴통
    n = 40
    w = x1 - x0
    if tyre:
        prof = [(x0, r - .07), (x0, r - .015), (x0 + .012, r), (x1 - .012, r), (x1, r - .015), (x1, r - .07)]
        lathe(cy, cz, prof, lambda i: 1, n, side)
        rim_r = r - .07
    else:
        rim_r = r
    lathe(cy, cz, [(x1 - .01, rim_r), (x1 - .01, rim_r - .045)], lambda i: 0, n, side)
    lathe(cy, cz, [(x0 + .01, rim_r - .045), (x0 + .01, rim_r)], lambda i: 4, n, side)
    lathe(cy, cz, [(x0 + .01, rim_r - .045), (x1 - .01, rim_r - .045)], lambda i: 0, n, side)
    for k in range(spokes):
        a = 2 * math.pi * (k + .5) / spokes
        rm_ = (rim_r - .045 + .085) / 2; L = rim_r - .045 - .085
        rot = Matrix.Rotation(a, 3, 'X')
        box((side * (x0 + x1) / 2, cy + rm_ * math.cos(a), cz + rm_ * math.sin(a)), w / 2 - .02, L / 2 + .01, .028, 0,
            rot=rot)
    # 바퀴통 + 덮개
    hub = [(x0 + .02, .095), (x1 + .015, .095), (x1 + .035, .07), (x1 + .04, .0)]
    rings = lathe(cy, cz, hub, lambda i: 0, 20, side)
    return rings
# 큰 바퀴: 이중 (안쪽 원판, 바깥 원판), 사이로 안내 뿔이 지나감
for wy in WY:
    for side in (-1, 1):
        spoked_wheel(wy, WZ, WR, TRK_IN + .01, TRK_IN + .17, side)
        spoked_wheel(wy, WZ, WR, TRK_OUT - .17, TRK_OUT - .01, side)
        # 바퀴 축 (차체 옆판까지)
        lathe(wy, WZ, [(.88, .05), (TRK_IN + .02, .05)], lambda i: 4, 12, side)
# 유도륜 · 기동륜
for side in (-1, 1):
    iy, iz, ir = IDL
    spoked_wheel(iy, iz, ir, TRK_IN + .02, TRK_IN + .16, side, tyre=False, spokes=6)
    spoked_wheel(iy, iz, ir, TRK_OUT - .16, TRK_OUT - .02, side, tyre=False, spokes=6)
    lathe(iy, iz, [(.86, .06), (TRK_IN + .03, .06)], lambda i: 4, 12, side)
    sy, sz, sr = SPR
    for x0, x1 in ((TRK_IN + .03, TRK_IN + .15), (TRK_OUT - .15, TRK_OUT - .03)):
        lathe(sy, sz, [(x0, .09), (x0, sr - .03), (x0 + .02, sr - .03 + .0), (x1 - .02, sr - .03), (x1, sr - .03), (x1, .09)],
              lambda i: 0 if i in (1, 2, 3) else 4, 36, side)
        lathe(sy, sz, [(x1, .09), (x1 + .03, .08), (x1 + .04, 0)], lambda i: 0, 16, side)
    for k in range(6):                   # 롤러 (안내 뿔을 문다)
        a = 2 * math.pi * k / 6
        cy_, cz_ = sy + .17 * math.cos(a), sz + .17 * math.sin(a)   # 뿔 끝(반지름 .245)보다 안쪽
        rr = [ring_verts(cy_, cz_, .045, side * x, 12) for x in (TRK_IN + .15, TRK_OUT - .15)]
        bridge(rr[0], rr[1], 3, flip=(side < 0))
    lathe(sy, sz, [(.86, .07), (TRK_IN + .03, .07)], lambda i: 4, 12, side)
    # 차체 아랫옆판 (지운 곳 구멍 메우기)
    xs = side * .90
    vs = [bm.verts.new((xs, y, z)) for y, z in ((-2.55, .62), (2.62, .62), (2.62, 1.0), (-2.55, 1.0))]
    f = bm.faces.new(vs if side > 0 else vs[::-1]); f[PART] = 4

# ── 궤도 고리: 모든 원(궤도 중심선 = 반지름 + T/2)의 볼록 껍질 + 위쪽 처짐 ──
circles = [(IDL[0], IDL[1], IDL[2] + T / 2)] + [(y, WZ, WR + T / 2) for y in WY] + [(SPR[0], SPR[1], SPR[2] + T / 2)]
P = []
for cy, cz, r in circles:
    for k in range(360):
        a = 2 * math.pi * k / 360; P.append((cy + r * math.cos(a), cz + r * math.sin(a)))
P = np.array(P)
def hull2d(pts):
    pts = sorted(map(tuple, pts))
    def cross(o, a, b): return (a[0] - o[0]) * (b[1] - o[1]) - (a[1] - o[1]) * (b[0] - o[0])
    lo, up = [], []
    for p in pts:
        while len(lo) >= 2 and cross(lo[-2], lo[-1], p) <= 0: lo.pop()
        lo.append(p)
    for p in reversed(pts):
        while len(up) >= 2 and cross(up[-2], up[-1], p) <= 0: up.pop()
        up.append(p)
    return np.array(lo[:-1] + up[:-1])
H = hull2d(P)
# 촘촘히 다시 뽑기
seg = np.diff(np.vstack([H, H[:1]]), axis=0); sl = np.hypot(seg[:, 0], seg[:, 1]); cum = np.concatenate([[0], np.cumsum(sl)])
D = np.linspace(0, cum[-1], 4000, endpoint=False)
idx = np.searchsorted(cum, D, side='right') - 1; t = (D - cum[idx]) / sl[idx]
Q = H[idx] + seg[idx] * t[:, None]
# 위쪽 처짐: 큰 바퀴 꼭대기 사이 (그리고 유도륜 · 기동륜과 끝 바퀴 사이) 를 아래로
tops = sorted([IDL[0]] + WY + [SPR[0]])
top_z = lambda y: WZ + WR + T / 2
for i in range(len(tops) - 1):
    a, b = tops[i], tops[i + 1]
    m = (Q[:, 0] > a) & (Q[:, 0] < b) & (Q[:, 1] > WZ + WR * .6)
    s = .022 if 0 < i < len(tops) - 2 else .012
    Q[m, 1] -= s * np.sin(np.pi * (Q[m, 0] - a) / (b - a))
seg = np.diff(np.vstack([Q, Q[:1]]), axis=0); sl = np.hypot(seg[:, 0], seg[:, 1]); cum = np.concatenate([[0], np.cumsum(sl)])
loop_len = cum[-1]; pitch = loop_len / N_LINK
log.update(loop_len=float(loop_len), pitch=float(pitch))
np.save(os.path.join(outdir, 'gear_loop.npy'), Q)   # 궤도 중심선 (Blender y, z) — 게임 궤도 굴림 JSON 용
# 볼록 껍질은 반시계: 바깥 노멀 = 진행 방향을 시계로 90°
for side in (-1, 1):
    for k in range(N_LINK):
        d0 = k * pitch
        i = np.searchsorted(cum, d0, side='right') - 1; tt = (d0 - cum[i]) / sl[i]
        p = Q[i] + seg[i] * tt
        tan = Vector((0, seg[i][0], seg[i][1])).normalized()
        nrm = Vector((0, tan.z, -tan.y))        # 바깥쪽
        # 마디 좌표계: u = 진행, n = 바깥, x = 폭
        R = Matrix(((1, 0, 0), (0, tan.y, nrm.y), (0, tan.z, nrm.z)))   # 열: x, u, n
        c = Vector((side * XC, p[0], p[1]))
        hl = pitch / 2 - .006
        box(c, (TRK_OUT - TRK_IN) / 2, hl, T / 2 - .004, 2, rot=R)
        # 바닥 돌기 2줄 (바깥면)
        for off in (-.11, .11):
            box(c + R @ Vector((off * side, 0, T / 2 + .008)), .085, .018, .010, 3, rot=R)
        box(c + R @ Vector((side * .2, hl * .55, T / 2 + .006)), .03, .02, .008, 3, rot=R)
        # 경첩 혹 (마디 앞뒤, 바깥 · 안 가장자리)
        for ex in (-1, 1):
            box(c + R @ Vector((ex * .23, hl, 0)), .015, .012, .02, 2, rot=R)
        # 안내 뿔 (한 마디 걸러, 안쪽)
        if k % 2 == 0:
            box(c + R @ Vector((0, 0, -(T / 2 + .03))), .022, .045, .03, 3, rot=R)   # 높이 6 cm (게임 궤도 굴림의 뿔 범위 안)
bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
bm.to_mesh(gm); bm.free()
for p in gm.polygons: p.use_smooth = True
gm.set_sharp_from_angle(angle=math.radians(35))
log['gear_tris'] = sum(len(p.vertices) - 2 for p in gm.polygons)

# ── UV · 굽기 ──
bpy.ops.object.select_all(action='DESELECT'); gear.select_set(True); bpy.context.view_layer.objects.active = gear
bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT')
bpy.ops.uv.smart_project(angle_limit=math.radians(55), island_margin=.003)
bpy.ops.object.mode_set(mode='OBJECT')
sc.render.engine = 'CYCLES'; sc.cycles.samples = 16
try:
    pref = bpy.context.preferences.addons['cycles'].preferences
    for tdev in ('OPTIX', 'CUDA'):
        try:
            pref.compute_device_type = tdev; pref.get_devices()
            if any(d.type == tdev for d in pref.devices):
                for d in pref.devices: d.use = True
                sc.cycles.device = 'GPU'; break
        except Exception: pass
except Exception: pass
mat = bpy.data.materials.new('M_VH_T34_85_CIA_Gear'); mat.use_nodes = True; gm.materials.append(mat)
nt = mat.node_tree; out = nt.nodes['Material Output']
def N(tp, **kw):
    n = nt.nodes.new(tp)
    for k, v in kw.items(): setattr(n, k, v)
    return n
L = lambda a, i, b, j: nt.links.new(a.outputs[i], b.inputs[j])
def MI(n, name):   # 혼합 노드 색 소켓 (Blender 5 는 번호가 달라 이름 · 종류로 찾는다)
    return next(s for s in n.inputs if s.name == name and s.type == 'RGBA')
def MO(n):
    return next(s for s in n.outputs if s.type == 'RGBA') if n.bl_idname == 'ShaderNodeMix' else n.outputs[0]
attr = N('ShaderNodeAttribute', attribute_name='part', attribute_type='GEOMETRY')
lin = lambda c: tuple(x ** 2.2 for x in c)          # 아래 색은 sRGB 로 적고 선형으로 바꿔 넣는다
cols = {k: lin(c) for k, c in {0: (.345, .337, .259), 1: (.11, .105, .10), 2: (.21, .19, .16), 3: (.43, .41, .38), 4: (.21, .21, .165)}.items()}
# part 값 → 색 (구간별 혼합)
def by_part(vals):
    prev = None
    for k in range(5):
        cmp = N('ShaderNodeMath', operation='COMPARE'); cmp.inputs[1].default_value = k; cmp.inputs[2].default_value = .5
        L(attr, 'Fac', cmp, 0)
        rgb = N('ShaderNodeRGB'); rgb.outputs[0].default_value = (*vals[k], 1)
        if prev is None: prev = rgb; continue
        mx = N('ShaderNodeMix', data_type='RGBA'); L(cmp, 0, mx, 'Factor'); nt.links.new(MO(prev), MI(mx, 'A')); nt.links.new(rgb.outputs[0], MI(mx, 'B'))
        prev = mx
    return prev
base = by_part(cols)
geo = N('ShaderNodeNewGeometry'); sep = N('ShaderNodeSeparateXYZ'); L(geo, 'Position', sep, 0)
nz = N('ShaderNodeTexNoise'); nz.inputs['Scale'].default_value = 3.0; nz.inputs['Detail'].default_value = 7
mud = N('ShaderNodeMapRange', interpolation_type='SMOOTHERSTEP'); mud.inputs[1].default_value = .95; mud.inputs[2].default_value = .05; L(sep, 2, mud, 0)
nzr = N('ShaderNodeMapRange'); nzr.inputs[1].default_value = .30; nzr.inputs[2].default_value = .55; L(nz, 0, nzr, 0)
mm = N('ShaderNodeMath', operation='MULTIPLY'); L(mud, 0, mm, 0); L(nzr, 0, mm, 1)
mm2 = N('ShaderNodeMath', operation='MULTIPLY'); mm2.inputs[1].default_value = .95; L(mm, 0, mm2, 0)
mudc = N('ShaderNodeMix', data_type='RGBA'); MI(mudc, 'B').default_value = (*lin((.42, .36, .27)), 1)   # 마른 황토
L(mm2, 0, mudc, 'Factor'); nt.links.new(MO(base), MI(mudc, 'A'))
ao = N('ShaderNodeAmbientOcclusion', samples=24, only_local=True); ao.inputs['Distance'].default_value = .35
aom = N('ShaderNodeMapRange'); aom.inputs[3].default_value = .55; aom.inputs[4].default_value = 1; L(ao, 'AO', aom, 0)
mul = N('ShaderNodeMix', data_type='RGBA', blend_type='MULTIPLY'); mul.inputs['Factor'].default_value = 1
nt.links.new(MO(mudc), MI(mul, 'A')); nt.links.new(aom.outputs[0], MI(mul, 'B'))
pt = N('ShaderNodeMapRange'); pt.inputs[1].default_value = .52; pt.inputs[2].default_value = .64; L(geo, 'Pointiness', pt, 0)
wr = N('ShaderNodeMath', operation='MULTIPLY'); wr.inputs[1].default_value = .35; L(pt, 0, wr, 0)
wc = N('ShaderNodeMix', data_type='RGBA', blend_type='SCREEN'); MI(wc, 'B').default_value = (*lin((.25, .24, .21)), 1)
L(wr, 0, wc, 'Factor'); nt.links.new(MO(mul), MI(wc, 'A'))
em = N('ShaderNodeEmission'); nt.links.new(MO(wc), em.inputs[0]); L(em, 0, out, 'Surface')
def bake(name, cs):
    img = bpy.data.images.new(name, 2048, 2048, alpha=True); img.colorspace_settings.name = cs
    t = N('ShaderNodeTexImage'); t.image = img
    for n in nt.nodes: n.select = False
    t.select = True; nt.nodes.active = t
    bpy.ops.object.bake(type='EMIT', margin=16, margin_type='EXTEND')
    return img, t
img_c, tc = bake('T_VH_T34_85_CIA_Gear_BaseColor', 'sRGB')
img_c.filepath_raw = os.path.join(fdir, img_c.name + '.png'); img_c.file_format = 'PNG'; img_c.save()
# 금속(R) · 매끈함(A): 부위값 → 회색으로 굽고 numpy 로 채널 만들기
rgh = by_part({0: (.20, .20, .20), 1: (.06, .06, .06), 2: (.18, .18, .18), 3: (.42, .42, .42), 4: (.18, .18, .18)})   # 매끈함
met = by_part({0: (0, 0, 0), 1: (0, 0, 0), 2: (.15, .15, .15), 3: (.45, .45, .45), 4: (0, 0, 0)})   # 흙 낀 궤도는 하늘을 비추지 않게 낮게
cmb = N('ShaderNodeCombineColor')
sm = N('ShaderNodeMath', operation='MULTIPLY'); nt.links.new(MO(rgh), sm.inputs[0])
inv = N('ShaderNodeMath', operation='SUBTRACT'); inv.inputs[0].default_value = 1; L(mm2, 0, inv, 1); L(inv, 0, sm, 1)
nt.links.new(MO(met), cmb.inputs[0]); L(sm, 0, cmb, 1)
L(cmb, 0, em, 0)
img_m, tm = bake('gear_ms', 'Non-Color')
px = np.array(img_m.pixels[:], np.float32).reshape(2048, 2048, 4)
ms = np.dstack([px[..., 0], px[..., 0], px[..., 0], px[..., 1]])
img_o = bpy.data.images.new('T_VH_T34_85_CIA_Gear_MetallicSmoothness', 2048, 2048, alpha=True); img_o.colorspace_settings.name = 'Non-Color'
img_o.pixels = ms.ravel(); img_o.filepath_raw = os.path.join(fdir, img_o.name + '.png'); img_o.file_format = 'PNG'; img_o.save()
# 내보내기용 재질: 구운 텍스처만
for n in list(nt.nodes):
    if n.type != 'OUTPUT_MATERIAL': nt.nodes.remove(n)
p = nt.nodes.new('ShaderNodeBsdfPrincipled'); t = nt.nodes.new('ShaderNodeTexImage'); t.image = img_c
nt.links.new(t.outputs[0], p.inputs['Base Color']); nt.links.new(p.outputs[0], out.inputs['Surface'])

# ── 내보내기 ──
bpy.ops.object.select_all(action='DESELECT')
for o in (body, gun, gear): o.select_set(True)
fbx = os.path.join(outdir, 'SM_VH_T34_85_CIA.fbx')
bpy.ops.export_scene.fbx(filepath=fbx, use_selection=True, apply_unit_scale=True, axis_forward='-Z', axis_up='Y',
                         add_leaf_bones=False, bake_anim=False, use_mesh_modifiers=False, path_mode='STRIP', mesh_smooth_type='OFF')
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(outdir, 't34_cia_gear.blend'))
log['body_tris'] = sum(len(p.vertices) - 2 for p in body.data.polygons)
json.dump(log, open(os.path.join(outdir, 'gear_log.json'), 'w'), indent=1)
print('LOG', json.dumps(log))
