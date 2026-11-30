# M20 을 쥔 두 손의 파지 자세를 Blender 에서 잡는다.
# 2026-11-29 사용자 지시: "이거 두개보고 바주카 다시 만들고 손도 다시 파지하는걸로 fable5.2한테 블랜더에서 만지라고 시켜"
# 참고: C:/sk_assets/capture/bazooka_hands/ref/ref_M20_grip_hands_20261129.png (권총 손잡이를 감아쥔 손 + 그 아래 · 앞의 다른 손)
#
# 입력: out/hand_export.json  — Unity 플레이에서 뽑은 두 손(손목 뼈 기준 틀의 관절 · 굽힘 축 · 관절 범위 · 살 메시 · 뼈 가중치)
#        SM_WP_Bazooka_M20_20261129.blend — build_m20.py 가 만든 발사기
# 하는 일: 손목 자리 · 방향을 정하고(아래 POSE), 손가락을 뿌리 → 가운데 → 끝 마디 순서로 "살이 손잡이(또는 제 손바닥)에 닿을 때까지"
#          감는다. 관절 범위와 굽힘 축은 게임(FirstPersonFingerCurl)과 같은 것을 쓰므로 Unity 에서 같은 각도를 넣으면 같은 손이 된다.
# 출력: Assets/.../Bazooka/M20_GripPose_20261129.json (Unity 의 FiveRivers/Setup/Bazooka M20 20261129 메뉴가 읽는다), out/grip_*.png (확인용 렌더)
# 좌표: 계산은 모두 Unity 의 발사기 틀(x 오른쪽, y 위, z 앞). Blender 로 그릴 때만 (x, z, y) 로 바꾼다.
# 실행: blender -b SM_WP_Bazooka_M20_20261129.blend --python grip_pose.py
import bpy, bmesh, json, math, os, sys
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree
from mathutils.kdtree import KDTree

HERE = os.path.dirname(os.path.abspath(__file__)); OUT = os.path.join(HERE, "out")
DEST = "C:/team/five_river/Assets/_Project/Art/Models/Weapons/Bazooka/M20_GripPose_20261129.json"
D = json.load(open(os.path.join(OUT, "hand_export.json")))
MK = json.load(open(os.path.join(OUT, "markers.json")))

# ───────────── 손목 자세(발사기 틀) ─────────────
# long: 손목 → 가운데손가락 뿌리 방향, index: 새끼 뿌리 → 검지 뿌리 방향(손바닥 면 안), at: 손가락 뿌리 손금의 살이 닿을 손잡이 겉면의 점,
# press: 살이 눌리는 깊이(m), along: 그 점을 손바닥 면 안에서 손목 쪽(-)/손가락 쪽(+)으로 옮김
POSE = dict(
    rightElbowBehindHand=True,  # (2026-11-30 2차 검수 반영) 오른팔도: 손을 손잡이 위쪽에 수평으로 쥐어도 손목이 곧게
    leftElbowBehindHand=True,   # (2026-11-30 검수 반영) 왼팔 팔꿈치를 손 뒤에: BazookaPresentation.leftElbowBehindHand
    # 왼손: 방아쇠울 앞 기둥의 아래쪽을 왼쪽 아래에서 올려 쥔다(오른손보다 아래 · 앞). 손바닥은 기둥의 왼쪽 면, 손가락은 앞을 돌아 오른쪽으로.
    left=dict(long=(0.40, 0.36, 0.84), index=(0.0, 1.0, -0.2), at=(-0.014, -0.125, 0.207), press=-0.003, along=0.0, across=0.0, natural=(60, 95, 60), thumbOn=0, followIndex=0.08, thumbTarget=(0.006, -0.097, 0.186)),
    # 오른손: 권총 손잡이. 손바닥은 손잡이 오른쪽 · 뒤, 손가락은 앞을 돌아 왼쪽으로, 검지는 방아쇠.
    right=dict(long=(-0.20, 0.26, 0.94), index=(0.05, 0.96, -0.27), at=(0.0165, -0.115, 0.104), press=-0.004, along=0.0, across=0.0, natural=(40, 88, 57), naturalWeight=0.03, follow=0.03, thumbOn=1, thumbTarget=(-0.026, -0.097, 0.104)),
)
ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
if "--pose" in ARGS: POSE = json.load(open(ARGS[ARGS.index("--pose") + 1]))
if "--leftlong" in ARGS: POSE["left"]["long"] = tuple(float(x) for x in ARGS[ARGS.index("--leftlong") + 1].split(","))
if "--rightlong" in ARGS: POSE["right"]["long"] = tuple(float(x) for x in ARGS[ARGS.index("--rightlong") + 1].split(","))
if "--rightat" in ARGS: POSE["right"]["at"] = tuple(float(x) for x in ARGS[ARGS.index("--rightat") + 1].split(","))
if "--leftat" in ARGS: POSE["left"]["at"] = tuple(float(x) for x in ARGS[ARGS.index("--leftat") + 1].split(","))
TAG = ARGS[ARGS.index("--tag") + 1] if "--tag" in ARGS else "grip"

