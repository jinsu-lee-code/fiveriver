# 새벽 보충병 트럭(GMC CCKW 2½톤, Varco 생성물) 다듬기: AI 메시를 '측정 기준'으로만 쓰고 본체 · 짐칸을 손작업 모델처럼 다시 세운 뒤 텍스처를 새 형태에서 굽는다
# blender -b --factory-startup -P truck_polish.py -- <GMC_Truck_Open.fbx> <텍스처 폴더> <out dir> [mesh] [keep-wheel-x]
#   mesh          : 형태만 만들고 FBX · blend 저장(굽기 생략) — 빠른 확인용
#   keep-wheel-x  : 바퀴 좌우 자리를 원본 그대로(x -0.09 치우침) 둔다. 기본은 좌우 대칭(축 y · 높이 · 반지름은 어느 쪽이든 원본 그대로)
# 물체 이름(GMC_Body · CargoRack) · 재질 칸(OriginalAtlas · Wood) · 축 · 내보내기 설정은 polish_truck.py(12-01) · truck_fix.py(12-04)와 같다
# 여러 번 돌려도 같은 결과 (입력 FBX 에서 매번 새로 만든다, 난수 없음)
import bpy, bmesh, sys, os, math, json, time
import numpy as np
from mathutils import Vector as V, Matrix

argv = sys.argv[sys.argv.index('--') + 1:]
SRC_FBX, SRC_TEX, OUT = [os.path.abspath(p) for p in argv[:3]]
OPTS = argv[3:]; STAGE = 'mesh' if 'mesh' in OPTS else 'all'; KEEP_WHEEL_X = 'keep-wheel-x' in OPTS
os.makedirs(OUT, exist_ok=True)
T0 = time.time(); log = {}
pi = math.pi

# part 값 (본체): 텍스처 합성에서 재질을 가른다
(P_PAINT, P_CANVAS, P_RUBBER, P_DARK, P_STEEL, P_SEAT, P_GLASS, P_BLACK, P_UNDER, P_RED, P_GAUGE, P_MIRROR, P_CORE, P_TREAD) = range(14)
# part 값 (짐칸 나무)
(W_FLOOR, W_RAIL, W_POST, W_BENCH, W_IRON, W_SILL, W_UNDER) = range(7)


# ════════ 원본 측정 ════════
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=SRC_FBX)
src_body = bpy.data.objects['GMC_Body']; src_rack = bpy.data.objects['CargoRack']
for o in (src_body, src_rack):
    assert max(abs(a - b) for ra, rb in zip(o.matrix_world, Matrix.Identity(4)) for a, b in zip(ra, rb)) < 1e-4      # 물체 좌표 = 세계 좌표
SLOTS = {o.name: [s.material.name for s in o.material_slots] for o in (src_body, src_rack)}


def island_boxes(me):
    bm = bmesh.new(); bm.from_mesh(me); seen = set(); out = []
    for f in bm.faces:
        if f in seen: continue
        st = [f]; seen.add(f); fs = []
        while st:
            g = st.pop(); fs.append(g)
            for e in g.edges:
                for h in e.link_faces:
                    if h not in seen: seen.add(h); st.append(h)
        co = np.array([v.co for f in fs for v in f.verts]); out.append((len(fs), co.min(0), co.max(0)))
    bm.free(); return out


def bbox(me):
    co = np.array([v.co for v in me.vertices]); return co.min(0), co.max(0)


b_lo, b_hi = bbox(src_body.data); r_lo, r_hi = bbox(src_rack.data)
ALL_LO = np.minimum(b_lo, r_lo); ALL_HI = np.maximum(b_hi, r_hi)
RK = island_boxes(src_rack.data)
sz = lambda r: r[2] - r[1]; cen = lambda r: (r[1] + r[2]) / 2
floor = max(RK, key=lambda r: float(np.prod(sz(r))))
RK = [r for r in RK if r is not floor and cen(r)[1] > -1.0]                                    # y < -1 : 운전석 옆에 떠 있던 계단 모양 나무 조각(버린다)
side_posts = sorted([r for r in RK if sz(r)[2] > .7 and cen(r)[0] > 1.2], key=lambda r: cen(r)[1])
side_rails = sorted([r for r in RK if sz(r)[1] > 3 and cen(r)[0] > 1.15 and sz(r)[2] < .2], key=lambda r: cen(r)[2])
front_rails = sorted([r for r in RK if sz(r)[0] > 2 and sz(r)[2] < .2], key=lambda r: cen(r)[2])
front_posts = sorted([r for r in RK if sz(r)[2] > .7 and abs(cen(r)[0]) < 1.0], key=lambda r: cen(r)[0])
benches = [r for r in RK if sz(r)[1] > 2.5 and .7 < cen(r)[0] < 1.19 and sz(r)[2] < .06]
legs = sorted([r for r in RK if .3 < sz(r)[2] < .5 and cen(r)[0] > 0], key=lambda r: cen(r)[1])
assert len(side_posts) == 7 and len(side_rails) == 3 and len(front_rails) == 3 and len(front_posts) == 2 and len(benches) == 1 and len(legs) == 3, 'CargoRack 구조가 예상과 다르다'
M = dict(floor=(floor[1], floor[2]), posts=side_posts, rails=side_rails, frails=front_rails, fposts=front_posts, bench=benches[0], legs=legs)
# 바퀴: 12-04 가 넣은 타이어(384면 고리) 에서 축 · 높이 · 반지름을 읽는다
tyres = [r for r in island_boxes(src_body.data) if r[0] == 384]
if len(tyres) == 10:
    AX = sorted({round(float(cen(r)[1]), 3) for r in tyres}); ZC = float(np.mean([cen(r)[2] for r in tyres])); RT = float(np.mean([sz(r)[2] for r in tyres])) / 2
    xo_l = max(float(r[2][0]) for r in tyres); xo_r = -min(float(r[1][0]) for r in tyres)
else:                                                                                           # 12-04 스크립트 값
    AX, ZC, RT, xo_l, xo_r = [-2.517, 1.003, 2.373], .612, .595, 1.19, 1.37
ZGROUND = ZC - RT
WX_OFF = (xo_l - xo_r) / 2 if KEEP_WHEEL_X else 0.0                                              # 원본은 바퀴가 x -0.09 치우쳐 있다
XO = (xo_l + xo_r) / 2                                                                           # 타이어 바깥 면 |x|
log['measure'] = dict(all_lo=ALL_LO.round(4).tolist(), all_hi=ALL_HI.round(4).tolist(), axles_y=AX, wheel_zc=round(ZC, 4), wheel_r=round(RT, 4), ground_z=round(ZGROUND, 4),
                      wheel_x_src=[round(-xo_r, 3), round(xo_l, 3)], wheel_x_new=[round(-XO + WX_OFF, 3), round(XO + WX_OFF, 3)],
                      floor=[floor[1].round(4).tolist(), floor[2].round(4).tolist()], bench=[benches[0][1].round(4).tolist(), benches[0][2].round(4).tolist()],
                      rails_z=[[round(float(r[1][2]), 4), round(float(r[2][2]), 4)] for r in side_rails], posts_y=[round(float(cen(r)[1]), 4) for r in side_posts],
                      post_z=[round(float(side_posts[0][1][2]), 4), round(float(side_posts[0][2][2]), 4)], slots=SLOTS)
print('MEASURE', json.dumps(log['measure']))
W_HALF = float(max(-ALL_LO[0], ALL_HI[0])); Y_FRONT = float(ALL_LO[1]); Y_REAR = float(ALL_HI[1]); Z_TOP = float(ALL_HI[2])     # 전체 폭 · 길이 · 높이 (그대로 둔다)


# ════════ 도구 ════════
def perp(d):
    a = V((0, 0, 1)) if abs(d.z) < .9 else V((1, 0, 0)); eu = d.cross(a).normalized(); return eu, d.cross(eu)


def smooth_path(pts, sub):
    pts = [V(p) for p in pts]; out = []; n = len(pts)
    for i in range(n - 1):
        p0, p1, p2, p3 = pts[max(i - 1, 0)], pts[i], pts[i + 1], pts[min(i + 2, n - 1)]
        for k in range(sub):
            t = k / sub; out.append(.5 * ((2 * p1) + (-p0 + p2) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t * t + (-p0 + 3 * p1 - 3 * p2 + p3) * t ** 3))
    out.append(pts[-1]); return out


