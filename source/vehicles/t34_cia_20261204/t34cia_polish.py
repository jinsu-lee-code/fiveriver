# CIA(Varco) T-34/85 게임 모델 다듬기: AI 메시를 '측정 기준'으로 써서 판 · 포탑 · 부품을 손작업 모델처럼 다시 세우고 텍스처를 새 형태에서 굽는다
# blender -b --factory-startup -P t34cia_polish.py -- <t34_cia_game.blend> <out dir> <gear_loop.npy> [mesh]
#   mesh  : 형태만 만들고 저장(굽기 생략) — 빠른 확인용
# 여러 번 돌려도 같은 결과 (입력 blend 에서 매번 새로 만든다, 난수 없음)
import bpy, bmesh, sys, os, math, json, time
import numpy as np
from mathutils import Vector as V, Matrix
from mathutils.bvhtree import BVHTree

argv = sys.argv[sys.argv.index('--') + 1:]
SRC, OUT, LOOPF = [os.path.abspath(p) for p in argv[:3]]
STAGE = argv[3] if len(argv) > 3 else 'all'
os.makedirs(OUT, exist_ok=True)
T0 = time.time()
log = {}

# ── 게임 연결 상수 (t34cia_game.py 와 같아야 한다) ──
ZC = 1.72
TURRET_O = V((0, -0.25, ZC)); GUN_O = V((0.0111, -1.35, 2.0479)); MUZZLE_Y = -4.741
AW = 4096; BODY_W = 3840; GUN_W = AW - BODY_W; DARK_H = 123; PAD = 3; STEEL_W = 100
DARK_UV = (.97, .015); STEEL_UV = ((BODY_W + STEEL_W / 2) / AW, .015)
DARK_RGB = (22, 21, 19); STEEL_RGB = (40, 39, 36)
RING_W, RING_H, RING_N = 0.055, 0.025, 64
# 궤도 · 바퀴 배치 (t34cia_gear.py · 게임 궤도 굴림 JSON 과 같아야 한다)
TRK_IN, TRK_OUT = .955, 1.455; XC = (TRK_IN + TRK_OUT) / 2
WY = [-1.56, -.735, .09, .915, 1.74]; WZ = .45; IDL = (-2.30, .60); SPR = (2.38, .60); N_LINK = 72
# part 값: 0 압연판 칠 · 1 주조 칠 · 2 고무 · 3 궤도 쇠 · 4 닳은 쇠 · 5 밑면(그늘진 칠) · 6 그을음/구멍
P_ROLLED, P_CAST, P_RUBBER, P_STEEL, P_WORN, P_UNDER, P_SOOT = range(7)


# ════════ 도구 ════════
class Frame:
    """판 위 좌표계: 점 = o + u·eu + v·ev + h·en"""
    def __init__(s, o, eu, ev, en):
        s.o, s.eu, s.ev, s.en = V(o), V(eu).normalized(), V(ev).normalized(), V(en).normalized()

    def p(s, u=0, v=0, h=0): return s.o + s.eu * u + s.ev * v + s.en * h

    def sub(s, u=0, v=0, h=0, rot=0):
        c, sn = math.cos(rot), math.sin(rot)
        return Frame(s.p(u, v, h), s.eu * c + s.ev * sn, -s.eu * sn + s.ev * c, s.en)

    def tilt(s, ang):   # eu 축 둘레로 기울임 (ev → en 쪽)
        c, sn = math.cos(ang), math.sin(ang)
        return Frame(s.o, s.eu, s.ev * c + s.en * sn, -s.ev * sn + s.en * c)


def axis_frame(p0, p1):
    d = (V(p1) - V(p0)).normalized(); a = V((0, 0, 1)) if abs(d.z) < .9 else V((1, 0, 0))
    eu = d.cross(a).normalized()
    return Frame(p0, eu, d.cross(eu), d)


WORLD = Frame((0, 0, 0), (1, 0, 0), (0, 1, 0), (0, 0, 1))


class Build:
    def __init__(s):
        s.bm = bmesh.new(); L = s.bm.faces.layers.int
        s.part = L.new('part'); s.fix = L.new('fix'); s.uv = s.bm.loops.layers.uv.new('UVMap'); s.cur = P_ROLLED

    def face(s, vs, part=None, fixuv=None):
        if len(set(vs)) < 3: return None
        try: f = s.bm.faces.new(vs)
        except ValueError: return None
        f[s.part] = s.cur if part is None else part; f.smooth = True
        if fixuv is not None:
            f[s.fix] = 1
            for l in f.loops: l[s.uv].uv = fixuv
        return f

    def poly(s, pts, want, part=None, fixuv=None):
        """독립 평면 폴리곤. want = 바깥쪽 방향"""
        f = s.face([s.bm.verts.new(p) for p in pts], part, fixuv)
        if f is None: return None
        f.normal_update()
        if f.normal.length < 1e-9: s.bm.faces.remove(f); return None
        if f.normal.dot(V(want)) < 0: f.normal_flip()
        return f

    def fixn(s, n0):
        s.bm.faces.ensure_lookup_table()
        bmesh.ops.recalc_face_normals(s.bm, faces=[s.bm.faces[i] for i in range(n0, len(s.bm.faces))])

    def box(s, F, u0, u1, v0, v1, h0, h1, part=None, bottom=False, top=1.0, topv=None):
        """판 위 상자. top/topv < 1 이면 윗면을 줄여 쐐기로"""
        n0 = len(s.bm.faces); tu, tv = top, (top if topv is None else topv)
        uc, vc = (u0 + u1) / 2, (v0 + v1) / 2
        P = [s.bm.verts.new(F.p(u, v, h0)) for v in (v0, v1) for u in (u0, u1)]
        P += [s.bm.verts.new(F.p(uc + (u - uc) * tu, vc + (v - vc) * tv, h1)) for v in (v0, v1) for u in (u0, u1)]
        for q in ((4, 5, 7, 6), (0, 1, 5, 4), (1, 3, 7, 5), (3, 2, 6, 7), (2, 0, 4, 6)) + (((0, 2, 3, 1),) if bottom else ()):
            s.face([P[i] for i in q], part)
        s.fixn(n0)

    def lathe(s, F, prof, n=16, u=0, v=0, part=None, a0=0.0):
        """회전체. prof = [(h, r) 또는 (h, r, part)] — r=0 이면 앞 점과 h 가 같을 때 평평한 마개, 다르면 꼭짓점"""
        n0 = len(s.bm.faces); rings = []
        for q in prof:
            h, r = q[0], q[1]
            if r < 1e-6: rings.append([s.bm.verts.new(F.p(u, v, h))])
            else: rings.append([s.bm.verts.new(F.p(u + r * math.cos(a0 + 2 * math.pi * k / n), v + r * math.sin(a0 + 2 * math.pi * k / n), h)) for k in range(n)])
        for i in range(len(rings) - 1):
            a, b = rings[i], rings[i + 1]; pt = prof[i + 1][2] if len(prof[i + 1]) > 2 else part
            if len(a) == 1 and len(b) == 1: continue
            if len(a) == 1 or len(b) == 1:
                one, ring = (a, b) if len(a) == 1 else (b, a)
                if abs(prof[i][0] - prof[i + 1][0]) < 1e-9:
                    s.bm.verts.remove(one[0]); s.face(ring, pt)
                else:
                    for k in range(n): s.face([one[0], ring[k], ring[(k + 1) % n]], pt)
                continue
            for k in range(n):
                j = (k + 1) % n; s.face([a[k], a[j], b[j], b[k]], pt)
        s.fixn(n0)

    def cyl(s, F, u, v, r, h0, h1, n=16, part=None, r1=None, cap=True):
        s.lathe(F, [(h0, r), (h1, r if r1 is None else r1)] + ([(h1, 0)] if cap else []), n, u, v, part)

    def tube(s, p0, p1, r, n=8, part=None, caps=(True, True), r1=None):
        F = axis_frame(p0, p1); L = (V(p1) - V(p0)).length
        s.lathe(F, ([(0, 0)] if caps[0] else []) + [(0, r), (L, r if r1 is None else r1)] + ([(L, 0)] if caps[1] else []), n, part=part)

    def dome(s, F, u, v, r, hgt, n=16, rings=3, h0=0, part=None):
        prof = [(h0 + hgt * math.sin(math.pi / 2 * i / rings), r * math.cos(math.pi / 2 * i / rings)) for i in range(rings)] + [(h0 + hgt, 0)]
        s.lathe(F, prof, n, u, v, part)

    def bolt(s, F, u, v, r=.014, h=.011, part=None):
        s.lathe(F, [(0, r), (h, r * .92), (h, 0)], 6, u, v, part)

    def grid(s, rows, closed=False, part=None, caps=False):
        """rows = 같은 길이의 점 목록들. closed = 각 줄이 닫힌 고리"""
        n0 = len(s.bm.faces); R = [[s.bm.verts.new(p) for p in row] for row in rows]; n = len(R[0])
        for a, b in zip(R, R[1:]):
            for k in range(n if closed else n - 1):
                j = (k + 1) % n; s.face([a[k], a[j], b[j], b[k]], part)
        if caps: s.face(R[0], part); s.face(R[-1], part)
        s.fixn(n0)

    def rail(s, p0, p1, out, h=.05, r=.011, part=None):
        """손잡이: 두 다리 + 가로 막대. out = 판에서 뜨는 방향"""
        o = V(out).normalized() * h; a, b = V(p0) + o, V(p1) + o; d = (b - a).normalized() * r * .6
        s.tube(p0, a + o.normalized() * r * .5, r, 6, part, (False, True)); s.tube(p1, b + o.normalized() * r * .5, r, 6, part, (False, True))
        s.tube(a - d, b + d, r, 6, part)

    def hook(s, F, u, v, w=.07, h=.06, r=.013, rot=0, part=None):
        """견인 · 인양 고리 (U 자)"""
        G = F.sub(u, v, 0, rot)
        s.tube(G.p(-w / 2, 0, -.005), G.p(-w / 2, 0, h), r, 6, part, (False, True)); s.tube(G.p(w / 2, 0, -.005), G.p(w / 2, 0, h), r, 6, part, (False, True))
        s.tube(G.p(-w / 2 - r * .7, 0, h), G.p(w / 2 + r * .7, 0, h), r, 6, part)

    def finish(s, name, weld=True):
        if weld: bmesh.ops.remove_doubles(s.bm, verts=s.bm.verts, dist=2e-5)
        bmesh.ops.triangulate(s.bm, faces=[f for f in s.bm.faces if len(f.verts) > 4], quad_method='BEAUTY', ngon_method='BEAUTY')
        me = bpy.data.meshes.new(name); s.bm.to_mesh(me); s.bm.free()
        me.set_sharp_from_angle(angle=math.radians(38))
        return me


