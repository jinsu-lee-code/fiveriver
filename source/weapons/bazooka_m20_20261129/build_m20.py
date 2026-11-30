# M20 3.5인치 로켓 발사기(슈퍼 바주카) 1인칭 모델을 처음부터 다시 만든다.
# 2026-11-29 사용자 지시: "이거 두개보고 바주카 다시 만들고 손도 다시 파지하는걸로 fable5.2한테 블랜더에서 만지라고 시켜"
# 참고: C:/sk_assets/capture/bazooka_hands/ref/ref_M20_museum_20261129.webp (박물관 실물, 왼쪽 면)
# 치수: 전체 60 in(1.524 m) · 앞 관 30 in · 뒤 관 30 in · 구경 3.5 in(89 mm) — FM 23-32 / TM 9-297 제원.
#       관 바깥지름 94 mm(구경 89 mm + 알루미늄 벽 2.5 mm). 나머지 부속은 박물관 사진의 비례(관 지름 기준)로 잡았다.
# 좌표: 아래 수치는 모두 Unity 의 발사기 틀(x 오른쪽, y 위, z 앞 — 총구 z=+0.94, 뒤 구멍 z=-0.58, 관 축 x=y=0).
# 실행: blender -b --python build_m20.py -- [--nobake]
import bpy, bmesh, math, json, os, sys
from mathutils import Vector, Matrix

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "out"); os.makedirs(OUT, exist_ok=True)
NOBAKE = "--nobake" in sys.argv
TEX = 2048

PAINT, BLACK, STEEL, BORE = 0, 1, 2, 3
R_OUT, R_IN = 0.047, 0.0445
MUZZLE, BREECH = 0.940, -0.580
SEG = 48

def U(x, y, z):            # Unity 틀 → Blender 틀 (거울상 포함: Blender +X = Unity +X, +Y = Unity +Z, +Z = Unity +Y; FBX 로 나가 Unity 에서 확인함)
    return Vector((x, z, y))

parts = []                 # (bmesh, 이름)

def finish(bm, name, smooth=True):
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    for f in bm.faces: f.smooth = smooth
    parts.append((bm, name))

def lathe(profile, name, segs=SEG):
    """profile: [(z, r, 재질)] 닫힌 고리(마지막 → 처음). 재질은 그 점에서 다음 점으로 가는 띠의 것."""
    bm = bmesh.new(); rings = []
    for z, r, m in profile:
        rings.append([bm.verts.new(U(r * math.cos(2 * math.pi * j / segs), r * math.sin(2 * math.pi * j / segs), z)) for j in range(segs)])
    n = len(profile)
    for i in range(n):
        a, b = rings[i], rings[(i + 1) % n]
        for j in range(segs):
            f = bm.faces.new((a[j], a[(j + 1) % segs], b[(j + 1) % segs], b[j])); f.material_index = profile[i][2]
    finish(bm, name)

def roll(angle):           # 관 축(Unity z) 둘레로 돌리기
    return Matrix.Rotation(math.radians(-angle), 4, Vector((0, 1, 0)))

def box(c, s, bevel, mat, name, ang=0.0, segs=2):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    for v in bm.verts: v.co = Vector((v.co.x * s[0], v.co.y * s[2], v.co.z * s[1])) + U(*c)
    if bevel > 0: bmesh.ops.bevel(bm, geom=list(bm.edges), offset=bevel, segments=segs, affect='EDGES', profile=0.5)
    if ang: bmesh.ops.transform(bm, matrix=roll(ang), verts=bm.verts)
    for f in bm.faces: f.material_index = mat
    finish(bm, name)

def prism(zy, x0, x1, bevel, mat, name, ang=0.0, segs=2):
    """옆모습(z, y) 다각형을 x 방향으로 뽑은 덩어리."""
    bm = bmesh.new()
    f = bm.faces.new([bm.verts.new(U(x0, y, z)) for z, y in zy])
    r = bmesh.ops.extrude_face_region(bm, geom=[f])
    bmesh.ops.translate(bm, verts=[e for e in r["geom"] if isinstance(e, bmesh.types.BMVert)], vec=U(x1 - x0, 0, 0))
    if bevel > 0: bmesh.ops.bevel(bm, geom=list(bm.edges), offset=bevel, segments=segs, affect='EDGES', profile=0.5)
    if ang: bmesh.ops.transform(bm, matrix=roll(ang), verts=bm.verts)
    for f in bm.faces: f.material_index = mat
    finish(bm, name)

