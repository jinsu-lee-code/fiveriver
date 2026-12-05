# 새벽 트럭 바퀴 · 아래쪽 바꿔 끼우기 (2026-12-04, 사용자 지시 "탱크하고 트럭 마감처리 미숙하게 된 것들 처리해")
# 12-01 다듬기(polish_truck.py: 붙이기 · 전조등 · 그릴 · 거울) 뒤에 남은 것:
#   바퀴 6개가 찌그러진 도넛처럼 각지고 울퉁불퉁하며 바퀴통이 뭉개져 있었다 → 지우고 새 바퀴를 끼운다
#     (앞은 외바퀴, 뒤 두 축은 겹바퀴. 타이어는 둥근 단면을 돌린 고리 + 좌우 엇갈린 가로 홈 무늬, 휠은 접시 모양 판 · 테 · 바퀴통 · 너트 8개)
#   발판 아래 · 차대 밑에 떠 있는 판 조각(본체와 안 붙은 8~34면 덩어리) → 지운다
#   앞 차축 밑이 깨진 조각 더미였다 → 앞바퀴 사이 아래를 비우고 곧은 차축 · 차동기 · 판 스프링을 넣는다
# 바퀴 자리는 원래 바퀴에 맞췄다(좌우가 x -0.1 쪽으로 치우친 원래 모델 그대로, 흙받기 속에 앉게).
# UV 는 원래 아틀라스에서 고른 점(목표색에 가깝고 노멀맵이 평평한 화소)이라 재질 칸은 그대로다.
# 물체 이름(GMC_Body · CargoRack) · 재질 칸 · 축 · 내보내기 설정은 polish_truck.py 와 같다.
# usage: blender -b --factory-startup -P truck_fix.py -- <in.fbx> <BaseColor.jpg> <Normal.jpg> <out.fbx>
import bpy, bmesh, sys, os, math, json
import numpy as np
from mathutils import Vector, Matrix

src, base_path, nrm_path, dst = sys.argv[sys.argv.index('--') + 1:][:4]
log = {}
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=src)
body = bpy.data.objects['GMC_Body']; rack = bpy.data.objects['CargoRack']
assert max(abs(a - b) for ra, rb in zip(body.matrix_world, Matrix.Identity(4)) for a, b in zip(ra, rb)) < 1e-4   # 물체 좌표 = 세계 좌표

# ---- 아틀라스에서 점 고르기 (목표색 · 평평한 노멀 · 둘레가 고른 곳)
def load(path):
    im = bpy.data.images.load(path); W, H = im.size
    a = np.empty(W * H * 4, dtype=np.float32); im.pixels.foreach_get(a)
    return a.reshape(H, W, 4)[:, :, :3], W, H
BASE, W, H = load(base_path)
NRM, NW, NH = load(nrm_path)
STEP = 2
bs = BASE[4:-4:STEP, 4:-4:STEP]
if (NW, NH) == (W, H):
    ns = NRM[4:-4:STEP, 4:-4:STEP]; flat = (np.abs(ns[:, :, 0] - .5) < .04) & (np.abs(ns[:, :, 1] - .5) < .04)
else:
    flat = np.ones(bs.shape[:2], bool)
smooth_px = (np.abs(np.roll(bs, 1, 0) - bs).sum(2) < .05) & (np.abs(np.roll(bs, 1, 1) - bs).sum(2) < .05)
ok = flat & smooth_px
def pick(rgb):
    d = ((bs - np.array(rgb, np.float32)) ** 2).sum(2); d[~ok] = 1e9
    y, x = np.unravel_index(np.argmin(d), d.shape); yy, xx = y * STEP + 4, x * STEP + 4
    return ((xx + .5) / W, (yy + .5) / H), BASE[yy, xx].round(3).tolist()
def face_rgb(me, point):
    best = min(me.polygons, key=lambda p: (p.center - point).length)
    uv = me.uv_layers.active.data[best.loop_indices[0]].uv
    return BASE[min(H - 1, int(uv.y * H)), min(W - 1, int(uv.x * W))].tolist()
paint_rgb = face_rgb(body.data, Vector((-.1, -2.4, 1.95)))          # 보닛 윗면 도장색
picks = {'paint': pick(paint_rgb), 'paint_dark': pick((np.array(paint_rgb) * .6).tolist()),
         'rubber': pick([.20, .19, .17]), 'rubber_side': pick([.27, .25, .22]),   # 먼지 낀 고무
         'dark': pick([.07, .07, .065]), 'steel': pick([.30, .29, .27])}
