# GPT(Codex)가 만든 한반도 지형 모형의 후속 보완 (2026-11-30, 사용자 지시 "그 gpt한테서 온것도 이어서 수정한뒤에 티져다시 만들어").
# 원본: Documents/Codex/2026-11-30/gks/outputs/korean_peninsula_terrain.blend (손대지 않음, 복사본 korean_peninsula_terrain_gpt_original.blend)
# 인계 문서(CLAUDE_HANDOFF.txt)의 순서대로:
#   1) 최종 메시 기준 수면-하상 교차 · 간격 검사 → 하상보다 낮은 수면 정점은 하상 위로 올린다
#   2) 작은 고립 수면 조각은 지우고, 큰 물줄기 가까이서 끊긴 지류는 짧은 수면 띠로 잇는다
#   3) 섬 · 해안 가장자리의 계단(격자 자국)을 가장자리 정점의 XY 만 고르게 펴서 다듬는다 (높이 · 본류 · 산맥 · 윤곽은 그대로)
#   4) 메시 검사(경계 에지 · non-manifold · 고립 정점) + 검수 렌더
# 실행: blender -b --factory-startup -P fix_gpt_model.py -- <원본 복사본.blend> <출력 폴더>
import sys, os, math, json
import bpy, bmesh
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree

args = sys.argv[sys.argv.index("--") + 1:]
SRC, OUT = args[0], args[1]
os.makedirs(OUT, exist_ok=True)
bpy.ops.wm.open_mainfile(filepath=SRC)
terrain = bpy.data.objects["Korea_Terrain_Carved"]
water = bpy.data.objects["Korea_Rivers_Surface"]
report = {}

def mesh_checks(ob):
    bm = bmesh.new(); bm.from_mesh(ob.data)
    r = {"verts": len(bm.verts), "faces": len(bm.faces),
         "boundary_edges": sum(1 for e in bm.edges if e.is_boundary),
         "nonmanifold_edges": sum(1 for e in bm.edges if not e.is_manifold and not e.is_boundary),
         "loose_verts": sum(1 for v in bm.verts if not v.link_edges)}
    bm.free(); return r
report["before"] = {"terrain": mesh_checks(terrain), "water": mesh_checks(water)}

# ---------------------------------------------------------------- 3) 해안 계단 다듬기 (지형 먼저: 수면 검사는 다듬은 하상 기준)
bm = bmesh.new(); bm.from_mesh(terrain.data); bm.normal_update()
mw = terrain.matrix_world
side = set()
for f in bm.faces:
    if abs((mw.to_3x3() @ f.normal).normalized().z) < 0.25:
        side.update(f.verts)
side = list(side)
before_xy = np.array([(v.co.x, v.co.y) for v in side])
for _ in range(6):
    bmesh.ops.smooth_vert(bm, verts=side, factor=0.5, use_axis_x=True, use_axis_y=True, use_axis_z=False)
moved = np.linalg.norm(np.array([(v.co.x, v.co.y) for v in side]) - before_xy, axis=1)
report["coast_smooth"] = {"edge_verts": len(side), "moved_mean": float(moved.mean()), "moved_max": float(moved.max())}
bm.to_mesh(terrain.data); bm.free(); terrain.data.update()

dg = bpy.context.evaluated_depsgraph_get()
bvh = BVHTree.FromObject(terrain, dg)   # terrain local space
t_inv = terrain.matrix_world.inverted()

def bed_z_world(p_world):
    lp = t_inv @ Vector((p_world.x, p_world.y, p_world.z + 5.0))
    ld = (t_inv.to_3x3() @ Vector((0, 0, -1))).normalized()
    hit = bvh.ray_cast(lp, ld)
    if hit[0] is None: return None
    return (terrain.matrix_world @ hit[0]).z

# ---------------------------------------------------------------- 2) 수면 조각 정리
bm = bmesh.new(); bm.from_mesh(water.data)
wmw = water.matrix_world
faces_left = set(bm.faces); comps = []
while faces_left:
    f0 = faces_left.pop(); stack = [f0]; comp = {f0}
    while stack:
        f = stack.pop()
        for e in f.edges:
            for g in e.link_faces:
                if g in faces_left: faces_left.remove(g); comp.add(g); stack.append(g)
    comps.append(comp)
def comp_info(c):
    vs = {v for f in c for v in f.verts}
    pts = np.array([tuple(wmw @ v.co) for v in vs])
    return {"faces": len(c), "verts": vs, "pts": pts, "area": sum(f.calc_area() for f in c),
            "diag": float(np.linalg.norm(pts[:, :2].max(0) - pts[:, :2].min(0)))}
