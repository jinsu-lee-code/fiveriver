# 트럭 바퀴 중심 · 반지름 · 폭 재기 (임시)
import bpy, sys
import numpy as np
fbx = sys.argv[sys.argv.index('--') + 1]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=fbx)
o = bpy.data.objects['GMC_Body']; M = np.array(o.matrix_world)
V = np.array([v.co for v in o.data.vertices]); V = V @ M[:3, :3].T + M[:3, 3]
for side in (-1, 1):
    S = V[(V[:, 0] * side > .75) & (V[:, 2] < 1.15)]
    ys = np.sort(S[:, 1])
    # y 간격이 0.12 넘게 비면 다른 바퀴
    cuts = np.where(np.diff(ys) > .12)[0]
    groups = np.split(ys, cuts + 1)
    for g in groups:
        if len(g) < 30: continue
        G = S[(S[:, 1] >= g[0]) & (S[:, 1] <= g[-1])]
        yc = (G[:, 1].min() + G[:, 1].max()) / 2; zc = (G[:, 2].min() + G[:, 2].max()) / 2
        r_y = (G[:, 1].max() - G[:, 1].min()) / 2; r_z = (G[:, 2].max() - G[:, 2].min()) / 2
        # 바퀴 바깥면 x (가장 바깥) 와 안쪽
        xs = np.abs(G[:, 0])
        d = np.hypot(G[:, 1] - yc, G[:, 2] - zc)
        print('WHEEL side', side, 'n', len(G), 'y %.3f..%.3f c %.3f' % (G[:, 1].min(), G[:, 1].max(), yc), 'z %.3f..%.3f c %.3f' % (G[:, 2].min(), G[:, 2].max(), zc),
              'r_y %.3f r_z %.3f' % (r_y, r_z), '|x| %.3f..%.3f' % (xs.min(), xs.max()),
              'x pct', np.percentile(xs, [5, 25, 50, 75, 95]).round(3).tolist(), 'dist pct', np.percentile(d, [50, 90, 99]).round(3).tolist())