def catmull(pts, per=8, closed=False):
    out = []; n = len(pts)
    rng = range(n) if closed else range(n - 1)
    for i in rng:
        p0 = pts[(i - 1) % n] if closed or i > 0 else pts[0]
        p1 = pts[i]; p2 = pts[(i + 1) % n]
        p3 = pts[(i + 2) % n] if closed or i + 2 < n else pts[-1]
        for k in range(per):
            t = k / per
            out.append(tuple(0.5 * ((2 * p1[d]) + (-p0[d] + p2[d]) * t + (2 * p0[d] - 5 * p1[d] + 4 * p2[d] - p3[d]) * t * t + (-p0[d] + 3 * p1[d] - 3 * p2[d] + p3[d]) * t ** 3) for d in range(len(p1))))
    if not closed: out.append(tuple(pts[-1]))
    return out

def sweep_zy(path, section, mat, name, x=0.0, closed=False, ang=0.0):
    """x = 일정한 평면 안의 길(z, y)을 따라 단면 [(옆 x, 길에 수직)]을 민다."""
    bm = bmesh.new(); rings = []; n = len(path)
    for i in range(n):
        a = path[(i - 1) % n] if closed or i > 0 else path[i]
        b = path[(i + 1) % n] if closed or i < n - 1 else path[i]
        t = Vector((b[0] - a[0], b[1] - a[1])).normalized(); nrm = Vector((-t.y, t.x))
        rings.append([bm.verts.new(U(x + sx, path[i][1] + nrm.y * sn, path[i][0] + nrm.x * sn)) for sx, sn in section])
    m = len(section)
    for i in range(n if closed else n - 1):
        a, b = rings[i], rings[(i + 1) % n]
        for j in range(m): bm.faces.new((a[j], a[(j + 1) % m], b[(j + 1) % m], b[j]))
    if not closed:
        bm.faces.new(rings[0]); bm.faces.new(list(reversed(rings[-1])))
    if ang: bmesh.ops.transform(bm, matrix=roll(ang), verts=bm.verts)
    for f in bm.faces: f.material_index = mat
    finish(bm, name)

def circle(r, sides): return [(r * math.cos(2 * math.pi * k / sides), r * math.sin(2 * math.pi * k / sides)) for k in range(sides)]
def strap(w, t, c=0.003):   # 모서리를 딴 납작한 띠 단면 (폭 w = x, 두께 t)
    return [(-w / 2 + c, -t / 2), (w / 2 - c, -t / 2), (w / 2, -t / 2 + c), (w / 2, t / 2 - c), (w / 2 - c, t / 2), (-w / 2 + c, t / 2), (-w / 2, t / 2 - c), (-w / 2, -t / 2 + c)]

def cyl_x(c, r, half, mat, name, sides=16, ang=0.0, bevel=0.002):
    """축이 x 인 원통(옆으로 누운 단추 · 축)."""
    bm = bmesh.new()
    a = [bm.verts.new(U(c[0] - half, c[1] + r * math.sin(2 * math.pi * k / sides), c[2] + r * math.cos(2 * math.pi * k / sides))) for k in range(sides)]
    b = [bm.verts.new(U(c[0] + half, c[1] + r * math.sin(2 * math.pi * k / sides), c[2] + r * math.cos(2 * math.pi * k / sides))) for k in range(sides)]
    for k in range(sides): bm.faces.new((a[k], a[(k + 1) % sides], b[(k + 1) % sides], b[k]))
    fa = bm.faces.new(a); fb = bm.faces.new(list(reversed(b)))
    if bevel > 0: bmesh.ops.bevel(bm, geom=list(fa.edges) + list(fb.edges), offset=bevel, segments=1, affect='EDGES')
    if ang: bmesh.ops.transform(bm, matrix=roll(ang), verts=bm.verts)
    for f in bm.faces: f.material_index = mat
    finish(bm, name)

