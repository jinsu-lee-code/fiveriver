# T-34-85 V5 궤도 띠 · 앞 유도륜 바꿔 끼우기 (2026-12-04, 사용자 지시 "탱크하고 트럭 마감처리 미숙하게 된 것들 처리해")
# 검사: 궤도 띠는 마디가 구분되지 않고 녹아 붙은 띠처럼 울퉁불퉁했고(가장자리 톱니), 앞 유도륜은 바큇살이 깨지고 구멍이 나 있었다.
# 면을 펴는 것으로는 안 되는 모양이라(AI 생성 모델) 그 부분을 지우고 새로 만들어 끼운다.
#   1. TankRunningGear.cs 가 띠로 떼어 돌리는 영역(고리 중심선 바깥 beltHalf · 안쪽 beltInside, x*sign > beltInner)에
#      꼭짓점이 하나라도 든 옛 면, 유도륜 둘레(중심에서 0.30 m 안, x*sign > wheelInner)의 옛 면을 지운다.
#   2. 같은 영역 안에 마디 64개짜리 띠를 만든다(마디마다 모따기한 판 + 바깥 돌기 + 양 끝 핀 머리). 고리 좌표(s, 바깥, 옆)로
#      만들어 고리에 맞춰 휘므로, 게임이 꼭짓점을 고리를 따라 옮겨도 마디 모양이 그대로 돈다.
#   3. 유도륜 원판(반지름 0.279) 안에 바큇살 6개 · 테 두 겹 · 바퀴통을 만든다 — 게임이 원판 안을 통째로 돌린다.
#   UV 는 원래 아틀라스에서 고른 점(목표색에 가깝고 노멀맵이 평평한 화소)이라 재질 · 텍스처는 그대로다.
# 물체 이름 · 계층 · 축 · 내보내기 설정은 split_tank5.py 와 같다. 차체 · 포탑 · 포신은 손대지 않는다.
# usage: blender -b --factory-startup -P tank_fix.py -- <SM_VH_T34_85_V5.fbx> <T34_RunningGear.json> <BaseColor.png> <Normal.png> <out.fbx>
import bpy, bmesh, sys, os, json, math
import numpy as np
from mathutils import Vector, Matrix

src, js, base_png, nrm_png, dst = sys.argv[sys.argv.index('--') + 1:][:5]
D = json.load(open(js))
log = {}
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=src)

# ---- 아틀라스에서 점 고르기: 목표색에 가깝고 노멀맵이 평평한 화소의 UV
def load(path):
    im = bpy.data.images.load(path); W, H = im.size
    a = np.empty(W * H * 4, dtype=np.float32); im.pixels.foreach_get(a)
    return a.reshape(H, W, 4)[:, :, :3], W, H
BASE, W, H = load(base_png)
NRM, NW, NH = load(nrm_png)
STEP = 2
bs = BASE[4:-4:STEP, 4:-4:STEP]
ns = NRM[4:-4:STEP, 4:-4:STEP] if (NW, NH) == (W, H) else None
flat = np.ones(bs.shape[:2], bool) if ns is None else (np.abs(ns[:, :, 0] - .5) < .03) & (np.abs(ns[:, :, 1] - .5) < .03)
# 이웃 화소도 비슷한 곳(얼룩 경계가 아닌 곳)
smooth = (np.abs(np.roll(bs, 1, 0) - bs).sum(2) < .04) & (np.abs(np.roll(bs, 1, 1) - bs).sum(2) < .04)
ok = flat & smooth
def pick(rgb, k=1):
    d = ((bs - np.array(rgb, np.float32)) ** 2).sum(2); d[~ok] = 1e9
    order = np.argsort(d, axis=None)
    out = []; used = []
    for idx in order:
        y, x = np.unravel_index(idx, d.shape)
        if any(abs(y - u) + abs(x - v) < 40 for u, v in used): continue   # 서로 떨어진 곳에서 고른다(같은 얼룩 반복 방지)
        used.append((y, x)); yy, xx = y * STEP + 4, x * STEP + 4
        out.append((((xx + .5) / W, (yy + .5) / H), BASE[yy, xx].round(3).tolist()))
        if len(out) == k: break
    return out