def arc_pts(c, r, a0, a1, n, plane='yz', x=0.0):
    out = []
    for i in range(n + 1):
        a = a0 + (a1 - a0) * i / n; u, w = c[0] + r * math.cos(a), c[1] + r * math.sin(a)
        out.append(V((x, u, w)) if plane == 'yz' else V((u, x, w)))
    return out


class Build:
    LAYERS = ('part', 'tpl', 'dens', 'wear', 'pid')

    def __init__(s):
        s.bm = bmesh.new(); L = s.bm.faces.layers.int
        s.L = {n: L.new(n) for n in s.LAYERS}; s.uv = s.bm.loops.layers.uv.new('UVMap'); s.cur = dict.fromkeys(s.LAYERS, 0)

    def set(s, **kw): s.cur.update(kw); return s

    def v(s, p): return s.bm.verts.new(p)

    def f(s, vs):
        try: f = s.bm.faces.new(vs)
        except ValueError: return None
        for n, l in s.L.items(): f[l] = s.cur[n]
        f.smooth = True; return f

    def fix(s, fs):
        fs = [f for f in fs if f is not None]; bmesh.ops.recalc_face_normals(s.bm, faces=fs); return fs

    def orient(s, fs, out):
        for f in fs:
            if f is None: continue
            f.normal_update(); o = out(f.calc_center_median()) if callable(out) else out
            if f.normal.dot(o) < 0: f.normal_flip()
        return [f for f in fs if f is not None]

    def cbox(s, lo, hi, ch=0.0, R=None, o=None):
        """모서리를 ch 만큼 죽인 상자. lo · hi = 로컬 범위, R(3×3) · o = 로컬 → 세계"""
        lo, hi = V(lo), V(hi); c = (lo + hi) / 2; h = (hi - lo) / 2; ch = min(ch, min(h) * .45)
        T = lambda p: (R @ p if R is not None else p) + (V(o) if o is not None else V())
        fs = []; C = [(sx, sy, sz) for sx in (-1, 1) for sy in (-1, 1) for sz in (-1, 1)]
        if ch <= 0:
            vs = {k: s.v(T(c + V((k[0] * h.x, k[1] * h.y, k[2] * h.z)))) for k in C}
            for ax in range(3):
                a, b = [i for i in range(3) if i != ax]
                for sg in (-1, 1):
                    def key(u, w): k = [0, 0, 0]; k[ax] = sg; k[a] = u; k[b] = w; return tuple(k)
                    fs.append(s.f([vs[key(-1, -1)], vs[key(1, -1)], vs[key(1, 1)], vs[key(-1, 1)]]))
        else:
            vs = {}
            for k in C:
                for ax in range(3):
                    p = [k[i] * h[i] for i in range(3)]
                    for j in range(3):
                        if j != ax: p[j] -= k[j] * ch
                    vs[k, ax] = s.v(T(c + V(p)))
            for ax in range(3):
                a, b = [i for i in range(3) if i != ax]
                for sg in (-1, 1):
                    def key(u, w): k = [0, 0, 0]; k[ax] = sg; k[a] = u; k[b] = w; return tuple(k)
                    fs.append(s.f([vs[key(-1, -1), ax], vs[key(1, -1), ax], vs[key(1, 1), ax], vs[key(-1, 1), ax]]))
                for sa in (-1, 1):
                    for sb in (-1, 1):
                        k0 = [0, 0, 0]; k0[ax] = -1; k0[a] = sa; k0[b] = sb; k1 = list(k0); k1[ax] = 1; k0, k1 = tuple(k0), tuple(k1)
                        fs.append(s.f([vs[k0, a], vs[k1, a], vs[k1, b], vs[k0, b]]))
            for k in C: fs.append(s.f([vs[k, 0], vs[k, 1], vs[k, 2]]))
        return s.fix(fs)

    def ring(s, c, eu, ev, r, seg, ph=0.0):
        return [s.v(c + (eu * math.cos(ph + 2 * pi * i / seg) + ev * math.sin(ph + 2 * pi * i / seg)) * r) for i in range(seg)]

    def cyl(s, p0, p1, r0, seg=12, r1=None, caps=(1, 1), ph=0.0):
        p0, p1 = V(p0), V(p1); d = (p1 - p0).normalized(); eu, ev = perp(d)
        A = s.ring(p0, eu, ev, r0, seg, ph); B = s.ring(p1, eu, ev, r0 if r1 is None else r1, seg, ph)
        fs = [s.f([A[i], A[(i + 1) % seg], B[(i + 1) % seg], B[i]]) for i in range(seg)]
        if caps[0]: fs.append(s.f(A[::-1]))
        if caps[1]: fs.append(s.f(B))
        return fs

    def lathe(s, prof, o, d, seg, closed=False, eu=None):
        """(r, t) 단면을 축 d 둘레로 돌린다. 단면 진행 방향의 오른쪽((dr,dt) → (dt,-dr))이 바깥. r = 0 인 점은 꼭짓점 하나"""
        o, d = V(o), V(d).normalized(); eu_, ev = perp(d)
        if eu is not None: eu_ = V(eu); ev = d.cross(eu_)
        R = [([s.v(o + d * t)] if r < 1e-6 else s.ring(o + d * t, eu_, ev, r, seg)) for r, t in prof]
        fs = []; n = len(prof)
        for k in range(n if closed else n - 1):
            A, B = R[k], R[(k + 1) % n]
            for i in range(seg):
                j = (i + 1) % seg
                if len(A) == 1 and len(B) == 1: continue
                if len(A) == 1: fs.append(s.f([A[0], B[j], B[i]]))
                elif len(B) == 1: fs.append(s.f([A[i], A[j], B[0]]))
                else: fs.append(s.f([A[i], A[j], B[j], B[i]]))
        return [f for f in fs if f is not None]

    def tube(s, path, r, seg=8, caps=(1, 1), radii=None):
        path = [V(p) for p in path]; n = len(path); rings = []; eu = None
        for i, p in enumerate(path):
            t = (path[min(i + 1, n - 1)] - path[max(i - 1, 0)]).normalized()
            if eu is None: eu, ev = perp(t)
            else:
                eu = (eu - t * eu.dot(t)).normalized(); ev = t.cross(eu)
            rings.append(s.ring(p, eu, ev, r if radii is None else radii[i], seg))
        fs = []
        for A, B in zip(rings, rings[1:]):
            fs += [s.f([A[i], A[(i + 1) % seg], B[(i + 1) % seg], B[i]]) for i in range(seg)]
        if caps[0]: fs.append(s.f(rings[0][::-1]))
        if caps[1]: fs.append(s.f(rings[-1]))
        return fs

    def shell(s, P, thick, out, under=None):
        """격자 곡면 P[j][k] 에 두께를 준 닫힌 판. out = 윗면 쪽 방향(가운데 점에서 한 번 판정). under = 밑면 part"""
        nj, nk = len(P), len(P[0]); N = [[None] * nk for _ in range(nj)]
        for j in range(nj):
            for k in range(nk):
                du = P[min(j + 1, nj - 1)][k] - P[max(j - 1, 0)][k]; dv = P[j][min(k + 1, nk - 1)] - P[j][max(k - 1, 0)]
                n = du.cross(dv); N[j][k] = n.normalized() if n.length > 1e-12 else V((0, 0, 1))
        jm, km = nj // 2, nk // 2; o = out(P[jm][km]) if callable(out) else V(out); sg = -1 if N[jm][km].dot(o) < 0 else 1
        Tp = [[s.v(P[j][k]) for k in range(nk)] for j in range(nj)]; Bt = [[s.v(P[j][k] - N[j][k] * sg * thick) for k in range(nk)] for j in range(nj)]
        top = []; bot = []; rim = []
        for j in range(nj - 1):
            for k in range(nk - 1):
                top.append(s.f([Tp[j][k], Tp[j][k + 1], Tp[j + 1][k + 1], Tp[j + 1][k]])); bot.append(s.f([Bt[j][k], Bt[j + 1][k], Bt[j + 1][k + 1], Bt[j][k + 1]]))
        loop = [(0, k) for k in range(nk)] + [(j, nk - 1) for j in range(1, nj)] + [(nj - 1, k) for k in range(nk - 2, -1, -1)] + [(j, 0) for j in range(nj - 2, 0, -1)]
        for a, b in zip(loop, loop[1:] + loop[:1]): rim.append(s.f([Tp[a[0]][a[1]], Tp[b[0]][b[1]], Bt[b[0]][b[1]], Bt[a[0]][a[1]]]))
        s.fix(top + bot + rim)
        if under is not None:
            for f in bot:
                if f is not None: f[s.L['part']] = under
        return top, bot, rim

    def loft(s, rings, out, close=False):
        R = [[s.v(p) for p in r] for r in rings]; fs = []; n = len(R[0])
        for A, B in zip(R, R[1:]):
            for k in range(n if close else n - 1):
                fs.append(s.f([A[k], A[(k + 1) % n], B[(k + 1) % n], B[k]]))
        return s.orient(fs, out), R

    def prism(s, pts, to3, t0, t1):
        """2D 다각형을 t0..t1 로 밀어낸 덩어리. to3(a, b, t) → 세계 좌표"""
        A = [s.v(to3(a, b, t0)) for a, b in pts]; B = [s.v(to3(a, b, t1)) for a, b in pts]; n = len(pts)
        return s.fix([s.f([A[i], A[(i + 1) % n], B[(i + 1) % n], B[i]]) for i in range(n)] + [s.f(A[::-1]), s.f(B)])

    def mesh(s, name):
        fs = [f for f in s.bm.faces if len(f.verts) > 4]
        if fs: bmesh.ops.triangulate(s.bm, faces=fs, quad_method='BEAUTY', ngon_method='EAR_CLIP')
        s.bm.normal_update(); me = bpy.data.meshes.new(name); s.bm.to_mesh(me); return me


