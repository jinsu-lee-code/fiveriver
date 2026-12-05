# CIA T-34/85 (Body · Gun · RunningGear) → 게임 구조(Hull · Turret · Gun · TrackL · TrackR) + 텍스처 두 장
# blender -b --factory-startup -P t34cia_game.py -- <t34_cia_gear.blend> <final tex dir> <out dir>
# 여러 번 돌려도 같은 결과 (매번 입력 blend 에서 새로 만든다)
import bpy, bmesh, sys, os, math, shutil, json
import numpy as np
from mathutils import Vector, Matrix

blend, td, od = [os.path.abspath(p) for p in sys.argv[sys.argv.index('--') + 1:]]
os.makedirs(od, exist_ok=True)

# ── 분할 · 원점 · 아틀라스 상수 ──
ZC = 1.72                                   # 포탑 절단 평면
Y0, Y1 = -1.85, 1.08                        # 포탑 평면 영역 y 범위
EX, EY, ECY = 0.97, 1.62, -0.25             # 타원 반지름 · 중심 y
TURRET_O = Vector((0, -0.25, ZC))
GUN_OY = -1.35
AW = 4096; BODY_W = 3840; GUN_W = AW - BODY_W; DARK_H = 123; GUN_H = AW - DARK_H   # 4096 기준 칸
PAD = 3                                     # 포신 칸 안쪽 여유(4096 기준 픽셀) — UV · 그림 둘 다 같은 식
DARK_UV = (.97, .015)
DARK_RGB = (22, 21, 19)
STEEL_W = 100                               # 어두운 칸 123줄의 왼쪽 100열 = 쇠 칸(포탑 링), 나머지 156열 = 어두운 칸
STEEL_UV = ((BODY_W + STEEL_W / 2) / AW, .015)
STEEL_RGB = (48, 46, 42); STEEL_MS = (.3, .3, .3, .35); STEEL_AO = .8
RING_R, RING_W, RING_H, RING_N, RING_MARGIN = 0.80, 0.055, 0.025, 64, 0.02   # 포탑 링(회전축 중심). 포탑 단면 안에 숨게 반지름을 줄일 수 있다
log = {}


def in_turret(c):
    return c.z > ZC + 1e-4 and Y0 < c.y < Y1 and (c.x / EX) ** 2 + ((c.y - ECY) / EY) ** 2 < 1


def gun_uv(u, v):   # 포신 UV → 아틀라스 (그림도 이 식의 역으로 뽑는다)
    return (BODY_W + PAD + u * (GUN_W - 2 * PAD)) / AW, (DARK_H + PAD + v * (GUN_H - 2 * PAD)) / AW


# ════════ 1. 메시 ════════
bpy.ops.wm.open_mainfile(filepath=blend)
sc = bpy.context.scene
body, gun, gear = (bpy.data.objects[n] for n in ('Body', 'Gun', 'RunningGear'))
for o in (body, gun, gear):
    o.data.transform(o.matrix_world); o.matrix_world = Matrix.Identity(4)
for o in list(bpy.data.objects):
    if o not in (body, gun, gear): bpy.data.objects.remove(o)

mat_body = bpy.data.materials.new('M_VH_T34_Body'); mat_track = bpy.data.materials.new('M_VH_T34_Track')


