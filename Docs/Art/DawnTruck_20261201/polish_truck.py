# 새벽 트럭 다듬기 (2026-12-01, 사용자 지시 "트럭도 블랜더에 가져가서 말끔하게 다듬어서 다시 적용시켜")
# 입력: 지금 쓰는 GMC_Truck_Open.fbx (DawnTruck_20261105 → 20261110 바닥 수정의 결과). 입력은 고치지 않고 새 FBX 를 쓴다.
# 검사(Blender): 본체 7,518면이 모두 꼭짓점을 따로 가진 낱장(모든 모서리가 열림)이라 면마다 각진 그늘 · 틈이 보였고,
# 전조등은 울퉁불퉁한 스캔 덩어리, 거울은 화살표처럼 튀어나온 막대 끝 네 면, 1~4면짜리 떠 있는 조각이 있었다.
#   1. 1 mm 안 꼭짓점을 붙인다(UV 는 면 모서리마다 그대로). 곡면은 부드럽게, 40° 넘게 꺾인 모서리는 날카롭게(짐받이 나무는 30°).
#   2. 1~4면짜리 떠 있는 조각을 지운다.
#   3. 전조등 덩어리를 지우고 같은 자리에 깨끗한 원통 전조등(테 · 유리)을, 거울 막대 · 머리를 지우고 곧은 팔 + 네모 거울을 넣는다.
#      새 부품의 UV 는 원래 아틀라스에서 고른 한 점(올리브 도장 · 어두운 쇠 · 유리)이라 재질 칸은 그대로다.
# 물체 이름(GMC_Body · CargoRack) · 재질 칸(OriginalAtlas · Wood) · 축 · 내보내기 설정은 전 스크립트와 같다.
# usage: blender -b --factory-startup --python polish_truck.py -- <in.fbx> <atlas.jpg> <out.fbx>
import bpy, bmesh, sys, os, math, json
import numpy as np
from mathutils import Vector, Matrix

src, atlas_path, dst = sys.argv[sys.argv.index('--') + 1:][:3]
log = {}
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=src)
body = bpy.data.objects['GMC_Body']; rack = bpy.data.objects['CargoRack']

# ---- 아틀라스에서 색 고르기 (목표색에 가장 가까운 화소의 UV)
img = bpy.data.images.load(atlas_path)
W, H = img.size
px = np.empty(W * H * 4, dtype=np.float32); img.pixels.foreach_get(px); px = px.reshape(H, W, 4)[:, :, :3]
def pick(rgb):
    d = ((px[8:-8:4, 8:-8:4] - np.array(rgb, dtype=np.float32)) ** 2).sum(2)
    y, x = np.unravel_index(np.argmin(d), d.shape)
    y = y * 4 + 8; x = x * 4 + 8
    return ((x + .5) / W, (y + .5) / H), px[y, x].tolist()
# 본체 보닛 윗면의 실제 도장색을 목표로 (보닛 가운데 면의 UV 화소)
def face_color_at(me, point):
    best = min(me.polygons, key=lambda p: (p.center - point).length)
    uv = me.uv_layers.active.data[best.loop_indices[0]].uv
    return px[min(H - 1, int(uv.y * H)), min(W - 1, int(uv.x * W))].tolist()
paint_rgb = face_color_at(body.data, Vector((0, -2.4, 1.95)))
UV_PAINT, c1 = pick(paint_rgb)
UV_DARK, c2 = pick([0.06, 0.06, 0.05])
UV_GLASS, c3 = pick([0.46, 0.47, 0.45])
log['uv'] = {'paint': [UV_PAINT, c1], 'dark': [UV_DARK, c2], 'glass': [UV_GLASS, c3]}

# ---- 1 · 2: 붙이기, 떠 있는 조각 지우기, 부드러운 음영
def islands(bm):
    seen = set(); out = []
    for f in bm.faces:
        if f in seen: continue
        st = [f]; seen.add(f); fs = []
        while st:
            g = st.pop(); fs.append(g)
            for e in g.edges:
                for h in e.link_faces:
                    if h not in seen: seen.add(h); st.append(h)
        out.append(fs)
    return out