# ════════ 1. Varco 메시 측정 ════════
bpy.ops.wm.open_mainfile(filepath=SRC)


def world_tris(name):
    o = bpy.data.objects[name]; me = o.data; M = np.array(o.matrix_world)
    co = np.array([v.co for v in me.vertices]) @ M[:3, :3].T + M[:3, 3]
    me.calc_loop_triangles(); tri = np.array([t.vertices for t in me.loop_triangles])
    return co, tri


def tri_stats(co, tri):
    X = co[tri]; n = np.cross(X[:, 1] - X[:, 0], X[:, 2] - X[:, 0]); a = np.linalg.norm(n, axis=1)
    return n / np.maximum(a, 1e-12)[:, None], a / 2, X.mean(1)


def wmedian(x, w):
    i = np.argsort(x); c = np.cumsum(w[i]); return float(x[i][np.searchsorted(c, c[-1] / 2)])


def fit_plane(n, a, c, seed, ang=12, region=None):
    """씨앗 방향과 ang° 안의 면만 모아 면적 가중 평균 법선 + 가중 중앙값 거리 (혹 · 주름에 끌려가지 않는 강건 맞춤)"""
    seed = np.array(seed, float); seed /= np.linalg.norm(seed)
    m = n @ seed > math.cos(math.radians(ang))
    if region is not None: m &= region(c)
    nn = (n[m] * a[m, None]).sum(0); nn /= np.linalg.norm(nn)
    d = wmedian(c[m] @ nn, a[m])
    m2 = m & (np.abs(c @ nn - d) < .03)          # 평면 3 cm 안의 면만으로 한 번 더
    nn = (n[m2] * a[m2, None]).sum(0); nn /= np.linalg.norm(nn)
    return nn, wmedian(c[m2] @ nn, a[m2]), float(a[m2].sum())


hco, htri = world_tris('Hull'); hn, ha, hc = tri_stats(hco, htri)
ng, dg, ag = fit_plane(hn, ha, hc, (0, -.486, .874), region=lambda c: (c[:, 2] > 1.2) & (np.abs(c[:, 0]) < .8))
nsL, dsL, _ = fit_plane(hn, ha, hc, (.752, 0, .659), region=lambda c: c[:, 2] > 1.25)
nsR, dsR, _ = fit_plane(hn, ha, hc, (-.752, 0, .659), region=lambda c: c[:, 2] > 1.25)
nr, dr, _ = fit_plane(hn, ha, hc, (0, .857, .514), region=lambda c: (c[:, 2] > .95) & (np.abs(c[:, 0]) < .6))
ng[0] = 0; ng /= np.linalg.norm(ng); nr[0] = 0; nr /= np.linalg.norm(nr)                    # 좌우 대칭
ns = np.array([(nsL[0] - nsR[0]) / 2, 0, (nsL[2] + nsR[2]) / 2]); ns /= np.linalg.norm(ns); ds = (dsL + dsR) / 2
m = (hn[:, 2] > .95) & (np.abs(hc[:, 0]) > 1.33) & (hc[:, 2] > 1.05) & (hc[:, 2] < 1.3) & (np.abs(hc[:, 1]) < 1.8)
ZS = min(max(wmedian(hc[m, 2], ha[m]), 1.12), 1.20)                                             # 흙받기 윗면 높이
m = (hn[:, 2] < -.95) & (hc[:, 2] < .5)
Z0 = wmedian(hc[m, 2], ha[m])                                                                   # 바닥
m = (np.abs(hn[:, 0]) > .95) & (hc[:, 2] < .9) & (hc[:, 2] > .45) & (np.abs(hc[:, 0]) < .92)
XL = min(wmedian(np.abs(hc[m, 0]), ha[m]), .86)                                                 # 아래 차체 반폭
XO = min((hco[:, 0].max() - hco[:, 0].min()) / 2, 1.49)                                          # 흙받기 바깥
ZB = ZS - .016; ZN = .80; ZT = .80
deg = lambda x: round(math.degrees(x), 2)
log['hull_fit'] = dict(glacis_n=ng.round(4).tolist(), glacis_d=round(dg, 4), glacis_from_vertical_deg=deg(math.acos(-ng[1])),
                       side_n=ns.round(4).tolist(), side_d=round(ds, 4), side_from_vertical_deg=deg(math.acos(ns[0])),
                       rear_n=nr.round(4).tolist(), rear_d=round(dr, 4), rear_from_vertical_deg=deg(math.acos(nr[1])),
                       shelf_z=round(ZS, 4), floor_z=round(Z0, 4), lower_half_width=round(XL, 4), fender_x=round(XO, 4))
yg = lambda z: (dg - ng[2] * z) / ng[1]; yr = lambda z: (dr - nr[2] * z) / nr[1]; xs = lambda z: (ds - ns[2] * z) / ns[0]
_yb, _yt = yr(ZC) - .30, yr(ZT)                                                                   # 뒤 위판: 위 모서리를 0.20 m 앞으로(실차 쪽으로 눕힘), 아래 모서리는 Varco 그대로
nr = np.array([0, ZC - ZT, _yt - _yb]); nr /= np.linalg.norm(nr); dr = float(nr[1] * _yt + nr[2] * ZT)
log['hull_fit']['rear_from_vertical_deg_used'] = deg(math.acos(nr[1]))
YA, YB, XA, X1 = yg(ZC), yr(ZC), xs(ZC), xs(ZS)