def U(p): return Vector((p[0], p[2], p[1]))
def nrm(v): v = np.asarray(v, float); return v / np.linalg.norm(v)
def qmat(q):
    x, y, z, w = q
    return np.array([[1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)], [2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)], [2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)]])
def axis_angle(axis, deg):
    a = nrm(axis); t = math.radians(deg); c, s = math.cos(t), math.sin(t); x, y, z = a
    return np.array([[c + x * x * (1 - c), x * y * (1 - c) - z * s, x * z * (1 - c) + y * s], [y * x * (1 - c) + z * s, c + y * y * (1 - c), y * z * (1 - c) - x * s], [z * x * (1 - c) - y * s, z * y * (1 - c) + x * s, c + z * z * (1 - c)]])
def mat_quat(m):
    t = m[0, 0] + m[1, 1] + m[2, 2]
    if t > 0: s = math.sqrt(t + 1) * 2; return [(m[2, 1] - m[1, 2]) / s, (m[0, 2] - m[2, 0]) / s, (m[1, 0] - m[0, 1]) / s, 0.25 * s]
    if m[0, 0] > m[1, 1] and m[0, 0] > m[2, 2]: s = math.sqrt(1 + m[0, 0] - m[1, 1] - m[2, 2]) * 2; return [0.25 * s, (m[0, 1] + m[1, 0]) / s, (m[0, 2] + m[2, 0]) / s, (m[2, 1] - m[1, 2]) / s]
    if m[1, 1] > m[2, 2]: s = math.sqrt(1 + m[1, 1] - m[0, 0] - m[2, 2]) * 2; return [(m[0, 1] + m[1, 0]) / s, 0.25 * s, (m[1, 2] + m[2, 1]) / s, (m[0, 2] - m[2, 0]) / s]
    s = math.sqrt(1 + m[2, 2] - m[0, 0] - m[1, 1]) * 2; return [(m[0, 2] + m[2, 0]) / s, (m[1, 2] + m[2, 1]) / s, 0.25 * s, (m[1, 0] - m[0, 1]) / s]

# ───────────── 발사기(충돌 · 거리) ─────────────
gun = bpy.data.objects["SM_WP_Bazooka_M20"]
gbm = bmesh.new(); gbm.from_mesh(gun.data); bmesh.ops.triangulate(gbm, faces=gbm.faces); gbm.normal_update()
BVH = BVHTree.FromBMesh(gbm)
def sd(p):
    """발사기 겉면까지의 부호 거리(m, 속이면 음수). p 는 Unity 틀."""
    loc, n, _, dist = BVH.find_nearest(U(p))
    return dist if (U(p) - loc).dot(n) >= 0 else -dist