UV = {k: v[0] for k, v in picks.items()}
log['colors'] = picks

bm = bmesh.new(); bm.from_mesh(body.data)
uvl = bm.loops.layers.uv.active
f0 = len(bm.faces)

# ---- 바퀴 자리 (원래 바퀴에서 잼: truck_wheels_fit.py). 차축 y, 중심 높이, 쪽마다 안쪽 · 바깥 x
R_TYRE, ZC = .595, .612
AXLES = [(-2.517, 'front'), (1.003, 'rear'), (2.373, 'rear')]
SIDES = {-1: (.86, 1.37), 1: (.70, 1.19)}                      # |x| 안쪽 · 바깥 (원래 타이어 폭)
log['wheels'] = {'r': R_TYRE, 'zc': ZC, 'axles': AXLES, 'sides': SIDES}

# ---- 1. 옛 바퀴 지우기: 꼭짓점이 모두 바퀴 원통 안(중심 0.70 안, 그 쪽 x 안쪽 0.68 밖)인 면
def wheel_zone(co):
    for y0, _ in AXLES:
        if math.hypot(co.y - y0, co.z - ZC) < .70:
            for s, (xi, xo) in SIDES.items():
                if .68 < co.x * s < xo + .12: return True
    return False
dead = [f for f in bm.faces if all(wheel_zone(v.co) for v in f.verts)]
log['wheel_faces_removed'] = len(dead)
bmesh.ops.delete(bm, geom=dead, context='FACES')

# ---- 2. 앞 차축 밑 조각 더미: 앞바퀴 사이 아래(범퍼 · 라디에이터 · 엔진 바닥은 남김)
FRONT_Y0, FRONT_Y1, FRONT_Z1 = -3.02, -1.98, .84
junk = [f for f in bm.faces if (lambda c: FRONT_Y0 < c.y < FRONT_Y1 and -.80 < c.x < .64 and .12 < c.z < FRONT_Z1)(f.calc_center_median())]
log['front_under_faces_removed'] = len(junk)
bmesh.ops.delete(bm, geom=junk, context='FACES')
# 가운데 · 뒤 차축 밑 (차대 가운데 폭 안쪽, 0.78 m 아래): 같은 조각 더미
MID_Y0, MID_Y1, MID_Z1, MID_HALF = -1.9, 3.0, .78, .60
junk = [f for f in bm.faces if (lambda c: MID_Y0 < c.y < MID_Y1 and abs(c.x + .1) < MID_HALF and .12 < c.z < MID_Z1)(f.calc_center_median())]
log['mid_under_faces_removed'] = len(junk)
bmesh.ops.delete(bm, geom=junk, context='FACES')

# ---- 3. 떠 있는 작은 조각: 본체와 안 붙은 40면 이하 덩어리 중 낮은 곳(차대 밑 · 발판 아래) 것
def islands():
    seen = set(); out = []
    for f in bm.faces:
        if f in seen: continue
        st = [f]; seen.add(f); fs = []
        while st:
            g = st.pop(); fs.append(g)
            for e in g.edges:
                for h in e.link_faces:
                    if h not in seen: seen.add(h); st.append(h)
        out.append(fs)
    return out
floating = []
for fs in islands():
    if len(fs) > 40: continue
    zs = [v.co.z for f in fs for v in f.verts]; ys = [v.co.y for f in fs for v in f.verts]
    if max(zs) < .95 and -1.7 < min(ys) and max(ys) < 2.1: floating += fs
    elif len(fs) <= 3: floating += fs                 # 바퀴 · 앞 아래를 지우고 남은 1~3면 부스러기
log['floating_faces_removed'] = len(floating)
bmesh.ops.delete(bm, geom=floating, context='FACES')
bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context='VERTS')

# ---- 새 부품 도구
new_faces = []
def paint(fs, uv):
    for f in fs:
        for l in f.loops: l[uvl].uv = uv
    new_faces.extend(fs)
    return fs
def revolve(profile, center, axis_sign, seg, uv_of):
    """(r, 축 방향 거리) 닫힌 단면을 x 축 둘레로 돌린 고리. axis_sign: 바깥(+1)/안(-1) 쪽 방향"""
    n = len(profile); rings = []
    for i in range(seg):
        a = 2 * math.pi * i / seg; ca, sa = math.cos(a), math.sin(a)
        rings.append([bm.verts.new(center + Vector((axis_sign * t, r * ca, r * sa))) for r, t in profile])
    out = []
    for i in range(seg):
        A, B = rings[i], rings[(i + 1) % seg]
        for k in range(n):
            f = bm.faces.new((A[k], B[k], B[(k + 1) % n], A[(k + 1) % n]))
            for l in f.loops: l[uvl].uv = uv_of(k)
            out.append(f)
    new_faces.extend(out)
    return out