def pick_roof_uv(me):
    """포탑 둘레 차체 지붕 면들의 색 중앙값에 가깝고 주변이 고른(이음 · 무늬 없는) 화소 한 점을 고른다. 원본 Body UV 기준."""
    def px(name):
        im = bpy.data.images.load(os.path.join(td, name)); w, h = im.size
        a = np.empty(w * h * 4, np.float32); im.pixels.foreach_get(a); bpy.data.images.remove(im); return a.reshape(h, w, 4)[..., :3]
    C = px('T_VH_T34_85_CIA_BaseColor.png'); Nn = px('T_VH_T34_85_CIA_Normal.png'); H, W = C.shape[:2]; kn = Nn.shape[0] / H
    uvs = me.uv_layers.active.data; cand = []
    for p in me.polygons:
        c = p.center
        if p.normal.z > .9 and 1.55 < c.z < 1.71 and abs(c.x) < 1.0 and math.hypot(c.x, c.y - TURRET_O.y) < 1.5:
            uv = sum((uvs[i].uv for i in p.loop_indices), Vector((0, 0))) / p.loop_total; cand.append((uv.x, uv.y))
    cand = np.array(cand); ix = np.clip((cand[:, 0] * W).astype(int), 0, W - 1); iy = np.clip((cand[:, 1] * H).astype(int), 0, H - 1)
    med = np.median(C[iy, ix], 0); R = 16; best = None
    for x, y in zip(ix, iy):
        if x < R or y < R or x >= W - R or y >= H - R: continue
        w = C[y - R:y + R + 1, x - R:x + R + 1].reshape(-1, 3)
        n = Nn[int((y - R) * kn):int((y + R) * kn) + 1, int((x - R) * kn):int((x + R) * kn) + 1].reshape(-1, 3)
        sc_ = float(np.abs(w.mean(0) - med).sum() + 2 * w.std(0).sum() + 3 * np.abs(n - (128 / 255, 128 / 255, 1)).mean())
        if best is None or sc_ < best[0]: best = (sc_, x, y, w.mean(0), w.std(0))
    _, x, y, mean, std = best
    uv = ((x + .5) / W * BODY_W / AW, (y + .5) / H)
    log['roof_pixel'] = dict(uv_atlas=[round(uv[0], 5), round(uv[1], 5)], px_src=[int(x), int(H - 1 - y)], candidates=len(cand),
                             rgb=[int(round(v * 255)) for v in C[y, x]], win33_mean=[round(float(v) * 255, 1) for v in mean],
                             win33_std=[round(float(v) * 255, 2) for v in std], roof_median=[round(float(v) * 255, 1) for v in med])
    return uv


def add_turret_ring(bm, wall):
    """Hull 뚜껑 위에 둥근 포탑 링(바깥 · 윗면 · 안쪽 면)과 그 안의 어두운 바닥을 얹는다. wall = 포탑 단면 고리 선분 [(ax,ay,bx,by)]."""
    uvl = bm.loops.layers.uv.active; capl = bm.faces.layers.int.get('cap') or bm.faces.layers.int.new('cap')
    cx, cy = TURRET_O.x, TURRET_O.y; W = np.array(wall); a = W[:, :2] - (cx, cy); e = W[:, 2:] - W[:, :2]
    clear = 1e9      # 회전축에서 포탑 벽까지 가장 가까운 거리(모든 방향)
    for k in range(720):
        d = np.array((math.cos(k * math.pi / 360), math.sin(k * math.pi / 360)))
        den = d[0] * e[:, 1] - d[1] * e[:, 0]
        with np.errstate(divide='ignore', invalid='ignore'):
            t = (a[:, 0] * e[:, 1] - a[:, 1] * e[:, 0]) / den; q = (a[:, 0] * d[1] - a[:, 1] * d[0]) / den
        hit = t[(np.abs(den) > 1e-12) & (q >= 0) & (q <= 1) & (t > 0)]
        if len(hit): clear = min(clear, float(hit.min()))
    R = min(RING_R, clear - RING_MARGIN); Ri = R - RING_W; n0 = len(bm.faces)

    def loop_(r, z):
        return [bm.verts.new((cx + r * math.cos(2 * math.pi * i / RING_N), cy + r * math.sin(2 * math.pi * i / RING_N), z)) for i in range(RING_N)]

    def face(vs, code, uv, want):
        f = bm.faces.new(vs); f.normal_update()
        if f.normal.dot(want) < 0: f.normal_flip()
        f[capl] = code; f.material_index = 0; f.smooth = True
        for l in f.loops: l[uvl].uv = uv

    def band(r0, z0, r1, z1, code, sign):
        A, B = loop_(r0, z0), loop_(r1, z1)
        for i in range(RING_N):
            j = (i + 1) % RING_N; m = (A[i].co + A[j].co) / 2
            face((A[i], A[j], B[j], B[i]), code, STEEL_UV, Vector((0, 0, 1)) if code == 1 else Vector((m.x - cx, m.y - cy, 0)) * sign)
    zt, zf = ZC + RING_H, ZC + 0.002
    band(R, ZC, R, zt, 3, 1); band(R, zt, Ri, zt, 1, 1); band(Ri, zt, Ri, zf, 4, -1)
    D = loop_(Ri, zf); c = bm.verts.new((cx, cy, zf))      # 링 안쪽 바닥 = 어두운 칸 (포탑 안 그늘)
    for i in range(RING_N): face((c, D[i], D[(i + 1) % RING_N]), 1, DARK_UV, Vector((0, 0, 1)))
    log['turret_ring'] = dict(center=[cx, cy], r_outer=round(R, 4), r_inner=round(Ri, 4), height=RING_H, width=RING_W, segments=RING_N,
                              wall_clearance_min=round(clear, 4), margin_to_wall=round(clear - R, 4), faces_added=len(bm.faces) - n0)