def bounds(fs):
    pts = [v.co for f in fs for v in f.verts]
    return Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts))), Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts)))

bm = bmesh.new(); bm.from_mesh(body.data)
before = len(bm.verts)
bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=0.001)
log['body_weld'] = [before, len(bm.verts)]
lamps = {-1: [], 1: []}
removed = 0
for fs in islands(bm):
    mn, mx = bounds(fs)
    c = (mn + mx) / 2
    if c.y < -2.6 and 1.5 < c.z < 1.9 and len(fs) <= 14 and abs(c.x) > .4:          # 전조등 덩어리
        lamps[1 if c.x > 0 else -1].append((mn, mx)); bmesh.ops.delete(bm, geom=fs, context='FACES'); continue
    if abs(c.x) > 1.38 and -1.6 < c.y < -1.35 and c.z > 2.0:                          # 거울 머리
        bmesh.ops.delete(bm, geom=fs, context='FACES'); continue
    if len(fs) <= 4:
        bmesh.ops.delete(bm, geom=fs, context='FACES'); removed += 1
log['removed_fragments'] = removed
# 거울 팔: 본체에 붙은 가는 막대 (운전석 옆 바깥, 문 위)
arm = [f for f in bm.faces if abs(f.calc_center_median().x) > 1.28 and -1.62 < f.calc_center_median().y < -1.32 and f.calc_center_median().z > 1.95]
log['mirror_arm_faces'] = len(arm)
bmesh.ops.delete(bm, geom=arm, context='FACES')
# 그릴: 앞면 y -3.15 · 라디에이터 y -2.96 사이, 테두리 기둥(x ±0.45) 안쪽의 들쭉날쭉한 스캔 살 · 라디에이터를 지운다
GRILLE_X, GRILLE_Z0, GRILLE_Z1 = .44, 1.12, 1.80
grille = [f for f in bm.faces if abs(f.calc_center_median().x) < GRILLE_X and GRILLE_Z0 < f.calc_center_median().z < GRILLE_Z1 and -3.20 < f.calc_center_median().y < -2.90]
log['grille_faces_removed'] = len(grille)
bmesh.ops.delete(bm, geom=grille, context='FACES')
bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context='VERTS')

# ---- 3: 새 부품
uvl = bm.loops.layers.uv.active
def paint_uv(faces, uv):
    for f in faces:
        for l in f.loops: l[uvl].uv = uv

def cylinder(p0, p1, r, seg, caps=True):
    axis = (p1 - p0); L = axis.length; axis.normalize()
    rot = axis.to_track_quat('Z', 'Y').to_matrix().to_4x4()
    res = bmesh.ops.create_cone(bm, cap_ends=caps, cap_tris=False, segments=seg, radius1=r, radius2=r, depth=L,
                                matrix=Matrix.Translation((p0 + p1) / 2) @ rot)
    return [f for f in {f for v in res['verts'] for f in v.link_faces}]

def box(center, size):
    res = bmesh.ops.create_cube(bm, size=1.0, matrix=Matrix.Translation(center) @ Matrix.Diagonal((*size, 1)))
    return [f for f in {f for v in res['verts'] for f in v.link_faces}]

lamp_log = []
# 스캔 전조등이 찌그러져 좌우 자리가 달랐다(-0.84 / +0.61) → 두 덩어리 가운데의 평균으로 좌우 대칭
lamp_box = {}
for side, parts in lamps.items():
    if parts:
        lamp_box[side] = (Vector((min(p[0].x for p in parts), min(p[0].y for p in parts), min(p[0].z for p in parts))),
                          Vector((max(p[1].x for p in parts), max(p[1].y for p in parts), max(p[1].z for p in parts))))