RX = lambda deg: Matrix.Rotation(math.radians(deg), 3, 'X')
RY = lambda deg: Matrix.Rotation(math.radians(deg), 3, 'Y')
RZ = lambda deg: Matrix.Rotation(math.radians(deg), 3, 'Z')
ex, ey, ez = V((1, 0, 0)), V((0, 1, 0)), V((0, 0, 1))

# ════════ 본체 ════════
B = Build()
TW = .25                    # 타이어 폭
XF = .43                    # 차대 세로 보 중심 |x|
Z_FR0, Z_FR1 = .84, 1.06    # 차대 보 아래 · 위
CABW = 1.04                 # 운전석 통 바깥 반폭
FLZ = 1.22                  # 운전석 바닥 윗면
Y_DASH, Y_BACK = -1.50, -.56   # 계기판(방화벽) · 뒷벽 바깥면
Z_BACK = 2.16               # 뒷벽 위
RUNZ = .97                  # 발판 윗면
FEN_XO = 1.36               # 앞 흙받기 바깥 |x|
Z_FEN = 1.555               # 앞 흙받기 윗면
Y_BUMP = Y_FRONT            # 범퍼 앞면 = 원본 앞끝


def chassis():
    B.set(part=P_DARK, dens=2, wear=0, tpl=0)
    for sx in (-1, 1):
        B.cbox((sx * XF - .04, Y_BUMP + .075, Z_FR0), (sx * XF + .04, 3.30, Z_FR1), .006)                    # 세로 보
        B.cbox((sx * XF - .045, -.50, Z_FR1), (sx * XF + .045, 3.30, 1.20), .004)                           # 짐칸 받침 세로목
    for y, z0, z1, hw in ((-3.18, .88, 1.02, XF), (-1.86, .88, 1.02, XF), (-.42, .88, 1.02, XF), (1.69, .86, 1.04, XF), (3.265, Z_FR0, Z_FR1, .52)):
        B.cbox((-hw, y - .035, z0), (hw, y + .035, z1), .005)                                               # 가로 보
    # 엔진 · 변속기 · 분배기 (보닛 아래 · 운전석 아래를 밑에서 봤을 때 비어 보이지 않게)
    B.cbox((-.33, -2.98, .80), (.33, -1.62, 1.90), .03)                                                      # 엔진 덩어리
    B.cbox((-.24, -2.86, .62), (.24, -2.02, .82), .05)                                                       # 오일 팬
    B.cbox((-.17, -1.62, .78), (.17, -1.10, 1.14), .04)                                                      # 변속기
    B.cbox((-.20, -.66, .62), (.20, -.22, .98), .04)                                                         # 분배기
    # 추진축
    B.tube([(0, -1.10, .92), (0, -.66, .86)], .04, 8)
    B.tube([(.02, -.66, .72), (.0, -2.20, ZC + .02)], .036, 8)
    B.tube([(0, -.22, .78), (0, AX[1] - .30, ZC + .02)], .04, 8)
    B.tube([(0, AX[1] + .22, ZC + .06), (0, AX[2] - .30, ZC + .02)], .04, 8)
    # 차축 · 차동기
    for i, y in enumerate(AX):
        xr = XO - TW - .02 if i == 0 else XO - 2 * TW - .04
        B.cyl((-xr + WX_OFF, y, ZC), (xr + WX_OFF, y, ZC), .062, 12)
        B.lathe([(0, -.20), (.10, -.185), (.165, -.11), (.185, 0), (.165, .11), (.10, .185), (0, .20)], (WX_OFF, y, ZC), ex, 14)   # 차동기 (호박)
        B.cyl((WX_OFF, y - .30, ZC + .02), (WX_OFF, y - .12, ZC + .01), .06, 10, r1=.085)                    # 피니언 쪽 목
    # 앞 판 스프링 (겹판 3장, 아래로 볼록한 활) + 걸이
    yf = AX[0]
    for sx in (-1, 1):
        for n, (L, zoff) in enumerate(((1.24, 0), (.90, -.014), (.56, -.028))):
            P = []
            for j in range(9):
                t = j / 8 * 2 - 1; y = yf + t * L / 2; z = ZC + .095 + zoff + .11 * (t * L / 1.24) ** 2
                P.append([V((sx * XF - .032, y, z)), V((sx * XF + .032, y, z))])
            B.shell(P, .012, ez)
        for dy in (-.62, .62):
            B.cyl((sx * XF - .05, yf + dy, ZC + .212), (sx * XF + .05, yf + dy, ZC + .212), .024, 8)       # 스프링 눈
            B.cbox((sx * XF - .045, yf + dy - .03, ZC + .20), (sx * XF + .045, yf + dy + .03, Z_FR0 + .01), .004)
        B.cbox((sx * XF - .05, yf - .05, ZC - .075), (sx * XF + .05, yf + .05, ZC + .10), .006)               # U 볼트 받침
    B.tube([(-XO + TW + .08 + WX_OFF, yf + .16, ZC - .02), (XO - TW - .08 + WX_OFF, yf + .16, ZC - .02)], .016, 6)   # 조향 연결봉
    # 뒤 현가: 가운데 축받이 + 위로 볼록한 겹판이 두 축 위에 얹힌다
    ym = (AX[1] + AX[2]) / 2; L0 = AX[2] - AX[1] + .10
    for sx in (-1, 1):
        xs = sx * .575
        for n, (L, zoff) in enumerate(((L0, 0), (L0 * .74, .014), (L0 * .48, .028))):
            P = []
            for j in range(9):
                t = j / 8 * 2 - 1; y = ym + t * L / 2; z = ZC + .078 + zoff + .095 * (1 - (t * L / L0) ** 2)
                P.append([V((xs - .036, y, z)), V((xs + .036, y, z))])
            B.shell(P, .012, ez)
        B.cbox((xs - .06, ym - .10, ZC + .14), (xs + .06, ym + .10, Z_FR0 + .02), .008)                       # 축받이 받침
        B.cbox((sx * XF - .04, ym - .09, Z_FR0 - .16), (xs + sx * .02, ym + .09, Z_FR0), .008)
        for y in AX[1:]: B.cbox((xs - .05, y - .06, ZC + .055), (xs + .05, y + .06, ZC + .10), .005)          # 스프링 끝 받침
    B.cyl((-.62, ym, ZC + .17), (.62, ym, ZC + .17), .045, 10)                                              # 축받이 가로축
    # 배기: 소음기(차대 사이) → 꼬리 관이 오른쪽 뒷바퀴 앞으로
    B.cyl((-.24, -1.45, .80), (-.24, -.72, .80), .085, 12)
    B.tube([(-.24, -1.9, .84), (-.24, -1.45, .80)], .03, 6); B.tube([(-.24, -.72, .80), (-.30, -.2, .78), (-.62, .30, .76), (-1.02, .345, .74)], .03, 6)