def cap_holes(bm, up, tag, uv=DARK_UV):
    """z=ZC 위 경계 고리를 평면으로 메운다. up=True 면 법선 +Z."""
    uvl = bm.loops.layers.uv.active; capl = bm.faces.layers.int.get('cap') or bm.faces.layers.int.new('cap')
    onp = lambda e: all(abs(v.co.z - ZC) < 1e-4 for v in e.verts)
    edges = [e for e in bm.edges if e.is_boundary and onp(e)]
    deg = {}
    for e in edges:
        for v in e.verts: deg[v] = deg.get(v, 0) + 1
    open_ends = sum(1 for d in deg.values() if d == 1); branch = sum(1 for d in deg.values() if d > 2)
    r = bmesh.ops.triangle_fill(bm, use_beauty=True, use_dissolve=False, edges=edges, normal=(0, 0, 1 if up else -1))
    faces = [g for g in r['geom'] if isinstance(g, bmesh.types.BMFace)]
    for f in faces:
        f.normal_update()
        if (f.normal.z > 0) != up: f.normal_flip()
        f[capl] = 1; f.material_index = 0; f.smooth = False
        for l in f.loops: l[uvl].uv = uv
    unfilled = sum(1 for e in edges if e.is_valid and not any(g[capl] for g in e.link_faces))
    # 뚜껑을 벽에서 떼어 노멀이 섞이지 않게 한다
    bmesh.ops.split_edges(bm, edges=[e for e in bm.edges if onp(e) and any(f[capl] for f in e.link_faces) and not all(f[capl] for f in e.link_faces)])
    area = sum(f.calc_area() for f in faces)
    wall = [(e.verts[0].co.x, e.verts[0].co.y, e.verts[1].co.x, e.verts[1].co.y) for e in edges if e.is_valid]
    log['cap_' + tag] = dict(ring_edges=len(edges), open_ends=open_ends, branch_verts=branch, cap_faces=len(faces), cap_area=round(area, 3), unfilled_edges=unfilled)
    return wall


def to_mesh(bm, name, cap_up=None):
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    if cap_up is not None and 'cap' in me.attributes:   # 원래 노멀은 그대로, 뚜껑만 ±Z
        cap = np.zeros(len(me.polygons), np.int32); me.attributes['cap'].data.foreach_get('value', cap)
        cn = np.zeros(len(me.loops) * 3, np.float32); me.corner_normals.foreach_get('vector', cn); cn = cn.reshape(-1, 3)
        ls = np.zeros(len(me.polygons), np.int32); lt = np.zeros(len(me.polygons), np.int32)
        me.polygons.foreach_get('loop_start', ls); me.polygons.foreach_get('loop_total', lt)
        for s, t in zip(ls[cap == 1], lt[cap == 1]): cn[s:s + t] = (0, 0, 1 if cap_up else -1)
        vi = np.zeros(len(me.loops), np.int32); me.loops.foreach_get('vertex_index', vi)
        co = np.zeros(len(me.vertices) * 3, np.float32); me.vertices.foreach_get('co', co); co = co.reshape(-1, 3)
        for code, sgn in ((3, 1), (4, -1)):                 # 링 옆면: 반지름 방향 노멀
            for s, t in zip(ls[cap == code], lt[cap == code]):
                d = co[vi[s:s + t], :2] - (TURRET_O.x, TURRET_O.y); d = d / np.linalg.norm(d, axis=1)[:, None] * sgn
                cn[s:s + t] = np.c_[d, np.zeros(t)]
        me.attributes.remove(me.attributes['cap'])
        me.normals_split_custom_set(cn.tolist())
    return me


