# 티저 3D 지형 시네마 — GPT 모형판 (2026-11-30, 사용자 지시 "그 gpt한테서 온것도 이어서 수정한뒤에 티져다시 만들어").
# 지형: GPT(Codex)가 Blender 로 만든 한반도 지형 모형(산맥 · 파인 하천 · 별도 수면). 인계받은 후속 보완(수면-하상 보정, 끊긴 지류 잇기,
# 해안 계단 다듬기)을 gpt_model/fix_gpt_model.py 로 한 결과 gpt_model/out/korean_peninsula_terrain_fixed.glb 를 쓴다.
# 모형은 그림에서 뽑아 지리 왜곡이 있으므로, 기준점 8곳(본토 남 · 서 · 북동 끝, 호미곶, 부산, 태안, 제주, 울릉)을 실제 경위도에 맞춰
# 매끈하게 펴서(thin-plate) 전선 · 도시가 제자리에 오게 한다. 전선 · 지명 근거: 『6·25전쟁사 5권』 18 · 103 · 120쪽(6.28 · 7.20 개략선).
# 실행: blender -b --factory-startup -P make_teaser_gpt.py -- [--preview] [--out 경로]  → five_river/Assets/StreamingAssets/Teaser/teaser.mp4
import json, math, os, sys
import bpy, bmesh
import numpy as np
from mathutils import Vector
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import korea_handmade as KH
from mathutils.bvhtree import BVHTree
MODEL = os.path.join(os.path.dirname(os.path.abspath(__file__)), "gpt_model", "out", "korean_peninsula_terrain_fixed.glb")
# 기준점: 모형 XY → 실제 (경도, 위도)
ANCHORS = [((-1.788, -6.472), (126.53, 34.29)), ((-2.741, -7.179), (126.55, 33.38)), ((3.906, -1.827), (130.87, 37.50)),
           ((4.498, 7.299), (130.65, 42.35)), ((-4.588, 2.488), (124.45, 39.80)), ((2.638, -3.658), (129.57, 36.08)),
           ((2.092, -5.052), (129.12, 35.08)), ((-3.106, -2.326), (126.13, 36.80))]
def tps_fit(src, dst):
    P = np.array(src, float); n = len(P)
    def U(r): return np.where(r > 0, r * r * np.log(np.maximum(r, 1e-12)), 0.0)
    K = U(np.linalg.norm(P[:, None] - P[None], axis=2)); Q = np.hstack([np.ones((n, 1)), P])
    L = np.zeros((n + 3, n + 3)); L[:n, :n] = K; L[:n, n:] = Q; L[n:, :n] = Q.T
    W = np.linalg.solve(L, np.vstack([np.array(dst, float), np.zeros((3, 2))]))
    def apply(X):
        X = np.asarray(X, float); r = np.linalg.norm(X[:, None] - P[None], axis=2)
        return U(r) @ W[:n] + np.hstack([np.ones((len(X), 1)), X]) @ W[n:]
    return apply
TO_LONLAT = tps_fit([a for a, _ in ANCHORS], [b for _, b in ANCHORS])

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "..", "..", ".."))
GAME = os.path.join(ROOT, "five_river", "Assets")
OUT = os.path.join(GAME, "StreamingAssets", "Teaser", "teaser.mp4")
args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
PREVIEW = "--preview" in args
if "--out" in args: OUT = args[args.index("--out") + 1]
FONT = os.path.join(GAME, "_Project", "Art", "Fonts", "FONT_Letter_Serif.ttf")
AUDIO = os.path.join(GAME, "_Project", "Audio")
FPS = 30
LAT0 = 36.5
EXAG = 0.009 * 4.5          # 1 km 높이 = 0.009 (위도 1도 = 1) × 과장 4.5배 (다큐 지도처럼 산줄기가 읽히되 뾰족하지 않게)
STEP = 0.01                 # 지형 격자 (도)
LON0, LON1, LAT_S, LAT_N = 123.6, 131.2, 32.8, 41.2

def XY(lon, lat): return ((lon - 127.6) * math.cos(math.radians(LAT0)), lat - LAT0)