def texel(uv):
    return BASE[min(H - 1, int(uv[1] * H)), min(W - 1, int(uv[0] * W))]
belt_rgb = texel(D['TrackL']['beltFill']).tolist()
# 차체 도장색: 차체 윗면(뒤 엔진 덮개 쪽) 면들의 화소 중앙값
hull = bpy.data.objects['Hull']; hm = hull.data; huv = hm.uv_layers.active.data
cols = []
for p in hm.polygons:
    if p.normal.z > .9 and p.center.z > 1.2:
        u = huv[p.loop_indices[0]].uv; cols.append(texel(u))
paint_rgb = np.median(np.array(cols), 0).tolist()
b = np.array(belt_rgb)
UV = {
    # 마디 윗면: 띠 평균색 · 조금 어둡게 · 조금 밝게 · 녹슨 갈색 — 마디마다 섞어 한 색 플라스틱처럼 보이지 않게
    'link': [pick(c.tolist(), 1)[0] for c in (b, b * .88, b * 1.1, b + np.array([.05, .015, -.02]))],
    'link_dark': pick((b * .62).tolist(), 1),                    # 옆 · 안쪽 면
    'link_worn': pick((b * 1.15 + .01).tolist(), 2),             # 돌기 · 핀 머리: 조금 닳은 쇠
    'paint': pick(paint_rgb, 2),
    'paint_dark': pick((np.array(paint_rgb) * .55).tolist(), 1),
}
log['colors'] = {'belt_target': belt_rgb, 'paint_target': paint_rgb, 'picked': UV}

def tank(o):
    """물체 좌표 → 차체 공간(Unity) 변환 행렬 · 역행렬. Unity (x,y,z) = (-Bx, Bz, -By)"""
    A = Matrix(((-1, 0, 0, 0), (0, 0, 1, 0), (0, -1, 0, 0), (0, 0, 0, 1)))
    M = A @ o.matrix_world
    return M, M.inverted()

# ---- 고리 표 (TankRunningGear.BuildTable 과 같은 방식, 512 표본)
TABLE = 512
def build_table(loop):
    L = np.array(loop).reshape(-1, 2); n = len(L)
    seg = np.linalg.norm(np.roll(L, -1, 0) - L, axis=1); cum = np.r_[0, np.cumsum(seg)]; length = cum[-1]
    s = np.arange(TABLE) * length / TABLE
    i = np.clip(np.searchsorted(cum, s, side='right') - 1, 0, n - 1)
    u = (s - cum[i]) / np.maximum(1e-6, cum[i + 1] - cum[i]); j = (i + 1) % n
    Z = L[i, 0] + (L[j, 0] - L[i, 0]) * u; Y = L[i, 1] + (L[j, 1] - L[i, 1]) * u
    Z = np.r_[Z, Z[0]]; Y = np.r_[Y, Y[0]]
    b = (np.arange(TABLE + 1) - 1) % TABLE; a = (np.arange(TABLE + 1) + 1) % TABLE
    dz = Z[a] - Z[b]; dy = Y[a] - Y[b]; ln = np.maximum(1e-6, np.hypot(dz, dy))
    return dict(Z=Z, Y=Y, TZ=dz / ln, TY=dy / ln, length=length)
def sample(T, s):
    f = (s % T['length']) / T['length'] * TABLE; i = min(int(f), TABLE - 1); u = f - i
    lerp = lambda k: T[k][i] + (T[k][i + 1] - T[k][i]) * u
    return lerp('Z'), lerp('Y'), lerp('TZ'), lerp('TY')
def project(T, z, y):
    """점(측면) → 고리에서 바깥 거리 (TankRunningGear.Project 와 같은 정의, 전역 탐색)"""
    Z, Y = T['Z'][:-1], T['Y'][:-1]; BZ = T['Z'][1:] - Z; BY = T['Y'][1:] - Y
    out = np.empty(len(z))
    for k in range(0, len(z), 4096):
        pz = z[k:k + 4096, None]; py = y[k:k + 4096, None]
        u = np.clip(((pz - Z) * BZ + (py - Y) * BY) / np.maximum(1e-9, BZ * BZ + BY * BY), 0, 1)
        ez = pz - Z - BZ * u; ey = py - Y - BY * u; d = ez * ez + ey * ey
        m = np.argmin(d, 1); r = np.arange(len(m))
        tz = T['TZ'][m]; ty = T['TY'][m]   # 표본점의 방향(코드와 같이 표본 사이를 보간하지 않아도 1 mm 안)
        out[k:k + 4096] = ez[r, m] * ty - ey[r, m] * tz
    return out