# Body → Hull + Turret
ROOF_UV = pick_roof_uv(body.data)
bm = bmesh.new(); bm.from_mesh(body.data)
uvl = bm.loops.layers.uv.active
for f in bm.faces:
    for l in f.loops: l[uvl].uv.x *= BODY_W / AW
bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:], dist=1e-5, plane_co=(0, 0, ZC), plane_no=(0, 0, 1))
bm.faces.ensure_lookup_table()
# z>ZC 면을 이어진 섬으로 묶고, 섬 중심이 포탑 영역 안이면 섬 전체가 Turret (영역 경계에서 면이 갈리지 않게)
up = [max(v.co.z for v in f.verts) > ZC + 2e-5 for f in bm.faces]   # bisect 뒤라 면은 평면 한쪽에만 있다
is_t = [False] * len(bm.faces); seen = set(); log['islands_above_cut'] = []
for f in bm.faces:
    if not up[f.index] or f.index in seen: continue
    st = [f]; seen.add(f.index); cur = []
    while st:
        g = st.pop(); cur.append(g)
        for e in g.edges:
            for h in e.link_faces:
                if up[h.index] and h.index not in seen: seen.add(h.index); st.append(h)
    c = sum((g.calc_center_median() for g in cur), Vector()) / len(cur); t = in_turret(c)
    ys = [v.co.y for g in cur for v in g.verts]
    log['islands_above_cut'].append(dict(faces=len(cur), y=[round(min(ys), 3), round(max(ys), 3)], turret=t))
    for g in cur: is_t[g.index] = t
# 평면 밖에서 갈린 이음(영역 경계가 z>ZC 면 사이를 지나간 곳) — 0 이어야 깨끗
log['vertical_seam_edges'] = sum(1 for e in bm.edges if len({is_t[f.index] for f in e.link_faces}) == 2
                                 and not all(abs(v.co.z - ZC) < 1e-4 for v in e.verts))
bt = bm.copy(); bt.faces.ensure_lookup_table()
bmesh.ops.delete(bt, geom=[f for f in bt.faces if not is_t[f.index]], context='FACES')
bmesh.ops.delete(bm, geom=[f for f in bm.faces if is_t[f.index]], context='FACES')
add_turret_ring(bm, cap_holes(bm, True, 'hull', ROOF_UV)); cap_holes(bt, False, 'turret')
hull_me = to_mesh(bm, 'Hull', True); tur_me = to_mesh(bt, 'Turret', False)

old = body.data; body.data = hull_me; body.name = 'Hull'; bpy.data.meshes.remove(old); hull = body
turret = bpy.data.objects.new('Turret', tur_me); sc.collection.objects.link(turret)

# Gun UV → 아틀라스 포신 칸
gun.data.name = 'Gun'
guv = gun.data.uv_layers.active.data
for d in guv: d.uv = gun_uv(*d.uv)

# RunningGear → TrackL(+x) / TrackR(−x)
bm = bmesh.new(); bm.from_mesh(gear.data); bm.faces.ensure_lookup_table()
left = [f.calc_center_median().x > 0 for f in bm.faces]
log['gear_faces_crossing_x0'] = sum(1 for f in bm.faces if min(v.co.x for v in f.verts) < 0 < max(v.co.x for v in f.verts))
br = bm.copy(); br.faces.ensure_lookup_table()
bmesh.ops.delete(br, geom=[f for f in br.faces if left[f.index]], context='FACES')
bmesh.ops.delete(bm, geom=[f for f in bm.faces if not left[f.index]], context='FACES')
old = gear.data; gear.data = to_mesh(bm, 'TrackL'); gear.name = 'TrackL'; bpy.data.meshes.remove(old); trackL = gear
trackR = bpy.data.objects.new('TrackR', to_mesh(br, 'TrackR')); sc.collection.objects.link(trackR)
for o in (trackL, trackR):
    xs = [v.co.x for v in o.data.vertices]; log[o.name + '_x'] = [round(min(xs), 3), round(max(xs), 3)]