# ---------------------------------------------------------------- 시간표
T_END = 46.0
CAPTIONS = [
    (1.2, 5.6, "1950년 6월 25일 새벽", ""),
    (6.0, 11.0, "북한군이 38선을 넘어", "남쪽으로 내려왔다"),
    (11.4, 16.4, "사흘 만에 서울이 무너지고", "국군은 한 달 넘게 밀려났다"),
    (17.0, 22.6, "8월. 남은 땅은 국토의 열에 하나", "낙동강 방어선 — 더는 물러설 곳이 없다"),
    (23.4, 29.6, "경상북도 칠곡군 다부동", "대구에서 북쪽으로 22km"),
    (30.2, 36.0, "여기가 뚫리면 대구가,", "그다음은 부산이다"),
]
DATES = [(0.0, "1950. 6. 25"), (12.0, "1950. 6. 28"), (13.6, "1950. 7. 20"), (15.2, "1950. 7. 31"), (17.2, "1950. 8. 4"), (23.4, "1950. 8. 21")]
TITLE_AT = 37.6
LINES = [
    (1.6, [(124.7, 38.0), (125.6, 38.0), (126.6, 38.0), (127.4, 38.0), (128.2, 38.0), (128.65, 38.0)]),   # 6.25 새벽: 38선 그대로
    (12.2, [(126.55, 37.35), (126.95, 37.47), (127.4, 37.55), (127.8, 37.75), (128.4, 37.75), (128.95, 37.65)]),
    (13.8, [(126.3, 36.15), (127.0, 36.2), (127.4, 36.33), (127.9, 36.55), (128.5, 36.75), (129.4, 36.55)]),
    (15.4, [(128.05, 34.95), (128.08, 35.18), (128.11, 36.12), (128.16, 36.41), (128.18, 36.58), (128.73, 36.57), (129.37, 36.41)]),
    (17.4, None),
]
MOVE = 1.2
CITY = {"서울": (126.98, 37.57), "대전": (127.38, 36.35), "대구": (128.60, 35.87), "부산": (129.07, 35.18), "다부동": (128.53, 36.03)}
def F(t): return 1 + int(round(t * FPS))

# ---------------------------------------------------------------- 전선 · 점령 시각
nak = list(KH.NAKDONG)   # 상류(북) → 하류(남)
# 8월 방어선은 남강 합류점(남지) 위로만 강을 따른다. 그 아래 삼랑진 쪽 강줄기를 넣으면 선이 동쪽으로 갔다 되돌아오며 접힌다.
river_part = [tuple(p) for p in nak if 35.38 <= p[1] <= 36.05 and not (p[1] < 35.55 and p[0] > 128.47)]
LINES[4] = (17.4, [(128.42, 35.05), (128.38, 35.22)] + river_part[::-1] + [(128.55, 36.12), (128.9, 36.25), (129.38, 36.40)])

def occupied_poly(line):
    """the occupied side (north / west of the line) as a closed polygon in map units"""
    (fx, fy), (lx, ly) = line[0], line[-1]
    head = [(fx, 32.0)] if fy < 36.0 else []
    pts = head + list(line) + [(lx + 4, ly), (lx + 4, 46.0), (fx - 4, 46.0), (fx - 4, head[0][1] if head else fy)]
    return np.array([XY(*q) for q in pts])
def inside(px, py, poly):
    res = np.zeros(px.shape, bool); n = len(poly)
    for i in range(n):
        ax, ay = poly[i]; bx, by = poly[(i + 1) % n]
        cond = (ay > py) != (by > py)
        with np.errstate(divide="ignore", invalid="ignore"):
            xint = ax + (py - ay) * (bx - ax) / (by - ay)
        res ^= cond & (px < xint)
    return res
def dist(px, py, line):
    P = np.array([XY(*q) for q in line]); d = np.full(px.shape, 1e9)
    for i in range(len(P) - 1):
        ax, ay = P[i]; bx, by = P[i + 1]; dx, dy = bx - ax, by - ay
        t = np.clip(((px - ax) * dx + (py - ay) * dy) / (dx * dx + dy * dy), 0, 1)
        d = np.minimum(d, np.hypot(px - ax - dx * t, py - ay - dy * t))
    return d

# ---------------------------------------------------------------- 장면
bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene
sc.render.fps = FPS; sc.frame_start, sc.frame_end = 1, int(T_END * FPS)
sc.render.resolution_x, sc.render.resolution_y = 1920, 1080
for e in ("BLENDER_EEVEE_NEXT", "BLENDER_EEVEE"):
    try: sc.render.engine = e; break
    except TypeError: pass
sc.view_settings.view_transform = "AgX"; sc.view_settings.look = "AgX - Medium High Contrast"
try:
    sc.eevee.use_shadows = True; sc.eevee.shadow_ray_count = 2
except Exception: pass
font = bpy.data.fonts.load(FONT)