def prism(section, t0, t1, center, axis_sign, uv):
    """바퀴 둘레 좌표 (각, 반지름) 단면 → 축 방향 t0..t1 로 밀어낸 덩어리 (홈 무늬 · 너트)"""
    def P(a, r, t): return center + Vector((axis_sign * t, r * math.cos(a), r * math.sin(a)))
    r0 = [bm.verts.new(P(a, r, t0)) for a, r in section]; r1 = [bm.verts.new(P(a, r, t1)) for a, r in section]
    n = len(section); fs = [bm.faces.new((r0[i], r0[(i + 1) % n], r1[(i + 1) % n], r1[i])) for i in range(n)]
    fs += [bm.faces.new(r0[::-1]), bm.faces.new(r1)]
    return paint(fs, uv)
def cylinder(p0, p1, r, seg, uv):
    axis = p1 - p0; L = axis.length; axis.normalize()
    rot = axis.to_track_quat('Z', 'Y').to_matrix().to_4x4()
    res = bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=seg, radius1=r, radius2=r, depth=L,
                                matrix=Matrix.Translation((p0 + p1) / 2) @ rot)
    return paint(list({f for v in res['verts'] for f in v.link_faces}), uv)
def box(center, size):
    res = bmesh.ops.create_cube(bm, size=1.0, matrix=Matrix.Translation(center) @ Matrix.Diagonal((*size, 1)))
    return list({f for v in res['verts'] for f in v.link_faces})

def tyre(center, s, width):
    """center: 타이어 폭 가운데. s: 바깥 방향(+1 오른쪽 · -1 왼쪽). 둥근 단면 + 엇갈린 가로 홈 무늬"""
    w = width / 2; ro = R_TYRE; ri = .34
    prof = [(ri, -w + .015), (ro - .07, -w), (ro - .025, -w + .012), (ro, -w + .045), (ro, w - .045), (ro - .025, w - .012), (ro - .07, w), (ri, w - .015)]
    revolve(prof, center, s, 48, lambda k: UV['rubber'] if k in (3, 4) else UV['paint_dark'] if k == 7 else UV['rubber_side'])   # 7: 안쪽 면 = 휠 통
    n = 26; da = 2 * math.pi / n
    for i in range(n):
        for half, off in ((-1, 0), (1, .5)):
            a0 = (i + off) * da; a1 = a0 + da * .42
            sec = [(a0, ro - .004), (a1, ro - .004), (a1 - .01, ro + .016), (a0 + .01, ro + .016)]
            t0, t1 = (-w + .05, -.012) if half < 0 else (.012, w - .05)
            prism(sec, t0, t1, center, s, UV['rubber'])
def rim(center, s, width, front):
    """휠: 바깥 테 · 접시 모양 판 · 바퀴통 · 너트 8개 (바깥 면 쪽)"""
    w = width / 2
    revolve([(.300, w - .055), (.348, w - .055), (.348, w - .005), (.300, w - .005)], center, s, 40, lambda k: UV['paint'])    # 테
    revolve([(.10, w - .10), (.305, w - .07), (.305, w - .05), (.10, w - .08)], center, s, 40, lambda k: UV['paint'])         # 접시 판
    hub_out = w + (.07 if front else .02)
    cylinder(center + Vector((s * (w - .10), 0, 0)), center + Vector((s * hub_out, 0, 0)), .11, 24, UV['paint_dark'])         # 바퀴통
    cylinder(center + Vector((s * hub_out, 0, 0)), center + Vector((s * (hub_out + .025), 0, 0)), .065, 20, UV['dark'])      # 바퀴통 뚜껑
    for b in range(8):
        a = 2 * math.pi * b / 8
        prism([(a - .045, .155), (a + .045, .155), (a + .045, .19), (a - .045, .19)], w - .085, w - .055, center, s, UV['steel'])

for y0, kind in AXLES:
    for s, (xi, xo) in SIDES.items():
        width = xo - xi
        if kind == 'front':                       # 앞: 외바퀴 (바깥쪽 0.34 폭)
            tw = .34; c = Vector((s * (xo - tw / 2), y0, ZC))
            tyre(c, s, tw); rim(c, s, tw, True)
        else:                                     # 뒤: 겹바퀴 두 개 (사이 2 cm)
            tw = (width - .02) / 2
            co = Vector((s * (xo - tw / 2), y0, ZC)); ci = Vector((s * (xi + tw / 2), y0, ZC))
            tyre(co, s, tw); rim(co, s, tw, False); tyre(ci, s, tw)
            revolve([(.10, -tw / 2 + .04), (.30, -tw / 2 + .04), (.30, -tw / 2 + .06), (.10, -tw / 2 + .06)], ci, s, 32, lambda k: UV['paint_dark'])