class Hand:
    def __init__(self, name):
        h = D["hands"][name]; self.name = name; self.h = h
        J = h["joints"]
        self.p = np.array([j["pos"] for j in J]); self.R = [qmat(j["rot"]) for j in J]; self.axis = [np.array(j["axis"]) for j in J]
        self.lo = [j["lo"] for j in J]; self.hi = [j["hi"] for j in J]; self.rest = [j["restFlex"] for j in J]
        self.tips = np.array(h["tips"]); self.N = nrm(h["palmNormal"]); self.liftAxis = np.array(h["thumbLift"])
        self.V = np.array(h["verts"]).reshape(-1, 3); w = np.array(h["weights"]).reshape(-1, 4, 2)
        self.wi = w[:, :, 0].astype(int); self.ww = w[:, :, 1]; self.ww /= np.maximum(self.ww.sum(1, keepdims=True), 1e-9)
        self.tris = np.array(h["tris"]).reshape(-1, 3)
        self.dom = self.wi[np.arange(len(self.V)), self.ww.argmax(1)]          # 정점마다 가장 센 뼈(0 = 손바닥 · 손목)
        self.seg = [np.where(self.dom == 1 + i)[0] for i in range(15)]
        self.palm = np.where(self.dom == 0)[0]
        self.angles = np.zeros((5, 3)); self.spread = np.zeros(4); self.lift = 0.0
        # 손의 틀: 길이 축 L, 손바닥 법선 N(손바닥에서 나가는 쪽), 검지 쪽 축 I
        self.L = nrm(self.p[3]); self.Nn = nrm(self.N - self.L * np.dot(self.N, self.L)); self.A = np.cross(self.L, self.Nn)
        self.s = 1.0 if np.dot(self.A, self.p[0] - self.p[9]) > 0 else -1.0     # A 가 검지 쪽이면 +1
        self.Rw = np.eye(3); self.Pw = np.zeros(3)
        # 손가락 뿌리 손금의 살(가운데 · 약지 뿌리 사이에서 손바닥 쪽으로 가장 먼 손바닥 정점)
        mid = (self.p[3] + self.p[6]) / 2; pv = self.V[self.palm]; rel = pv - mid
        lat = rel - np.outer(rel @ self.Nn, self.Nn); near = np.linalg.norm(lat, axis=1) < 0.012 * D["armScale"]
        self.ref = mid + self.Nn * (rel[near] @ self.Nn).max()
        self.palmThick = (rel[near] @ self.Nn).max()

    def place(self, long, index, at, press=0.002, along=0.0, across=0.0):
        Lw = nrm(long); Iw = nrm(np.asarray(index, float) - Lw * np.dot(index, Lw)); Aw = Iw * self.s; Nw = np.cross(Aw, Lw)
        self.Rw = np.stack([Lw, Nw, Aw], 1) @ np.stack([self.L, self.Nn, self.A], 1).T
        ref = self.ref + self.L * along + self.A * self.s * across
        self.Pw = np.asarray(at, float) + Nw * press - self.Rw @ ref
        self.Nw = Nw; return Nw

    def globals(self):
        G = [None] * 15
        for c in range(5):
            b = c * 3
            M0 = np.eye(4); M0[:3, :3] = self.R[b]; M0[:3, 3] = self.p[b]
            rot = np.eye(4)
            if c == 4: rot[:3, :3] = axis_angle(self.liftAxis, self.lift) @ axis_angle(self.axis[b], self.angles[c][0])
            else: rot[:3, :3] = axis_angle(self.axis[b], self.angles[c][0])
            S = np.eye(4)
            if c < 4 and self.spread[c] != 0:
                r = axis_angle(self.N, self.spread[c]); S[:3, :3] = r; S[:3, 3] = self.p[b] - r @ self.p[b]
            G[b] = S @ M0 @ rot
            for j in (1, 2):
                Mp = np.eye(4); Mp[:3, :3] = self.R[b + j - 1]; Mp[:3, 3] = self.p[b + j - 1]
                Mc = np.eye(4); Mc[:3, :3] = self.R[b + j]; Mc[:3, 3] = self.p[b + j]
                rot = np.eye(4); rot[:3, :3] = axis_angle(self.axis[b + j], self.angles[c][j])
                G[b + j] = G[b + j - 1] @ np.linalg.inv(Mp) @ Mc @ rot
        return G

    def skin(self, idx=None):
        """굽힌 손의 살 정점(손목 틀). idx 를 주면 그 정점만."""
        G = self.globals(); T = [np.eye(4)]
        for i in range(15):
            M = np.eye(4); M[:3, :3] = self.R[i]; M[:3, 3] = self.p[i]; T.append(G[i] @ np.linalg.inv(M))
        T = np.array(T)
        idx = np.arange(len(self.V)) if idx is None else idx
        v = np.concatenate([self.V[idx], np.ones((len(idx), 1))], 1); out = np.zeros((len(idx), 3))
        for k in range(4): out += self.ww[idx, k, None] * np.einsum('nij,nj->ni', T[self.wi[idx, k]], v)[:, :3]
        return out
    def world(self, v): return v @ self.Rw.T + self.Pw
    def tip(self, c):
        G = self.globals(); b = c * 3 + 2; M = np.eye(4); M[:3, :3] = self.R[b]; M[:3, 3] = self.p[b]
        return (G[b] @ np.linalg.inv(M) @ np.append(self.tips[c], 1))[:3]

    def depth(self, idx):
        """그 정점들 가운데 발사기 속으로 가장 깊이 든 값(m, 밖이면 음수)."""
        w = self.world(self.skin(idx)); return max(-sd(p) for p in w) if len(w) else -1.0

    def finger_fit(self, c, natural, others, tol=1.2, follow=0.006):
        """손가락 c: 뿌리 · 가운데 마디를 훑고(끝마디는 가운데 마디의 0.65배에서 조금 가감) 살이 발사기 속으로 tol mm 넘게 들지 않으면서
        세 마디의 살이 손잡이에 가장 가까이 붙는 자세. 제 손바닥 · 다른 손과 겹치면 벌점."""
        b = c * 3; idx = [self.seg[b], self.seg[b + 1], self.seg[b + 2]]; allv = np.concatenate(idx); cut = np.cumsum([len(x) for x in idx])
        pw = self.world(self.skin(self.palm)); palmTree = KDTree(len(pw))
        for i, p in enumerate(pw): palmTree.insert(Vector(p), i)
        palmTree.balance()
        def cost(a0, a1, a2):
            self.angles[c] = (a0, a1, a2); w = self.world(self.skin(allv)); d = np.array([sd(p) for p in w]) * 1000
            pen = max(0.0, -d.min() - tol); g = [max(0.0, d[:cut[0]].min()), max(0.0, d[cut[0]:cut[1]].min()), max(0.0, d[cut[1]:].min())]
            k = 60 * pen * pen + 0.7 * min(g[0], 10) + 1.6 * min(g[1], 10) + 2.2 * min(g[2], 10)   # (뜬 마디 벌점: 처음 값 0.25 · 1.0 · 1.4 는 가운데 마디가 5~8 mm 떠도 그대로 뒀다)
            tipw = w[cut[1]:]; near = min(palmTree.find(Vector(q))[2] for q in tipw[::3]) * 1000
            if near < 2.0: k += 40 * (2.0 - near) ** 2                                   # 손끝이 제 손바닥을 파고듦
            if others is not None:
                o = min(others.find(Vector(q))[2] for q in w[::3]) * 1000
                if o < 1.0: k += 40 * (1.0 - o) ** 2
            pip = a1 + self.rest[b + 1]; dip = a2 + self.rest[b + 2]
            return k + follow * ((a0 + self.rest[b] - natural[0]) ** 2 + (pip - natural[1]) ** 2) + 0.02 * (dip - 0.65 * pip) ** 2
        # 끝마디는 가운데 마디를 따라 굽는다: 실제 굽힘(뼈에서 뼈)으로 가운데 마디의 ratio 배(0.65 ± 0.15 안에서만 고른다)
        def a2of(a1, ratio=0.65): return float(np.clip(ratio * (a1 + self.rest[b + 1]) - self.rest[b + 2], self.lo[b + 2], self.hi[b + 2]))
        best = None
        for a0 in np.arange(max(self.lo[b], -34), self.hi[b] + 0.1, 4):
            for a1 in np.arange(max(self.lo[b + 1], 0), self.hi[b + 1] + 0.1, 4):
                k = cost(a0, a1, a2of(a1))
                if best is None or k < best[0]: best = (k, a0, a1, a2of(a1))
        for st in (2.0, 1.0):
            _, c0, c1, c2 = best
            for a0 in (c0 - st, c0, c0 + st):
                for a1 in (c1 - st, c1, c1 + st):
                    for ex in (0.52, 0.58, 0.65, 0.72, 0.78):
                        a0c = float(np.clip(a0, self.lo[b], self.hi[b])); a1c = float(np.clip(a1, self.lo[b + 1], self.hi[b + 1])); a2 = a2of(a1c, ex)
                        k = cost(a0c, a1c, a2)
                        if k < best[0]: best = (k, a0c, a1c, a2)
        self.angles[c] = best[1:]
        return best

    def flex(self, c, j): return self.angles[c][j] + (self.rest[c * 3 + j] if c < 4 else 0.0)   # 뼈에서 뼈로 잰 실제 굽힘

    def mesh(self, name, mat):
        v = self.world(self.skin()); me = bpy.data.meshes.new(name)
        me.from_pydata([U(p) for p in v], [], [(int(a), int(c), int(b)) for a, b, c in self.tris]); me.update()
        for p in me.polygons: p.use_smooth = True
        o = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(o); me.materials.append(mat); return o