# ---------------------------------------------------------------- 지형: GPT 모형을 경위도 자리로 펴서 놓는다
ZS = 0.20                  # 모형 높이 배율 (모형 Z 0~0.705 → 지도 단위 0~0.14: 산줄기는 읽히되 다시 과장하지 않게)
before = set(bpy.data.objects)
bpy.ops.import_scene.gltf(filepath=MODEL)
new = [o for o in bpy.data.objects if o not in before]
meshes = {o.name.split(".")[0]: o for o in new if o.type == "MESH"}
terrain = meshes.get("Korea_Terrain_Carved"); waterob = meshes.get("Korea_Rivers_Surface")
for o in new:
    if o.type == "MESH":
        mwo = o.matrix_world.copy(); o.parent = None; o.matrix_world = mwo
bpy.ops.object.select_all(action="DESELECT")
for o in (terrain, waterob):
    if o is None: continue
    o.select_set(True); bpy.context.view_layer.objects.active = o
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
for o in new:
    if o.type != "MESH": bpy.data.objects.remove(o)
def warp(ob):
    me = ob.data; co = np.empty(len(me.vertices) * 3, np.float32); me.vertices.foreach_get("co", co); co = co.reshape(-1, 3).astype(float)
    ll = TO_LONLAT(co[:, :2])
    co[:, 0] = (ll[:, 0] - 127.6) * math.cos(math.radians(LAT0)); co[:, 1] = ll[:, 1] - LAT0; co[:, 2] = co[:, 2] * ZS
    me.vertices.foreach_set("co", co.astype(np.float32).ravel()); me.update()
    return co
co = warp(terrain)
if waterob is not None: warp(waterob)
for p in terrain.data.polygons: p.use_smooth = True
SEA_Z = 0.055 * ZS          # 해안 단면(모형 Z 0.064)의 바로 아래: 옆면은 바다에 잠기고 해안선만 보인다
bpy.ops.mesh.primitive_plane_add(size=60, location=(0, 0, SEA_Z)); ocean = bpy.context.object; ocean.name = "ocean"
bvh = BVHTree.FromObject(terrain, bpy.context.evaluated_depsgraph_get())
print("gpt model", len(co), "verts; z max", co[:, 2].max())

def ground(lon, lat):
    x, y = XY(lon, lat)
    hit = bvh.ray_cast(Vector((x, y, 5.0)), Vector((0, 0, -1)))
    return max(hit[0].z, SEA_Z) if hit[0] is not None else SEA_Z

# 꼭짓점마다 점령 시각
X = co[:, 0]; Y = co[:, 1]
occ = np.full(len(co), 999.0)
land = co[:, 2] > SEA_Z
done = np.zeros(len(co), bool)
for li, (t, line) in enumerate(LINES):
    ins = inside(X, Y, occupied_poly(line)) & land & ~done
    if li == 0: occ[ins] = -1.0   # 38선 북쪽은 첫 장면부터 적의 땅(붉게)
    else:
        d1 = dist(X[ins], Y[ins], line); d0 = dist(X[ins], Y[ins], LINES[li - 1][1])
        occ[ins] = t + MOVE * d0 / np.maximum(d0 + d1, 1e-6)
    done |= ins
me = terrain.data
a_occ = me.attributes.new("occ", "FLOAT", "POINT"); a_occ.data.foreach_set("value", occ.astype(np.float32).tolist())