def wheel(cx, y0, kind):
    """템플릿 바퀴 (왼쪽, +x 가 바깥). kind: front · rear_out · rear_in"""
    o = V((cx, y0, ZC)); w = TW / 2; rs = RT - .013
    B.set(part=P_RUBBER, dens=0, wear=0)
    B.lathe([(.325, -w + .022), (.40, -w + .005), (.50, -w), (rs - .03, -w + .012), (rs, -w + .042), (rs, w - .042), (rs - .03, w - .012), (.50, w), (.40, w - .005), (.325, w - .022)], o, ex, 40, eu=ey)
    B.set(part=P_TREAD)
    n = 30; da = 2 * pi / n
    Pt = lambda a, t, r: o + ex * t + (ey * math.cos(a) + ez * math.sin(a)) * r
    for i in range(n):                                                                                      # 좌우 엇갈린 비스듬한 홈 무늬 덩이
        for sg, off in ((-1, 0), (1, .5)):
            a0 = (i + off) * da; t0, t1 = sg * .010, sg * (w - .030); sk = da * .55; wd = da * .46
            base = [(a0, t0), (a0 + wd, t0), (a0 + wd + sk, t1), (a0 + sk, t1)]
            lo = [B.v(Pt(a, t, rs - .004)) for a, t in base]; hi = [B.v(Pt(a + (.012 if k in (0, 3) else -.012), t, RT)) for k, (a, t) in enumerate(base)]
            B.fix([B.f([lo[k], lo[(k + 1) % 4], hi[(k + 1) % 4], hi[k]]) for k in range(4)] + [B.f(hi), B.f(lo[::-1])])
    B.set(part=P_DARK)
    B.orient(B.lathe([(.12, -w + .035), (.33, -w + .022)], o, ex, 24, eu=ey), -ex)                           # 안쪽 면 막기
    if kind == 'rear_in':
        B.orient(B.lathe([(.33, w - .022), (.12, w - .035)], o, ex, 24, eu=ey), ex); return
    B.set(part=P_PAINT)
    if kind == 'front':                                                                                     # 앞: 볼록한 원판 + 큰 바퀴통
        disc = [(.335, w - .034), (.335, w - .008), (.318, w - .003), (.300, w - .028), (.272, w - .044), (.19, w + .004), (.09, w + .018)]
        zn = w + .012; hub = [(w + .018, w + .125, .105, .095), (w + .125, w + .155, .062, .056)]
    else:                                                                                                   # 뒤 바깥: 깊이 들어간 원판 + 축 끝
        disc = [(.335, w - .034), (.335, w - .008), (.318, w - .003), (.300, w - .028), (.284, w - .060), (.20, w - .112), (.08, w - .122)]
        zn = w - .118; hub = [(w - .122, w - .035, .098, .092), (w - .035, w - .012, .060, .054)]
    B.lathe(disc, o, ex, 28, eu=ey)
    for t0, t1, r0, r1 in hub: B.cyl(o + ex * t0, o + ex * t1, r0, 16, r1=r1, caps=(0, 1))
    B.set(part=P_STEEL)
    for k in range(6):                                                                                      # 바퀴 너트 6개
        a = 2 * pi * (k + .5) / 6; c = o + (ey * math.cos(a) + ez * math.sin(a)) * .165
        B.cyl(c + ex * (zn - .004), c + ex * (zn + .026), .019, 6, caps=(0, 1))
    if kind == 'front':
        for k in range(6):
            a = 2 * pi * k / 6; c = o + (ey * math.cos(a) + ez * math.sin(a)) * .078
            B.cyl(c + ex * (w + .125), c + ex * (w + .137), .011, 6, caps=(0, 1))


def bumper_and_guard():
    B.set(part=P_PAINT, dens=0, wear=1)
    B.cbox((-1.22, Y_BUMP, .82), (1.22, Y_BUMP + .075, 1.07), .012)                                          # 앞 범퍼 (ㄷ자 강재)
    B.set(wear=0)
    for sx in (-1, 1):
        B.cbox((sx * XF - .05, Y_BUMP + .07, .86), (sx * XF + .05, Y_BUMP + .20, 1.06), .005)
        # 견인 고리 (범퍼 위 차대 끝)
        B.set(part=P_STEEL)
        B.cbox((sx * XF - .035, Y_BUMP + .012, 1.07), (sx * XF + .035, Y_BUMP + .07, 1.115), .004)
        pts = [V((sx * XF + .045 * math.cos(a), Y_BUMP + .041, 1.125 + .055 * math.sin(a))) for a in np.linspace(-.25, pi + .25, 9)]
        B.tube(pts, .012, 6)
        B.set(part=P_PAINT)
    # 덤불막이(브러시 가드): 바깥 테 · 가운데 세로살 · 양옆 가로살
    yg0, yg1 = -3.275, -3.245; z0, z1 = 1.115, 1.965; xg = .975; xm = .455
    B.set(wear=1)
    for sx in (-1, 1):
        B.cbox((sx * xg - .016, yg0 - .006, z0), (sx * xg + .016, yg1 + .006, z1), .004)
        B.cbox((sx * xm - .013, yg0 - .004, z0), (sx * xm + .013, yg1 + .004, z1), .003)
        for z in (1.36, 1.565, 1.77):
            B.cbox((min(sx * xm, sx * xg), yg0, z - .013), (max(sx * xm, sx * xg), yg1, z + .013), .003)
        B.cbox((sx * XF - .03, Y_BUMP + .06, 1.07), (sx * XF + .03, yg1, 1.118), .003)                        # 받침
    B.cbox((-xg, yg0 - .006, z1 - .032), (xg, yg1 + .006, z1), .004); B.cbox((-xg, yg0 - .006, z0), (xg, yg1 + .006, z0 + .032), .004)
    nb = 9
    for i in range(nb):
        x = -xm + (i + 1) * 2 * xm / (nb + 1)
        B.cbox((x - .007, yg0, z0 + .03), (x + .007, yg1, z1 - .03), .002)
    B.set(wear=0)
    # 전조등 (총알 모양 통 + 테 + 볼록 유리) · 등화관제등
    for sx in (-1, 1):
        o = V((sx * .705, -3.035, 1.715)); d = V((0, -1, 0))
        B.set(part=P_PAINT); B.lathe([(0, -.165), (.045, -.150), (.085, -.105), (.108, -.04), (.112, 0), (.121, 0), (.121, .022), (.108, .028)], o, d, 20)
        B.set(part=P_GLASS); B.lathe([(.108, .028), (.075, .040), (.04, .047), (0, .050)], o, d, 20)
        B.set(part=P_PAINT); B.cyl(o + V((0, .03, -.10)), V((o.x, o.y + .03, Z_FEN - .01)), .022, 8, caps=(0, 0))
        o2 = V((sx * .93, -3.03, 1.63))
        B.lathe([(0, -.07), (.025, -.06), (.038, -.02), (.040, 0), (.044, 0), (.044, .012), (.036, .016)], o2, d, 10)
        B.set(part=P_GLASS); B.lathe([(.036, .016), (.02, .021), (0, .023)], o2, d, 10)
        B.set(part=P_PAINT); B.cyl(o2 + V((0, .01, -.036)), V((o2.x, o2.y + .01, Z_FEN - .01)), .012, 6, caps=(0, 0))


HOOD = [(-3.075, .435, 1.995, 1.24), (-3.03, .46, 2.04, 1.22), (-1.82, .74, 2.14, 1.22), (Y_DASH, CABW, 2.205, 1.12)]   # (y, 반폭, 능선 높이, 측판 아래)


def hood_sec(y, w, zt, zb, crown=.035, r=.10, na=4):
    zs = zt - crown; half = [(w, zb), (w, zs - r)]
    for i in range(1, na + 1):
        a = pi / 2 * i / na * .93; half.append((w - r + r * math.cos(a), zs - r + r * math.sin(a)))
    half.append((w * .45, zs + crown * .80))
    return [V((x, y, z)) for x, z in half + [(0, zt)] + [(-x, z) for x, z in reversed(half)]]


def hood_w(y):
    for (y0, w0, *_), (y1, w1, *_) in zip(HOOD, HOOD[1:]):
        if y0 <= y <= y1: return w0 + (w1 - w0) * (y - y0) / (y1 - y0)
    return HOOD[-1][1]