# 포탑: 회전축 둘레로 바깥에서 안으로 광선을 쏘아 높이별 윤곽 r(θ) 을 뜬다 → 좌우 대칭 · 중앙값(뾰족 조각 제거) · 매끈하게
tco, ttri = world_tris('Turret'); tn, ta, tc = tri_stats(tco, ttri)
m = (tn[:, 2] > .97) & (np.abs(tc[:, 0]) < .45) & (tc[:, 1] > -1.15) & (tc[:, 1] < .15) & (tc[:, 2] > 2.2)
A = np.c_[np.ones(m.sum()), tc[m, 1]] * np.sqrt(ta[m])[:, None]
RZ0, RZS = np.linalg.lstsq(A, tc[m, 2] * np.sqrt(ta[m]), rcond=None)[0]                         # 지붕 z = RZ0 + RZS·y
RZS = float(np.clip(RZS, 0, .12)); zroof = lambda y: RZ0 + RZS * y
bvh = BVHTree.FromPolygons([V(p) for p in tco], [tuple(t) for t in ttri])
NT = 72; TL = [0, .04, .10, .2, .32, .45, .58, .7, .82, .92, 1.0]                                # θ 수 · 벽 높이 비율
TH = [2 * math.pi * (k + .5) / NT for k in range(NT)]                                           # θ=0 → +x, 90° → +y(뒤)
R = np.zeros((len(TL), NT))
for i, t in enumerate(TL):
    for k, th in enumerate(TH):
        d = V((math.cos(th), math.sin(th), 0)); yy = TURRET_O.y + .8 * d.y
        z = ZC + .006 + min(t, .93) * (zroof(yy) - .05 - ZC - .006)
        hit = bvh.ray_cast(V((TURRET_O.x, TURRET_O.y, z)) + d * 4, -d)
        R[i, k] = 4 - hit[3] if hit[0] is not None else np.nan
