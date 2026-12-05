# 트럭 FBX 구조 · 덩어리(섬) · 바퀴 위치 재기 (임시)
import bpy, bmesh, sys, math
import numpy as np
from mathutils import Vector
fbx = sys.argv[sys.argv.index('--') + 1]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=fbx)
for o in bpy.data.objects:
    print('OBJ', o.name, o.type, 'parent', o.parent.name if o.parent else '-', 'loc', [round(x, 4) for x in o.location],
          'rot', [round(math.degrees(x), 2) for x in o.rotation_euler], 'scale', [round(x, 4) for x in o.scale],
          'faces', len(o.data.polygons) if o.type == 'MESH' else 0, 'dims', [round(x, 3) for x in o.dimensions],
          'mats', [m.name for m in o.data.materials] if o.type == 'MESH' else '')
body = bpy.data.objects['GMC_Body']
bm = bmesh.new(); bm.from_mesh(body.data); bm.transform(body.matrix_world)
seen = set(); isl = []
for f in bm.faces:
    if f in seen: continue
    st = [f]; seen.add(f); fs = []
    while st:
        g = st.pop(); fs.append(g)
        for e in g.edges:
            for h in e.link_faces:
                if h not in seen: seen.add(h); st.append(h)
    P = np.array([v.co for g in fs for v in g.verts]); isl.append((len(fs), P.min(0), P.max(0)))
isl.sort(key=lambda t: -t[0])
print('ISLANDS', len(isl))
for n, lo, hi in isl[:60]:
    print('  %5d  lo %s hi %s size %s' % (n, lo.round(2), hi.round(2), (hi - lo).round(2)))
# 바퀴: z < 0.9 인 점들의 y 분포(앞뒤), x 분포
V = np.array([v.co for v in bm.verts])
low = V[V[:, 2] < .9]
h, e = np.histogram(low[:, 1], bins=40); print('LOW y hist', list(zip(e[:-1].round(2).tolist(), h.tolist())))
print('BOUNDS', V.min(0).round(3), V.max(0).round(3))