lamp_x = sum(abs((b[0].x + b[1].x) / 2) for b in lamp_box.values()) / max(1, len(lamp_box))
for side, (mn, mx) in lamp_box.items():
    c = (mn + mx) / 2; c.x = lamp_x * side
    r = min(.115, max(mx.x - mn.x, mx.z - mn.z) / 2)
    front = Vector((c.x, mn.y, c.z)); back = Vector((c.x, mn.y + .16, c.z))
    shell = cylinder(back, front + Vector((0, .012, 0)), r, 24)
    paint_uv(shell, UV_PAINT)
    rim = cylinder(front + Vector((0, .02, 0)), front, r + .008, 24, caps=False)
    paint_uv(rim, UV_DARK)
    lens = cylinder(front + Vector((0, .006, 0)), front - Vector((0, .002, 0)), r - .012, 24)
    paint_uv(lens, UV_GLASS)
    lamp_log.append({'side': side, 'center': list(c), 'radius': r})
log['lamps'] = lamp_log
# 새 그릴: 어두운 라디에이터 판, 도장된 테두리, 곧은 세로살
zc = (GRILLE_Z0 + GRILLE_Z1) / 2; zh = GRILLE_Z1 - GRILLE_Z0
paint_uv(box(Vector((0, -2.94, zc)), (GRILLE_X * 2 + .02, .02, zh + .02)), UV_DARK)
paint_uv(box(Vector((0, -3.14, GRILLE_Z1 - .01)), (GRILLE_X * 2 + .06, .06, .05)), UV_PAINT)
paint_uv(box(Vector((0, -3.14, GRILLE_Z0 + .01)), (GRILLE_X * 2 + .06, .06, .05)), UV_PAINT)
for side in (-1, 1):
    paint_uv(box(Vector((side * (GRILLE_X + .005), -3.10, zc)), (.05, .14, zh + .04)), UV_PAINT)
BARS = 11
for i in range(BARS):
    x = -GRILLE_X + .06 + i * (2 * GRILLE_X - .12) / (BARS - 1)
    paint_uv(box(Vector((x, -3.12, zc)), (.022, .05, zh - .06)), UV_PAINT)
log['grille_bars'] = BARS
for side in (-1, 1):
    root = Vector((1.27 * side, -1.47, 2.02)); head = Vector((1.48 * side, -1.47, 2.28))
    paint_uv(cylinder(root, head, .011, 10), UV_DARK)
    paint_uv(box(head + Vector((.02 * side, 0, .04)), (.13, .018, .19)), UV_DARK)

bm.normal_update()
bm.to_mesh(body.data); bm.free()

def smooth(o, angle):
    me = o.data
    if me.has_custom_normals: bpy.context.view_layer.objects.active = o; me.normals_split_custom_set(None) if False else None
    try:
        me.free_normals_split()
    except AttributeError:
        pass
    for p in me.polygons: p.use_smooth = True
    me.set_sharp_from_angle(angle=math.radians(angle))
    if me.has_custom_normals:
        bpy.context.view_layer.objects.active = o
        bpy.ops.object.select_all(action='DESELECT'); o.select_set(True)
        bpy.ops.mesh.customdata_custom_splitnormals_clear()

bm = bmesh.new(); bm.from_mesh(rack.data)
bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=0.0005)
bm.to_mesh(rack.data); bm.free()
smooth(body, 40); smooth(rack, 30)
log['body_faces'] = len(body.data.polygons)

bpy.ops.object.select_all(action='DESELECT')
for o in (body, rack): o.select_set(True)
bpy.context.view_layer.objects.active = body
bpy.ops.export_scene.fbx(filepath=dst, use_selection=True, object_types={'MESH'}, apply_unit_scale=True,
                         axis_forward='-Z', axis_up='Y', add_leaf_bones=False, bake_anim=False,
                         use_mesh_modifiers=False, path_mode='STRIP', mesh_smooth_type='FACE')
json.dump(log, open(os.path.splitext(dst)[0] + '_polish_log.json', 'w'), indent=2, default=str)
print('POLISH', json.dumps(log, default=str))