# ───────────────────────── 1. 관 (앞 관 + 뒤 관, 안쪽 면까지 한 껍질) ─────────────────────────
P = PAINT
JOINT = 0.190                          # 두 동강이 만나는 곳(앞 관 0.75 m · 뒤 관 0.77 m: 실물 30 in + 30 in, 이음 고리 몫)
tube = [
    # 총구 나팔(화염 가리개): 사진에서 지름이 관의 1.5배, 길이 약 4.5 cm
    (MUZZLE, 0.0690, P), (MUZZLE, 0.0715, P), (MUZZLE - 0.004, 0.0715, P), (0.897, 0.0500, P), (0.889, 0.0500, P), (0.887, R_OUT, P),
    # 앞 관: 멜빵 고리 띠
    (0.640, R_OUT, P), (0.639, 0.0492, P), (0.617, 0.0492, P), (0.616, R_OUT, P),
    # 앞 관 뒤 끝의 꽂이 고리 → 이음 고리(뒤 관 쪽, 굵은 테)
    (0.232, R_OUT, P), (0.230, 0.0500, P), (JOINT + 0.012, 0.0500, P), (JOINT + 0.010, 0.0535, P), (JOINT, 0.0535, P),
    (JOINT, 0.0570, P), (JOINT - 0.004, 0.0585, P), (JOINT - 0.018, 0.0585, P), (JOINT - 0.020, 0.0550, P), (JOINT - 0.052, 0.0550, P), (JOINT - 0.056, 0.0585, P), (JOINT - 0.066, 0.0585, P), (JOINT - 0.070, 0.0500, P),
    # 방아쇠 뭉치 · 조준기 받침이 물리는 조임 띠(관보다 3 mm 굵다)
    (0.020, 0.0500, P), (0.018, R_OUT, P),
    # 어깨 받침 뒤 조임 띠
    (-0.196, R_OUT, P), (-0.198, 0.0500, P), (-0.236, 0.0500, P), (-0.238, R_OUT, P),
    # 뒤 멜빵 고리 띠
    (-0.400, R_OUT, P), (-0.401, 0.0492, P), (-0.423, 0.0492, P), (-0.424, R_OUT, P),
    # 접점 걸쇠 받침 띠 → 뒤 보호 고리(둥글게 벌어진 테)
    (-0.462, R_OUT, P), (-0.464, 0.0500, P), (-0.526, 0.0500, P), (-0.530, 0.0520, P), (-0.546, 0.0560, P), (-0.560, 0.0625, P), (-0.572, 0.0660, P), (BREECH, 0.0650, P),
    (BREECH, 0.0600, BORE), (-0.568, 0.0560, BORE), (-0.548, 0.0470, BORE), (-0.530, R_IN, BORE),
    # 안쪽 면(그을린 속)
    (0.880, R_IN, BORE), (0.897, 0.0475, BORE), (MUZZLE - 0.004, 0.0690, BORE),
]
lathe(tube, "Tube")

# ───────────────────────── 2. 이음 고리의 잠금 걸쇠(위) ─────────────────────────
box((0, 0.0655, JOINT - 0.036), (0.022, 0.012, 0.050), 0.003, STEEL, "CouplingLatch")
box((0, 0.0740, JOINT - 0.046), (0.012, 0.008, 0.026), 0.0025, STEEL, "CouplingLatchLever")

# ───────────────────────── 3. 방아쇠 뭉치: 집 · 권총 손잡이 · 방아쇠 · 방아쇠울 ─────────────────────────
# 손잡이 집(관 아래 조임 띠에 묻힌다: 윗면 y = -0.0455 는 띠 벽(0.0445~0.050) 속)
prism([(0.158, -0.0455), (0.158, -0.064), (0.150, -0.072), (0.058, -0.072), (0.050, -0.064), (0.050, -0.0455)], -0.018, 0.018, 0.003, PAINT, "GripHousing")   # (밑면 -0.078 → -0.072: 방아쇠 검지가 집 밑을 지나갈 틈)
# 권총 손잡이(검은 베이클라이트, 발전기(마그네토)가 든 굵은 손잡이): 뒤로 11° 누움
GRIP_TOP, GRIP_BOT = -0.070, -0.196   # (손이 실물의 1.2배로 그려지므로 손잡이 길이도 1 cm 넉넉히)
grip = [(0.130, GRIP_TOP), (0.127, -0.100), (0.119, -0.145), (0.109, GRIP_BOT), (0.056, GRIP_BOT), (0.059, -0.155), (0.066, -0.112), (0.068, -0.092), (0.072, GRIP_TOP)]
prism(grip, -0.0165, 0.0165, 0.0065, BLACK, "TriggerGrip", segs=3)
box((0, GRIP_BOT - 0.003, 0.084), (0.030, 0.008, 0.050), 0.003, PAINT, "GripButt")
# 방아쇠(손잡이 앞, 집 아래)
TRIG_Z, TRIG_Y = 0.146, -0.092
sweep_zy(catmull([(0.146, -0.070), (0.142, -0.081), (TRIG_Z - 0.004, TRIG_Y), (0.142, -0.104), (0.147, -0.114)], 4), strap(0.010, 0.006, 0.0015), STEEL, "Trigger")
# 방아쇠울: 이음 고리 밑에서 내려와 손잡이 밑동으로 돌아가는 굵은 띠 — 앞 손(왼손)이 이 앞 기둥을 쥔다
BAR_Z = 0.205                          # 앞 기둥의 가운데(앞뒤)
guard_path = catmull([(BAR_Z + 0.002, -0.054), (BAR_Z, -0.080), (BAR_Z, -0.130), (BAR_Z - 0.002, -0.178), (BAR_Z - 0.018, -0.198), (BAR_Z - 0.045, -0.204), (0.112, -0.202), (0.098, -0.200)], 6)
# (2026-11-29 검수 반영: 앞 기둥은 앞 손이 쥐는 자리라 단면을 26 x 10 → 28 x 16 mm 로 둥글게 — 10 mm 띠는 손가락이 감아 닫히지 못하고
#  가운데 마디가 띠 뒤로 2~3 cm 삐져나와 "걸고만 있는" 손으로 보였다. 밑으로 돌아가는 띠는 그대로 얇다.)
sweep_zy(guard_path[:21], strap(0.028, 0.016, 0.0055), PAINT, "TriggerGuardBar")
sweep_zy(guard_path[18:], strap(0.026, 0.010), PAINT, "TriggerGuard")
box((0, -0.0545, BAR_Z + 0.001), (0.030, 0.012, 0.020), 0.003, PAINT, "GuardLug")