infos = [comp_info(c) for c in comps]
report["water_components_before"] = len(infos)
TINY_DIAG = 0.06          # 이보다 짧은 조각은 물줄기로 읽히지 않는다 → 지운다
JOIN_GAP = 0.18           # 더 큰 물줄기와 이만큼 가까우면 잇는다
big = [i for i in infos if i["diag"] >= TINY_DIAG]
tiny = [i for i in infos if i["diag"] < TINY_DIAG]
bmesh.ops.delete(bm, geom=list({f for i in tiny for f in comps[infos.index(i)]}), context="FACES")
report["water_removed_tiny"] = len(tiny)
# 잇기: 큰 순서대로, 각 조각의 정점 중 다른(더 큰) 조각과 가장 가까운 쌍을 찾아 수면 띠를 놓는다
big.sort(key=lambda i: -i["area"])
joins = []
for k, a in enumerate(big[1:], 1):
    best = None
    for b in big[:k]:
        d = np.linalg.norm(a["pts"][:, None, :2] - b["pts"][None, ::4, :2], axis=2) if len(a["pts"]) * len(b["pts"]) < 4e7 else None
        if d is None: continue
        ij = np.unravel_index(np.argmin(d), d.shape)
        if best is None or d[ij] < best[0]: best = (float(d[ij]), a["pts"][ij[0]], b["pts"][::4][ij[1]])
    if best and 0.01 < best[0] < JOIN_GAP:
        joins.append(best)
width = 0.012
bm.verts.ensure_lookup_table()
w_inv = wmw.inverted()
for gap, p, q in joins:
    p = Vector(p); q = Vector(q); d = (q - p); d.z = 0; L = d.length
    if L < 1e-6: continue
    n = Vector((-d.y, d.x, 0)).normalized() * width; steps = max(2, int(L / 0.008))
    prev = None
    for s in range(steps + 1):
        c = p + (q - p) * (s / steps)
        z = bed_z_world(c); z = (z if z is not None else c.z) + 0.004
        a = bm.verts.new(w_inv @ Vector((c.x + n.x, c.y + n.y, z))); b = bm.verts.new(w_inv @ Vector((c.x - n.x, c.y - n.y, z)))
        if prev: bm.faces.new((prev[0], prev[1], b, a))
        prev = (a, b)
report["water_joined"] = len(joins)
report["water_join_gaps"] = [round(j[0], 3) for j in joins]

# ---------------------------------------------------------------- 1) 수면-하상 간격 검사 · 보정
gaps = []; raised = 0
for v in bm.verts:
    pw = wmw @ v.co
    z = bed_z_world(pw)
    if z is None: continue
    g = pw.z - z
    gaps.append(g)
    if g < 0.002:
        v.co = w_inv @ Vector((pw.x, pw.y, z + 0.004)); raised += 1
gaps = np.array(gaps)
report["water_bed_gap"] = {"checked": int(len(gaps)), "min": float(gaps.min()), "p5": float(np.percentile(gaps, 5)), "median": float(np.median(gaps)),
                           "below_bed": int((gaps < 0).sum()), "raised_to_bed_plus_0.004": raised}
bm.to_mesh(water.data); bm.free(); water.data.update()
report["after"] = {"terrain": mesh_checks(terrain), "water": mesh_checks(water)}

bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, "korean_peninsula_terrain_fixed.blend"), copy=True)
bpy.ops.object.select_all(action="DESELECT")
for o in (terrain, water): o.select_set(True)
bpy.ops.export_scene.gltf(filepath=os.path.join(OUT, "korean_peninsula_terrain_fixed.glb"), use_selection=True, export_apply=True)

# ---------------------------------------------------------------- 4) 검수 렌더: 위 · 남부 회색 확대(지형 색 뺌, 수면 청록)
sc = bpy.context.scene
sc.render.resolution_x, sc.render.resolution_y = 1400, 1000
cam = sc.camera
grey = bpy.data.materials.new("grey"); grey.use_nodes = True
next(n for n in grey.node_tree.nodes if n.type == "BSDF_PRINCIPLED").inputs["Base Color"].default_value = (0.7, 0.7, 0.7, 1)
orig = list(terrain.data.materials)
def shot(name, loc, rot, lens, greyed):
    if greyed:
        for i in range(len(terrain.data.materials)): terrain.data.materials[i] = grey
    else:
        for i, m in enumerate(orig): terrain.data.materials[i] = m
    cam.location = loc; cam.rotation_euler = rot; cam.data.type = "PERSP"; cam.data.lens = lens
    sc.render.filepath = os.path.join(OUT, name); bpy.ops.render.render(write_still=True)
bb = [terrain.matrix_world @ Vector(c) for c in terrain.bound_box]
cx = sum(p.x for p in bb) / 8; cy = sum(p.y for p in bb) / 8
shot("fixed_top.png", (cx, cy, 30), (0, 0, 0), 35, False)
shot("fixed_detail_grey.png", (cx + 0.4, cy - 6.5, 4.2), (math.radians(52), 0, 0), 40, True)
json.dump(report, open(os.path.join(OUT, "fix_report.json"), "w"), indent=1, default=float)
print("FIXDONE", json.dumps({k: v for k, v in report.items() if k != "water_join_gaps"}, default=float))