def hood():
    B.set(part=P_PAINT, dens=0, wear=0)
    rings = [hood_sec(*h) for h in HOOD]
    fs, R = B.loft(rings, lambda c: V((c.x, 0, c.z - 1.6)))
    B.orient([B.f(R[0])], -ey)                                                                              # 앞면 (방열기 틀)
    B.set(part=P_CORE); B.cbox((-.36, -3.083, 1.36), (.36, -3.073, 1.93), .0)                               # 방열기 심
    B.set(part=P_PAINT)
    B.cyl((0, -3.06, 2.043), (0, -1.84, 2.143), .011, 6)                                                    # 가운데 경첩
    B.cyl((0, -3.105, 2.03), (0, -3.105, 2.075), .032, 10)                                                  # 방열기 마개
    for sx in (-1, 1):
        # 보닛 옆판 좌표계: 원점 = 앞 아래, eu = 뒤쪽(판을 따라), ev = 위, en = 바깥
        p0 = V((sx * HOOD[1][1], HOOD[1][0], 0)); p1 = V((sx * HOOD[2][1], HOOD[2][0], 0)); eu = (p1 - p0).normalized()
        en = eu.cross(ez) * (1 if eu.cross(ez).x * sx > 0 else -1)
        for i in range(9):                                                                                  # 세로 통풍 덮개(루버): 뒤로 열린 쐐기
            u = .30 + i * .075
            a = [p0 + eu * u + ez * z for z in (1.62, 1.90)]; b = [p0 + eu * (u + .052) + ez * z for z in (1.62, 1.90)]; c = [p + en * .013 for p in b]
            va, vb, vc = [B.v(p) for p in a], [B.v(p) for p in b], [B.v(p) for p in c]
            B.orient([B.f([va[0], va[1], vc[1], vc[0]])], en + eu * -.3); B.set(part=P_CORE); B.orient([B.f([vb[0], vb[1], vc[1], vc[0]])], eu); B.set(part=P_PAINT)
            B.orient([B.f([va[0], vb[0], vc[0]])], -ez); B.orient([B.f([va[1], vb[1], vc[1]])], ez)
        for u in (.22, 1.02):                                                                               # 보닛 걸쇠
            Rm = Matrix((eu, en, ez)).transposed()
            B.set(part=P_STEEL, wear=1); B.cbox((-.016, 0, -.05), (.016, .014, .05), .003, R=Rm, o=p0 + eu * u + ez * 1.60)
            B.cbox((-.022, .010, -.065), (.022, .022, -.045), .003, R=Rm, o=p0 + eu * u + ez * 1.60); B.set(part=P_PAINT, wear=0)


FENDER = [(-3.36, 1.215), (-3.335, 1.36), (-3.25, 1.47), (-3.11, 1.53), (-2.90, Z_FEN), (-2.50, Z_FEN + .005), (-2.16, Z_FEN - .005), (-1.99, 1.50), (-1.87, 1.39), (-1.79, 1.20), (-1.745, RUNZ)]


def fenders_and_boards():
    prof = smooth_path([V((0, y, z)) for y, z in FENDER], 3)
    nrm = []
    for i, p in enumerate(prof):
        t = (prof[min(i + 1, len(prof) - 1)] - prof[max(i - 1, 0)]).normalized(); nrm.append(V((0, -t.z, t.y)))   # 진행(뒤쪽)의 왼쪽 = 위 · 바깥
    for sx in (-1, 1):
        B.set(part=P_PAINT, dens=0, wear=1)
        ks = ((.44, 0), (FEN_XO - .06, 0), (FEN_XO - .014, .005), (FEN_XO, .022), (FEN_XO + .001, .058))                # 바깥 가장자리는 아래로 말린 테
        P = [[V((sx * x, p.y, p.z)) - n * d for x, d in ks] for p, n in zip(prof, nrm)]
        B.shell(P, .016, ez, under=P_UNDER)
        # 발판 + 받침
        B.set(wear=2); B.cbox((sx * .76, -1.76, RUNZ - .035) if sx > 0 else (sx * FEN_XO, -1.76, RUNZ - .035), (sx * FEN_XO, -.58, RUNZ) if sx > 0 else (sx * .76, -.58, RUNZ), .006)
        B.set(part=P_DARK, wear=0, dens=2)
        for y in (-1.62, -.74):
            B.cbox((min(sx * XF, sx * 1.30), y - .025, RUNZ - .075), (max(sx * XF, sx * 1.30), y + .025, RUNZ - .035), .004)
        # 휠하우스 안쪽 가림판 (보닛 옆판 아래 → 차대)
        B.set(part=P_UNDER); B.cbox((sx * .43 - .012, -3.03, Z_FR1 - .02), (sx * .43 + .012, -1.84, 1.26), .0)


def cab():
    B.set(part=P_PAINT, dens=1, wear=0)
    # 바닥 · 방화벽 · 뒷벽
    B.set(wear=2); B.cbox((-CABW + .005, Y_DASH, FLZ - .04), (CABW - .005, Y_BACK, FLZ), .004); B.set(wear=0)
    sec = hood_sec(*HOOD[-1]); pts = [(p.x, p.z) for p in sec]
    B.prism(pts, lambda a, b, t: V((a, t, b)), Y_DASH - .002, Y_DASH + .03)                                   # 방화벽 · 계기판 판
    B.set(wear=1); B.cbox((-CABW, Y_BACK - .035, 1.12), (CABW, Y_BACK, Z_BACK), .008)
    B.tube([(-CABW + .012, Y_BACK - .0175, Z_BACK + .004), (CABW - .012, Y_BACK - .0175, Z_BACK + .004)], .02, 8)   # 뒷벽 위 말린 테
    # 옆벽: 문 없는 열린 운전석 — 뒤쪽은 높고 앞쪽은 문턱만
    side = [(Y_DASH, 1.12), (Y_BACK, 1.12), (Y_BACK, Z_BACK), (-.76, Z_BACK), (-.86, 2.10), (-.95, 1.93), (-1.01, 1.66), (-1.06, 1.44), (-1.13, 1.335), (-1.24, 1.30), (Y_DASH, 1.30)]
    for sx in (-1, 1):
        B.set(part=P_PAINT, wear=2)
        curve = smooth_path([V((0, y, z)) for y, z in side[3:]], 4)
        B.prism(side[:3] + [(p.y, p.z) for p in curve], lambda a, b, t: V((t, a, b)), sx * (CABW - .03), sx * CABW)
        edge = [V((sx * (CABW - .015), p.y, p.z)) for p in curve]
        B.set(wear=1); B.tube(edge, .016, 6)                                                                # 개구부 둘레 말린 테
        B.set(part=P_STEEL, wear=1)
        B.tube([(sx * (CABW + .012), Y_DASH - .03, 1.70), (sx * (CABW + .045), Y_DASH - .03, 1.76), (sx * (CABW + .045), Y_DASH - .03, 2.02), (sx * (CABW + .012), Y_DASH - .03, 2.08)], .011, 6)   # 손잡이
    # 변속기 덮개 (바닥 가운데 낮은 턱)
    B.set(part=P_PAINT, wear=0); B.cbox((-.19, Y_DASH + .03, FLZ), (.21, -1.0, FLZ + .10), .02)
    # 좌석: 받침 상자 + 쿠션 + 등받이 (왼쪽 = 운전석)
    for x0, x1 in ((.16, .96), (-.96, -.06)):
        B.set(part=P_PAINT, wear=0); B.cbox((x0 + .02, -1.08, FLZ), (x1 - .02, -.62, 1.60), .008)
        B.set(part=P_SEAT, wear=0)
        B.cbox((x0, -1.11, 1.60), (x1, -.65, 1.725), .028)
        Rm = RX(-9); B.cbox((x0, -.045, 0), (x1, .045, .50), .028, R=Rm, o=(0, -.715, 1.715))                # 등받이 (위가 뒤로 9°)
        B.set(part=P_PAINT); B.cbox((x0 + .01, .045, .0), (x1 - .01, .057, .50), .003, R=Rm, o=(0, -.715, 1.715))   # 등받이 뒤판
    # 운전대: 테 + 살 3개 + 가운데 + 기둥
    cw = V((.56, -1.165, 2.035)); dcol = V((0, -.36, -.56)).normalized(); eu, ev = perp(dcol)
    B.set(part=P_BLACK, wear=1, dens=1)
    Rw, rw = .215, .0165
    B.fix(B.lathe([(Rw + rw * math.cos(a), rw * math.sin(a)) for a in (2 * pi * i / 8 for i in range(8))], cw, dcol, 36, closed=True))
    hubc = cw + dcol * .045
    for k in range(3):
        a = pi / 2 + 2 * pi * k / 3; rim = cw + (eu * math.cos(a) + ev * math.sin(a)) * (Rw - .004)
        B.tube([hubc + (eu * math.cos(a) + ev * math.sin(a)) * .03, rim], .0105, 6, caps=(0, 0))
    B.cyl(hubc - dcol * .028, hubc + dcol * .02, .048, 12); B.cyl(hubc - dcol * .04, hubc - dcol * .028, .026, 10)
    B.set(part=P_PAINT, wear=0); B.cyl(hubc + dcol * .02, hubc + dcol * .76, .024, 8)
    # 계기 뭉치: 판 + 테 5개 (큰 속도계 + 작은 계기 4)
    B.set(part=P_PAINT); yd = Y_DASH + .03
    B.cbox((-.30, yd, 1.865), (.34, yd + .012, 2.105), .004)
    for (gx, gz, gr) in GAUGES:
        B.set(part=P_STEEL); B.lathe([(gr + .008, 0), (gr + .008, .010), (gr, .012)], (gx, yd + .012, gz), ey, 14)
        B.set(part=P_GAUGE); B.lathe([(gr, .012), (0, .012)], (gx, yd + .012, gz), ey, 14)
    B.set(part=P_BLACK)
    for kx in (-.22, -.10, .26): B.cyl((kx, yd, 1.82), (kx, yd + .035, 1.82), .013, 8)                       # 당김 손잡이(초크 · 스로틀 · 등)
    B.set(part=P_STEEL)
    for px0, pz0, pw, ph in ((-.86, 1.95, .26, .13), (-.52, 1.96, .15, .10), (-.86, 1.78, .18, .09)):       # 조수석 앞 명판
        B.cbox((px0, yd, pz0), (px0 + pw, yd + .004, pz0 + ph), .0)
    # 레버: 변속 · 주차 제동 · 분배기 2개
    def lever(path, r, knob, part=P_STEEL, kr=.027):
        B.set(part=part, wear=1); B.tube(path, r, 6)
        if knob == 'ball':
            B.set(part=P_BLACK); t = path[-1]; d = (V(path[-1]) - V(path[-2])).normalized()
            B.lathe([(0, -kr), (kr * .7, -kr * .7), (kr, 0), (kr * .7, kr * .7), (0, kr)], V(t) + d * kr * .6, d, 8)
        elif knob == 'grip':
            B.set(part=P_BLACK); d = (V(path[-1]) - V(path[-2])).normalized(); B.cyl(V(path[-1]) - d * .10, V(path[-1]) + d * .01, r + .008, 8)
    lever([(.03, -1.21, FLZ + .10), (.05, -1.13, 1.62), (.07, -1.02, 1.88), (.08, -.99, 1.93)], .012, 'ball')
    lever([(-.10, -1.30, FLZ + .10), (-.11, -1.24, 1.55), (-.12, -1.21, 1.66)], .010, 'ball', kr=.022)
    lever([(-.155, -1.36, FLZ + .10), (-.165, -1.31, 1.50), (-.175, -1.29, 1.60)], .010, 'ball', kr=.022)
    lever([(.15, -1.02, FLZ + .10), (.17, -1.08, 1.60), (.175, -1.11, 1.78), (.175, -1.12, 1.84)], .012, 'grip')
    # 페달: 클러치 · 제동(봉 + 발판) · 가속(바닥 판)
    B.set(part=P_STEEL, wear=2)
    for px in (.40, .58):
        B.tube([(px, Y_DASH + .03, 1.50), (px, Y_DASH + .14, 1.42)], .010, 6); B.cbox((-.04, -.008, -.03), (.04, .008, .03), .004, R=RX(-55), o=(px, Y_DASH + .15, 1.415))
    B.cbox((-.03, -.006, -.09), (.03, .006, .09), .003, R=RX(-40), o=(.76, Y_DASH + .14, FLZ + .085))