# 모형 자체 텍스처 위에, 시간이 지나며 점령된 땅을 붉게 섞는다
for m in me.materials:
    if m is None or not m.use_nodes: continue
    nt = m.node_tree
    bsdf = next((n for n in nt.nodes if n.type == "BSDF_PRINCIPLED"), None)
    if bsdf is None: continue
    bc = bsdf.inputs["Base Color"]
    src = bc.links[0].from_socket if bc.is_linked else None
    aoc = nt.nodes.new("ShaderNodeAttribute"); aoc.attribute_name = "occ"
    timev = nt.nodes.new("ShaderNodeValue"); timev.name = "time"
    dfc = timev.outputs[0].driver_add("default_value"); dfc.driver.expression = f"frame / {FPS}"
    sub = nt.nodes.new("ShaderNodeMath"); sub.operation = "SUBTRACT"
    nt.links.new(timev.outputs[0], sub.inputs[0]); nt.links.new(aoc.outputs["Fac"], sub.inputs[1])
    # 2026-11-30 (사용자 지시 "티저에서 붉은색 확실히 구별되게 해놔 우리쪽은 파란색으로 칠하고"): 적이 차지한 땅은 붉게, 우리 땅은 파랗게.
    # 지형 명암(산 그림자)은 그대로 두고 색만 바꾼다(COLOR 섞기). 전선이 지나가는 순간 파랑 → 빨강.
    sm = nt.nodes.new("ShaderNodeMapRange"); sm.inputs[1].default_value = 0; sm.inputs[2].default_value = 0.5; sm.inputs[3].default_value = 0; sm.inputs[4].default_value = 1
    nt.links.new(sub.outputs[0], sm.inputs[0])
    tint = nt.nodes.new("ShaderNodeMixRGB"); tint.blend_type = "MIX"
    tint.inputs[1].default_value = (0.08, 0.36, 1.0, 1)     # 우리 쪽: 파랑
    tint.inputs[2].default_value = (0.90, 0.01, 0.02, 1)    # 적: 빨강(주황으로 보이지 않게 진하게)
    nt.links.new(sm.outputs[0], tint.inputs[0])
    fv = nt.nodes.new("ShaderNodeValue"); fv.name = "washfade"; fv.outputs[0].default_value = 1.0
    amount = nt.nodes.new("ShaderNodeMath"); amount.operation = "MULTIPLY"; amount.inputs[1].default_value = 0.86
    nt.links.new(fv.outputs[0], amount.inputs[0])
    paint = nt.nodes.new("ShaderNodeMixRGB"); paint.blend_type = "COLOR"
    nt.links.new(amount.outputs[0], paint.inputs[0])
    if src is not None: nt.links.new(src, paint.inputs[1])
    else: paint.inputs[1].default_value = bc.default_value
    nt.links.new(tint.outputs[0], paint.inputs[2])
    nt.links.new(paint.outputs[0], bc)
    for t, v in ((0, 1.0), (TITLE_AT, 1.0), (TITLE_AT + 1.2, 0.35)):
        fv.outputs[0].default_value = v; fv.outputs[0].keyframe_insert("default_value", frame=F(t))
om = bpy.data.materials.new("ocean"); om.use_nodes = True
ob_ = next(n for n in om.node_tree.nodes if n.type == "BSDF_PRINCIPLED"); ob_.inputs["Base Color"].default_value = (0.035, 0.055, 0.075, 1); ob_.inputs["Roughness"].default_value = 0.35
ocean.data.materials.append(om)

def emis(name, color, strength=1.0, alpha=1.0):
    mm = bpy.data.materials.new(name); mm.use_nodes = True; t = mm.node_tree; t.nodes.clear()
    o = t.nodes.new("ShaderNodeOutputMaterial"); em = t.nodes.new("ShaderNodeEmission"); em.inputs["Color"].default_value = (*color, 1); em.inputs["Strength"].default_value = strength
    tr = t.nodes.new("ShaderNodeBsdfTransparent"); mx = t.nodes.new("ShaderNodeMixShader"); mx.inputs[0].default_value = alpha
    t.links.new(tr.outputs[0], mx.inputs[1]); t.links.new(em.outputs[0], mx.inputs[2]); t.links.new(mx.outputs[0], o.inputs[0])
    try: mm.surface_render_method = "BLENDED"
    except Exception: mm.blend_method = "BLEND"
    return mm
def fade(mm, keys):
    mx = next(n for n in mm.node_tree.nodes if n.type == "MIX_SHADER")
    for t, a in keys: mx.inputs[0].default_value = a; mx.inputs[0].keyframe_insert("default_value", frame=F(t))

def draped(name, pts, lift, bevel, closed=False, step=0.01):
    """a curve laid on the terrain: densified so it follows the ground"""
    dense = []
    for i in range(len(pts) - 1 + (1 if closed else 0)):
        a, b = pts[i], pts[(i + 1) % len(pts)]
        n = max(1, int(math.hypot(b[0] - a[0], b[1] - a[1]) / step))
        for k in range(n): dense.append((a[0] + (b[0] - a[0]) * k / n, a[1] + (b[1] - a[1]) * k / n))
    if not closed: dense.append(pts[-1])
    cu = bpy.data.curves.new(name, "CURVE"); cu.dimensions = "3D"; cu.bevel_depth = bevel
    sp = cu.splines.new("POLY"); sp.points.add(len(dense) - 1)
    for i, (lon, lat) in enumerate(dense):
        x, y = XY(lon, lat); sp.points[i].co = (x, y, ground(lon, lat) + lift, 1)
    sp.use_cyclic_u = closed
    ob = bpy.data.objects.new(name, cu); sc.collection.objects.link(ob)
    return ob, sp, dense

