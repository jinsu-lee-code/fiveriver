# 전차 FBX 구조 · 궤도 띠 영역 측정 (2026-12-04 임시)
# blender -b --factory-startup -P tank_probe.py -- <SM_VH_T34_85_V5.fbx> <T34_RunningGear.json>
import bpy, sys, json, math
import numpy as np

fbx, js = sys.argv[sys.argv.index('--') + 1:][:2]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=fbx)
D = json.load(open(js))
for o in bpy.data.objects:
    print('OBJ', o.name, o.type, 'parent', o.parent.name if o.parent else '-', 'loc', [round(x, 4) for x in o.location],
          'rot', [round(math.degrees(x), 2) for x in o.rotation_euler], 'scale', [round(x, 4) for x in o.scale],
          'faces', len(o.data.polygons) if o.type == 'MESH' else 0)

def unity(o):
    M = np.array(o.matrix_world)
    V = np.array([v.co for v in o.data.vertices]); V = V @ M[:3, :3].T + M[:3, 3]
    return np.c_[-V[:, 0], V[:, 2], -V[:, 1]]

for n in ('Hull', 'TrackL', 'TrackR', 'Turret', 'Gun'):
    U = unity(bpy.data.objects[n])
    print('BOUNDS', n, U.min(0).round(3), U.max(0).round(3))

# 띠 영역 분류 (TankRunningGear 와 같은 값: outward + beltInside, beltHalf - outward, x*sign - beltInner 의 최솟값 > 0)
def loop_arr(side):
    L = np.array(D[side]['loop']).reshape(-1, 2); return L
for side, sign in (('TrackL', -1), ('TrackR', 1)):
    o = bpy.data.objects[side]; U = unity(o)
    L = loop_arr(side); Ln = np.roll(L, -1, 0); seg = Ln - L
    # 각 점에서 가장 가까운 선분
    P = U[:, [2, 1]]
    best = np.full(len(P), 1e9); outward = np.zeros(len(P))
    for i in range(0, len(L)):
        a = L[i]; b = seg[i]
        u = np.clip(((P - a) @ b) / max(1e-9, b @ b), 0, 1)
        e = P - a - np.outer(u, b); d = (e ** 2).sum(1)
        t = b / max(1e-9, np.linalg.norm(b))
        ow = e[:, 0] * t[1] - e[:, 1] * t[0]
        m = d < best; best[m] = d[m]; outward[m] = ow[m]
    val = np.minimum(outward + D['beltInside'], np.minimum(D['beltHalf'] - outward, U[:, 0] * sign - D['beltInner']))
    print('BELT', side, 'verts', len(U), 'in band', int((val > 0).sum()), 'x range in band', U[val > 0, 0].min().round(3), U[val > 0, 0].max().round(3))
    # 유도륜 (마지막 바퀴) 원판 안
    w = D['wheels']; wz, wy, r = w[-4], w[-3], w[-2]
    dd = np.hypot(U[:, 2] - wz, U[:, 1] - wy)
    m = (dd < r) & (U[:, 0] * sign > D['wheelInner'])
    print('IDLER', side, 'verts', int(m.sum()), 'x', U[m, 0].min().round(3), U[m, 0].max().round(3))
    m2 = (dd < r + 0.03)
    print('IDLER_ALLX', side, 'x', U[m2, 0].min().round(3), U[m2, 0].max().round(3))
    w0z, w0y, r0 = w[0], w[1], w[2]
    dd0 = np.hypot(U[:, 2] - w0z, U[:, 1] - w0y); m3 = dd0 < r0
    print('SPROCKET', side, 'x', U[m3, 0].min().round(3), U[m3, 0].max().round(3))
    np.save(fbx.replace('.fbx', '') + '_' + side + '_probe.npy', np.c_[U, val]) if False else None