GAUGES = [(.02, 1.985, .070), (-.185, 2.035, .036), (-.185, 1.935, .036), (.225, 2.035, .036), (.225, 1.935, .036)]
WS = dict(y0=Y_DASH + .012, z0=2.212, y1=Y_DASH + .095, z1=2.868, hw=.985)                                    # 앞유리 틀 (아래 · 위)
ROOF = dict(yf=Y_DASH - .012, yb=Y_BACK + .045, ybow=Y_BACK - .0175, zf=2.905, xr=1.065)


def windshield_mirror_roof():
    y0, z0, y1, z1, hw = WS['y0'], WS['z0'], WS['y1'], WS['z1'], WS['hw']
    H = math.hypot(y1 - y0, z1 - z0); tilt = math.degrees(math.atan2(y1 - y0, z1 - z0)); Rm = RX(-tilt); o = (0, y0, z0)   # 로컬 z = 틀을 따라 위, 로컬 y = 틀 두께
    B.set(part=P_PAINT, dens=1, wear=0)
    for sx in (-1, 1): B.cbox((sx * hw - .024, -.018, 0), (sx * hw + .024, .018, H), .006, R=Rm, o=o)         # 바깥 틀
    B.cbox((-hw, -.018, 0), (hw, .018, .05), .006, R=Rm, o=o); B.cbox((-hw, -.018, H - .045), (hw, .018, H), .006, R=Rm, o=o)
    B.cbox((-.022, -.016, .04), (.022, .016, H - .04), .005, R=Rm, o=o)                                     # 가운데 기둥
    for sx in (-1, 1):                                                                                      # 여닫이 유리 틀 (가는 안쪽 틀)
        xa, xb = sorted((sx * .034, sx * (hw - .034)))
        for a, b in (((xa, -.010, .062), (xb, .010, .082)), ((xa, -.010, H - .078), (xb, .010, H - .058)), ((xa, -.010, .062), (xa + .02, .010, H - .058)), ((xb - .02, -.010, .062), (xb, .010, H - .058))):
            B.cbox(a, b, .003, R=Rm, o=o)
        B.set(part=P_STEEL); B.cbox((sx * hw - .03, -.03, -.012), (sx * hw + .03, .0, .03), .004, R=Rm, o=o); B.set(part=P_PAINT)   # 틀 아래 경첩
    # 거울: 팔 + 둥근 거울 (테 · 볼록한 뒤통 · 거울면). 전체 폭(원본 거울 끝)을 그대로 지킨다
    for sx in (-1, 1):
        mr = .075; mc = V((sx * (W_HALF - mr - .006), Y_DASH - .035, 2.52)); root = V((sx * (CABW - .01), Y_DASH - .03, 2.26))
        B.set(part=P_STEEL, wear=0); B.tube([root, root + V((sx * .10, 0, .03)), mc + V((-sx * .11, 0, -.14)), mc + V((0, -.012, -mr - .005))], .0085, 6)
        B.cbox((sx * (CABW - .035), Y_DASH - .05, 2.235), (sx * (CABW + .005), Y_DASH - .01, 2.285), .004) if sx > 0 else B.cbox((sx * (CABW + .005), Y_DASH - .05, 2.235), (sx * (CABW - .035), Y_DASH - .01, 2.285), .004)
        B.set(part=P_PAINT); B.lathe([(0, -.030), (mr * .6, -.024), (mr + .004, -.008), (mr + .006, 0), (mr + .006, .008), (mr - .004, .010)], mc, ey, 16)
        B.set(part=P_MIRROR); B.lathe([(mr - .004, .010), (0, .010)], mc, ey, 16)
    # 뒤 활대 · 옆 가로대 (지붕 틀)
    xr = ROOF['xr']; zb = Z_TOP - .010 - .018; yb = ROOF['ybow']; xb = CABW - .0175
    B.set(part=P_PAINT, wear=0, dens=1)
    bow = [V((-xb, yb, Z_BACK))] + [V((-xb, yb, 2.6))] + arc_pts((-xb + .10, zb - .10), .10, pi, pi / 2, 4, 'xz', yb) + arc_pts((xb - .10, zb - .10), .10, pi / 2, 0, 4, 'xz', yb) + [V((xb, yb, 2.6)), V((xb, yb, Z_BACK))]
    B.tube(bow, .018, 8)
    for sx in (-1, 1):
        B.tube([(sx * (hw - .0), y1, z1 - .02), (sx * (xb - .01), yb, zb - .03)], .014, 6)
        B.cbox((sx * xb - .03, yb - .03, Z_BACK - .10), (sx * xb + .03, yb + .03, Z_BACK + .03), .005)       # 활대 받침
    # 캔버스 지붕: 앞유리 위 → 뒤 활대. 팽팽하되 가운데가 조금 처지고, 옆 · 앞 · 뒤 가장자리는 아래로 접혀 내려온다
    B.set(part=P_CANVAS, dens=1, wear=0)
    yf, ybk, zf = ROOF['yf'], ROOF['yb'], ROOF['zf']; zt = Z_TOP - .0005
    ys = [yf - .012, yf] + list(np.linspace(yf + .05, yb - .03, 6)) + [yb, ybk - .01, ybk]
    xs = [-(xr + .010), -(xr + .008), -(xr + .002), -(xr - .035)] + list(np.linspace(-(xr - .10), xr - .10, 9)) + [xr - .035, xr + .002, xr + .008, xr + .010]
    dzx = [-.165, -.085, -.030, -.006] + [0] * 9 + [-.006, -.030, -.085, -.165]

    def zc(y):
        t = min(1, max(0, (y - yf) / (yb - yf))); z = zf + (zt - zf) * t - .020 * math.sin(pi * t)
        if y < yf: z -= .055 * ((yf - y) / .012)
        if y > yb: z -= .012 + .075 * ((y - yb) / (ybk - yb)) ** 1.5
        return z
    P = []
    for y in ys:
        t = min(1, max(0, (y - yf) / (yb - yf))); row = []
        for x, dz in zip(xs, dzx):
            sag = .012 * math.sin(pi * t) * (1 - (x / xr) ** 2)                                              # 가운데가 더 처진다
            scal = .010 * math.sin(pi * t * 3) ** 2 if dz < -.15 else 0                                      # 옆 단 아래 끝의 얕은 물결
            row.append(V((x, y, zc(y) + dz - sag + scal)))
        P.append(row)
    B.shell(P, .007, ez)
    # 말아 올린 뒤 가리개 (활대 뒤 아래에 끈 3개로 묶음)
    B.set(part=P_CANVAS); yr = ybk - .028; zr = zc(ybk) - .012
    xs_ = np.linspace(-.93, .93, 13); rr = [.030 if abs(x) > .92 else .046 + .004 * math.cos(x * 9) for x in xs_]
    B.tube([(x, yr + .003 * math.sin(x * 5), zr - .004 * math.cos(x * 7)) for x in xs_], .046, 8, radii=rr)
    B.set(part=P_SEAT)
    for x in (-.62, 0, .62): B.fix(B.lathe([(.052, -.014), (.056, -.014), (.056, .014), (.052, .014)], (x, yr, zr), ex, 8, closed=True))