# 축 끝 (안쪽 겹바퀴 · 앞바퀴 안쪽을 잇는 짧은 축통): 바퀴 안쪽에서 차대 쪽으로
for y0, kind in AXLES:
    cylinder(Vector((-SIDES[-1][0] + .02, y0, ZC)), Vector((SIDES[1][0] - .02, y0, ZC)), .065, 16, UV['dark'])

# ---- 앞 차축 밑: 차동기 · 판 스프링 (차축통은 위 축과 같음)
yf = AXLES[0][0]
cylinder(Vector((-.10, yf - .14, ZC)), Vector((-.10, yf + .14, ZC)), .16, 24, UV['dark'])          # 차동기
cylinder(Vector((-.10, yf + .14, ZC + .02)), Vector((-.10, yf + .62, ZC + .14)), .045, 12, UV['dark'])  # 추진축
for xs in (-.62, .46):                                                                              # 판 스프링 (차대 쪽 x)
    paint(box(Vector((xs, yf, ZC + .11)), (.08, .95, .07)), UV['dark'])
    for dy in (-.46, .46):
        cylinder(Vector((xs - .05, yf + dy, ZC + .15)), Vector((xs + .05, yf + dy, ZC + .15)), .035, 10, UV['steel'])

# ---- 가운데 · 뒤: 변속기 상자 · 추진축 · 뒤 차동기 두 개 · 뒤 판 스프링(두 축을 잇는 긴 스프링)
paint(box(Vector((-.10, -.55, ZC + .06)), (.34, .40, .28)), UV['dark'])                                # 변속기(분배기) 상자
cylinder(Vector((-.10, -.35, ZC + .04)), Vector((-.10, AXLES[1][0] - .15, ZC)), .045, 12, UV['dark'])   # 추진축
cylinder(Vector((-.10, AXLES[1][0] + .15, ZC)), Vector((-.10, AXLES[2][0] - .15, ZC)), .045, 12, UV['dark'])
for y0, kind in AXLES[1:]:
    cylinder(Vector((-.10, y0 - .15, ZC)), Vector((-.10, y0 + .15, ZC)), .17, 24, UV['dark'])            # 뒤 차동기
for xs in (-.62, .46):
    paint(box(Vector((xs, (AXLES[1][0] + AXLES[2][0]) / 2, ZC + .12)), (.09, AXLES[2][0] - AXLES[1][0] + .3, .08)), UV['dark'])
    cylinder(Vector((xs - .06, (AXLES[1][0] + AXLES[2][0]) / 2, ZC + .12)), Vector((xs + .06, (AXLES[1][0] + AXLES[2][0]) / 2, ZC + .12)), .07, 16, UV['steel'])

bmesh.ops.recalc_face_normals(bm, faces=new_faces)
big = [f for f in new_faces if f.is_valid and len(f.verts) > 4]
bmesh.ops.triangulate(bm, faces=big, quad_method='BEAUTY', ngon_method='BEAUTY')
bm.normal_update()
bm.to_mesh(body.data); bm.free()

def smooth(o, angle):
    me = o.data
    for p in me.polygons: p.use_smooth = True
    me.set_sharp_from_angle(angle=math.radians(angle))
    if me.has_custom_normals:
        bpy.context.view_layer.objects.active = o
        bpy.ops.object.select_all(action='DESELECT'); o.select_set(True)
        bpy.ops.mesh.customdata_custom_splitnormals_clear()
smooth(body, 40)
body.data.validate(verbose=False)
log['body_faces'] = [f0, len(body.data.polygons)]

bpy.ops.object.select_all(action='DESELECT')
for o in (body, rack): o.select_set(True)
bpy.context.view_layer.objects.active = body
bpy.ops.export_scene.fbx(filepath=dst, use_selection=True, object_types={'MESH'}, apply_unit_scale=True,
                         axis_forward='-Z', axis_up='Y', add_leaf_bones=False, bake_anim=False,
                         use_mesh_modifiers=False, path_mode='STRIP', mesh_smooth_type='FACE')
json.dump(log, open(os.path.splitext(dst)[0] + '_log.json', 'w'), indent=1, default=str)
print('TRUCKFIX', json.dumps(log, default=str)[:3000])