# ───────────────────────── 4. 전기 뭉치(손잡이 뒤의 둥근 단추 집) · 안전 스위치 ─────────────────────────
prism([(0.046, -0.0455), (0.046, -0.072), (0.018, -0.072), (0.018, -0.0455)], -0.016, 0.016, 0.003, PAINT, "SwitchBox")
cyl_x((0, -0.074, 0.032), 0.019, 0.021, PAINT, "SwitchDrum", sides=16)
cyl_x((-0.024, -0.074, 0.032), 0.008, 0.004, STEEL, "SafetyKnob", sides=10, bevel=0.001)
box((-0.029, -0.074, 0.032), (0.004, 0.024, 0.007), 0.0015, STEEL, "SafetyLever")

# ───────────────────────── 5. 어깨 받침(관 모양 고리: 앞 조임 띠에서 내려와 뒤 조임 띠로 휘어 올라간다) ─────────────────────────
stock = catmull([(0.006, -0.050), (0.000, -0.085), (-0.012, -0.130), (-0.040, -0.164), (-0.085, -0.176), (-0.135, -0.166), (-0.175, -0.135), (-0.200, -0.092), (-0.212, -0.050)], 6)
sweep_zy(stock, circle(0.0105, 10), PAINT, "Stock")
box((0, -0.0500, 0.004), (0.030, 0.012, 0.026), 0.003, PAINT, "StockLugFront")
box((0, -0.0500, -0.214), (0.030, 0.012, 0.026), 0.003, PAINT, "StockLugRear")
# 가로 버팀(받침 고리와 관 사이의 짧은 기둥)
sweep_zy([(-0.100, -0.172), (-0.104, -0.110), (-0.106, -0.048)], circle(0.007, 8), PAINT, "StockBrace")

# ───────────────────────── 6. 조준기 받침(왼쪽 옆의 네모 뭉치) + 반사 조준기 ─────────────────────────
# ang = -90: 아래(-y)에 붙는 모양을 왼쪽(-x)으로 돌려 붙인다(방향은 아래 검사에서 확인)
SIGHT_Z = 0.088
prism([(SIGHT_Z + 0.034, -0.0455), (SIGHT_Z + 0.034, -0.074), (SIGHT_Z + 0.028, -0.080), (SIGHT_Z - 0.028, -0.080), (SIGHT_Z - 0.034, -0.074), (SIGHT_Z - 0.034, -0.0455)], -0.030, 0.034, 0.004, PAINT, "SightBracket", ang=-90)
# (반사 조준기의 팔 · 렌즈 틀은 만들지 않는다: 박물관 실물에도 받침만 남아 있고, 2026-11-16 사용자 지시 "바주카의 가늠자는 필요없다")
SIGHT_X, SIGHT_Y = -0.0900, 0.0520

