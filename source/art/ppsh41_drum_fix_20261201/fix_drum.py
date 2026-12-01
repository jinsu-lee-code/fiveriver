# 2026-12-01 PPSh-41 드럼 탄창이 90° 돌아가 붙어 있었다(앞에서 보면 동그랗고 옆에서 보면 좁음 — 실물은 반대).
# 드럼에 속한 떨어진 조각(앞뒤 범위가 드럼 자리 안 + 몸통보다 아래 또는 옆으로 넓음)만 골라 세로축으로 90° 돌린다.
# 사용: blender -b --factory-startup --python fix_drum.py -- <입력 fbx> <출력 fbx>
import bpy, bmesh, sys, math
from mathutils import Vector, Matrix
src, dst = sys.argv[sys.argv.index('--') + 1:][:2]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=src)
ob = [o for o in bpy.context.scene.objects if o.type == 'MESH'][0]
bm = bmesh.new(); bm.from_mesh(ob.data); bm.verts.ensure_lookup_table()
Z0, Z1 = 0.150, 0.222
seen = set(); drum = []
for v in bm.verts:
    if v.index in seen: continue
    stack = [v]; ids = []
    while stack:
        a = stack.pop()
        if a.index in seen: continue
        seen.add(a.index); ids.append(a.index)
        for e in a.link_edges:
            b = e.other_vert(a)
            if b.index not in seen: stack.append(b)
    co = [bm.verts[i].co for i in ids]
    zmin, zmax = min(c.z for c in co), max(c.z for c in co)
    ymin = min(c.y for c in co); xext = max(abs(c.x) for c in co)
    if zmin >= Z0 and zmax <= Z1 and (ymin < -0.06 or xext > 0.036): drum.extend(ids)
pts = [bm.verts[i].co.copy() for i in drum]
cx = (min(p.x for p in pts) + max(p.x for p in pts)) / 2; cz = (min(p.z for p in pts) + max(p.z for p in pts)) / 2
print('DRUM verts', len(drum), 'centre x', round(cx, 4), 'z', round(cz, 4))
rot = Matrix.Rotation(math.radians(90), 3, 'Y')
for i in drum:
    v = bm.verts[i]; p = v.co - Vector((cx, 0, cz)); v.co = rot @ p + Vector((cx, 0, cz))
# 이 모델의 드럼은 둥근 옆띠만 있고 양쪽 납작한 면이 없다(옆에서 보면 속 빈 고리) — 드럼의 뚫린 테두리를 면으로 메운다.
dset = set(drum)
bm.edges.ensure_lookup_table()
rim = [e for e in bm.edges if e.is_boundary and e.verts[0].index in dset and e.verts[1].index in dset]
loops = []; used = set()
for e in rim:
    if e.index in used: continue
    stack = [e]; grp = []
    while stack:
        a = stack.pop()
        if a.index in used: continue
        used.add(a.index); grp.append(a)
        for v in a.verts:
            for b in v.link_edges:
                if b.is_boundary and b.index not in used and b in rim: stack.append(b)
    loops.append(grp)
uv = bm.loops.layers.uv.active
# 드럼 옆띠(금속)에서 고른 한 점의 UV — 메운 면은 같은 금속색
band_uv = None
# 총열 덮개(어두운 강철)의 면 하나 — 드럼 띠 텍스처는 밝은 회색이라 몸통이 떠 보였다
for f in bm.faces:
    c = f.calc_center_median()
    if c.z > 0.33 and c.y > 0.02 and abs(c.x) > 0.01:
        band_uv = f.loops[0][uv].uv.copy(); break
filled = 0
for grp in loops:
    xs = [v.co.x for e in grp for v in e.verts]
    if len(grp) < 8 or abs(sum(xs) / len(xs)) < 0.02: continue
    res = bmesh.ops.holes_fill(bm, edges=grp, sides=0)
    for f in res['faces']:
        filled += 1
        if uv is not None and band_uv is not None:
            for l in f.loops: l[uv].uv = band_uv
        f.material_index = 0
print('RIM loops', len(loops), 'filled faces', filled)
# 띠가 닫힌 고리라 구멍으로 잡히지 않는다 → 띠 안쪽에 꼭 맞는 납작한 원통(드럼 몸통, 두께 6 cm)을 넣는다
pts = [bm.verts[i].co for i in drum]
ymin, ymax = min(p.y for p in pts), max(p.y for p in pts)
zmin, zmax = min(p.z for p in pts), max(p.z for p in pts)
cy = ymin + (ymax - ymin) * 0.47; cz = (zmin + zmax) / 2
ry = (ymax - ymin) * 0.47 * 0.97; rz = (zmax - zmin) / 2 * 0.95
M = Matrix.Translation((0.0, cy, cz)) @ Matrix.Rotation(math.radians(90), 4, 'Y') @ Matrix.Diagonal((rz, ry, 0.06, 1.0))
before = set(bm.faces)
bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=40, radius1=1.0, radius2=1.0, depth=1.0, matrix=M)
bm.verts.ensure_lookup_table(); bm.faces.ensure_lookup_table()
new = [f for f in bm.faces if f not in before]
for f in new:
    f.material_index = 0
    if uv is not None and band_uv is not None:
        for l in f.loops: l[uv].uv = band_uv
print('DRUM body faces', len(new), 'centre y', round(cy, 3), 'z', round(cz, 3), 'radii', round(ry, 3), round(rz, 3))
bmesh.ops.recalc_face_normals(bm, faces=[f for f in bm.faces if all(v.index in dset or v.index >= len(bm.verts) for v in f.verts)])
bm.normal_update(); bm.to_mesh(ob.data); ob.data.update()
pts = [bm.verts[i].co for i in drum]
print('DRUM after: x', round(min(p.x for p in pts), 3), round(max(p.x for p in pts), 3), ' z', round(min(p.z for p in pts), 3), round(max(p.z for p in pts), 3))
bpy.ops.object.select_all(action='DESELECT'); ob.select_set(True)
bpy.ops.export_scene.fbx(filepath=dst, use_selection=True, object_types={'MESH'}, path_mode='STRIP', embed_textures=False, apply_scale_options='FBX_SCALE_ALL')
print('EXPORTED', dst)