R = np.where(np.isnan(R), np.nanmedian(R, 1)[:, None], R)
R = (R + R[:, (NT // 2 - 1 - np.arange(NT)) % NT]) / 2                                          # x 대칭: θ → π−θ
Rm = np.median(np.stack([np.roll(R, s, 1) for s in (-2, -1, 0, 1, 2)]), 0)
for _ in range(3): Rm = (np.roll(Rm, 1, 1) + 2 * Rm + np.roll(Rm, -1, 1)) / 4
Rz = Rm.copy(); Rz[1:-1] = (Rm[:-2] + 2 * Rm[1:-1] + Rm[2:]) / 4
Rz[-1] = Rz[-3] + (Rz[-2] - Rz[-3]) * (TL[-1] - TL[-3]) / (TL[-2] - TL[-3])                       # 맨 윗줄은 바로 아래 기울기로 잇는다
Rz[-1] = np.minimum(Rz[-1], Rz[-2])
Rz[0] = np.maximum(Rz[0], .825)                                                                  # 포탑 링이 밑에서 보이지 않게
log['turret_fit'] = dict(roof_z0=round(float(RZ0), 4), roof_slope=round(RZS, 4), base_r_min=round(float(Rz[0].min()), 4), base_r_max=round(float(Rz[0].max()), 4),
                         top_r_min=round(float(Rz[-1].min()), 4), top_r_max=round(float(Rz[-1].max()), 4))
FRONT_Y = -1.57                                                                                 # 포탑 앞면(포방패 뒤)


# 포탑 평면 윤곽: 길이(앞면 · 뒤끝) · 높이 · 지붕 기울기 · 회전축은 Varco 측정값, 폭과 둥글림은 실차 비례(방패 0.4 m 뒤가 가장 넓고 뒤로 좁아지며 뒤 모서리는 크게 둥글다)
Y_BACK = TURRET_O.y + float(np.median(Rz[3:8, NT // 4 - 1:NT // 4 + 1]))
_c = [(0, FRONT_Y), (.43, FRONT_Y), (.84, FRONT_Y + .13), (.985, FRONT_Y + .45), (.965, -.6), (.89, .15), (.83, Y_BACK - .54), (.66, Y_BACK - .13), (.33, Y_BACK), (0, Y_BACK)]
_poly = np.array(_c + [(-x, y) for x, y in _c[-2:0:-1]], float)
for _ in range(4): _poly = np.stack([.75 * _poly + .25 * np.roll(_poly, -1, 0), .25 * _poly + .75 * np.roll(_poly, -1, 0)], 1).reshape(-1, 2)   # 모서리 깎기(Chaikin)
_i0 = int(np.argmin(np.abs(_poly[:, 0]) + (_poly[:, 1] > 0) * 9)); _poly = np.roll(_poly, -_i0, 0)                     # 앞 가운데에서 시작, +x 쪽으로 돈다
_d = np.linalg.norm(np.diff(np.vstack([_poly, _poly[:1]]), axis=0), axis=1); _cs = np.concatenate([[0], np.cumsum(_d)]); _L = _cs[-1]
_s = (_L / 2 - _L / 4 + (np.arange(NT) + .5) * _L / NT) % _L                                    # k = NT/4 가 뒤 가운데 (전과 같은 번호 규칙)
_pp = np.vstack([_poly, _poly[:1]]); OUTL = np.c_[np.interp(_s, _cs, _pp[:, 0]), np.interp(_s, _cs, _pp[:, 1])]
OUTL = (OUTL + OUTL[(NT // 2 - 1 - np.arange(NT)) % NT] * (-1, 1)) / 2                             # 좌우 대칭 맞춤
PS = lambda t: float(np.interp(t, [0, .06, .15, .3, 1.0], [.94, .975, .995, 1.0, .84]))  # 높이별 폭 비율(아래는 안으로 물리고 위는 기운다)


def wall_pt(i, k):
    x, y = OUTL[k % NT]; sx = PS(TL[i]); sy = 1 - (1 - sx) * (.25 if y < TURRET_O.y else .8)     # 앞면은 거의 서 있고 옆 · 뒤가 기운다
    y = TURRET_O.y + (y - TURRET_O.y) * sy; z = ZC + TL[i] * (zroof(y) - .05 - ZC)
    return V((x * sx, y, z))


BASE_RMIN = min(math.hypot(wall_pt(0, k).x, wall_pt(0, k).y - TURRET_O.y) for k in range(NT))
log['turret_fit'].update(outline_width=round(float(2 * np.abs(OUTL[:, 0]).max()), 3), outline_y=[round(float(OUTL[:, 1].min()), 3), round(float(OUTL[:, 1].max()), 3)], base_r_min_new=round(BASE_RMIN, 4))
for o in list(bpy.data.objects): bpy.data.objects.remove(o)
for blk in (bpy.data.meshes, bpy.data.materials, bpy.data.images):
    for d in list(blk): blk.remove(d)
sc = bpy.context.scene


# ════════ 2. 차체 ════════
def build_hull():
    b = Build()
    FG = Frame((0, YA, ZC), (1, 0, 0), np.cross(ng, (1, 0, 0)) * (-1 if np.cross(ng, (1, 0, 0))[2] < 0 else 1), ng)       # 앞 경사판: v=0 지붕 모서리, 아래로 −
    FR = Frame((0, YB, ZC), (1, 0, 0), np.cross(nr, (1, 0, 0)) * (-1 if np.cross(nr, (1, 0, 0))[2] < 0 else 1), nr)       # 뒤 위판
    FS = {s: Frame((s * XA, 0, ZC), (0, 1, 0), (-s * ns[2], 0, ns[0]), (s * ns[0], 0, ns[2])) for s in (1, -1)}          # 옆 경사판: u=y
    vg = lambda z: (z - ZC) / FG.ev.z; vr = lambda z: (z - ZC) / FR.ev.z
    YFB, YRB = yg(ZN) + .42, yr(ZT) - .70                                                       # 아래 앞 · 뒤판이 바닥과 만나는 곳 (단면에서 읽은 값)
    # ── 장갑판 (평면끼리의 교선으로 만든 다면체) ──
    b.poly([(-XA, YA, ZC), (XA, YA, ZC), (XA, YB, ZC), (-XA, YB, ZC)], (0, 0, 1))                                          # 지붕
    b.poly([(-XA, YA, ZC), (XA, YA, ZC), (X1, yg(ZS), ZS), (-X1, yg(ZS), ZS)], ng)                                          # 앞 경사판 위
    b.poly([(-XL, yg(ZS), ZS), (XL, yg(ZS), ZS), (XL, yg(ZN), ZN), (-XL, yg(ZN), ZN)], ng)                                  # 앞 경사판 아래(궤도 사이)
    b.poly([(-XA, YB, ZC), (XA, YB, ZC), (X1, yr(ZS), ZS), (-X1, yr(ZS), ZS)], nr)                                          # 뒤 위판
    b.poly([(-XL, yr(ZS), ZS), (XL, yr(ZS), ZS), (XL, yr(ZT), ZT), (-XL, yr(ZT), ZT)], nr)
    b.poly([(-XL, yg(ZN), ZN), (XL, yg(ZN), ZN), (XL, YFB, Z0), (-XL, YFB, Z0)], (0, -1, -1))                               # 아래 앞판
    b.poly([(-XL, yr(ZT), ZT), (XL, yr(ZT), ZT), (XL, YRB, Z0), (-XL, YRB, Z0)], (0, 1, -1))                                # 아래 뒤판
    b.poly([(-XL, YFB, Z0), (XL, YFB, Z0), (XL, YRB, Z0), (-XL, YRB, Z0)], (0, 0, -1), P_UNDER)                             # 바닥
    for s in (1, -1):
        b.poly([(s * XA, YA, ZC), (s * XA, YB, ZC), (s * X1, yr(ZS), ZS), (s * X1, yg(ZS), ZS)], (s, 0, .5))                # 옆 경사판
        b.poly([(s * XL, yg(ZN), ZN), (s * XL, YFB, Z0), (s * XL, YRB, Z0), (s * XL, yr(ZT), ZT), (s * XL, yr(ZB), ZB), (s * XL, yg(ZB), ZB)], (s, 0, 0), P_UNDER)   # 아래 옆판
        # ── 흙받기: 2.5 cm 판을 길 따라 민다 (앞 = 둥글게 내려오는 머드가드, 뒤 = 짧게 꺾인 끝) ──
        YF, YR = yg(ZS) - .22, 2.71; a = math.radians(28); dn = V((0, -math.sin(a), math.cos(a)))                         # 앞 = 28° 숙인 곧은 판 하나(길이 0.42), 속이 찬 판
        XI = XL - .03                                                                                                      # 코 앞 구간은 안쪽 끝을 경사판 쪽으로 3 cm 더 넣어 틈을 막는다
        path = [(YF - .42 * math.cos(a), ZS - .42 * math.sin(a), dn, XI), (YF, ZS, dn, XI), (YF, ZS, V((0, 0, 1)), XI)]
        path += [(yg(ZS), ZS, V((0, 0, 1)), XI), (yg(ZS), ZS, V((0, 0, 1)), X1), (yr(ZS), ZS, V((0, 0, 1)), X1), (yr(ZS), ZS, V((0, 0, 1)), XL), (YR, ZS, V((0, 0, 1)), XL)]
        a = math.radians(32); up = V((0, math.sin(a), math.cos(a))); path += [(YR, ZS, up, XL), (YR + .11 * math.cos(a), ZS - .11 * math.sin(a), up, XL)]
        TH_ = .016
        for kq, ((y0, z0, n0, xi0), (y1, z1, n1, xi1)) in enumerate(zip(path, path[1:])):
            if abs(y0 - y1) + abs(z0 - z1) < 1e-9: continue
            TH_ = .025 if kq == 0 else .016; xc0, xc1 = min(xi0, XL), min(xi1, XL)                                           # 숙인 앞판만 2.5 cm
            A0, A1 = V((s * XO, y0, z0)), V((s * XO, y1, z1)); B0, B1 = V((s * xi0, y0, z0)), V((s * xi1, y1, z1))
            C0, C1 = V((s * xc0, y0, z0)) - n0 * TH_, V((s * xc1, y1, z1)) - n1 * TH_; D0, D1 = A0 - n0 * TH_, A1 - n1 * TH_                                            # 바깥 가장자리는 아래로 접힌 테(3 cm)
            nn = (n0 + n1) / 2
            b.poly([A0, A1, B1, B0], nn); b.poly([D0, D1, C1, C0], -nn, P_UNDER); b.poly([A0, A1, D1, D0], (s, 0, 0))   # 밑면은 늘 아래 옆판(XL)까지 덮는다
            if xi0 <= XL and xi1 <= XL: b.poly([B0, B1, C1, C0], (-s, 0, 0))
        zg_ = lambda y: ZS + (y - yg(ZS)) * (ZC - ZS) / (yg(ZC) - yg(ZS))                                                   # 경사판 표면 높이
        web = [(yg(ZS), ZS - .002), (YF, ZS - .002), (path[0][0], path[0][1] - .002), (path[0][0], zg_(path[0][0]) - .01), (yg(ZS), ZS - .03)]   # 흙받기 안쪽 끝에서 경사판까지 내려오는 막이(떠 있는 틈으로 궤도 · 바닥이 비치지 않게)
        b.poly([V((s * XI, y, z)) for y, z in web], (-s, 0, 0)); b.poly([V((s * (XI + .012), y, z)) for y, z in web], (s, 0, 0), P_UNDER)
        for (y, z, n, xi) in (path[0], path[-1]):                                                                          # 끝 마개
            TH_ = .025 if y < 0 else .016; A0, B0 = V((s * XO, y, z)), V((s * min(xi, XL), y, z)); b.poly([A0, B0, B0 - n * TH_, A0 - n * TH_], (0, -1 if y < 0 else 1, -.3))
        # ── 서스펜션 팔 · 축 (아래 옆판, 가만히 서 있는 부분) ──
        b.cur = P_UNDER
        for wy in WY:
            b.tube((s * XL, wy, WZ), (s * (TRK_IN + .03), wy, WZ), .055, 12, caps=(False, False))
            b.tube((s * (XL + .035), wy, WZ), (s * (XL + .035), wy + .36, WZ + .21), .05, 8)
            b.tube((s * XL, wy + .36, WZ + .21), (s * (XL + .075), wy + .36, WZ + .21), .075, 12, caps=(False, True))
        for (y, z), r in ((IDL, .06), (SPR, .09)):
            b.tube((s * XL, y, z), (s * (TRK_IN + .03), y, z), r, 12, caps=(False, False))
        b.tube((s * XL, SPR[0], SPR[1]), (s * (XL + .05), SPR[0], SPR[1]), .21, 20, caps=(False, True))                    # 최종 감속기 덮개
        b.cur = P_ROLLED

    # ── 지붕: 포탑 링 + 링 안 어두운 바닥 (포탑을 돌려도 구멍이 보이지 않는다) ──
    ring_r = min(.80, BASE_RMIN - .02); ri = ring_r - RING_W; zt, zf = ZC + RING_H, ZC + .002
    FT = Frame((TURRET_O.x, TURRET_O.y, 0), (1, 0, 0), (0, 1, 0), (0, 0, 1))
    n0 = len(b.bm.faces)
    b.lathe(FT, [(ZC, ring_r), (zt, ring_r), (zt, ri), (zf, ri)], RING_N)
    for f in list(b.bm.faces)[n0:]:
        f[b.fix] = 1
        for l in f.loops: l[b.uv].uv = STEEL_UV
    b.poly([FT.p(ri * math.cos(2 * math.pi * k / RING_N), ri * math.sin(2 * math.pi * k / RING_N), zf) for k in range(RING_N)], (0, 0, 1), P_SOOT, DARK_UV)
    log['turret_ring'] = dict(r_outer=round(ring_r, 4), r_inner=round(ri, 4), turret_base_r_min=round(BASE_RMIN, 4))

    # ── 앞 경사판 부품 ──
    # 조종수 해치 (차량 왼쪽 = +x): 두꺼운 덮개 + 잠망경 덮개 2 + 경첩 2
    hu, hv = .33, -.50
    b.box(FG, hu - .30, hu + .30, hv - .23, hv + .21, 0, .04, top=.96)
    for du in (-.14, .14):
        b.box(FG, hu + du - .075, hu + du + .075, hv + .07, hv + .15, .04, .075, top=.9)
        b.tube(FG.p(hu + du - .05, hv + .225, .03), FG.p(hu + du + .05, hv + .225, .03), .022, 8)
    b.box(FG, hu - .03, hu + .03, hv - .19, hv - .13, .04, .055)
    for du in (-.27, .27):
        for dv in (-.19, 0, .17): b.bolt(FG, hu + du, hv + dv, .012, .048)
    # 차체 기관총 볼 마운트 (오른쪽 = −x)
    mu, mv = -.60, -.84
    b.lathe(FG, [(0, .185), (.02, .185), (.02, .16)], 20, mu, mv)
    b.dome(FG, mu, mv, .16, .13, 20, 4, .02, P_CAST)
    gd = (V((0, -1, 0)) * .95 + FG.en * .3).normalized(); g0 = FG.p(mu, mv, .12)
    b.tube(g0, g0 + gd * .17, .028, 10, r1=.022); b.tube(g0 + gd * .17, g0 + gd * .30, .013, 8); b.tube(g0 + gd * .299, g0 + gd * .301, .008, 6, P_SOOT)
    # 견인 고리 (받침판 + U 고리) · 전조등 (왼쪽) · 예비 궤도 걸이 볼트 줄
    for su in (-1, 1):
        u, v = su * .52, vg(.98)
        b.box(FG, u - .07, u + .07, v - .06, v + .06, 0, .018); b.hook(FG, u, v, .075, .075, .017)
        for dv in (-1, 1): b.bolt(FG, u + .05 * su, v + dv * .04, .011, .028)
    lu, lv = .93, vg(1.40)
    b.tube(FG.p(lu, lv, 0), FG.p(lu, lv, .05), .014, 6, caps=(False, False))
    lc = FG.p(lu, lv, .10)
    b.lathe(Frame(lc + V((0, .05, 0)), (1, 0, 0), (0, 0, 1), (0, -1, 0)), [(0, 0), (.0, .045), (.03, .068), (.10, .072), (.105, .066), (.105, 0)], 14)

    # ── 엔진 덮개 (포탑 뒤 지붕) ──
    y0, y1 = 1.22, YB - .03; ROOF = WORLD.sub(0, 0, ZC)
    b.box(WORLD, -.36, .36, y0 + .04, y1 - .02, ZC, ZC + .04, top=.95, topv=.975)                                          # 가운데 엔진 점검 덮개
    b.lathe(WORLD, [(ZC + .04, .11), (ZC + .052, .105), (ZC + .052, 0)], 16, 0, (y0 + y1) / 2 + .1)
    for sx in (-1, 1):
        b.tube((sx * .22, y0 + .04, ZC + .03), (sx * .30, y0 + .04, ZC + .03), .018, 8)                                    # 경첩
        b.rail((sx * .22, y1 - .1, ZC + .04), (sx * .22, y1 - .3, ZC + .04), (0, 0, 1), .025, .009)
        # 흡기 그릴: 틀 + 세로 루버
        gx0, gx1 = sx * .44, sx * (XA - .05); xa_, xb_ = min(gx0, gx1), max(gx0, gx1)
        b.box(WORLD, xa_, xb_, y0 + .04, y1 - .02, ZC, ZC + .012)
        for y in np.linspace(y0 + .09, y1 - .07, 9): b.box(WORLD, xa_ + .025, xb_ - .025, y - .022, y + .022, ZC + .012, ZC + .034, top=1, topv=.35)
        for y in (y0 + .055, y1 - .035):
            for x in (xa_ + .012, xb_ - .012): b.bolt(ROOF, x, y, .01, .02)
    for x in np.linspace(-XA + .06, XA - .06, 10): b.bolt(ROOF, x, y0 - .03, .012, .011)                              # 엔진실 칸막이 볼트 줄
    b.box(WORLD, -XA + .02, XA - .02, y0 - .008, y0 + .008, ZC, ZC + .006)
    # 지붕 앞쪽: 환기구 덮개 · 인양 고리
    for sx in (-1, 1): b.hook(ROOF, sx * (XA - .07), YA + .12, .06, .045, .011, math.pi / 2)

    # ── 옆 경사판 부품: 연료통(원기둥 + 띠 + 받침), 공구 상자, 손잡이 ──
    def fuel(s, yc, L=.86, r=.17):
        F = FS[s]; vc = -.42; off = r + .035
        c0, c1 = F.p(yc - L / 2, vc, off), F.p(yc + L / 2, vc, off); A = Frame(c0, F.ev, F.en, F.eu)
        b.lathe(A, [(-.008, 0), (-.004, r * .7), (0, r - .008), (0, r + .004), (.016, r + .004), (.016, r), (L - .016, r), (L - .016, r + .004), (L, r + .004), (L, r - .008), (L + .004, r * .7), (L + .008, 0)], 20)   # 끝은 살짝 볼록한 원판 + 이음 테
        for t in (.2, .8):                                                                                                 # 고정 띠 + 받침
            b.lathe(A, [(L * t - .02, r + .001), (L * t - .02, r + .008), (L * t + .02, r + .008), (L * t + .02, r + .001)], 20)
            b.box(F, yc - L / 2 + L * t - .03, yc - L / 2 + L * t + .03, vc - .12, vc + .12, 0, off - r * .8)
        b.lathe(Frame(F.p(yc + L * .3, vc, off), F.eu, F.ev, F.en).tilt(-.5), [(r - .005, .035), (r + .03, .035), (r + .03, 0)], 10)   # 주입구 마개
        b.rail(F.p(yc - L / 2 - .001, vc - .05, off), F.p(yc - L / 2 - .001, vc + .05, off), -F.eu, .028, .008)
    fuel(-1, .40); fuel(-1, 1.45); fuel(1, 1.45)
    F = FS[1]                                                                                                              # 왼쪽 앞: 공구 상자
    b.box(F, -.95, -.35, -.56, -.20, 0, .15, top=1, topv=.92)
    b.box(F, -.96, -.34, -.215, -.19, .13, .16)
    for u in (-.82, -.48): b.box(F, u - .02, u + .02, -.60, -.50, .05, .158)
    for s in (1, -1):
        F = FS[s]
        for (u0, u1) in (((-.95, -.5), (.1, .6)) if s == 1 else ((-.95, -.5),)):
            b.rail(F.p(u0, -.12), F.p(u1, -.12), F.en, .06, .011)
    # ── 뒤 위판: 원형 점검 덮개 · 배기관 장갑 덮개 2 · 견인 고리 · 경첩 ──
    cv = vr(1.30)
    b.lathe(FR, [(0, .27), (.022, .27), (.03, .255), (.03, 0)], 28, 0, cv)
    for k in range(8): b.bolt(FR, .235 * math.cos(2 * math.pi * (k + .5) / 8), cv + .235 * math.sin(2 * math.pi * (k + .5) / 8), .014, .042)
    b.box(FR, -.035, .035, cv + .255, cv + .31, 0, .035)
    for su in (-1, 1):
        u, v = su * .62, vr(1.36)
        b.lathe(FR, [(0, .135), (.015, .135), (.015, .12)], 18, u, v)                                                      # 받침 테
        b.dome(FR, u, v, .12, .11, 18, 3, .015, P_CAST)
        for k in range(6): b.bolt(FR, u + .127 * math.cos(math.pi * k / 3), v + .127 * math.sin(math.pi * k / 3), .01, .026)
        d = (V((0, 1, 0)) * .8 + V((0, 0, -1)) * .6).normalized(); p0 = FR.p(u, v - .03, .07)
        b.lathe(axis_frame(p0, p0 + d), [(0, .052), (.20, .052), (.20, .044), (.15, .04, P_SOOT), (.15, 0, P_SOOT)], 12)             # 배기관 (안은 그을음)
        uu, vv = su * .50, vr(.93)
        b.box(FR, uu - .06, uu + .06, vv - .05, vv + .05, 0, .016); b.hook(FR, uu, vv, .07, .07, .016)
        b.tube(FR.p(su * .40 - .06, -.035, .012), FR.p(su * .40 + .06, -.035, .012), .02, 8)                               # 위 경첩
        b.tube(FR.p(su * (XL - .12), vr(ZS + .06), .0), FR.p(su * (XL - .12), vr(ZS + .06), .03), .03, 8)
    for u in np.linspace(-XA + .1, XA - .1, 9): b.bolt(FR, u, -.09)
    for u in np.linspace(-XL + .08, XL - .08, 8): b.bolt(FR, u, vr(ZT) + .04)
    return b.finish('Hull')


# ════════ 3. 포탑 ════════
def build_turret():
    b = Build(); b.cur = P_CAST; NL = len(TL)
    W = [[wall_pt(i, k) for k in range(NT)] for i in range(NL)]
    c = lambda p, f: V((TURRET_O.x + (p.x - TURRET_O.x) * f, max(TURRET_O.y + (p.y - TURRET_O.y) * f, FRONT_Y + (1 - f) * .3), 0))
    rows = list(W)
    for f, dz in ((.993, .025), (.974, .0433), (.947, .05), (.943, .055), (.927, .055), (.923, .05)):                      # 벽 → 지붕: 반지름 5 cm 둥글림 + 지붕판 둘레 용접 비드(폭 2 cm, 높이 5 mm)
        row = []
        for p in W[-1]:
            q = c(p, f); q.z = p.z + dz if dz < .05 else zroof(q.y) + (dz - .05); row.append(q)
        rows.append(row)
    rows.append([V((q.x, q.y, zroof(q.y))) for q in (c(p, .6) for p in rows[-1])])
    n0 = len(b.bm.faces)
    VR = [[b.bm.verts.new(p) for p in row] for row in rows]
    uvw = []                                                                                                               # 벽 UV: 둘레를 편 띠 2장(오른쪽 · 왼쪽), 지붕은 위에서 본 그대로
    k0 = NT // 4                                                                                                         # 이음: 맨 뒤(θ=90°) 와 맨 앞(θ=270°)
    arc = np.cumsum([0] + [(W[4][(k0 + q + 1) % NT] - W[4][(k0 + q) % NT]).length for q in range(NT)])
    hgt = [0.0]
    for i in range(1, len(rows)): hgt.append(hgt[-1] + (rows[i][0] - rows[i - 1][0]).length)
    half = NT // 2
    for i in range(len(rows) - 1):
        for k in range(NT):
            j = (k + 1) % NT; f = b.face([VR[i][k], VR[i][j], VR[i + 1][j], VR[i + 1][k]])
            if f is None: continue
            f[b.fix] = 2; kk = (k - k0) % NT; strip = kk // half; a0, a1 = arc[kk] - arc[strip * half], arc[kk + 1] - arc[strip * half]
            if i >= NL + 5:                                                                                               # 지붕 고리 = 평면 투영
                for l in f.loops: l[b.uv].uv = (l.vert.co.x + 5, l.vert.co.y)
            else:
                for l, (a, h) in zip(f.loops, ((a0, hgt[i]), (a1, hgt[i]), (a1, hgt[i + 1]), (a0, hgt[i + 1]))): l[b.uv].uv = (a + strip * 10, h + 3)
    f = b.face(VR[-1]); f[b.fix] = 2
    for l in f.loops: l[b.uv].uv = (l.vert.co.x + 5, l.vert.co.y)
    b.fixn(n0)
    b.poly([p for p in W[0]], (0, 0, -1), P_SOOT, DARK_UV)                                                                 # 밑 뚜껑
    # 포이 둘레 원통(포방패 뒤를 채운다 — 포를 올리고 내려도 틈이 없다)

    b.cur = P_ROLLED
    FT = Frame((0, 0, RZ0), (1, 0, 0), (0, 1, RZS), (0, -RZS, 1))                                                          # 지붕 평면
    ry = lambda y: y * math.hypot(1, RZS)
    # 전차장 큐폴라 (차량 왼쪽 뒤 = +x): 받침 테 + 벽 + 관측창 5 + 두 쪽 해치 + MK-4
    cu, cv = .27, ry(.34); b.cur = P_CAST
    b.lathe(FT, [(-.03, .305), (.02, .305), (.03, .29), (.15, .275), (.168, .262), (.168, .245), (.168, 0)], 28, cu, cv)
    for k in range(5):
        G = FT.sub(cu, cv, 0, 2 * math.pi * k / 5 + math.pi / 2)
        b.box(G, -.065, .065, -.30, -.268, .075, .125, top=.9)
    b.cur = P_ROLLED
    b.lathe(FT, [(.168, .235), (.186, .235), (.186, 0)], 28, cu, cv)
    b.box(FT, cu - .235, cu + .235, cv - .006, cv + .006, .186, .189)
    b.box(FT, cu - .05, cu + .05, cv - .19, cv - .09, .186, .245); b.box(FT, cu - .06, cu + .06, cv - .20, cv - .08, .245, .256)
    b.tube(FT.p(cu - .09, cv + .2, .19), FT.p(cu + .09, cv + .2, .19), .018, 8); b.rail(FT.p(cu - .05, cv + .1, .186), FT.p(cu + .05, cv + .1, .186), FT.en, .03, .008)
    # 장전수 해치 (오른쪽 뒤)
    lu, lv = -.33, ry(.36)
    b.lathe(FT, [(-.03, .24), (.012, .24), (.012, .225), (.035, .22), (.04, .20), (.04, 0)], 24, lu, lv)
    b.tube(FT.p(lu - .1, lv + .225, .025), FT.p(lu + .1, lv + .235, .025), .02, 8); b.rail(FT.p(lu - .05, lv - .1, .04), FT.p(lu + .05, lv - .1, .04), FT.en, .03, .008)
    # 버섯형 환기구 2 (뒤 지붕) · MK-4 잠망경 2 (앞)
    b.cur = P_CAST
    for su in (-1, 1):
        u, v = su * .15, ry(.76)                                                                                           # 반구 장갑 덮개(지름 0.25, 높이 0.10) + 바닥 테 + 볼트 4
        b.lathe(FT, [(-.03, .145), (.012, .145), (.012, .125)], 20, u, v); b.dome(FT, u, v, .125, .10, 20, 5, .012)
        for q in range(4): b.bolt(FT, u + .135 * math.cos(math.pi / 4 + q * math.pi / 2), v + .135 * math.sin(math.pi / 4 + q * math.pi / 2), .009, .02)
    b.cur = P_ROLLED
    for su in (-1, 1):
        u, v = su * .36, ry(-.62)
        b.box(FT, u - .07, u + .07, v - .06, v + .06, -.02, .012); b.box(FT, u - .055, u + .055, v - .04, v + .04, .012, .085)
        b.box(FT, u - .065, u + .065, v - .05, v + .05, .085, .097)
    # 포탑 옆: 손잡이 · 권총구 마개 · 인양 고리
    b.cur = P_ROLLED
    for s in (0, 1):
        mk = lambda k: k if s == 0 else (NT // 2 - 1 - k) % NT
        for ka, kb in ((3, 9), (NT - 9, NT - 4)):                                                                          # θ=0 은 +x 옆, 뒤(+)·앞(−) 한 개씩
            pa, pb = wall_pt(6, mk(ka)), wall_pt(6, mk(kb)); n = ((pa + pb) / 2 - V((0, TURRET_O.y, pa.z))); n.z = .35 * n.length
            b.rail(pa, pb, n, .055, .011)
        p = wall_pt(4, mk(NT - 1)); n = (p - V((0, TURRET_O.y, p.z))).normalized(); n.z = .3
        b.dome(Frame(p, (0, 1, 0), n.cross(V((0, 1, 0))), n), 0, 0, .05, .035, 12, 2, -.01, P_CAST)
        for kq in (13, NT - 12):
            p = rows[NL + 1][mk(kq)]; b.hook(Frame(p, (1, 0, 0), (0, 1, 0), (0, 0, 1)), 0, 0, .06, .04, .011, math.atan2(p.y - TURRET_O.y, p.x) + math.pi / 2)
    return b.finish('Turret')


# ════════ 4. 포 (포방패 포함 — 포와 같이 위아래로 움직인다) ════════
BAR_H0 = .70; BAR_L = GUN_O.y - MUZZLE_Y; BAR_RM = .075
GUV_PPM = (GUN_W - 2 * PAD) / (2 * math.pi * BAR_RM)                                             # 포신 칸: 둘레 → 칸 폭, 길이도 같은 밀도


def build_gun():
    b = Build(); b.cur = P_CAST
    FGN = Frame(GUN_O, (1, 0, 0), (0, 0, 1), (0, -1, 0))                                                                   # h = 앞쪽 거리
    # 포방패: 한 덩어리 주조. 옆에서 보면 포이 중심 반지름 0.35 호(높이 0.55), 정면 폭 0.95, 옆 가장자리는 둥글게. 표면은 매끈한 원통(주조 거칠기는 노멀)
    RMN = .35; XM = .475; RE = .07; phis = np.radians(np.linspace(-52, 42, 17))
    xp = [(-XM + RE * (1 - math.sin(a)), RMN - RE * (1 - math.cos(a))) for a in np.radians((90, 67.5, 45, 22.5, 0))]; xp = xp + [(-x, r) for x, r in xp[::-1]]
    pt = lambda x, r, p: GUN_O + V((x, -r * math.cos(p), r * math.sin(p)))
    VG = [[b.bm.verts.new(pt(x, r, p)) for p in phis] for x, r in xp]; n0 = len(b.bm.faces)
    ul = np.cumsum([0] + [math.hypot(xp[i + 1][0] - xp[i][0], xp[i + 1][1] - xp[i][1]) for i in range(len(xp) - 1)])
    for i in range(len(xp) - 1):
        for j in range(len(phis) - 1):
            f = b.face([VG[i][j], VG[i + 1][j], VG[i + 1][j + 1], VG[i][j + 1]]); f[b.fix] = 2                              # 한 장으로 편 UV (이음 없음)
            for l, (a, c_) in zip(f.loops, ((i, j), (i + 1, j), (i + 1, j + 1), (i, j + 1))): l[b.uv].uv = (ul[a] + 20, RMN * phis[c_] + 8)
    b.fixn(n0)
    bk = lambda x, r, p: V((GUN_O.x + x, GUN_O.y + .05, GUN_O.z + r * math.sin(p)))                                         # 방패 뒤는 수평으로 포탑 안까지 들어가는 한 덩어리
    for x, r in (xp[0], xp[-1]): b.poly([pt(x, r, p) for p in phis] + [bk(x, r, phis[-1]), bk(x, r, phis[0])], (x, 0, 0))   # 옆판
    for p, sg in ((phis[0], -1), (phis[-1], 1)):                                                                          # 위 · 아래 두께면 (포탑 쪽 포이 원통 안으로 들어간다)
        b.poly([pt(x, r, p) for x, r in xp] + [bk(x, r, p) for x, r in xp[::-1]], (0, 0, sg))
    # 포신 덮개 원통 (지름 0.30, 길이 0.35)
    b.lathe(FGN, [(.33, .15), (.672, .15), (BAR_H0, .13), (BAR_H0, .086)], 24)
    # 동축 기관총 구멍(차량 오른쪽 = −x, 지름 4 cm) + 짧은 총구 / 조준경 구멍(왼쪽)
    FM = Frame(GUN_O + V((-.30, -RMN + .004, 0)), (1, 0, 0), (0, 0, 1), (0, -1, 0))
    b.lathe(FM, [(0, .04), (.012, .036), (.012, .02), (.002, .02, P_SOOT), (.002, 0, P_SOOT)], 12); b.tube(FM.p(0, 0, .002), FM.p(0, 0, .035), .011, 8, P_ROLLED); b.tube(FM.p(0, 0, .0345), FM.p(0, 0, .0355), .006, 6, P_SOOT)
    FSg = Frame(GUN_O + V((.30, -math.sqrt(RMN ** 2 - .1 ** 2) + .006, .10)), (1, 0, 0), (0, 0, 1), (0, -1, 0))
    b.lathe(FSg, [(0, .045), (.014, .04), (.014, .025), (.003, .025, P_SOOT), (.003, 0, P_SOOT)], 12)
    # 포신: 회전체, UV 는 포신 칸에 바로(둘레 = 칸 폭, 길이 = 같은 텍셀 밀도)
    b.cur = P_ROLLED; n = 20; n0 = len(b.bm.faces)
    prof = [(BAR_H0, .086), (BAR_H0 + .25, .084), (BAR_H0 + .27, .079), (1.6, .074), (2.6, .068), (BAR_L - .16, .0645), (BAR_L - .15, .071), (BAR_L - .012, .071), (BAR_L, .066), (BAR_L, .046), (BAR_L - .07, .044)]
    R_ = [[b.bm.verts.new(FGN.p(r * math.cos(2 * math.pi * k / n), r * math.sin(2 * math.pi * k / n), h)) for k in range(n)] for h, r in prof]
    slen = np.cumsum([0] + [math.hypot(prof[i + 1][0] - prof[i][0], prof[i + 1][1] - prof[i][1]) for i in range(len(prof) - 1)])
    U0 = (BODY_W + PAD) / AW; UW = (GUN_W - 2 * PAD) / AW; V0 = (DARK_H + PAD + 4) / AW; VS = GUV_PPM / AW
    for i in range(len(prof) - 1):
        for k in range(n):
            f = b.face([R_[i][k], R_[i][(k + 1) % n], R_[i + 1][(k + 1) % n], R_[i + 1][k]]); f[b.fix] = 1
            for l, (a, h) in zip(f.loops, ((k, i), (k + 1, i), (k + 1, i + 1), (k, i + 1))): l[b.uv].uv = (U0 + UW * a / n, V0 + VS * slen[h])
            if i == len(prof) - 2:                                                                                        # 포구 안 = 어두운 칸
                f[b.part] = P_SOOT
                for l in f.loops: l[b.uv].uv = DARK_UV
    f = b.face(R_[-1], P_SOOT, DARK_UV); b.fixn(n0)
    log['gun_uv'] = dict(px_per_m=round(GUV_PPM, 1), barrel_px=round(float(slen[-2]) * GUV_PPM))
    return b.finish('Gun')


# ════════ 5. 궤도 · 바퀴 (배치는 그대로, 모양만) ════════
def build_track_templates():
    """부품 본(바퀴 바깥 · 안 원판, 유도륜, 기동륜, 마디 두 가지)을 한 메시에 늘어놓는다. 같은 부품은 UV 를 같이 쓴다. 잔 형태(타이어 모서리 둥글림 등)는 노멀로 굽는다"""
    b = Build(); parts = {}

    def begin(): return len(b.bm.faces)

    def end(name, n0, origin): parts[name] = (n0, len(b.bm.faces), V(origin))
    AX = lambda O: Frame(O, (0, 1, 0), (0, 0, 1), (1, 0, 0))                                      # 축 = +x(바깥)
    # 큰 바퀴 바깥 원판: 고무 타이어 + 가운데가 3.7 cm 들어간 접시 + 방사 리브 8 + 허브 캡 · 볼트 6. 원점 = 바깥면 중심
    O = V((0, 0, 0)); n0 = begin(); b.cur = P_ROLLED
    b.lathe(AX(O), [(-.16, .10, P_UNDER), (-.16, .345, P_UNDER), (-.16, .40, P_RUBBER), (0, .40, P_RUBBER), (0, .345, P_RUBBER), (-.045, .31), (-.008, .14), (0, .105), (.04, .085), (.058, 0)], 28)
    for k in range(8):
        a = 2 * math.pi * (k + .5) / 8; G = Frame(O, (0, math.cos(a), math.sin(a)), (0, -math.sin(a), math.cos(a)), (1, 0, 0)).tilt(0)
        R0, R1 = G.p(.15, 0, -.012), G.p(.305, 0, -.046); ax = (R1 - R0).normalized(); up = V((1, 0, 0)); sd = ax.cross(up).normalized(); nn = sd.cross(ax)
        b.box(Frame(R0, ax, sd, nn), 0, (R1 - R0).length, -.014, .014, -.004, .016, top=1, topv=.45)
    for k in range(6): b.box(AX(O), .122 * math.cos(math.pi * k / 3) - .011, .122 * math.cos(math.pi * k / 3) + .011, .122 * math.sin(math.pi * k / 3) - .011, .122 * math.sin(math.pi * k / 3) + .011, -.006, .012, top=.8)
    end('wheel', n0, O)
    # 큰 바퀴 안쪽 원판(거의 안 보인다): 타이어 + 평평한 판
    O = V((0, 1.0, 0)); n0 = begin()
    b.lathe(AX(O), [(-.16, .10, P_UNDER), (-.16, .345, P_UNDER), (-.16, .40, P_RUBBER), (0, .40, P_RUBBER), (0, .345, P_RUBBER), (-.03, .30, P_UNDER), (-.03, .10, P_UNDER)], 24)
    end('wheel_in', n0, O)
    # 유도륜 한 장 (쇠 테, 반지름 0.30) + 경량 구멍 6(어두운 원판)
    O = V((0, 2.0, 0)); n0 = begin()
    b.lathe(AX(O), [(-.14, .08, P_UNDER), (-.14, .30, P_UNDER), (0, .30), (0, .27), (-.04, .24), (-.04, .13), (0, .105), (.03, .075), (.047, 0)], 24)
    for k in range(6): b.lathe(AX(O + V((-.0385, 0, 0))), [(0, .03), (0, 0)], 8, .185 * math.cos(math.pi * k / 3), .185 * math.sin(math.pi * k / 3), P_SOOT)
    end('idler', n0, O)
    # 기동륜 전체 (원점 = 축 위 |x| = XC): 살 6개짜리 바깥 원판(창이 뚫림) + 안쪽 원판 + 통 + 원판 사이 롤러 6 (살 뒤에 박힘, 머리 너트가 살 위에 보인다)
    # 테 반지름 SR: 게임은 맨 뒤 큰 바퀴를 반지름 0.415 원으로 먼저 잘라 돌린다 → 기동륜은 그 원 밖(중심 거리 − 0.415)에 있어야 조각이 딸려 돌지 않는다
    O = V((0, 3.0, 0)); n0 = begin(); SR = math.hypot(SPR[0] - WY[-1], SPR[1] - WZ) - .415 - .004; SPOKE_R = .165
    b.lathe(AX(O), [(.185, .195), (.185, SR), (.212, SR), (.218, SR - .008), (.218, .195), (.185, .195)], 24)                    # 바깥 테 고리
    b.lathe(AX(O), [(.186, .075), (.186, .108), (.206, .108), (.210, .100), (.210, .066), (.238, .060), (.256, .045), (.262, 0)], 16)   # 바퀴통 + 덮개
    for k in range(8): b.bolt(AX(O + V((.210, 0, 0))), .084 * math.cos(math.pi * (k + .5) / 4), .084 * math.sin(math.pi * (k + .5) / 4), .010, .009)
    b.lathe(AX(O), [(-.215, .075), (-.215, SR), (-.185, SR), (-.185, .075, P_UNDER)], 20)                                         # 안쪽 원판
    b.lathe(AX(O), [(-.23, 0), (-.23, .075), (.186, .075, P_UNDER)], 12)                                                          # 통
    b.lathe(AX(O), [(.085, .075), (.085, SR), (.100, SR), (.100, .075)], 24)                                                      # 바깥 원판 8.6 cm 뒤의 둘째 원판(구멍 없음) — 이 둘 사이에 롤러
    for k in range(6):
        a = 2 * math.pi * k / 6; G = Frame(O, (0, math.cos(a), math.sin(a)), (0, -math.sin(a), math.cos(a)), (1, 0, 0))
        b.box(G, .098, .200, -.041, .041, .186, .209, bottom=True, top=1, topv=.86)                                               # 살 (테보다 9 mm 들어간 접시)
        b.bolt(Frame(G.p(SPOKE_R, 0, .209), G.eu, G.ev, G.en), 0, 0, .021, .013)                                                   # 롤러 축 머리
        a2 = a + math.pi / 6; q_ = lambda x_: O + V((x_, SPOKE_R * math.cos(a2), SPOKE_R * math.sin(a2)))
        b.tube(q_(.100), q_(.184), .0325, 10, P_WORN, (False, True))                                                               # 롤러(지름 6.5 cm): 살 사이 창으로 보인다
    end('sprocket', n0, O)
    # 궤도 마디 두 가지. 마디 좌표: u = 폭(x), v = 진행, h = 바깥(+) — 고리 중심선이 h = 0
    pitch = LOOP_LEN / N_LINK; hl = pitch / 2 - .004; b.cur = P_STEEL
    for nm, oy, horn in (('linkA', LINK_Y[0], True), ('linkB', LINK_Y[1], False)):
        O = V((0, oy, 0)); F = Frame(O, (1, 0, 0), (0, 1, 0), (0, 0, 1)); n0 = begin()
        b.box(F, -.25, .25, -hl, hl, -.020, .016, bottom=True)                                                             # 판
        if horn:
            for u0, u1 in ((-.245, -.045), (.045, .245)): b.box(F, u0, u1, -.024, .024, .016, .044, top=.96, topv=.5)        # 가로 돌기(땅 닿는 면)
            b.box(Frame(O, (1, 0, 0), (0, -1, 0), (0, 0, -1)), -.034, .034, -.052, .052, .020, .085, top=.42, topv=.36)     # 안내 뿔(쐐기)
        else:
            b.box(F, -.245, .245, -.022, .022, .016, .042, top=.98, topv=.5)
        end(nm, n0, O)
    return b, parts


LINK_Y = (4.0, 4.5)
LOOP = np.load(LOOPF); _seg = np.diff(np.vstack([LOOP, LOOP[:1]]), axis=0); _sl = np.hypot(_seg[:, 0], _seg[:, 1]); _cum = np.concatenate([[0], np.cumsum(_sl)])
LOOP_LEN = float(_cum[-1])


def track_instances():
    """(부품 이름, 4×4 행렬) — 왼쪽(+x) 한쪽"""
    out = []
    for wy in WY:
        for nm_, x1 in (('wheel_in', 1.16), ('wheel', 1.41)): out.append((nm_, Matrix.Translation((x1, wy, WZ))))
    for x1 in (1.16, 1.41): out.append(('idler', Matrix.Translation((x1, IDL[0], IDL[1]))))
    out.append(('sprocket', Matrix.Translation((XC, SPR[0], SPR[1]))))
    pitch = LOOP_LEN / N_LINK
    for k in range(N_LINK):
        d0 = k * pitch; i = int(np.searchsorted(_cum, d0, side='right') - 1); p = LOOP[i] + _seg[i] * (d0 - _cum[i]) / _sl[i]
        tan = V((0, _seg[i][0], _seg[i][1])).normalized(); nrm = V((0, tan.z, -tan.y))
        M = Matrix(((1, 0, 0, XC), (0, tan.y, nrm.y, p[0]), (0, tan.z, nrm.z, p[1]), (0, 0, 0, 1)))
        out.append(('linkA' if k % 2 == 0 else 'linkB', M))
    return out


TRK = {}


def assemble_track(tpl, parts, name, mirror):
    """UV 가 끝난 본 메시에서 부품을 떠서 제자리에 놓는다"""
    src = bmesh.new(); src.from_mesh(tpl); src.faces.ensure_lookup_table(); uvs = src.loops.layers.uv.active; pl = src.faces.layers.int['part']
    dst = bmesh.new(); uvd = dst.loops.layers.uv.new('UVMap'); pd = dst.faces.layers.int.new('part')
    S = Matrix.Diagonal((-1, 1, 1, 1)) if mirror else Matrix.Identity(4)
    geo = {}
    pidl = src.faces.layers.int['pid']
    for f in src.faces: geo.setdefault(f[pidl], []).append(f)
    names = list(parts)
    for nm, M in track_instances():
        if not mirror: TRK.setdefault('inst', []).append((nm, len(dst.verts), M.translation.y, M.translation.z))
        o = parts[nm][2]; X = S @ M @ Matrix.Translation(-o); flip = X.determinant() < 0; vm = {}
        for f in geo[names.index(nm)]:
            vs = []
            for v in f.verts:
                if v.index not in vm: vm[v.index] = dst.verts.new(X @ v.co)
                vs.append(vm[v.index])
            g = dst.faces.new(vs[::-1] if flip else vs); g.smooth = True; g[pd] = f[pl]
            for l, u in zip(g.loops, [l[uvs].uv.copy() for l in f.loops][::-1] if flip else [l[uvs].uv.copy() for l in f.loops]): l[uvd].uv = u
    src.free(); me = bpy.data.meshes.new(name); dst.to_mesh(me); dst.free(); me.set_sharp_from_angle(angle=math.radians(38))
    return me


# ════════ 6. 만들기 · 물체 구성 ════════
def add(name, me, mat):
    o = bpy.data.objects.new(name, me); sc.collection.objects.link(o); me.materials.append(mat); return o


mat_body = bpy.data.materials.new('M_VH_T34_Body'); mat_track = bpy.data.materials.new('M_VH_T34_Track')
hull = add('Hull', build_hull(), mat_body); turret = add('Turret', build_turret(), mat_body); gun = add('Gun', build_gun(), mat_body)
tb, tparts = build_track_templates()
pid = tb.bm.faces.layers.int.new('pid'); tb.bm.faces.ensure_lookup_table()
for i, (nm, (a, b_, o)) in enumerate(tparts.items()):
    for k in range(a, b_): tb.bm.faces[k][pid] = i
tpl = add('TrackTpl', tb.finish('TrackTpl', weld=True), mat_track)
tris = lambda o: sum(len(p.vertices) - 2 for p in o.data.polygons)
log['tris'] = {o.name: tris(o) for o in (hull, turret, gun)}
log['tris']['body_total'] = sum(log['tris'].values())
print('MESH', json.dumps(log, indent=1, default=float), 'sec', round(time.time() - T0, 1))

if STAGE == 'mesh':                                                                              # 형태 확인용: 굽지 않고 저장
    add('TrackL', assemble_track(tpl.data, tparts, 'TrackL', False), mat_track); add('TrackR', assemble_track(tpl.data, tparts, 'TrackR', True), mat_track)
    bpy.data.objects.remove(tpl)
    for o_, p_ in ((turret, TURRET_O), (gun, GUN_O)): o_.data.transform(Matrix.Translation(-p_)); o_.matrix_world = Matrix.Translation(p_)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, 't34_cia_polish.blend'))
else:
    exec(compile(open(os.path.join(os.path.dirname(os.path.abspath(__file__)), 't34cia_polish_tex.py'), encoding='utf-8').read(), 't34cia_polish_tex.py', 'exec'))