# ───────────────────────── 7. 뒤 접점 걸쇠(위) · 전선관 · 멜빵 고리 ─────────────────────────
prism([(-0.468, -0.0455), (-0.468, -0.066), (-0.474, -0.072), (-0.516, -0.072), (-0.522, -0.066), (-0.522, -0.0455)], -0.015, 0.015, 0.003, PAINT, "ContactorBox", ang=180)
box((0, 0.079, -0.492), (0.010, 0.016, 0.044), 0.003, STEEL, "ContactorLever")
# 전선관: 전기 뭉치에서 관의 왼쪽 아래를 따라 접점 걸쇠까지
a = math.radians(215); cr = R_OUT + 0.0045
sweep_zy([(0.020, 0.0), (-0.462, 0.0)], circle(0.0042, 6), PAINT, "Conduit")   # (칠한 관: 맨 쇠로 두면 달빛에 흰 줄로 뜬다)
bmc = parts[-1][0]; bmesh.ops.translate(bmc, verts=bmc.verts, vec=U(cr * math.cos(a), cr * math.sin(a), 0))
def swivel(z, name):
    box((0, -0.0500, z), (0.014, 0.010, 0.016), 0.002, STEEL, name + "Lug")
    bm = bmesh.new()
    R, r, M, N = 0.011, 0.0022, 12, 6     # 고리는 작은 도넛
    vs = [[bm.verts.new(U((R + r * math.cos(2 * math.pi * q / N)) * math.cos(2 * math.pi * p / M), -0.064 + (R + r * math.cos(2 * math.pi * q / N)) * math.sin(2 * math.pi * p / M), z + r * math.sin(2 * math.pi * q / N))) for q in range(N)] for p in range(M)]
    for p in range(M):
        for q in range(N): bm.faces.new((vs[p][q], vs[(p + 1) % M][q], vs[(p + 1) % M][(q + 1) % N], vs[p][(q + 1) % N]))
    for f in bm.faces: f.material_index = STEEL
    finish(bm, name + "Ring")
swivel(0.628, "SwivelFront"); swivel(-0.412, "SwivelRear")

# ───────────────────────── 한 메시로 ─────────────────────────
for o in list(bpy.data.objects): bpy.data.objects.remove(o, do_unlink=True)
mesh = bpy.data.meshes.new("SM_WP_Bazooka_M20"); allbm = bmesh.new()
for bm, name in parts:
    tmp = bpy.data.meshes.new("tmp"); bm.to_mesh(tmp); allbm.from_mesh(tmp); bpy.data.meshes.remove(tmp); bm.free()
bmesh.ops.triangulate(allbm, faces=[f for f in allbm.faces if len(f.verts) > 4])
allbm.to_mesh(mesh); tri = sum(len(f.verts) - 2 for f in allbm.faces); allbm.free()
obj = bpy.data.objects.new("SM_WP_Bazooka_M20", mesh); bpy.context.scene.collection.objects.link(obj)
bpy.context.view_layer.objects.active = obj; obj.select_set(True)
mesh.set_sharp_from_angle(angle=math.radians(38))
print("M20 triangles", tri, "verts", len(mesh.vertices))