def tank_boxes_rear():
    # 연료통 (오른쪽, 둥근 모서리 + 고정 띠 2 + 주입구)
    B.set(part=P_PAINT, dens=0, wear=0)
    B.cbox((-1.16, -.48, .74), (-.52, .26, 1.14), .045)
    B.set(part=P_STEEL)
    for y in (-.30, .08): B.cbox((-1.166, y - .022, .734), (-.514, y + .022, 1.146), .047)
    B.set(part=P_PAINT, wear=1); B.cyl((-1.02, -.36, 1.14), (-1.02, -.36, 1.185), .042, 10); B.cyl((-1.02, -.36, 1.185), (-1.02, -.36, 1.205), .052, 10)
    # 공구 상자 (왼쪽, 뚜껑 턱 + 걸쇠)
    B.set(part=P_PAINT, wear=0); B.cbox((.52, -.46, .80), (1.12, .20, 1.11), .008); B.cbox((.51, -.47, 1.11), (1.135, .21, 1.145), .006)
    B.set(part=P_STEEL, wear=1)
    for y in (-.28, .02): B.cbox((1.12, y - .02, 1.02), (1.134, y + .02, 1.12), .003)
    B.set(part=P_DARK, wear=0, dens=2)
    for y in (-.30, .08): B.cbox((-.52, y - .03, 1.0), (-XF, y + .03, 1.05), .0)
    B.cbox((XF, -.2, .98), (.52, -.1, 1.04), .0)
    # 짐칸 아래 강재: 가로 보 · 옆 테 · 뒤 테
    f_lo, f_hi = M['floor']; xh = float(f_hi[0]); yb0 = float(f_lo[1]); yb1 = float(f_hi[1]); zf0 = float(f_lo[2])
    B.set(part=P_PAINT, dens=2, wear=0)
    for y in (-.42, .14, .68, 1.34, 2.04, 2.72):
        B.cbox((-xh + .03, y - .03, 1.20), (xh - .03, y + .03, zf0), .004)
    B.set(dens=0)
    for sx in (-1, 1): B.cbox((sx * xh - .036 if sx > 0 else sx * xh, yb0, 1.225), (sx * xh if sx > 0 else sx * xh + .036, yb1, zf0), .004)
    B.set(wear=1); B.cbox((-xh, yb1 - .06, 1.225), (xh, yb1, zf0), .005); B.set(wear=0)
    # 뒤끝: 가로 보 · 범퍼 토막 2 · 견인 갈고리 · 후미등 · 흙막이 고무
    B.set(part=P_PAINT, wear=1)
    for sx in (-1, 1):
        a, b = sorted((sx * .50, sx * .90)); B.cbox((a, 3.335, .89), (b, Y_REAR, 1.035), .014)
    B.set(part=P_STEEL, wear=1)
    B.cbox((-.11, 3.30, .86), (.11, 3.345, 1.04), .006)
    B.cbox((-.035, 3.345, .93), (.035, 3.40, .99), .008)
    hook = [V((0, 3.40 + .045 * math.sin(a) * .9, .975 + .05 - .05 * math.cos(a))) for a in np.linspace(0, pi * 1.25, 8)]
    B.tube(hook, .019, 6, radii=[.022, .021, .020, .019, .018, .016, .014, .011])
    for sx in (-1, 1):
        B.set(part=P_PAINT, wear=0); B.cbox((sx * .70 - .05, 3.30, 1.075), (sx * .70 + .05, 3.33, 1.17), .004)
        B.cyl((sx * .70, 3.33, 1.125), (sx * .70, 3.352, 1.125), .042, 12)
        B.set(part=P_RED); B.lathe([(.034, 0), (.02, .007), (0, .009)], (sx * .70, 3.352, 1.125), ey, 12)
        B.set(part=P_RUBBER, dens=0)
        a, b_ = sorted((sx * .78, sx * (XO + .005)))
        P = [[V((x, 3.115 + .03 * ((1.19 - z) / .7) ** 2, z)) for x in (a, b_)] for z in np.linspace(1.19, .66, 5)]
        B.shell(P, .012, ey)


chassis()
bumper_and_guard()
hood()
fenders_and_boards()
cab()
windshield_mirror_roof()
tank_boxes_rear()
# 바퀴 템플릿 3종 (왼쪽 앞 · 왼쪽 가운데축 바깥 · 안). 굽고 난 뒤 나머지 자리로 복제한다
XW_OUT = XO - TW / 2; XW_IN = XO - TW - .02 - TW / 2
B.set(tpl=1); wheel(XW_OUT + WX_OFF, AX[0], 'front')
B.set(tpl=2); wheel(XW_OUT + WX_OFF, AX[1], 'rear_out')
B.set(tpl=3); wheel(XW_IN + WX_OFF, AX[1], 'rear_in')
B.set(tpl=0)
# 템플릿 → 놓을 자리 (tpl, 좌우 뒤집기, y 이동)
WHEEL_COPIES = [(1, True, 0.0), (2, True, 0.0), (3, True, 0.0), (2, False, AX[2] - AX[1]), (3, False, AX[2] - AX[1]), (2, True, AX[2] - AX[1]), (3, True, AX[2] - AX[1])]

# ════════ 짐칸 (나무) ════════
C = Build(); PLANKS = {}                                                                                    # pid → (결 방향 축, lo, hi, 종류)


def plank(lo, hi, axis, kind, ch=.004, dens=0):
    pid = len(PLANKS) + 1; PLANKS[pid] = (axis, tuple(float(a) for a in lo), tuple(float(a) for a in hi), kind)
    C.set(part=kind, pid=pid, dens=dens); return C.cbox(lo, hi, ch)