def tree_of(points):
    t = KDTree(len(points))
    for i, p in enumerate(points): t.insert(Vector(p), i)
    t.balance(); return t

FINGER = (60.0, 85.0, 55.0)
names = ["검지", "가운데", "약지", "새끼", "엄지"]
report = {}

def thumb_fit(h, target, others, own=None):
    """엄지(맞섬): 뿌리 돌림 · 들림 · 두 마디를 모두 훑어, 살이 손잡이 · 다른 손 · 제 손가락을 파고들지 않으면서 끝이 target(감은 손가락의
    가운데 마디 등) 가까이 오고 끝마디 살이 손잡이나 제 손가락에 닿는 자세. 굵게 훑은 뒤 그 둘레를 잘게 다듬는다."""
    b = 12; idx = np.concatenate([h.seg[13][::2], h.seg[14][::2]]); n13 = len(h.seg[13][::2])
    def cost(lift, a0, a1, a2, bound=None):
        h.lift = lift; h.angles[4] = (a0, a1, a2)
        tipw = h.world(h.tip(4)[None])[0]; dist = np.linalg.norm(tipw - target) * 1000
        if bound is not None and dist * 0.6 > bound: return None
        w = h.world(h.skin(idx)); d = np.array([sd(p) for p in w]) * 1000
        pen = max(0.0, -d.min() - 1.5)
        if pen > 1.5: return None
        k = dist * 0.6 + 30 * pen * pen + 0.0015 * (lift - 25) ** 2 + 0.0008 * a0 * a0 + 0.004 * (a2 - 0.6 * a1) ** 2 + (1.5 if a2 < 12 else 0.0)   # 끝마디가 곧게 선 '막대 엄지'를 피한다
        d12 = min(sd(p) for p in h.world(h.skin(h.seg[12][::3]))) * 1000                   # 엄지 뿌리 살(무지구)이 손잡이를 3 mm 넘게 파고들지 않게
        if d12 < -3.0: k += 30 * (-3.0 - d12) ** 2
        touch = max(0.0, d[n13:].min())                                               # 끝마디 살 ↔ 손잡이
        if own is not None:
            od = np.array([own.find(Vector(q))[2] for q in w]) * 1000
            if od.min() < 0.5: k += 30 * (0.5 - od.min()) ** 2 + 2
            touch = min(touch, od[n13:].min())                                        # … 또는 ↔ 제 손가락
        k += 1.2 * min(touch, 15)
        if others is not None:
            o = min(others.find(Vector(q))[2] for q in w) * 1000
            if o < 2.0: k += 30 * (2.0 - o) ** 2
        return k
    best = None
    for lift in np.arange(0, 60.1, 12):
        for a0 in np.arange(h.lo[b], h.hi[b] + 0.1, 10):
            for a1 in np.arange(h.lo[b + 1], h.hi[b + 1] + 0.1, 13):
                for a2 in np.arange(h.lo[b + 2], h.hi[b + 2] + 0.1, 15):
                    k = cost(lift, a0, a1, a2, None if best is None else best[0])
                    if k is not None and (best is None or k < best[0]): best = (k, lift, a0, a1, a2)
    for st in (5.0, 2.5):
        _, l0, c0, c1, c2 = best
        for lift in (l0 - st, l0, l0 + st):
            for a0 in (c0 - st, c0, c0 + st):
                for a1 in (c1 - st, c1, c1 + st):
                    for a2 in (c2 - st, c2, c2 + st):
                        v = (float(np.clip(lift, 0, 60)), float(np.clip(a0, h.lo[b], h.hi[b])), float(np.clip(a1, h.lo[b + 1], h.hi[b + 1])), float(np.clip(a2, h.lo[b + 2], h.hi[b + 2])))
                        k = cost(*v)
                        if k is not None and k < best[0]: best = (k,) + v
    h.lift = best[1]; h.angles[4] = np.array(best[2:])
    return best