# 재질(굽기용 절차 재질 4개 → 구운 뒤 Unity 에서는 재질 1개 · 텍스처 3장)
def build_mat(name, kind):
    m = bpy.data.materials.new(name); m.use_nodes = True; nt = m.node_tree; nt.nodes.clear()
    N = nt.nodes.new; L = nt.links.new
    tc = N("ShaderNodeTexCoord")
    def noise(scale, detail=4.0, rough=0.55):
        n = N("ShaderNodeTexNoise"); n.inputs["Scale"].default_value = scale; n.inputs["Detail"].default_value = detail; n.inputs["Roughness"].default_value = rough
        L(tc.outputs["Object"], n.inputs["Vector"]); return n.outputs[0]
    def ramp(sock, lo, hi):
        r = N("ShaderNodeMapRange"); r.inputs["From Min"].default_value = lo; r.inputs["From Max"].default_value = hi; r.clamp = True; L(sock, r.inputs["Value"]); return r.outputs["Result"]
    def math2(op, a, b):
        n = N("ShaderNodeMath"); n.operation = op
        for i, v in enumerate((a, b)):
            if isinstance(v, (int, float)): n.inputs[i].default_value = v
            else: L(v, n.inputs[i])
        return n.outputs[0]
    def mixc(f, c1, c2):
        n = N("ShaderNodeMix"); n.data_type = 'RGBA'
        if isinstance(f, (int, float)): n.inputs["Factor"].default_value = f
        else: L(f, n.inputs["Factor"])
        for key, v in (("A", c1), ("B", c2)):
            sock = [s for s in n.inputs if s.name == key and s.type == 'RGBA'][0]
            if isinstance(v, tuple): sock.default_value = v
            else: L(v, sock)
        return [s for s in n.outputs if s.type == 'RGBA'][0]
    def val(v):
        n = N("ShaderNodeValue"); n.outputs[0].default_value = v; return n.outputs[0]
    big = noise(4.0, 3.0); fine = noise(180.0, 2.0); mid = noise(22.0, 5.0, 0.6)
    if kind == PAINT:
        # 올리브 드랩 칠 — 2026-11-29 검수 반영: 밤 장면에서 밝은 민트 회색으로 떠 보였다 → 어둡고 갈색 기가 도는 녹색(OD)으로 명도를 낮추고,
        # 표면이 새것처럼 깨끗하다는 지적에 닳아 바랜 얼룩 · 아래로 흐른 때 · 흙먼지 · 길이 방향 긁힘 · 모서리와 군데군데 벗겨진 칠을 절차 무늬로 넣었다.
        # 벗겨진 자리는 번쩍이는 흰 점이 되지 않게 어두운 산화 알루미늄 색 · 거친 면으로(전선관 · 레일의 흰 얼룩 하이라이트가 이것이었다).
        col = mixc(ramp(big, 0.35, 0.7), (0.030, 0.032, 0.014, 1), (0.050, 0.050, 0.022, 1))
        worn = math2('MULTIPLY', ramp(noise(2.6, 3.0), 0.52, 0.74), ramp(noise(28.0, 4.0, 0.6), 0.35, 0.70))               # 닳아 바랜 넓은 얼룩
        col = mixc(math2('MULTIPLY', worn, 0.55), col, (0.074, 0.070, 0.040, 1))
        mpd = N("ShaderNodeMapping"); mpd.inputs["Scale"].default_value = (55.0, 55.0, 3.5); L(tc.outputs["Object"], mpd.inputs["Vector"])
        dn = N("ShaderNodeTexNoise"); dn.inputs["Scale"].default_value = 1.0; dn.inputs["Detail"].default_value = 4.0; L(mpd.outputs["Vector"], dn.inputs["Vector"])
        drip = math2('MULTIPLY', ramp(dn.outputs[0], 0.56, 0.72), ramp(noise(5.0, 2.0), 0.40, 0.62))                          # 아래로 흐른 때
        col = mixc(math2('MULTIPLY', drip, 0.60), col, (0.014, 0.012, 0.008, 1))
        dust = math2('MULTIPLY', ramp(mid, 0.50, 0.85), 0.50)
        col = mixc(dust, col, (0.085, 0.072, 0.046, 1))                                                                   # 흙먼지
        mp = N("ShaderNodeMapping"); mp.inputs["Scale"].default_value = (260.0, 5.0, 260.0); L(tc.outputs["Object"], mp.inputs["Vector"])
        sn = N("ShaderNodeTexNoise"); sn.inputs["Scale"].default_value = 1.0; sn.inputs["Detail"].default_value = 3.0; L(mp.outputs["Vector"], sn.inputs["Vector"])
        scratch = math2('MULTIPLY', ramp(sn.outputs[0], 0.64, 0.69), ramp(noise(6.0, 2.0), 0.42, 0.62))
        col = mixc(math2('MULTIPLY', scratch, 0.60), col, (0.115, 0.115, 0.085, 1))
        geo = N("ShaderNodeNewGeometry"); edge = math2('MULTIPLY', math2('MULTIPLY', ramp(geo.outputs["Pointiness"], 0.62, 0.72), ramp(noise(70.0, 4.0, 0.7), 0.52, 0.68)), 0.6)
        chip = math2('MAXIMUM', math2('MULTIPLY', ramp(noise(48.0, 6.0, 0.7), 0.66, 0.71), ramp(noise(8.0, 2.0), 0.46, 0.60)), edge)
        col = mixc(chip, col, (0.125, 0.122, 0.112, 1))
        metal = math2('MULTIPLY', chip, 0.55)
        rough = math2('ADD', math2('ADD', 0.72, math2('MULTIPLY', mid, 0.12)), math2('ADD', math2('MULTIPLY', dust, 0.20), math2('MULTIPLY', chip, -0.08)))
        height = math2('SUBTRACT', math2('SUBTRACT', math2('MULTIPLY', fine, 0.12), math2('MULTIPLY', chip, 0.5)), math2('MULTIPLY', scratch, 0.3))
    elif kind == BLACK:
        col = mixc(ramp(mid, 0.3, 0.8), (0.016, 0.016, 0.017, 1), (0.030, 0.029, 0.028, 1))
        metal = val(0.0); rough = math2('ADD', 0.46, math2('MULTIPLY', mid, 0.12))
        w = N("ShaderNodeTexWave"); w.wave_type = 'BANDS'; w.bands_direction = 'Z'; w.inputs["Scale"].default_value = 62.0; L(tc.outputs["Object"], w.inputs["Vector"])   # 가로 홈
        height = math2('ADD', math2('MULTIPLY', w.outputs[1], 0.9), math2('MULTIPLY', fine, 0.08))
    elif kind == STEEL:
        col = mixc(ramp(mid, 0.3, 0.8), (0.050, 0.050, 0.054, 1), (0.085, 0.083, 0.080, 1))
        metal = val(1.0); rough = math2('ADD', 0.40, math2('MULTIPLY', mid, 0.18)); height = math2('MULTIPLY', fine, 0.12)
    else:
        col = mixc(ramp(mid, 0.3, 0.8), (0.020, 0.020, 0.019, 1), (0.050, 0.047, 0.042, 1))
        metal = val(0.5); rough = math2('ADD', 0.62, math2('MULTIPLY', mid, 0.15)); height = math2('MULTIPLY', fine, 0.10)
    em = N("ShaderNodeEmission"); bsdf = N("ShaderNodeBsdfPrincipled"); bump = N("ShaderNodeBump"); out = N("ShaderNodeOutputMaterial")
    bump.inputs["Strength"].default_value = 0.35; bump.inputs["Distance"].default_value = 0.0006
    L(height, bump.inputs["Height"]); L(bump.outputs["Normal"], bsdf.inputs["Normal"]); L(col, bsdf.inputs["Base Color"]); L(rough, bsdf.inputs["Roughness"])
    img = N("ShaderNodeTexImage"); img.name = "BAKE"; nt.nodes.active = img
    return m, dict(color=col, rough=rough, metal=metal, em=em, bsdf=bsdf, out=out, img=img, nt=nt)