def rack():
    f_lo, f_hi = M['floor']; xh, y0, y1, zb, zt = float(f_hi[0]), float(f_lo[1]), float(f_hi[1]), float(f_lo[2]), float(f_hi[2])
    xi = xh - .041; th = .045
    # 바닥: 옆 테두리 보 · 뒤 문턱 · 세로 판 12장(폭이 조금씩 다르다) · 밑판
    for sx in (-1, 1): plank((min(sx * xi, sx * xh), y0, zb, ), (max(sx * xi, sx * xh), y1 - .06, zt), 1, W_SILL, .005)
    plank((-xh, y1 - .06, zb), (xh, y1, zt), 0, W_SILL, .006)
    ratio = [1.0, 1.12, .94, 1.05, .90, 1.10, 1.0, .92, 1.08, .96, 1.04, .89]; gap = .005; tot = 2 * xi - gap * (len(ratio) + 1); x = -xi + gap
    for r in ratio:
        wdt = tot * r / sum(ratio); plank((x, y0, zt - th), (x + wdt, y1 - .06 - gap, zt), 1, W_FLOOR, .003); x += wdt + gap
    plank((-xi, y0 + .01, zb), (xi, y1 - .06, zt - th - .002), 1, W_UNDER, 0, dens=2)
    # 옆: 기둥 7 · 가로대 3 (원본 자리 그대로)
    for sx in (-1, 1):
        for p in M['posts']:
            lo, hi = p[1].copy(), p[2].copy()
            if sx < 0: lo[0], hi[0] = -p[2][0], -p[1][0]
            plank(lo, hi, 2, W_POST, .005)
            C.set(part=W_IRON, pid=0, dens=0)                                                                # 기둥 꽂이(강재 띠)
            xa, xb = sorted((sx * (float(p[1][0]) - .004), sx * (float(p[2][0]) + .006))); yc = float(cen(p)[1])
            C.cbox((xa, yc - .047, float(p[1][2]) - .03), (xb, yc + .047, float(p[1][2]) + .075), .0)
        for r in M['rails']:
            lo, hi = r[1].copy(), r[2].copy()
            if sx < 0: lo[0], hi[0] = -r[2][0], -r[1][0]
            plank(lo, hi, 1, W_RAIL, .004)
            for p in M['posts']:                                                                             # 볼트: 안쪽 둥근 머리 · 바깥 네모 너트
                yc = float(cen(p)[1]); zc_ = float(cen(r)[2]); C.set(part=W_IRON, pid=0, dens=0)
                C.orient(C.lathe([(.012, 0), (.0085, .004), (0, .0055)], (sx * float(r[1][0]), yc, zc_), (-sx, 0, 0), 8), V((-sx, 0, 0)))
                xo_ = sx * float(p[2][0]); a, b = sorted((xo_, xo_ + sx * .012)); C.cbox((a, yc - .013, zc_ - .013), (b, yc + .013, zc_ + .013), .0)
    # 앞판: 가로대 3 · 기둥 2
    for r in M['frails']:
        plank(r[1], r[2], 0, W_RAIL, .004)
        for p in M['fposts']:
            xc = float(cen(p)[0]); zc_ = float(cen(r)[2]); C.set(part=W_IRON, pid=0, dens=0)
            C.orient(C.lathe([(.012, 0), (.0085, .004), (0, .0055)], (xc, float(r[2][1]), zc_), (0, 1, 0), 8), ey)
    for p in M['fposts']: plank(p[1], p[2], 2, W_POST, .005)
    # 긴 걸상: 널 3장 · 받침목 3 · 다리 3 (윗면 높이 · 자리 그대로)
    b_lo, b_hi = M['bench'][1], M['bench'][2]; bw = float(b_hi[0] - b_lo[0]); g = .012; sw = (bw - 2 * g) / 3
    for sx in (-1, 1):
        for i in range(3):
            xa = float(b_lo[0]) + i * (sw + g); a, b = sorted((sx * xa, sx * (xa + sw)))
            plank((a, float(b_lo[1]), float(b_lo[2])), (b, float(b_hi[1]), float(b_hi[2])), 1, W_BENCH, .005)
        for l in M['legs']:
            yc = float(cen(l)[1]); a, b = sorted((sx * float(l[1][0]), sx * float(l[2][0])))
            plank((a - .003, yc - .022, zt), (b + .003, yc + .022, float(b_lo[2]) - .035), 2, W_POST, .004)
            a, b = sorted((sx * (float(b_lo[0]) + .006), sx * (float(M['rails'][0][1][0]))))
            plank((a, yc - .03, float(b_lo[2]) - .035), (b, yc + .03, float(b_lo[2])), 0, W_POST, .004)


rack()
log['planks'] = len(PLANKS)

# ════════ 앞유리 유리 두 장 (재질 칸 'Glass' — 굽지 않고 내보내기 직전에 본체에 합친다) ════════
G = Build()
_H = math.hypot(WS['y1'] - WS['y0'], WS['z1'] - WS['z0']); _R = RX(-math.degrees(math.atan2(WS['y1'] - WS['y0'], WS['z1'] - WS['z0'])))
for sx in (-1, 1):
    xa, xb = sorted((sx * .034, sx * (WS['hw'] - .034)))
    G.cbox((xa + .012, -.0025, .074), (xb - .012, .0025, _H - .070), 0, R=_R, o=(0, WS['y0'], WS['z0']))


# ════════ 물체 만들기 ════════
bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene; vl = bpy.context.view_layer


def add(name, me, mat):
    o = bpy.data.objects.new(name, me); sc.collection.objects.link(o); me.materials.append(mat); return o


def tris(o): o.data.calc_loop_triangles(); return len(o.data.loop_triangles)


def shade(o, ang):
    for p in o.data.polygons: p.use_smooth = True
    o.data.set_sharp_from_angle(angle=math.radians(ang))


mat_body = bpy.data.materials.new(SLOTS['GMC_Body'][0]); mat_wood = bpy.data.materials.new(SLOTS['CargoRack'][0]); mat_glass = bpy.data.materials.new('Glass')
bmesh.ops.triangulate(G.bm, faces=G.bm.faces[:])
for b_ in (B, C):                                                                                           # 굽기 탄젠트 = 게임 탄젠트가 되게 미리 삼각형으로
    bmesh.ops.triangulate(b_.bm, faces=b_.bm.faces[:], quad_method='BEAUTY', ngon_method='EAR_CLIP')
body = add('GMC_Body', B.mesh('GMC_Body'), mat_body); racko = add('CargoRack', C.mesh('CargoRack'), mat_wood)
shade(body, 38); shade(racko, 30)
vl.update()
log['tris_template'] = dict(GMC_Body=tris(body), CargoRack=tris(racko))


def place_wheels(obj):
    """템플릿 바퀴를 나머지 자리에 복제 (UV 그대로). 좌우 뒤집기는 x 부호를 바꾸고 면을 뒤집는다"""
    bm = bmesh.new(); bm.from_mesh(obj.data); tl = bm.faces.layers.int['tpl']
    for k, mirror, dy in WHEEL_COPIES:
        src = [f for f in bm.faces if f[tl] == k]
        ret = bmesh.ops.duplicate(bm, geom=src + list({v for f in src for v in f.verts}) + list({e for f in src for e in f.edges}))
        nv = [g for g in ret['geom'] if isinstance(g, bmesh.types.BMVert)]; nf = [g for g in ret['geom'] if isinstance(g, bmesh.types.BMFace)]
        for v in nv:
            if mirror: v.co.x = -(v.co.x - WX_OFF) + WX_OFF
            v.co.y += dy
        for f in nf: f[tl] = 10 + k
        if mirror: bmesh.ops.reverse_faces(bm, faces=nf)
    bm.normal_update(); bm.to_mesh(obj.data); bm.free(); obj.data.update()


def export(path):
    bpy.ops.object.select_all(action='DESELECT')
    for o in (body, racko): o.select_set(True)
    vl.objects.active = body
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={'MESH'}, apply_unit_scale=True, axis_forward='-Z', axis_up='Y', add_leaf_bones=False, bake_anim=False,
                             use_mesh_modifiers=False, path_mode='STRIP', mesh_smooth_type='FACE')


def add_glass():
    g = add('glass_tmp', G.mesh('glass_tmp'), mat_glass)
    for p in g.data.polygons: p.use_smooth = False
    g.data.uv_layers[0].name = body.data.uv_layers[0].name
    n = len(g.data.polygons); bpy.ops.object.select_all(action='DESELECT'); g.select_set(True); body.select_set(True); vl.objects.active = body; bpy.ops.object.join()
    log['glass_tris'] = n; log['slots_new'] = dict(GMC_Body=[s.material.name for s in body.material_slots], CargoRack=[s.material.name for s in racko.material_slots])


def strip_attrs():
    for o in (body, racko):
        for a in Build.LAYERS:
            if a in o.data.attributes: o.data.attributes.remove(o.data.attributes[a])
        o.data.name = o.name


FBX = os.path.join(OUT, 'GMC_Truck_Open.fbx')
print('MESH', log['tris_template'], round(time.time() - T0, 1))
if STAGE == 'mesh':
    place_wheels(body); shade(body, 38); log['tris'] = dict(GMC_Body=tris(body), CargoRack=tris(racko)); print('TRIS', log['tris'])
    strip_attrs(); add_glass(); export(FBX); bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, 'truck_polish_mesh.blend'))
    json.dump(log, open(os.path.join(OUT, 'truck_polish_log.json'), 'w'), indent=1, default=float)
else:
    exec(compile(open(os.path.join(os.path.dirname(os.path.abspath(__file__)), 'truck_polish_tex.py'), encoding='utf-8').read(), 'truck_polish_tex.py', 'exec'))
