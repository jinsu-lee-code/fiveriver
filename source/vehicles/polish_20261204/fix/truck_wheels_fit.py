# 트럭 바퀴 6개 정밀 맞춤 (임시): 근사 중심에서 시작해 반지름 · 중심 · 안팎 x 를 잰다
import bpy, sys
import numpy as np
fbx = sys.argv[sys.argv.index('--') + 1]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=fbx)
o = bpy.data.objects['GMC_Body']; M = np.array(o.matrix_world)
V = np.array([v.co for v in o.data.vertices]); V = V @ M[:3, :3].T + M[:3, 3]
for side in (-1, 1):
    for y0 in (-2.53, 1.01, 2.375):
        yc, zc = y0, .6
        for it in range(6):
            S = V[(V[:, 0] * side > .70) & (np.hypot(V[:, 1] - yc, V[:, 2] - zc) < .66)]
            # 가장 바깥 둘레 점들(거리 상위 30%)로 중심 다시
            d = np.hypot(S[:, 1] - yc, S[:, 2] - zc)
            R = S[d > np.percentile(d, 70)]
            yc = (R[:, 1].min() + R[:, 1].max()) / 2; zc = (R[:, 2].min() + R[:, 2].max()) / 2
        d = np.hypot(S[:, 1] - yc, S[:, 2] - zc)
        xs = S[:, 0] * side
        rim = S[d < .30]
        print('FIT side %+d y0 %.2f -> c (%.3f, %.3f) r50 %.3f r90 %.3f r99 %.3f  x %.3f..%.3f (pct5 %.3f pct95 %.3f)  hub x max %.3f  n %d' % (
            side, y0, yc, zc, np.percentile(d, 50), np.percentile(d, 90), np.percentile(d, 99), xs.min(), xs.max(),
            np.percentile(xs, 5), np.percentile(xs, 95), (rim[:, 0] * side).max() if len(rim) else 0, len(S)))