mats = [build_mat(n, k) for n, k in (("OD_Paint", PAINT), ("Black_Grip", BLACK), ("Steel", STEEL), ("Bore", BORE))]
for m, _ in mats: mesh.materials.append(m)

# UV: 각도 기준 자동 펼침(무늬는 3차원 절차 무늬를 굽는 것이라 이음새가 보이지 않는다)
bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT')
bpy.ops.uv.smart_project(angle_limit=math.radians(66), island_margin=0.004, area_weight=0.0, correct_aspect=True, scale_to_bounds=False)
bpy.ops.object.mode_set(mode='OBJECT')
# 관 속(어두워서 거의 안 보임)은 텍스처 넓이를 1/3 로 줄이고 다시 채워, 겉면의 화소 밀도를 올린다
uvl = mesh.uv_layers.active.data
for poly in mesh.polygons:
    if poly.material_index == BORE:
        for li in poly.loop_indices: uvl[li].uv = (uvl[li].uv - Vector((0.5, 0.5))) * 0.33 + Vector((0.5, 0.5))
bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT'); bpy.ops.uv.select_all(action='SELECT')
bpy.ops.uv.pack_islands(rotate=True, margin=0.003)
bpy.ops.object.mode_set(mode='OBJECT')

if not NOBAKE:
    sc = bpy.context.scene; sc.render.engine = 'CYCLES'; sc.cycles.device = 'CPU'; sc.cycles.samples = 4; sc.render.bake.margin = 8
    sc.cycles.use_denoising = False
    def bake(kind, fname, key=None, samples=4, colorspace='sRGB'):
        image = bpy.data.images.new(fname, TEX, TEX, alpha=False, float_buffer=False); image.colorspace_settings.name = colorspace
        for m, d in mats:
            d["img"].image = image; d["nt"].nodes.active = d["img"]
            for l in list(d["out"].inputs["Surface"].links): d["nt"].links.remove(l)
            for l in list(d["em"].inputs["Color"].links): d["nt"].links.remove(l)
            if key: d["nt"].links.new(d[key], d["em"].inputs["Color"]); d["nt"].links.new(d["em"].outputs[0], d["out"].inputs["Surface"])
            else: d["nt"].links.new(d["bsdf"].outputs[0], d["out"].inputs["Surface"])
        sc.cycles.samples = samples
        bpy.ops.object.bake(type=kind)
        image.filepath_raw = os.path.join(OUT, fname + ".png"); image.file_format = 'PNG'; image.save()
        print("baked", fname)
    bake('EMIT', "bake_color", "color")
    bake('EMIT', "bake_rough", "rough", colorspace='Non-Color')
    bake('EMIT', "bake_metal", "metal", colorspace='Non-Color')
    bake('NORMAL', "bake_normal", None, colorspace='Non-Color')
    bake('AO', "bake_ao", None, samples=48, colorspace='Non-Color')