# 재질 슬롯
for o, m in ((hull, mat_body), (turret, mat_body), (gun, mat_body), (trackL, mat_track), (trackR, mat_track)):
    o.data.materials.clear(); o.data.materials.append(m)
    for p in o.data.polygons: p.material_index = 0


# 원점 (메시는 월드에서 그대로)
def set_origin(o, p):
    o.data.transform(Matrix.Translation(-Vector(p))); o.matrix_world = Matrix.Translation(p)


set_origin(turret, TURRET_O)
gv = np.array([v.co for v in gun.data.vertices])
GUN_O = Vector((float(gv[:, 0].mean()), GUN_OY, float((gv[:, 2].min() + gv[:, 2].max()) / 2)))
gun.data.transform(Matrix.Translation(-GUN_O))
gun.parent = turret; gun.matrix_parent_inverse = Matrix.Identity(4); gun.location = GUN_O - TURRET_O
gun.rotation_euler = (0, 0, 0); gun.scale = (1, 1, 1)
bpy.context.view_layer.update()
parts = [hull, turret, gun, trackL, trackR]
log['origin'] = {o.name: [round(x, 4) for x in o.matrix_world.translation] for o in parts}
log['faces'] = {o.name: len(o.data.polygons) for o in parts}
log['tris'] = {o.name: sum(len(p.vertices) - 2 for p in o.data.polygons) for o in parts}
tv = np.array([turret.matrix_world @ v.co for v in turret.data.vertices])
log['turret_bounds'] = [tv.min(0).round(3).tolist(), tv.max(0).round(3).tolist()]
# Hull 에 남은 z>ZC 부분이 어디인지 (엔진 덮개만 있어야 한다)
hc = np.array([hull.matrix_world @ p.center for p in hull.data.polygons]); hi = hc[hc[:, 2] > ZC + .02]
log['hull_above_cut'] = dict(n=len(hi), xy_min=hi[:, :2].min(0).round(3).tolist(), xy_max=hi[:, :2].max(0).round(3).tolist(),
                             n_front_of_y1=int((hi[:, 1] < 1.08).sum())) if len(hi) else dict(n=0)


# ════════ 2. 텍스처 ════════
def load(name):
    im = bpy.data.images.load(os.path.join(td, name)); w, h = im.size
    a = np.empty(w * h * 4, np.float32); im.pixels.foreach_get(a); bpy.data.images.remove(im)
    return a.reshape(h, w, 4)            # 행 0 = v 0 (아래)


def save(arr, name, gray=False):
    h, w = arr.shape[:2]
    im = bpy.data.images.new(name, w, h, alpha=True); im.colorspace_settings.name = 'Non-Color'
    im.pixels.foreach_set(np.ascontiguousarray(arr, np.float32).ravel())
    p = os.path.join(od, name)
    if gray:
        s = sc.render.image_settings; s.file_format = 'PNG'; s.color_mode = 'BW'; s.color_depth = '8'
        sc.view_settings.view_transform = 'Raw'; sc.view_settings.look = 'None'; im.save_render(p, scene=sc)
    else:
        im.filepath_raw = p; im.file_format = 'PNG'; im.save()
    bpy.data.images.remove(im)


def lerp_axis(a, pos, axis, wrap=False):   # pos = 원본 픽셀 좌표(중심 기준) 배열
    n = a.shape[axis]; i0 = np.floor(pos).astype(int); f = (pos - i0).astype(np.float32)
    i1 = i0 + 1
    if wrap: i0 %= n; i1 %= n
    else: i0 = np.clip(i0, 0, n - 1); i1 = np.clip(i1, 0, n - 1)
    sh = [1] * a.ndim; sh[axis] = -1; f = f.reshape(sh)
    return np.take(a, i0, axis) * (1 - f) + np.take(a, i1, axis) * f


