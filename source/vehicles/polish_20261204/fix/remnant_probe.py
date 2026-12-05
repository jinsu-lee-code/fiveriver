# 고친 FBX 에서 띠 영역 바로 안쪽에 남은 옛 띠 조각 위치 재기 (임시)
import bpy, sys, json
import numpy as np
sys.path.insert(0, __file__.rsplit('\\', 1)[0].rsplit('/', 1)[0])
fbx, js = sys.argv[sys.argv.index('--') + 1:][:2]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=fbx)
D = json.load(open(js)); W = np.array(D['wheels']).reshape(-1, 4)
for name, sign in (('TrackL', -1), ('TrackR', 1)):
    o = bpy.data.objects[name]; M = np.array(o.matrix_world)
    V = np.array([v.co for v in o.data.vertices]); V = V @ M[:3, :3].T + M[:3, 3]
    x, y, z = -V[:, 0] * sign, V[:, 2], -V[:, 1]
    L = np.array(D[name]['loop']).reshape(-1, 2)
    d = np.hypot(z[:, None] - L[None, :, 0], y[:, None] - L[None, :, 1]); m = d.argmin(1)
    Ln = np.roll(L, -1, 0); t = Ln - L; t /= np.linalg.norm(t, axis=1)[:, None]
    ez, ey = z - L[m, 0], y - L[m, 1]; ow = ez * t[m, 1] - ey * t[m, 0]
    wd = np.hypot(z[:, None] - W[None, :, 0], y[:, None] - W[None, :, 1]); near = wd.argmin(1); nd = wd.min(1)
    sel = (x > .85) & (ow > -.09) & (ow < -.035)
    print('REM', name, 'verts near band inside', int(sel.sum()))
    h, e = np.histogram(ow[sel], bins=[-.09, -.08, -.07, -.06, -.05, -.04, -.035]); print('  outward hist', h.tolist())
    for w in range(len(W)):
        s2 = sel & (near == w)
        if s2.sum(): print('  wheel', w, int(s2.sum()), 'dist range %.3f %.3f' % (nd[s2].min(), nd[s2].max()), 'x %.3f %.3f' % (x[s2].min(), x[s2].max()))
    # 보기륜 타이어 바깥 반지름 (x 가 띠 범위 안, 바퀴 가까이)
    for w in range(1, 6):
        s3 = (near == w) & (x > .9) & (nd < .5) & (ow < -.035)
        print('  tyre', w, 'max dist %.3f' % nd[s3].max() if s3.sum() else '-')