# rivers and the Nakdong
# 강은 모형 자체 수면(Korea_Rivers_Surface)을 쓴다. 낙동강 방어선만 밝은 선으로 따로 짚는다.
nk_ob, _, _ = draped("nakdong", [tuple(p) for p in nak], 0.006, 0.0055)
nkm = emis("nakdong", (0.25, 0.50, 0.85), 1.1, 0.0); nk_ob.data.materials.append(nkm)
fade(nkm, [(0.0, 0.0)]); nk_ob.hide_render = True   # GPT 모형은 자체 낙동강 수면이 있어 따로 그린 선은 겹쳐 보인다
def thin(curve, wide, narrow):
    """lines are world-sized tubes: thinner while the camera is close over Dabudong so they do not read as pipes"""
    for t, v in ((22.4, wide), (27.0, narrow), (31.5, narrow), (35.6, wide)):
        curve.bevel_depth = v; curve.keyframe_insert("bevel_depth", frame=F(t))
thin(nk_ob.data, 0.0055, 0.0022)
# the 38th parallel
p38, _, _ = draped("p38", [(124.6, 38.0), (128.7, 38.0)], 0.01, 0.003)
p38m = emis("p38", (0.95, 0.90, 0.75), 1.2, 0.0); p38.data.materials.append(p38m); fade(p38m, [(0.8, 0), (1.6, .8), (2.2, .8), (2.8, 0)])   # 흰 38선이 붉은 전선으로 바뀐다

# the front line, morphing: same number of points on every line, heights from the ground
N = 120
def resample(pts, n):
    seg = [math.hypot(pts[i + 1][0] - pts[i][0], pts[i + 1][1] - pts[i][1]) for i in range(len(pts) - 1)]; total = sum(seg); out = []
    for k in range(n):
        d = total * k / (n - 1); i = 0
        while i < len(seg) - 1 and d > seg[i]: d -= seg[i]; i += 1
        f = d / max(seg[i], 1e-9); out.append((pts[i][0] + (pts[i + 1][0] - pts[i][0]) * f, pts[i][1] + (pts[i + 1][1] - pts[i][1]) * f))
    return out
fp = [resample(l, N) for _, l in LINES]
cu = bpy.data.curves.new("front", "CURVE"); cu.dimensions = "3D"; cu.bevel_depth = 0.0075
sp = cu.splines.new("POLY"); sp.points.add(N - 1)
front = bpy.data.objects.new("front", cu); sc.collection.objects.link(front)
thin(cu, 0.0075, 0.003)
fm = emis("front", (0.95, 0.10, 0.04), 1.3, 0.0); cu.materials.append(fm); fade(fm, [(1.6, 0), (2.4, 1), (TITLE_AT, 1), (TITLE_AT + 1.2, .25)])
for li, (t, _) in enumerate(LINES):
    for tt, which in (((t, 0), (t + MOVE, 0)) if li == 0 else ((t, li - 1), (t + MOVE, li))):
        for k in range(N):
            lon, lat = fp[which][k]; x, y = XY(lon, lat)
            sp.points[k].co = (x, y, ground(lon, lat) + 0.04, 1); sp.points[k].keyframe_insert("co", frame=F(tt))

# arrows pushing south (3D, standing a little off the ground)
def arrow(name, s, e, t0, t1):
    a = Vector((*XY(*s), 0)); b = Vector((*XY(*e), 0)); d = b - a; L = d.length; d.normalize(); n = Vector((-d.y, d.x, 0)); w = .055
    pts = [a + n * w, a + d * (L - .16) + n * w, a + d * (L - .16) + n * w * 2.6, b, a + d * (L - .16) - n * w * 2.6, a + d * (L - .16) - n * w, a - n * w]
    z = max(ground(*s), ground(*e)) + 0.06
    bm_ = bmesh.new(); vs = [bm_.verts.new((p.x, p.y, z)) for p in pts]; f = bm_.faces.new(vs)
    bmesh.ops.extrude_face_region(bm_, geom=[f]);
    me_ = bpy.data.meshes.new(name); bm_.to_mesh(me_); bm_.free()
    ob = bpy.data.objects.new(name, me_); sc.collection.objects.link(ob)
    mm = emis(name, (0.80, 0.07, 0.03), 1.0, 0.0); ob.data.materials.append(mm); fade(mm, [(t0, 0), (t0 + .5, .85), (t1, .85), (t1 + .6, 0)])
for i, (s, e) in enumerate([((126.3, 38.35), (126.9, 37.7)), ((127.3, 38.4), (127.4, 37.8)), ((128.2, 38.45), (128.6, 37.9))]):
    arrow(f"arrow{i}", s, e, 6.2 + i * .25, 11.2)

