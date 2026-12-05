# 전차 · 트럭 표면 다듬기 (2026-12-04). 게임 파일은 건드리지 않고 사본(out/)에 쓴다.
# 실행: blender -b --factory-startup -P polish.py -- <원본 fbx> <출력 폴더> <이름> [smooth=0.5] [iters=6] [feature=30] [border=0.6]
#  1. 겹친 점 합치기(면마다 따로 떨어진 점 → 이어진 면, 음영이 매끄럽게 넘어감)
#  2. 평평해야 할 면의 물결만 펴기: 이웃 면과 꺾인 각이 feature 도 아래인 점에만 Laplacian 평활(부피 유지). 각진 모서리는 그대로
#  3. 벌어진 가장자리 톱니: 가장자리 점만 가장자리를 따라 고르게(border)
#  4. 음영: 각도로 나눈 매끄러운 음영 + 면 넓이 가중 법선(큰 면이 평평하게 보이게)
import bpy, bmesh, math, os, sys
from mathutils import Vector

argv = sys.argv[sys.argv.index("--") + 1:]
src, out, name = argv[0], argv[1], argv[2]
opt = {a.split("=")[0]: a.split("=")[1] for a in argv[3:] if "=" in a}
# 부품별: skip=이름,이름 (손대지 않음 — 둥근 포신 등), edgeonly=이름 (가장자리 톱니만)
SKIP = set(filter(None, opt.pop("skip", "").split(","))); EDGEONLY = set(filter(None, opt.pop("edgeonly", "").split(",")))
opt = {k: float(v) for k, v in opt.items()}
SMOOTH, ITERS, FEATURE, BORDER = opt.get("smooth", 0.5), int(opt.get("iters", 6)), opt.get("feature", 30.0), opt.get("border", 0.6)
os.makedirs(out, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=src)
report = []

for o in [o for o in bpy.context.scene.objects if o.type == "MESH"]:
    if o.name in SKIP: report.append(f"{o.name}: 그대로"); continue
    me = o.data
    bm = bmesh.new(); bm.from_mesh(me)
    before = len(bm.verts)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-4)
    merged = before - len(bm.verts)
    # 점마다: 둘레 모서리의 가장 큰 꺾임 각, 가장자리 점인지
    flat, edge = [], []
    for v in bm.verts:
        angs = [math.degrees(e.calc_face_angle(0.0)) for e in v.link_edges if e.is_manifold]
        on_border = any(e.is_boundary for e in v.link_edges)
        edge.append(1.0 if on_border else 0.0)
        flat.append(1.0 if (not on_border and angs and max(angs) < FEATURE) else 0.0)
    bm.to_mesh(me); bm.free()
    vg_flat = o.vertex_groups.new(name="flat"); vg_edge = o.vertex_groups.new(name="border")
    for i, w in enumerate(flat):
        if w: vg_flat.add([i], 1.0, "REPLACE")
    for i, w in enumerate(edge):
        if w: vg_edge.add([i], 1.0, "REPLACE")
    # 빈 무리에 평활을 걸면 부품 전체가 평활돼 부피 유지 때문에 부풀었다(짐칸 2.9 → 7.0 m) — 빈 무리는 건너뛴다
    if SMOOTH > 0 and any(flat) and o.name not in EDGEONLY:
        m = o.modifiers.new("flat_smooth", "LAPLACIANSMOOTH")
        m.vertex_group = "flat"; m.lambda_factor = SMOOTH; m.lambda_border = 0.0; m.iterations = ITERS
        m.use_volume_preserve = True; m.use_normalized = True
    if BORDER > 0 and any(edge):
        m = o.modifiers.new("border_smooth", "SMOOTH")
        m.vertex_group = "border"; m.factor = BORDER; m.iterations = 3
    bpy.context.view_layer.objects.active = o
    for s in o.select_get(), : pass
    bpy.ops.object.select_all(action="DESELECT"); o.select_set(True)
    for m in list(o.modifiers):
        bpy.ops.object.modifier_apply(modifier=m.name)
    bpy.ops.object.shade_smooth_by_angle(angle=math.radians(35), keep_sharp_edges=True)
    wn = o.modifiers.new("weighted", "WEIGHTED_NORMAL"); wn.keep_sharp = True; wn.weight = 50
    bpy.ops.object.modifier_apply(modifier=wn.name)
    o.vertex_groups.clear()
    report.append(f"{o.name}: 점 {before} → {len(me.vertices)} (합침 {merged}), 평평한 면 점 {int(sum(flat))}, 가장자리 점 {int(sum(edge))}")

bpy.ops.wm.save_as_mainfile(filepath=os.path.join(out, name + ".blend"))
bpy.ops.export_scene.fbx(filepath=os.path.join(out, name + ".fbx"), use_selection=False, object_types={"MESH", "EMPTY", "ARMATURE"},
                         mesh_smooth_type="OFF", use_mesh_modifiers=True, path_mode="COPY", embed_textures=False, add_leaf_bones=False)
print("POLISHED", name, " | ".join(report))