def atlas(body, gun_img, dark, steel, gun_fill=None):
    """body: (H,W,4) → 왼쪽 15/16, gun_img: 포신 그림(없으면 gun_fill 색), dark: 어두운 칸 값. H=W 해상도는 body 를 따른다."""
    H, W = body.shape[:2]; k = W / AW
    bw = round(BODY_W * k); dh = round(DARK_H * k)
    out = np.empty((H, W, 4), np.float32)
    out[:, :bw] = lerp_axis(body, (np.arange(bw) + .5) / bw * W - .5, 1)
    if gun_img is None:
        out[:, bw:] = gun_fill
    else:
        g = gun_img
        while g.shape[1] >= 2 * (W - bw):   # 가로 축소는 먼저 2배 묶음 평균
            g = (g[:, 0::2] + g[:, 1::2]) / 2
        u = ((np.arange(W - bw) + .5) / k - PAD) / (GUN_W - 2 * PAD)            # 둘레: 이어 붙임
        g = lerp_axis(g, u * g.shape[1] - .5, 1, wrap=True)
        v = np.clip(((np.arange(dh, H) + .5) / k - DARK_H - PAD) / (GUN_H - 2 * PAD), 0, 1)   # 길이: 가장자리 늘림
        out[dh:, bw:] = lerp_axis(g, v * g.shape[0] - .5, 0)
    out[:dh, bw:] = dark; out[:dh, bw:bw + round(STEEL_W * k)] = steel
    return out


B = load('T_VH_T34_85_CIA_BaseColor.png'); G = load('T_VH_T34_85_CIA_Gun_BaseColor.png')
a = atlas(B, G, tuple(c / 255 for c in DARK_RGB) + (1,), tuple(c / 255 for c in STEEL_RGB) + (1,)); a[..., 3] = 1
save(a, 'T_VH_T34_Body_BaseColor.png'); log['tex_base'] = list(a.shape)
B = load('T_VH_T34_85_CIA_MetallicSmoothness.png'); G = load('T_VH_T34_85_CIA_Gun_MetallicSmoothness.png')
a = atlas(B, G, (0, 0, 0, .1), STEEL_MS); save(a, 'T_VH_T34_Body_MetallicSmoothness.png'); log['tex_ms'] = list(a.shape)
B = load('T_VH_T34_85_CIA_Normal.png')
a = atlas(B, None, (128 / 255, 128 / 255, 1, 1), (128 / 255, 128 / 255, 1, 1), (128 / 255, 128 / 255, 1, 1)); a[..., 3] = 1
save(a, 'T_VH_T34_Body_Normal.png'); log['tex_normal'] = list(a.shape)
B = load('T_VH_T34_85_CIA_Occlusion.png')
a = atlas(B, None, (.3, .3, .3, 1), (STEEL_AO, STEEL_AO, STEEL_AO, 1), (1, 1, 1, 1)); a[..., 3] = 1
save(a, 'T_VH_T34_Body_Occlusion.png', gray=True); log['tex_occ'] = list(a.shape)
del a, B, G
shutil.copyfile(os.path.join(td, 'T_VH_T34_85_CIA_Gear_BaseColor.png'), os.path.join(od, 'T_VH_T34_Track_BaseColor.png'))
shutil.copyfile(os.path.join(td, 'T_VH_T34_85_CIA_Gear_MetallicSmoothness.png'), os.path.join(od, 'T_VH_T34_Track_MetallicSmoothness.png'))
flat = np.empty((512, 512, 4), np.float32); flat[:] = (128 / 255, 128 / 255, 1, 1); save(flat, 'T_VH_T34_Track_Normal.png')