# city pins and names (names turn to the camera)
cam = bpy.data.cameras.new("cam"); cam.lens = 35; cam.clip_start = 0.05; cam.clip_end = 100
co = bpy.data.objects.new("cam", cam); sc.collection.objects.link(co); sc.camera = co
def pin(name, at, t0, t1, color=(0.95, 0.90, 0.78), size=1.0, red=False):
    x, y = XY(*at); g = ground(*at)
    hold = bpy.data.objects.new("pin" + name, None); hold.location = (x, y, g); sc.collection.objects.link(hold)
    for i, d in enumerate(hold.driver_add("scale")):
        v = d.driver.variables.new(); v.name = "d"; v.type = "LOC_DIFF"; v.targets[0].id = hold; v.targets[1].id = co
        d.driver.expression = f"d * {0.016 * size}"
    bpy.ops.mesh.primitive_cylinder_add(vertices=12, radius=0.10, depth=1.6, location=(0, 0, 0.8)); st = bpy.context.object; st.parent = hold
    bpy.ops.mesh.primitive_uv_sphere_add(segments=16, ring_count=8, radius=0.32, location=(0, 0, 1.75)); hd = bpy.context.object; hd.parent = hold
    mm = emis("pin" + name, (0.90, .10, .05) if red else color, 1.3, 0.0); st.data.materials.append(mm); hd.data.materials.append(mm)
    cur = bpy.data.curves.new("lbl" + name, "FONT"); cur.body = name; cur.font = font; cur.size = 1.3; cur.align_x = "CENTER"
    lb = bpy.data.objects.new("lbl" + name, cur); lb.parent = hold; lb.location = (0, 0, 2.5); sc.collection.objects.link(lb)
    c = lb.constraints.new("TRACK_TO"); c.target = co; c.track_axis = "TRACK_Z"; c.up_axis = "UP_Y"
    lm = emis("lbl" + name, (1.0, .32, .22) if red else color, 1.2, 0.0); cur.materials.append(lm)
    for mm_ in (mm, lm): fade(mm_, [(t0, 0), (t0 + .6, 1), (t1, 1), (t1 + .6, 0)])
    return hold
pin("서울", CITY["서울"], 11.2, 16.6)
pin("대전", CITY["대전"], 13.6, 16.6)
pin("대구", CITY["대구"], 17.2, TITLE_AT)
pin("부산", CITY["부산"], 17.2, TITLE_AT)
pin("다부동", CITY["다부동"], 23.4, TITLE_AT, size=1.15, red=True)
road, _, _ = draped("road", [CITY["다부동"], CITY["대구"], CITY["부산"]], 0.008, 0.004)
road.data.bevel_factor_end = 0.0; road.data.keyframe_insert("bevel_factor_end", frame=F(30.4))
road.data.bevel_factor_end = 1.0; road.data.keyframe_insert("bevel_factor_end", frame=F(34.2))
rdm = emis("road", (0.95, 0.70, 0.30), 1.2, 0.95); road.data.materials.append(rdm); fade(rdm, [(30.2, .95), (TITLE_AT, .95), (TITLE_AT + .8, 0)])

# ---------------------------------------------------------------- 빛 · 하늘 · 안개
sun = bpy.data.lights.new("sun", "SUN"); sun.energy = 3.2; sun.angle = math.radians(2.0); sun.color = (1.0, 0.86, 0.70)
so = bpy.data.objects.new("sun", sun); sc.collection.objects.link(so); so.rotation_euler = (math.radians(45), 0, math.radians(-120))   # low from the west-northwest: long shadows on the ridges
w = bpy.data.worlds.new("w"); sc.world = w; w.use_nodes = True
bg = w.node_tree.nodes["Background"]; bg.inputs[0].default_value = (0.20, 0.22, 0.26, 1); bg.inputs[1].default_value = 0.55
# distance haze: a volume would be slow; a big inverted sphere tinted by depth is enough — mist pass in the compositor
sc.view_layers[0].use_pass_mist = True
w.mist_settings.start = 3.0; w.mist_settings.depth = 14.0; w.mist_settings.falloff = "QUADRATIC"

# ---------------------------------------------------------------- 카메라 길 (비스듬히 내려다보며 날아감)
target = bpy.data.objects.new("target", None); sc.collection.objects.link(target)
tc = co.constraints.new("TRACK_TO"); tc.target = target; tc.track_axis = "TRACK_NEGATIVE_Z"; tc.up_axis = "UP_Y"
def ck(t, look, dist, pitch_deg, yaw_deg=0.0):
    x, y = XY(*look); g = ground(*look)
    target.location = (x, y, g); target.keyframe_insert("location", frame=F(t))
    p = math.radians(pitch_deg); yw = math.radians(yaw_deg)
    co.location = (x + math.sin(yw) * dist * math.cos(p), y - math.cos(yw) * dist * math.cos(p), g + dist * math.sin(p)); co.keyframe_insert("location", frame=F(t))