wheels = np.array(D['wheels']).reshape(-1, 4)
IDLER = wheels[np.argmax(wheels[:, 0])]          # 가장 앞(+z) 바퀴 = 유도륜
log['idler'] = IDLER.tolist()
HALF, INSIDE, BIN, WIN = D['beltHalf'], D['beltInside'], D['beltInner'], D['wheelInner']
N_LINKS = 64

for name, sign in (('TrackL', -1.0), ('TrackR', 1.0)):
    o = bpy.data.objects[name]; me = o.data
    T = build_table(D[name]['loop'])
    M, Minv = tank(o)
    # 원래 모서리 노멀을 속성으로 들고 간다(남는 면은 그대로)
    cn = np.array([v.vector[:] for v in me.corner_normals], dtype=np.float32)
    at = me.attributes.new('nrm_tmp', 'FLOAT_VECTOR', 'CORNER'); at.data.foreach_set('vector', cn.ravel())
    f0 = len(me.polygons)
    bm = bmesh.new(); bm.from_mesh(me)
    uvl = bm.loops.layers.uv.active; nrl = bm.loops.layers.float_vector['nrm_tmp']
    bm.verts.ensure_lookup_table()
    P = np.array([(M @ v.co)[:] for v in bm.verts])            # 차체 공간
    x = P[:, 0] * sign; y = P[:, 1]; z = P[:, 2]
    ow = project(T, z, y)
    in_belt = (np.minimum(ow + INSIDE, np.minimum(HALF - ow, x - BIN)) > 0)
    in_idler = (np.hypot(z - IDLER[0], y - IDLER[1]) < .30) & (x > WIN)
    # 띠 영역 바로 안쪽(중심선에서 3.5 ~ 9 cm)에 남은 옛 띠 안쪽 면 · 돌기: 보기륜 타이어(중심 0.37 안) · 기동륜 둘레(0.30 안)는 남긴다
    wd = np.hypot(z[:, None] - wheels[None, :, 0], y[:, None] - wheels[None, :, 1])
    near_tyre = (wd[:, 1:-1] < .37).any(1) | (wd[:, 0] < .30)
    remnant = (x > BIN - .005) & (ow > -.09) & (ow <= -INSIDE + 1e-4) & ~near_tyre
    kill_all = remnant                      # 꼭짓점이 모두 이 조건일 때만 (타이어 · 차체 쪽 면을 건드리지 않게)
    kill = in_belt | in_idler
    dead = [f for f in bm.faces if any(kill[v.index] for v in f.verts) or all(kill_all[v.index] for v in f.verts)]
    log[name + '_removed_faces'] = len(dead)
    bmesh.ops.delete(bm, geom=dead, context='FACES')
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context='VERTS')
    # 남은 것 중 떠 있는 작은 조각(30면 미만)도 지운다
    seen = set(); small = []
    for f in bm.faces:
        if f in seen: continue
        st = [f]; seen.add(f); grp = []
        while st:
            g = st.pop(); grp.append(g)
            for e in g.edges:
                for h in e.link_faces:
                    if h not in seen: seen.add(h); st.append(h)
        if len(grp) < 30: small += grp
    log[name + '_removed_fragments'] = len(small)
    bmesh.ops.delete(bm, geom=small, context='FACES')
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context='VERTS')

    new_faces = []
    def to_obj(X, Y, Z):
        return Minv @ Vector((X, Y, Z))
    def prism(section, x0, x1, uv_of, mapper):
        """단면 다각형(시계 반대, 2D 점 목록)을 옆 방향 x0..x1 로 밀어낸 닫힌 기둥. mapper(a, b, x) → 차체 공간 점"""
        n = len(section)
        ring0 = [bm.verts.new(to_obj(*mapper(a, b, x0))) for a, b in section]
        ring1 = [bm.verts.new(to_obj(*mapper(a, b, x1))) for a, b in section]
        fs = []
        for i in range(n):
            j = (i + 1) % n
            fs.append((bm.faces.new((ring0[i], ring0[j], ring1[j], ring1[i])), uv_of('side', i)))
        fs.append((bm.faces.new(ring0[::-1]), uv_of('cap', 0)))
        fs.append((bm.faces.new(ring1), uv_of('cap', 1)))
        for f, uv in fs:
            for l in f.loops: l[uvl].uv = uv
        new_faces.extend(f for f, _ in fs)
        return [f for f, _ in fs]
    def subdiv(pts, k):
        out = []
        for i in range(len(pts)):
            a = Vector(pts[i]); b = Vector(pts[(i + 1) % len(pts)])
            steps = k if (b - a).length > .05 else 1
            for t in range(steps): out.append(tuple(a.lerp(b, t / steps)))
        return out
    # ---- 띠: 고리 좌표 (s 고리 거리, w 바깥 거리) → 차체 공간
    def belt_map(s, w, xx):
        Z, Y, tz, ty = sample(T, s)
        return sign * xx, Y - w * tz, Z + w * ty
    pitch = T['length'] / N_LINKS; gap = .016
    X0, X1 = BIN + .012, BIN + .546            # 0.864 .. 1.398 (원래 띠 폭)
    rng = np.random.default_rng(7 if sign < 0 else 11)
    for k in range(N_LINKS):
        s0 = k * pitch + gap / 2; s1 = (k + 1) * pitch - gap / 2; c = (s0 + s1) / 2
        top_uv = UV['link'][int(rng.integers(len(UV['link'])))][0]
        worn = UV['link_worn'][int(rng.integers(len(UV['link_worn'])))][0]
        dark = UV['link_dark'][0][0]
        # 판: 아래 -0.026, 위 0.020, 위 모서리 8 mm 모따기
        plate = subdiv([(s0, -.026), (s1, -.026), (s1, .012), (s1 - .008, .020), (s0 + .008, .020), (s0, .012)], 4)
        top_idx = {i for i, (a, b) in enumerate(plate) if b > .019 and plate[(i + 1) % len(plate)][1] > .019}
        prism(plate, X0, X1, lambda kind, i, t=top_uv, d=dark: t if (kind == 'side' and i in top_idx) else d, belt_map)
        # 바깥 돌기(가로 막대): 판 가운데, 옆으로 0.90 .. 1.36
        rib = [(c - .022, .019), (c + .022, .019), (c + .012, .042), (c - .012, .042)]
        prism(rib, BIN + .05, BIN + .51, lambda kind, i, w_=worn: w_, belt_map)
        # 핀 머리: 마디 이음매 바깥쪽 끝(x 1.398 밖으로 6 mm), 가로 단면 팔각형
        oct_ = [(s0 + .006 * math.cos(a), -.003 + .010 * math.sin(a)) for a in np.linspace(0, 2 * math.pi, 8, endpoint=False)]
        prism(oct_, X1 - .002, X1 + .006, lambda kind, i, w_=worn: w_, belt_map)
    # ---- 유도륜: 바퀴 중심 기준 (각, 반지름) → 차체 공간
    wz, wy = IDLER[0], IDLER[1]
    def wheel_map(r, a, xx):
        return sign * xx, wy + r * math.sin(a), wz + r * math.cos(a)
    paint = UV['paint'][0][0]; paint2 = UV['paint'][1][0]; pdark = UV['paint_dark'][0][0]; steel = UV['link_worn'][0][0]
    SEG = 40
    def tube(r_in, r_out, x0, x1, uv_out, uv_other):
        """속 빈 원통(테): 단면은 (반지름) 사각형 → 둘레로 돌린 고리. 사각 단면 4면 × SEG"""
        rings = []
        for ii in range(SEG):
            a = 2 * math.pi * ii / SEG
            rings.append([bm.verts.new(to_obj(*wheel_map(r, a, xx))) for r, xx in ((r_in, x0), (r_out, x0), (r_out, x1), (r_in, x1))])
        for ii in range(SEG):
            A, B = rings[ii], rings[(ii + 1) % SEG]
            for q in range(4):
                f = bm.faces.new((A[q], B[q], B[(q + 1) % 4], A[(q + 1) % 4]))
                uv = uv_out if q == 1 else uv_other
                for l in f.loops: l[uvl].uv = uv
                new_faces.append(f)
    def disc(r_out, x0, x1, uv):
        res = []
        ring0 = [bm.verts.new(to_obj(*wheel_map(r_out, 2 * math.pi * ii / SEG, x0))) for ii in range(SEG)]
        ring1 = [bm.verts.new(to_obj(*wheel_map(r_out, 2 * math.pi * ii / SEG, x1))) for ii in range(SEG)]
        for ii in range(SEG):
            jj = (ii + 1) % SEG
            res.append(bm.faces.new((ring0[ii], ring0[jj], ring1[jj], ring1[ii])))
        res.append(bm.faces.new(ring0[::-1])); res.append(bm.faces.new(ring1))
        for f in res:
            for l in f.loops: l[uvl].uv = uv
        new_faces.extend(res)
    tube(.226, .268, .885, 1.090, steel, paint)         # 안쪽 테 (가운데 틈은 유도 돌기 자리)
    tube(.226, .268, 1.170, 1.372, steel, paint)        # 바깥 테
    disc(.235, .905, .930, paint2)                      # 안쪽 판
    disc(.080, .930, 1.395, pdark)                      # 바퀴통 · 축
    disc(.055, 1.395, 1.405, steel)                     # 축 덮개
    disc(.110, 1.330, 1.362, paint)                     # 바퀴통 둘레 판
    for sp in range(6):                                 # 바큇살 6개 (바깥 테 안쪽 면에 붙음)
        a = 2 * math.pi * sp / 6 + math.pi / 12
        def spoke_map(u, v, xx, a=a):
            # u: 반지름, v: 둘레 방향 너비
            r = math.hypot(u, v); b = a + math.atan2(v, u)
            return wheel_map(r, b, xx)
        prism([(.09, -.028), (.232, -.020), (.232, .020), (.09, .028)], 1.300, 1.352, lambda kind, i: paint, spoke_map)
    for b in range(8):                                  # 바퀴통 볼트
        a = 2 * math.pi * b / 8
        def bolt_map(u, v, xx, a=a):
            cu = .088 + u; return wheel_map(math.hypot(cu, v), a + math.atan2(v, cu), xx)
        prism([(-.008, -.008), (.008, -.008), (.008, .008), (-.008, .008)], 1.362, 1.372, lambda kind, i: steel, bolt_map)

    # 새 면의 방향을 바깥으로 맞추고, 노멀은 면 노멀(날카롭게)
    bmesh.ops.recalc_face_normals(bm, faces=new_faces)
    bm.normal_update()
    for f in new_faces:
        for l in f.loops: l[nrl] = f.normal.copy()
    big = [f for f in new_faces if len(f.verts) > 4]
    bmesh.ops.triangulate(bm, faces=big, quad_method='BEAUTY', ngon_method='BEAUTY')
    bm.to_mesh(me); bm.free()
    nr = np.empty(len(me.loops) * 3, np.float32); me.attributes['nrm_tmp'].data.foreach_get('vector', nr)
    nr = nr.reshape(-1, 3); nr /= np.maximum(1e-9, np.linalg.norm(nr, axis=1))[:, None]
    me.attributes.remove(me.attributes['nrm_tmp'])
    me.normals_split_custom_set(nr.tolist())
    me.validate(verbose=False); me.calc_loop_triangles()
    log[name + '_faces'] = [f0, len(me.polygons), len(me.loop_triangles)]

meshes = [o for o in bpy.context.scene.objects if o.type == 'MESH']
bpy.ops.object.select_all(action='DESELECT')
for o in meshes: o.select_set(True)
bpy.context.view_layer.objects.active = meshes[0]
bpy.ops.export_scene.fbx(filepath=dst, use_selection=True, mesh_smooth_type='OFF', bake_anim=False, add_leaf_bones=False, path_mode='STRIP')
json.dump(log, open(os.path.splitext(dst)[0] + '_log.json', 'w'), indent=1, default=str)
print('TANKFIX', json.dumps(log, default=str)[:3000])