# ════════ 3. 재질 · 내보내기 ════════
def build_mat(m, base, ms, nrm):
    m.use_nodes = True; nt = m.node_tree
    for n in list(nt.nodes): nt.nodes.remove(n)
    out = nt.nodes.new('ShaderNodeOutputMaterial'); p = nt.nodes.new('ShaderNodeBsdfPrincipled'); nt.links.new(p.outputs[0], out.inputs['Surface'])

    def tex(n, cs):
        t = nt.nodes.new('ShaderNodeTexImage'); t.image = bpy.data.images.load(os.path.join(od, n), check_existing=True)
        t.image.colorspace_settings.name = cs; return t
    nt.links.new(tex(base, 'sRGB').outputs[0], p.inputs['Base Color'])
    t2 = tex(ms, 'Non-Color'); sep = nt.nodes.new('ShaderNodeSeparateColor'); nt.links.new(t2.outputs[0], sep.inputs[0])
    nt.links.new(sep.outputs[0], p.inputs['Metallic'])
    inv = nt.nodes.new('ShaderNodeMath'); inv.operation = 'SUBTRACT'; inv.inputs[0].default_value = 1
    nt.links.new(t2.outputs['Alpha'], inv.inputs[1]); nt.links.new(inv.outputs[0], p.inputs['Roughness'])
    nm = nt.nodes.new('ShaderNodeNormalMap'); nt.links.new(tex(nrm, 'Non-Color').outputs[0], nm.inputs['Color']); nt.links.new(nm.outputs[0], p.inputs['Normal'])


def build_mats():
    build_mat(bpy.data.materials['M_VH_T34_Body'], 'T_VH_T34_Body_BaseColor.png', 'T_VH_T34_Body_MetallicSmoothness.png', 'T_VH_T34_Body_Normal.png')
    build_mat(bpy.data.materials['M_VH_T34_Track'], 'T_VH_T34_Track_BaseColor.png', 'T_VH_T34_Track_MetallicSmoothness.png', 'T_VH_T34_Track_Normal.png')


build_mats()
for blk in (bpy.data.meshes, bpy.data.materials, bpy.data.images):
    for d in list(blk):
        if d.users == 0: blk.remove(d)
for o in parts: o.data.name = o.name
bpy.ops.object.select_all(action='DESELECT')
for o in parts: o.select_set(True)
bpy.context.view_layer.objects.active = hull
fbx = os.path.join(od, 'SM_VH_T34_85.fbx')
bpy.ops.export_scene.fbx(filepath=fbx, use_selection=True, object_types={'MESH'}, apply_unit_scale=True, axis_forward='-Z', axis_up='Y',
                         add_leaf_bones=False, bake_anim=False, use_mesh_modifiers=False, path_mode='STRIP', mesh_smooth_type='OFF')
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(od, 't34_cia_game.blend'))

# ════════ 4. 다시 가져와 확인 + 렌더 ════════
bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene
bpy.ops.import_scene.fbx(filepath=fbx)
bpy.context.view_layer.update()
chk = {}
allv = []
for o in sorted(sc.objects, key=lambda o: o.name):
    W = np.array([o.matrix_world @ v.co for v in o.data.vertices]) if o.type == 'MESH' else np.zeros((1, 3))
    allv.append(W)
    chk[o.name] = dict(type=o.type, mesh=o.data.name if o.data else None, parent=o.parent.name if o.parent else None,
                       slots=[s.material.name if s.material else None for s in o.material_slots],
                       origin=[round(x, 4) for x in o.matrix_world.translation],
                       bmin=W.min(0).round(3).tolist(), bmax=W.max(0).round(3).tolist(), faces=len(o.data.polygons) if o.type == 'MESH' else 0)
allv = np.concatenate(allv)
chk['_all'] = dict(names=sorted(o.name for o in sc.objects), width=round(float(allv[:, 0].max() - allv[:, 0].min()), 3),
                   muzzle_y=round(float(allv[:, 1].min()), 3), z=[round(float(allv[:, 2].min()), 3), round(float(allv[:, 2].max()), 3)])
ok = (chk['_all']['names'] == ['Gun', 'Hull', 'TrackL', 'TrackR', 'Turret'] and chk['Gun']['parent'] == 'Turret'
      and all(chk[n]['parent'] is None for n in ('Hull', 'Turret', 'TrackL', 'TrackR'))
      and all(chk[n]['slots'] == ['M_VH_T34_Body'] for n in ('Hull', 'Turret', 'Gun')) and all(chk[n]['slots'] == ['M_VH_T34_Track'] for n in ('TrackL', 'TrackR'))
      and all(chk[n]['mesh'] == n for n in chk['_all']['names'])
      and abs(chk['_all']['width'] - 3.0) < .3 and chk['_all']['muzzle_y'] < -3.5 and chk['TrackL']['bmin'][0] > 0 and chk['TrackR']['bmax'][0] < 0)