ck(0.0, (127.3, 37.9), 6.2, 58, -8)        # the 38th parallel from high in the south
ck(5.5, (127.3, 37.7), 5.0, 50, -4)
ck(11.0, (127.4, 37.2), 4.8, 48, 0)
ck(16.4, (128.0, 36.2), 4.4, 46, 6)
ck(22.4, (128.4, 35.95), 3.2, 42, 10)      # the Nakdong line
ck(29.0, (128.55, 36.0), 0.85, 34, 18)     # Dabudong over the ridges
ck(35.6, (128.75, 35.6), 2.2, 46, 8)       # Dabudong - Daegu - Busan
ck(T_END, (128.65, 35.85), 2.6, 52, 4)

# ---------------------------------------------------------------- 화면 글자 (카메라 앞 일정 거리, 화면 고정)
D = 1.0; HALF_W = D * math.tan(math.atan(36 / (2 * cam.lens))); HALF_H = HALF_W * 9 / 16
hud = bpy.data.objects.new("hud", None); hud.parent = co; hud.location = (0, 0, -D); sc.collection.objects.link(hud)
U = HALF_W / 3.8      # 화면 너비 7.6 단위로 맞춤
def stext(text, x, y, size, t0, t1, color=(0.94, 0.90, 0.82), align="CENTER", z=0.0):
    cur = bpy.data.curves.new("t", "FONT"); cur.body = text; cur.font = font; cur.size = size * U; cur.align_x = align; cur.align_y = "CENTER"
    ob = bpy.data.objects.new("t", cur); ob.parent = hud; ob.location = (x * U, y * U, z); sc.collection.objects.link(ob)
    mm = emis("t" + text[:5], color, 1.0, 0.0); cur.materials.append(mm); fade(mm, [(t0, 0), (t0 + .6, 1), (t1 - .6, 1), (t1, 0)])
def splane(name, x, y, sx, sy, color, keys, z=-0.002):
    bpy.ops.mesh.primitive_plane_add(size=1); pl = bpy.context.object; pl.name = name; pl.parent = hud
    pl.location = (x * U, y * U, z); pl.scale = (sx * U, sy * U, 1)
    mm = emis(name, color, 1.0, 0.0); pl.data.materials.append(mm); fade(mm, keys)
splane("band", 0, -1.71, 7.8, .8, (0.01, 0.01, 0.01), [(0.8, 0), (1.6, .5), (TITLE_AT - .5, .5), (TITLE_AT + .5, 0)])
for t0, t1, a, b in CAPTIONS:
    if b: stext(a, 0, -1.55, .40, t0, t1); stext(b, 0, -1.90, .40, t0, t1)
    else: stext(a, 0, -1.72, .44, t0, t1)
for i, (t, d) in enumerate(DATES):
    t1 = DATES[i + 1][0] if i + 1 < len(DATES) else TITLE_AT
    stext(d, -3.45, 1.80, .36, t, t1 + .3, color=(0.95, 0.88, 0.70), align="LEFT")
splane("veil", 0, 0, 9, 5, (0, 0, 0), [(TITLE_AT, 0), (TITLE_AT + 1.6, .78), (T_END - 1.0, .78), (T_END, 1.0)], z=-0.004 + 0.003)
stext("다섯 개의 강", 0, .22, .95, TITLE_AT + .8, T_END - .4, z=0.002)
stext("1950 · 다부동", 0, -.55, .40, TITLE_AT + 1.6, T_END - .4, color=(0.82, 0.74, 0.60), z=0.002)
stext("지형 모형: GPT(Codex) 제작 · Claude 보완 (그림 기반 개략)", 3.6, -2.0, .15, TITLE_AT + 2.0, T_END - .4, color=(0.55, 0.52, 0.48), align="RIGHT", z=0.002)
splane("black", 0, 0, 9, 5, (0, 0, 0), [(0.0, 1.0), (1.6, 0.0)], z=0.004)