DEBUG_TRIGGER = [9000.0] if '--debug' in ARGS else None
def solve(name, others=None, trigger=None):
    h = Hand(name); P = POSE[name]
    Nw = h.place(P["long"], P["index"], P["at"], P.get("press", 0.002), P.get("along", 0.0), P.get("across", 0.0))
    # 손가락 모으기(내전): 검지 · 약지 · 새끼의 뿌리를 손바닥 면 안에서 가운데손가락 방향 쪽으로 adduct 만큼(방아쇠 검지는 따로 정한다)
    dm = h.p[4] - h.p[3]; dm = dm - h.N * np.dot(dm, h.N)
    for c in (0, 2, 3):
        d = h.p[c * 3 + 1] - h.p[c * 3]; d = d - h.N * np.dot(d, h.N)
        ang = math.degrees(math.atan2(np.dot(np.cross(d, dm), h.N), np.dot(d, dm)))
        h.spread[c] = ang * P.get("adduct", 1.0)
    order = (1, 2, 3, 0)
    if '--wristonly' in ARGS: return h
    for c in order:
        if c == 0 and trigger is not None:
            # 방아쇠 검지: 끝마디 바닥이 방아쇠 앞면에 오는 자세(벌림 · 뿌리 · 가운데 마디를 훑는다, 끝마디 = 가운데 × 0.65)
            best = None; idx = np.concatenate([h.seg[0], h.seg[1], h.seg[2]])
            goal = np.asarray(trigger) + np.array(P.get("triggerOffset", (0, -0.003, 0.006)))   # 끝마디 속(뼈)이 올 자리: 방아쇠 앞면에서 살 두께만큼 앞
            M2 = np.eye(4); M2[:3, :3] = h.R[2]; M2[:3, 3] = h.p[2]; M2i = np.linalg.inv(M2); padLocal = np.append(h.p[2] * 0.4 + h.tips[0] * 0.6, 1)
            for sp in np.arange(-12, 12.1, 4):
                for a0 in np.arange(h.lo[0], min(h.hi[0], 70), 4):
                    for a1 in np.arange(0, min(h.hi[1], 100) + 0.1, 4):
                        for ratio in (0.55, 0.65, 0.75):
                            a2 = float(np.clip(ratio * (a1 + h.rest[1]) - h.rest[2], h.lo[2], h.hi[2]))
                            h.spread[0] = sp; h.angles[0] = (a0, a1, a2)
                            pad = h.world(((h.globals()[2] @ M2i @ padLocal)[:3])[None])[0]; dist = np.linalg.norm(pad - goal) * 1000
                            if DEBUG_TRIGGER is not None and dist < DEBUG_TRIGGER[0]: DEBUG_TRIGGER[:] = [dist, sp, a0, a1, [round(float(x), 3) for x in pad]]
                            if best is not None and dist > best[0] + 2: continue
                            w = h.world(h.skin(idx)); pen = max(0.0, max(-sd(q) for q in w) * 1000 - 2.0)
                            cost = dist + 8 * pen * pen + 0.04 * abs(sp) + 2.0 * abs(ratio - 0.65)
                            if best is None or cost < best[0]: best = (cost, sp, h.angles[0].copy(), dist)
            report[name + "_trigger_pad_to_goal_mm"] = round(float(best[3]), 1)
            if best: h.spread[0] = best[1]; h.angles[0] = best[2]
            if DEBUG_TRIGGER: print("DEBUGTRIG", DEBUG_TRIGGER)
            report[name + "_trigger_skin_gap_mm"] = round(min(np.linalg.norm(q - np.asarray(trigger)) for q in h.world(h.skin(h.seg[2]))) * 1000, 1)
            continue
        nat = np.array(P.get("natural", FINGER), float); fol = P.get("naturalWeight", 0.006)
        if c != 1:
            nb = 1 if c in (0, 2) else 2                                             # 따라갈 옆 손가락
            more = P.get("ulnarMore", 6.0)
            nat = np.array([h.flex(nb, 0) + (more if c > 1 else -more), h.flex(nb, 1), h.flex(nb, 2)]); fol = P.get("follow", 0.01) if c else P.get("followIndex", 0.01)
        h.finger_fit(c, nat, others, follow=fol)
    # 손가락 사이 틈 닫기(검수 지적: 손가락 하나 굵기쯤 벌어져 보임): 약지 → 새끼 → 검지 순으로, 옆 손가락과 살이 0.6 mm 로 닿을 때까지
    # 뿌리를 손바닥 면 안에서 옆 손가락 쪽으로 더 돌리고(최대 10°), 그 자리에서 다시 감는다.
    def gap_between(c, nb):
        t = tree_of(h.world(h.skin(np.concatenate([h.seg[nb * 3 + 1], h.seg[nb * 3 + 2]]))))
        return min(t.find(Vector(q))[2] for q in h.world(h.skin(np.concatenate([h.seg[c * 3 + 1], h.seg[c * 3 + 2]])))[::2])
    for c, nb in ((2, 1), (3, 2), (0, 1)):
        if c == 0 and trigger is not None: continue
        base = h.spread[c]; best_s = base; g0 = gap_between(c, nb)
        if g0 > 0.0006:
            for sgn in (1.0, -1.0):
                h.spread[c] = base + sgn * 2.0
                if gap_between(c, nb) < g0:
                    for d in np.arange(1.0, 10.1, 1.0):
                        h.spread[c] = base + sgn * d
                        if gap_between(c, nb) < 0.0006: break
                    best_s = h.spread[c]; break
            h.spread[c] = best_s
            nat = np.array([h.flex(nb, 0), h.flex(nb, 1), h.flex(nb, 2)])
            h.finger_fit(c, nat, others, follow=P.get("follow", 0.01) if c else P.get("followIndex", 0.01))
        # 그래도 끝이 3 mm 넘게 뜨거나 옆 손가락과 멀면(띠가 끝나는 자리의 새끼): 옆 손가락과 같은 굽힘으로 나란히 만다(살이 파고들면 그만둔다)
        b3 = c * 3; allv = np.concatenate([h.seg[b3], h.seg[b3 + 1], h.seg[b3 + 2]])
        if min(sd(q) for q in h.world(h.skin(h.seg[b3 + 2]))) > 0.003 or gap_between(c, nb) > 0.004:
            keep = (h.angles[c].copy(), h.spread[c])
            h.angles[c] = [float(np.clip(h.flex(nb, j) - h.rest[b3 + j], h.lo[b3 + j], h.hi[b3 + j])) for j in range(3)]
            for d in np.arange(0.0, 10.1, 1.0):
                ok = False
                for sgn in (1.0, -1.0):
                    h.spread[c] = keep[1] + sgn * d
                    if gap_between(c, nb) < 0.0008: ok = True; break
                if ok: break
            if max(-sd(q) for q in h.world(h.skin(allv))) > 0.002 or gap_between(c, nb) > 0.004: h.angles[c], h.spread[c] = keep
        report[name + "_gap_" + names[c] + "_mm"] = round(gap_between(c, nb) * 1000, 1)
    # 엄지: 맞세움 — 끝이 검지 · 가운데손가락의 가운데 마디 쪽으로
    G = h.globals()
    def jw(i): return h.world(G[i][:3, 3][None])[0]
    # 엄지 끝이 갈 곳: 감은 손가락(thumbOn: 0 검지, 1 가운데)의 가운데 마디 등 위 — 주먹 쥘 때 엄지가 손가락 위를 가로질러 덮는다
    f = P.get("thumbOn", 0) * 3
    target = (jw(f + 1) + jw(f + 2)) / 2 if "thumbTarget" not in P else np.asarray(P["thumbTarget"], float)
    if P.get("thumbOnTip"):   # 얇은 띠를 쥔 주먹: 손가락 끝마디가 손바닥 쪽으로 돌아와 있으므로 엄지는 그 끝마디(손톱 쪽) 위를 가로질러 덮는다
        target = (jw(f + 2) + h.world(h.tip(P.get("thumbOn", 0))[None])[0]) / 2
    own = tree_of(h.world(h.skin(np.concatenate([h.seg[i] for i in range(12)]))))
    thumb_fit(h, target, others, own)
    return h

