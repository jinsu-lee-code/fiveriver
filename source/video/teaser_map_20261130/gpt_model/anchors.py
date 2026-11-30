# 모형 좌표 ↔ 경위도 맞추기용 기준점 (2026-11-30): 지형 메시 윗면을 섬 단위로 나눠 제주 · 울릉 중심, 본토 동서남북 끝을 찾고
# 실제 경위도와 축마다 최소제곱으로 맞춘다. 결과(축척 · 이동)를 anchors.json 에 쓴다.
import sys, json, os
import bpy, bmesh
import numpy as np
blend = sys.argv[sys.argv.index("--") + 1]
bpy.ops.wm.open_mainfile(filepath=blend)
t = bpy.data.objects["Korea_Terrain_Carved"]
bm = bmesh.new(); bm.from_mesh(t.data); bm.normal_update()
mw = t.matrix_world
top = [f for f in bm.faces if (mw.to_3x3() @ f.normal).normalized().z > 0.3]
left = set(top); comps = []
while left:
    f0 = left.pop(); st = [f0]; c = [f0]
    while st:
        f = st.pop()
        for e in f.edges:
            for g in e.link_faces:
                if g in left: left.remove(g); c.append(g); st.append(g)
    comps.append(c)
info = []
for c in comps:
    pts = np.array([tuple(mw @ f.calc_center_median()) for f in c]); area = sum(f.calc_area() for f in c)
    info.append((area, pts.mean(0), pts.min(0), pts.max(0)))
info.sort(key=lambda x: -x[0])
main = info[0]
print("components", len(info), "main bbox", main[2].round(3), main[3].round(3))
for a, c, lo, hi in info[1:8]: print(" island area %.3f center %s" % (a, c.round(3)))
# Jeju: second largest, south of mainland; Ulleung: small, far east
jeju = min(info[1:6], key=lambda x: x[1][1])
ull = max(info[1:], key=lambda x: x[1][0])
X = [(main[2][0], 124.35), (main[3][0], 130.69), (ull[1][0], 130.87)]
Y = [(jeju[1][1], 33.38), (main[3][1], 43.01), (main[2][1], 34.29)]
def fit(pairs):
    a = np.array([[p, 1] for p, _ in pairs]); b = np.array([q for _, q in pairs])
    s, o = np.linalg.lstsq(a, b, rcond=None)[0]; res = a @ [s, o] - b
    return float(s), float(o), [float(r) for r in res]
fx, fy = fit(X), fit(Y)
out = {"lon": {"scale": fx[0], "offset": fx[1], "residual_deg": fx[2]}, "lat": {"scale": fy[0], "offset": fy[1], "residual_deg": fy[2]},
       "jeju_model": jeju[1].tolist(), "ulleung_model": ull[1].tolist(), "main_min": main[2].tolist(), "main_max": main[3].tolist()}
json.dump(out, open(os.path.join(os.path.dirname(os.path.abspath(blend)), "anchors.json"), "w"), indent=1)
print("FIT", json.dumps(out))