# 미리보기(옆 · 앞 · 위) — 형상 확인용
def preview():
    sc = bpy.context.scene; sc.render.engine = 'BLENDER_WORKBENCH'
    sc.display.shading.light = 'STUDIO'; sc.display.shading.color_type = 'MATERIAL'; sc.display.shading.show_cavity = True
    cols = [(0.20, 0.22, 0.12, 1), (0.03, 0.03, 0.03, 1), (0.12, 0.12, 0.13, 1), (0.05, 0.05, 0.05, 1)]
    for (m, _), c in zip(mats, cols): m.diffuse_color = c
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam")); sc.collection.objects.link(cam); sc.camera = cam; cam.data.type = 'ORTHO'
    sc.render.resolution_x = 2000; sc.render.resolution_y = 700
    views = dict(left=(Vector((-3, 0.18, -0.03)), 1.62), right=(Vector((3, 0.18, -0.03)), 1.62), top=(Vector((0, 0.18, 3)), 1.62), under=(Vector((0, 0.18, -3)), 1.62),
                 gripL=(Vector((-3, 0.10, -0.08)), 0.50), gripQ=(Vector((-1.6, 2.2, 0.6)), 0.60), front=(Vector((-0.5, 3, 0.3)), 0.45), rear=(Vector((-0.6, -3, 0.3)), 0.45))
    for k, (pos, scale) in views.items():
        target = Vector((0, pos.y if abs(pos.x) > 2.5 or abs(pos.z) > 2.5 else -0.1, -0.03 if k not in ("gripL", "gripQ") else -0.08))
        if k == "gripQ": target = Vector((0, 0.10, -0.08))
        if k in ("front", "rear"): target = Vector((0, 0.18, -0.03))
        cam.location = pos; cam.data.ortho_scale = scale
        d = target - pos; cam.rotation_euler = d.to_track_quat('-Z', 'Y' if abs(pos.z) < 2.5 else 'X').to_euler()
        sc.render.resolution_y = 700 if scale > 1 else 1300; sc.render.resolution_x = 2000 if scale > 1 else 1500
        sc.render.filepath = os.path.join(OUT, "preview_" + k + ".png"); bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(cam, do_unlink=True)
if "--preview" in sys.argv: preview()

# 내보내기: 재질 칸은 하나로(Unity 재질 1개)
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(HERE, "SM_WP_Bazooka_M20_20261129.blend"))
single = bpy.data.materials.new("M_WP_Bazooka_M20")
mesh.materials.clear(); mesh.materials.append(single)
for p in mesh.polygons: p.material_index = 0
bpy.ops.object.select_all(action='DESELECT'); obj.select_set(True)
bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, "SM_WP_Bazooka_M20_20261129.fbx"), use_selection=True, object_types={'MESH'}, apply_unit_scale=True,
                         apply_scale_options='FBX_SCALE_UNITS', axis_forward='-Z', axis_up='Y', bake_space_transform=True, mesh_smooth_type='OFF', use_tspace=False, add_leaf_bones=False)
# Unity 쪽이 맞출 부속 위치(발사기 틀, m)
markers = dict(muzzle=[0, 0, MUZZLE], rearMouth=[0, 0, BREECH], triggerPoint=[0, TRIG_Y, TRIG_Z - 0.001], sightRear=[SIGHT_X, SIGHT_Y, SIGHT_Z], sightFront=[SIGHT_X, SIGHT_Y, SIGHT_Z + 0.30],
               guardBar=[0, -0.125, BAR_Z], gripCentre=[0, -0.130, 0.092], gripTop=GRIP_TOP, gripBottom=GRIP_BOT, tubeRadius=R_OUT, boreRadius=R_IN, triangles=tri)
json.dump(markers, open(os.path.join(OUT, "markers.json"), "w"), indent=1)
print("DONE", markers)
