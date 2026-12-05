# 원본 FBX 의 물체 계층 · 변환과 떨어진 덩어리(작은 섬)를 적는다
import bpy, bmesh, sys, os
from mathutils import Vector
argv = sys.argv[sys.argv.index("--") + 1:]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=argv[0])
for o in bpy.context.scene.objects:
    print("OBJ", o.name, o.type, "부모", o.parent.name if o.parent else "-", "위치", tuple(round(x, 3) for x in o.location),
          "크기", tuple(round(x, 4) for x in o.scale), "세계 크기", tuple(round(x, 4) for x in o.matrix_world.to_scale()))
    if o.type != "MESH": continue
    bm = bmesh.new(); bm.from_mesh(o.data); bm.verts.ensure_lookup_table()
    seen, islands = set(), []
    for v in bm.verts:
        if v.index in seen: continue
        stack, comp = [v], []
        seen.add(v.index)
        while stack:
            x = stack.pop(); comp.append(x)
            for e in x.link_edges:
                y = e.other_vert(x)
                if y.index not in seen: seen.add(y.index); stack.append(y)
        ws = [o.matrix_world @ c.co for c in comp]
        lo = Vector((min(p.x for p in ws), min(p.y for p in ws), min(p.z for p in ws)))
        hi = Vector((max(p.x for p in ws), max(p.y for p in ws), max(p.z for p in ws)))
        islands.append(((hi - lo).length, len(comp)))
    islands.sort(reverse=True)
    small = [s for s in islands if s[0] < 0.25]
    print("ISLANDS", o.name, "덩어리", len(islands), "가장 큰 5", [(round(a, 2), b) for a, b in islands[:5]], "25cm 아래", len(small), "그 점 합", sum(b for _, b in small))
    bm.free()