right = solve("right", None, trigger=MK["triggerPoint"])
rt = tree_of(right.world(right.skin()))
left = solve("left", rt)

def stats(h):
    out = {}
    out["palm_pen_mm"] = round(h.depth(h.palm) * 1000, 1)
    out["finger_pen_mm"] = round(max(h.depth(s) for s in h.seg if len(s)) * 1000, 1)
    out["flex"] = {names[c]: [round(h.flex(c, j)) for j in range(3)] for c in range(5)}
    out["spread"] = [round(float(x), 1) for x in h.spread]; out["lift"] = round(float(h.lift), 1)
    # 손목 꺾임: 아래팔(팔꿈치 → 손목)과 손 길이 축 사이 — 내보낼 때의 아래팔 방향이 아니라, 손목에서 어깨 쪽 예상 방향과 견준다(참고값)
    out["palmNormal"] = [round(float(x), 2) for x in h.Nw]
    pt = tree_of(h.world(h.skin(h.palm)))
    def floats(c):
        w = h.world(h.skin(h.seg[c * 3 + 2])); g = min(sd(q) for q in w); pm = min(pt.find(Vector(q))[2] for q in w)
        rest_ = tree_of(h.world(h.skin(np.concatenate([h.seg[i] for i in range(15) if i // 3 != c]))))
        return round(max(0.0, min(g, pm, min(rest_.find(Vector(q))[2] for q in w))) * 1000, 1)
    out["tip_float_mm"] = {names[c]: floats(c) for c in range(5)}
    out["dip_per_pip"] = {names[c]: round(h.flex(c, 2) / max(1.0, h.flex(c, 1)), 2) for c in range(4)}
    out["thumb"] = [round(float(x), 1) for x in h.angles[4]] + [round(float(h.lift), 1)]
    G_ = h.globals(); web = h.world(((G_[13][:3, 3] + h.p[0]) / 2)[None])[0]      # 엄지 둘째 관절과 검지 뿌리의 가운데 = 갈퀴 언저리(뼈)
    out["web"] = [round(float(x), 3) for x in web]
    out["gap_mm"] = {names[c]: [round(min(sd(p) for p in h.world(h.skin(h.seg[c * 3 + j]))) * 1000, 1) for j in range(3)] for c in range(5)}
    return out
report["left"] = stats(left); report["right"] = stats(right)
for h in (left, right):
    G = h.globals(); pts = dict(wrist=h.Pw, idx0=h.world(h.p[0][None])[0], mid0=h.world(h.p[3][None])[0], pinky0=h.world(h.p[9][None])[0], thumb0=h.world(h.p[12][None])[0], ref=h.world(h.ref[None])[0],
               forearm=h.world(np.array(h.h["forearmPosHand"])[None])[0])
    for c in range(5): pts["tip" + str(c)] = h.world(h.tip(c)[None])[0]
    print("PTS", h.name, {k: [round(float(x), 3) for x in v] for k, v in pts.items()}, "palmThick", round(float(h.palmThick), 4))
    pv = h.world(h.skin(h.palm)); d = np.array([sd(p) for p in pv]); deep = pv[d.argmin()]
    print("PALM deepest", h.name, round(float(d.min()) * 1000, 1), [round(float(x), 3) for x in deep], "thumb0seg", round(min(sd(p) for p in h.world(h.skin(h.seg[12]))) * 1000, 1))
lw, rw = left.world(left.skin()), right.world(right.skin())
t2 = tree_of(rw); report["hands_gap_mm"] = round(min(t2.find(Vector(p))[2] for p in lw[::3]) * 1000, 1)

def axis_depth(h):
    c = h.world((h.p[3] * 0.55)[None])[0]; ins = [t for t in np.arange(0, 0.12, 0.002) if sd(c + h.Nw * t) < 0.002]
    return float(np.mean(ins)) if ins else 0.05
pose = dict(leftElbowBehindHand=bool(POSE.get("leftElbowBehindHand", False)), rightElbowBehindHand=bool(POSE.get("rightElbowBehindHand", False)), armScale=D["armScale"], triggerPoint=MK["triggerPoint"],
            hipViewPosition=POSE.get("hipViewPosition", [0.20, -0.08, 0.50]), hipViewEuler=POSE.get("hipViewEuler", [7, -10, 8]))
for h in (left, right):
    pose[h.name] = dict(wristPosition=[float(x) for x in h.Pw], wristRotation=[float(x) for x in mat_quat(h.Rw)], angles=[float(x) for x in h.angles.reshape(-1)],
                        spread=[float(x) for x in h.spread], lift=float(h.lift), axisDepth=axis_depth(h))
    report[h.name]["axisDepth"] = round(pose[h.name]["axisDepth"], 4)
if "--nowrite" not in ARGS: json.dump(pose, open(DEST, "w"), indent=1)
json.dump(report, open(os.path.join(OUT, TAG + "_report.json"), "w"), indent=1, ensure_ascii=False)
print("GRIP", json.dumps(report, ensure_ascii=False))

# ───────────── 확인용 렌더 ─────────────
sc = bpy.context.scene
skin = bpy.data.materials.new("skin"); skin.diffuse_color = (0.62, 0.42, 0.32, 1)
lo, ro = left.mesh("HandL", skin), right.mesh("HandR", skin)
cols = [(0.20, 0.22, 0.12, 1), (0.03, 0.03, 0.03, 1), (0.12, 0.12, 0.13, 1), (0.05, 0.05, 0.05, 1)]
for m, c in zip(gun.data.materials, cols): m.diffuse_color = c
sc.render.engine = 'BLENDER_WORKBENCH'; sc.display.shading.light = 'STUDIO'; sc.display.shading.color_type = 'MATERIAL'
sc.display.shading.show_cavity = True; sc.display.shading.cavity_type = 'BOTH'; sc.display.shading.show_shadows = False
cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam")); sc.collection.objects.link(cam); sc.camera = cam
sc.render.resolution_x = 900; sc.render.resolution_y = 760
centre = np.array([0.0, -0.140, 0.15])
def shoot(name, pos, target, up=(0, 1, 0), lens=None, fov=None):
    cam.location = U(pos); f = (U(target) - U(pos)).normalized(); cam.rotation_euler = f.to_track_quat('-Z', 'Y').to_euler()
    cam.data.type = 'PERSP'; cam.data.sensor_fit = 'VERTICAL'; cam.data.angle_y = math.radians(fov or 30); cam.data.clip_start = 0.01
    sc.render.filepath = os.path.join(OUT, TAG + "_" + name + ".png"); bpy.ops.render.render(write_still=True)
if "--norender" not in ARGS:
    for az in (0, 45, 90, 135, 180, 225, 270, 315):
        a = math.radians(az); shoot("az%03d" % az, centre + np.array([math.sin(a) * 0.55, -0.03, math.cos(a) * 0.55]), centre)
    shoot("under", centre + np.array([0.0, -0.62, 0.05]), centre)
    # 플레이어 눈(내보낼 때의 대기 자세)
    cp = np.array(D["camPos"]); cr = qmat(D["camRot"]); shoot("eye", cp, cp + cr @ np.array([0, 0, 1.0]), fov=D["fov"])
    # 1인칭 눈에서 손을 3배쯤 당겨 본 모습(검수 기준 화면) — 위 방향은 카메라의 위
    sc.render.resolution_x = 1100; sc.render.resolution_y = 1000
    upv = cr @ np.array([0, 1.0, 0]); tgt = np.array([0.0, -0.135, 0.16])
    cam.location = U(cp); f = (U(tgt) - U(cp)).normalized(); r = f.cross(U(upv)).normalized(); u2 = r.cross(f)
    from mathutils import Matrix as _M
    cam.rotation_euler = _M((r, u2, -f)).transposed().to_euler(); cam.data.angle_y = math.radians(20)
    sc.render.filepath = os.path.join(OUT, TAG + "_eyezoom.png"); bpy.ops.render.render(write_still=True)
    try:
        from PIL import Image
    except Exception: Image = None
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(HERE, "M20_grip_pose_20261129.blend"))
