import sys, json, os
import bpy, bmesh
import numpy as np
blend = sys.argv[sys.argv.index("--") + 1]
bpy.ops.wm.open_mainfile(filepath=blend)
t = bpy.data.objects["Korea_Terrain_Carved"]
bm = bmesh.new(); bm.from_mesh(t.data); bm.normal_update(); mw = t.matrix_world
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
comps.sort(key=lambda c: -sum(f.calc_area() for f in c))
main = np.array([tuple(mw @ f.calc_center_median()) for f in comps[0]])[:, :2]
def isl(c): return np.array([tuple(mw @ f.calc_center_median()) for f in c])[:, :2].mean(0)
islands = [(sum(f.calc_area() for f in c), isl(c)) for c in comps[1:40]]
jeju = min(islands[:5], key=lambda x: x[1][1])[1]
ull = [p for a, p in islands if p[0] > 3.0 and -3.5 < p[1] < 0.5]
ull = ull[0] if ull else None
pick = lambda k: main[k]
S = pick(np.argmin(main[:, 1])); N = pick(np.argmax(main[:, 1])); E = pick(np.argmax(main[:, 0])); W = pick(np.argmin(main[:, 0]))
# south-east corner of the mainland (Busan): maximise x - y within the southern third
south = main[main[:, 1] < main[:, 1].min() + 3.0]; SE = south[np.argmax(south[:, 0] - 0.6 * south[:, 1])]
print("S", S.round(3), "N", N.round(3), "E", E.round(3), "W", W.round(3), "SE", SE.round(3), "jeju", jeju.round(3), "ulleung", None if ull is None else ull.round(3))
json.dump({"S": S.tolist(), "N": N.tolist(), "E": E.tolist(), "W": W.tolist(), "SE": SE.tolist(), "jeju": jeju.tolist(), "ulleung": None if ull is None else ull.tolist()},
          open(os.path.join(os.path.dirname(os.path.abspath(blend)), "anchor_points.json"), "w"), indent=1)