# ---------------------------------------------------------------- 합성: 먼 곳은 안개빛, 가장자리 어둡게
def compositor():
    """Blender 5: the compositor is a node group (Group Output) and shares Mix / Math / Map Range with shaders"""
    ct = bpy.data.node_groups.new("comp", "CompositorNodeTree")
    ct.interface.new_socket("Image", in_out="OUTPUT", socket_type="NodeSocketColor")
    go = ct.nodes.new("NodeGroupOutput")
    rl = ct.nodes.new("CompositorNodeRLayers")
    def mix(blend="MIX"):
        n = ct.nodes.new("ShaderNodeMix"); n.data_type = "RGBA"; n.blend_type = blend
        ins = [i for i in n.inputs if i.type == "RGBA"]; return n, n.inputs[0], ins[0], ins[1], next(o for o in n.outputs if o.type == "RGBA")
    haze, hf, ha, hb, ho = mix(); hb.default_value = (0.40, 0.42, 0.47, 1)
    mm = ct.nodes.new("ShaderNodeMath"); mm.operation = "MULTIPLY"; mm.inputs[1].default_value = 0.6
    ct.links.new(rl.outputs["Mist"], mm.inputs[0]); ct.links.new(mm.outputs[0], hf); ct.links.new(rl.outputs["Image"], ha)
    el = ct.nodes.new("CompositorNodeEllipseMask"); el.inputs["Size"].default_value = (0.95, 0.85)
    bl = ct.nodes.new("CompositorNodeBlur"); sz = bl.inputs["Size"]
    sz.default_value = (220, 220) if hasattr(sz.default_value, "__len__") else 220
    ct.links.new(el.outputs[0], bl.inputs["Image"])
    mr = ct.nodes.new("ShaderNodeMapRange"); mr.inputs["To Min"].default_value = 0.5; mr.inputs["To Max"].default_value = 1.0
    ct.links.new(bl.outputs[0], mr.inputs["Value"])
    vg, vf, va, vb, vo = mix("MULTIPLY"); vf.default_value = 1.0
    ct.links.new(ho, va); ct.links.new(mr.outputs[0], vb); ct.links.new(vo, go.inputs[0])
    sc.compositing_node_group = ct
try: compositor(); print("compositor ok")
except Exception as e:
    print("compositor skipped:", repr(e))
    try: sc.compositing_node_group = None
    except Exception: pass

# ---------------------------------------------------------------- 소리
sc.sequence_editor_create()
seqs = sc.sequence_editor.strips if hasattr(sc.sequence_editor, "strips") else sc.sequence_editor.sequences
def sound(path, ch, t0, keys):
    s = seqs.new_sound(os.path.basename(path), path, ch, F(t0))
    for t, v in keys: s.volume = v; s.keyframe_insert("volume", frame=F(t))
    s.frame_final_end = min(s.frame_final_end, F(T_END))
sound(os.path.join(AUDIO, "AMB", "AMB_Night_Hills_Loop.wav"), 1, 0.0, [(0, 0), (1.5, .55), (T_END - 2, .45), (T_END, 0)])
sound(os.path.join(AUDIO, "AMB", "AMB_Battle_Distant_Loop.wav"), 2, 5.2, [(5.2, 0), (7.0, .7), (17, .5), (31, .25), (TITLE_AT, 0)])
sound(os.path.join(AUDIO, "BGM", "BGM_Title_Remembrance_Loop.wav"), 3, 14.5, [(14.5, 0), (18.0, .55), (T_END - 2.5, .6), (T_END, 0)])

# ---------------------------------------------------------------- 출력
r = sc.render
if PREVIEW:
    os.makedirs(os.path.join(HERE, "preview3d"), exist_ok=True)
    r.image_settings.file_format = "PNG"
    for t in (2.5, 8.0, 13.0, 16.0, 20.0, 26.0, 29.5, 33.0, 36.0, 41.0):
        sc.frame_set(F(t)); r.filepath = os.path.join(HERE, "preview3d", f"t{t:05.1f}.png"); bpy.ops.render.render(write_still=True)
else:
    try: r.image_settings.media_type = "VIDEO"
    except Exception: pass
    r.image_settings.file_format = "FFMPEG"
    r.ffmpeg.format = "MPEG4"; r.ffmpeg.codec = "H264"; r.ffmpeg.constant_rate_factor = "HIGH"
    r.ffmpeg.gopsize = FPS; r.ffmpeg.use_max_b_frames = True; r.ffmpeg.max_b_frames = 0
    r.ffmpeg.audio_codec = "AAC"; r.ffmpeg.audio_bitrate = 192; r.ffmpeg.audio_channels = "STEREO"
    r.filepath = OUT
    bpy.ops.render.render(animation=True)
print("done", "preview" if PREVIEW else OUT)