chk['_ok'] = bool(ok); log['reimport'] = chk

build_mats()
sc.render.engine = 'BLENDER_EEVEE'; sc.render.resolution_x, sc.render.resolution_y = 1100, 760
sc.view_settings.view_transform = 'Standard'
w = bpy.data.worlds.new('w'); sc.world = w; w.use_nodes = True
w.node_tree.nodes['Background'].inputs[0].default_value = (.55, .58, .62, 1); w.node_tree.nodes['Background'].inputs[1].default_value = .9
sun = bpy.data.objects.new('sun', bpy.data.lights.new('sun', 'SUN')); sc.collection.objects.link(sun)
sun.data.energy = 4; sun.rotation_euler = (math.radians(48), math.radians(8), math.radians(-35))
gp = bpy.data.objects.new('ground', bpy.data.meshes.new('g')); sc.collection.objects.link(gp)
gp.data.from_pydata([(-30, -30, 0), (30, -30, 0), (30, 30, 0), (-30, 30, 0)], [], [(0, 1, 2, 3)])
gm = bpy.data.materials.new('gm'); gm.use_nodes = True; gm.node_tree.nodes['Principled BSDF'].inputs['Base Color'].default_value = (.32, .30, .27, 1); gm.node_tree.nodes['Principled BSDF'].inputs['Roughness'].default_value = 1; gp.data.materials.append(gm)
cam = bpy.data.objects.new('c', bpy.data.cameras.new('c')); sc.collection.objects.link(cam); sc.camera = cam; cam.data.lens = 45
T, Gn = sc.objects['Turret'], sc.objects['Gun']
t0, g0 = T.matrix_world.copy(), Gn.matrix_local.copy()
views = {'front34': (Vector((-1, -1.05, .5)), 11.5, Vector((0, -.6, 1.2))), 'side': (Vector((-1, 0, .1)), 11.0, Vector((0, -.6, 1.2))),
         'top': (Vector((0, -.001, 1)), 12.0, Vector((0, -.6, 1.2))), 'ring': (Vector((-1, -.6, .45)), 4.2, Vector((0, -.25, 1.8))),
         'rear34': (Vector((1, 1, .6)), 9.0, Vector((0, .2, 1.4))),
         'gun': (Vector((-.5, -1, .25)), 5.5, Vector((0, -3.0, 1.9))), 'mantlet': (Vector((-1, -.55, .3)), 2.4, Vector((0, -1.75, 2.05)))}
for state in ('rest', 'turned'):
    if state == 'turned':
        o = t0.translation
        # 포신 5° 올림(포이 둘레, 앞 = −Y 이므로 X 축 −5°) → 포탑 45° 회전(월드 Z)
        Gn.matrix_local = g0 @ (g0.to_3x3().inverted().to_4x4() @ Matrix.Rotation(math.radians(-5), 4, 'X') @ g0.to_3x3().to_4x4())
        T.matrix_world = Matrix.Translation(o) @ Matrix.Rotation(math.radians(45), 4, 'Z') @ Matrix.Translation(-o) @ t0
    bpy.context.view_layer.update()
    for name, (d, dist, c0) in views.items():
        if state == 'turned' and name in ('gun', 'mantlet'):   # 포신 근접은 포탑과 같이 돈다
            R = Matrix.Rotation(math.radians(45), 4, 'Z'); d = R @ d; c0 = t0.translation + R @ (c0 - t0.translation)
        cam.location = c0 + d.normalized() * dist
        cam.rotation_euler = (c0 - cam.location).to_track_quat('-Z', 'Y').to_euler()
        sc.render.filepath = os.path.join(od, 'check_%s_%s.png' % (state, name)); bpy.ops.render.render(write_still=True)
json.dump(log, open(os.path.join(od, 'game_log.json'), 'w'), indent=1)
print('LOG', json.dumps(log, indent=1))
