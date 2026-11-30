# python human_hands_20261129.py <mesh dir> <texture dir> [preview dir]
#
# 2026-11-29 (사용자 지시 "손도 너무크고 사람손이라고 느껴지는 요소가 적은거 같으니까 고치고")
# 바주카 1인칭 팔(Tripo)의 손이 매끈한 분홍 마네킹으로 보였다: 마디 주름 · 손톱 · 피부색 변화 · 때가 하나도 없었다.
# 메시 · UV · 뼈는 그대로 두고 텍스처 세 장에 사람 손의 단서를 그려 넣는다(절차 생성, 손 그림 자료 없음):
#   - 손가락 마디(등 쪽) 가로 주름, 손바닥 쪽 굽힘 주름, 주먹 마디(MCP) 볼록함과 붉은 기
#   - 손톱(판 · 반달 · 끝의 흰 띠와 낀 때 · 둘레 홈, 윤기)
#   - 손등 힘줄과 핏줄, 손바닥 큰 손금
#   - 햇볕에 탄 피부색과 낮은 주파수 얼룩, 손끝 · 마디의 붉은 기, 주름 속 어두움
#   - 전선 병사의 때: 주름과 손톱 둘레에 낀 흙, 손가락 옆면 · 손등 · 팔뚝의 얼룩
#   - 매끈함: 피부 0.3 안팎(마디 · 때는 더 거칠게, 손톱은 0.55)
# 모든 무늬는 텍셀의 3차원 자리(바인드 자세)와 뼈에서 계산한다 — UV 섬 경계에서 끊기지 않는다(11-27 검수에서 UV 공간 무늬가
# 섬마다 끊겨 네모로 보였다).
# 입력: <mesh dir>/mesh_Left.json · mesh_Right.json (Unity 에서 내보낸 메시: v, n, uv, bi, bwt, tri, joint, tips, bones)
#       <texture dir>/T_CH_ROK_Arms_Tripo_{BaseColor,Normal,MetallicSmoothness,SkinMask}.png
# 출력: <texture dir>/T_CH_ROK_Arms_Tripo_{BaseColor,Normal,MetallicSmoothness,SkinMask}_Human.png (원본은 그대로 둔다)
import sys, os, json
import numpy as np
from PIL import Image
Image.MAX_IMAGE_PIXELS = None

mesh_dir, tex_dir = sys.argv[1], sys.argv[2]
preview = sys.argv[3] if len(sys.argv) > 3 else None
R = 4096

# ---- 수치 (m 는 메시 단위 = 팔 배율 전, 손바닥 폭 8.8 cm) ----
TONE = np.array([0.69, 0.68, 0.62])     # 전체 피부색(선형)에 곱함: 탄 피부(덜 밝고 덜 분홍)
RED_KNUCKLE, RED_PAD = 0.16, 0.05       # 마디 · 손끝의 붉은 기
CREASE_DARK = 0.55                      # 주름 속 어두움(깊이 1 일 때 곱 = 1 - 이 값)
CREASE_DEPTH = 0.00030                  # 마디 주름 깊이(m)
KNUCKLE_HEIGHT = 0.0011                 # 주먹 마디 볼록함(m)
TENDON_HEIGHT = 0.0006
NAIL_FROM, NAIL_TO = 0.36, 0.97         # 끝 마디 뼈(관절→끝 표식) 위의 손톱 구간
NAIL_HALF_ANGLE = 1.02                  # 손톱 반폭(등 가운데에서 rad)
NAIL_COLOR = np.array([0.27, 0.155, 0.10])   # 손톱 판(선형): 살빛이 비치는 옅은 색
DIRT_COLOR = np.array([0.050, 0.038, 0.026])  # 흙 · 때(선형)
DIRT_AMOUNT = 0.60
SMOOTH_SKIN, SMOOTH_NAIL, SMOOTH_DIRT = 0.31, 0.44, 0.14
FOREARM_MATCH = 0.85                    # 팔뚝 색조를 손등에 맞추는 정도
FOREARM_TAN = 1.0                       # 팔뚝 밝기(탄 피부)
NORMAL_GAIN = 1.0

def smooth(a, b, x):
    u = np.clip((x - a) / (b - a + 1e-12), 0, 1); return u * u * (3 - 2 * u)

def norm(v):
    return v / (np.linalg.norm(v, axis=-1, keepdims=True) + 1e-12)

def hash3(ix, iy, iz, seed):
    h = (ix * 374761393 + iy * 668265263 + iz * 2147483647 + seed * 974711) & 0xFFFFFFFF
    h = ((h ^ (h >> 13)) * 1274126177) & 0xFFFFFFFF
    return ((h ^ (h >> 16)) & 0xFFFF) / 65535.0

def vnoise(P, scale, seed):
    """3차원 값 잡음(0~1), scale = 1 m 당 격자 수"""
    q = P * scale; i = np.floor(q).astype(np.int64); f = q - i; f = f * f * (3 - 2 * f)
    out = 0
    for dx in (0, 1):
        for dy in (0, 1):
            for dz in (0, 1):
                w = (f[:, 0] if dx else 1 - f[:, 0]) * (f[:, 1] if dy else 1 - f[:, 1]) * (f[:, 2] if dz else 1 - f[:, 2])
                out = out + w * hash3(i[:, 0] + dx, i[:, 1] + dy, i[:, 2] + dz, seed)
    return out

def fbm(P, scale, seed, octaves=4):
    a, s, tot, out = 1.0, scale, 0.0, 0
    for o in range(octaves):
        out = out + a * vnoise(P, s, seed + o * 17); tot += a; a *= 0.5; s *= 2.03
    return out / tot

def srgb2lin(c): return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)
def lin2srgb(c): c = np.clip(c, 0, 1); return np.where(c <= 0.0031308, c * 12.92, 1.055 * c ** (1 / 2.4) - 0.055)

base_im = Image.open(os.path.join(tex_dir, 'T_CH_ROK_Arms_Tripo_BaseColor.png')).convert('RGBA')
base = np.asarray(base_im, np.float32) / 255.0
normal = np.asarray(Image.open(os.path.join(tex_dir, 'T_CH_ROK_Arms_Tripo_Normal.png')).convert('RGB'), np.float32) / 255.0
ms_im = Image.open(os.path.join(tex_dir, 'T_CH_ROK_Arms_Tripo_MetallicSmoothness.png')).convert('RGBA')
ms = np.asarray(ms_im.resize((R, R), Image.BILINEAR), np.float32) / 255.0
skinmask = np.asarray(Image.open(os.path.join(tex_dir, 'T_CH_ROK_Arms_Tripo_SkinMask.png')).convert('L'), np.float32) / 255.0
assert base.shape[0] == R and normal.shape[0] == R and skinmask.shape[0] == R

lin = srgb2lin(base[..., :3])
nrm = normal * 2 - 1
smoothness = ms[..., 3].copy()
height = np.zeros((R, R), np.float32)       # 그려 넣는 높이(m)
mpp = np.ones((R, R), np.float32)           # 텍셀 하나의 길이(m)
covered = np.zeros((R, R), bool)
painted = np.zeros((R, R), bool)
dbg = np.zeros((R, R, 3), np.float32)
nailmap = np.zeros((R, R), np.float32)

def rasterize(UV, T, attrs, margin):
    """UV 삼각형이 덮는 텍셀마다 꼭짓점 값을 보간. margin(텍셀)만큼 삼각형 밖까지(섬 가장자리 번짐용)."""
    out_idx = []; out_val = []
    P = UV * R
    for ti in range(len(T)):
        a, b, c = T[ti]
        p0, p1, p2 = P[a], P[b], P[c]
        x0 = int(np.floor(min(p0[0], p1[0], p2[0]) - margin)); x1 = int(np.ceil(max(p0[0], p1[0], p2[0]) + margin))
        y0 = int(np.floor(min(p0[1], p1[1], p2[1]) - margin)); y1 = int(np.ceil(max(p0[1], p1[1], p2[1]) + margin))
        if x1 <= x0 or y1 <= y0: continue
        d = (p1[1] - p2[1]) * (p0[0] - p2[0]) + (p2[0] - p1[0]) * (p0[1] - p2[1])
        if abs(d) < 1e-9: continue
        xs, ys = np.meshgrid(np.arange(x0, x1) + 0.5, np.arange(y0, y1) + 0.5)
        w0 = ((p1[1] - p2[1]) * (xs - p2[0]) + (p2[0] - p1[0]) * (ys - p2[1])) / d
        w1 = ((p2[1] - p0[1]) * (xs - p2[0]) + (p0[0] - p2[0]) * (ys - p2[1])) / d
        w2 = 1 - w0 - w1
        # 가장자리까지의 거리(텍셀)로 여유를 준다
        e = np.sqrt(abs(d))
        tol = margin / max(e, 1e-6) * 1.5
        m = (w0 >= -tol) & (w1 >= -tol) & (w2 >= -tol)
        if not m.any(): continue
        strict = (w0 >= 0) & (w1 >= 0) & (w2 >= 0)
        W = np.stack([w0[m], w1[m], w2[m]], 1)
        vals = W @ attrs[[a, b, c]]
        out_idx.append(np.stack([ys[m].astype(int), xs[m].astype(int), strict[m].astype(int)], 1)); out_val.append(vals)
    return np.concatenate(out_idx), np.concatenate(out_val)

FINGERS = ['Thumb', 'Index', 'Middle', 'Ring', 'Pinky']

for side in ('Left', 'Right'):
    d = json.load(open(os.path.join(mesh_dir, f'mesh_{side}.json'), encoding='utf-8'))
    V = np.array(d['v']).reshape(-1, 3); N = np.array(d['n']).reshape(-1, 3)
    UV = np.array(d['uv']).reshape(-1, 2) % 1.0
    T = np.array(d['tri'], int).reshape(-1, 3)
    J = np.array(d['joint']).reshape(-1, 3); bones = d['bones']; tips = d['tips']
    bi = np.array(d['bi'], int).reshape(-1, 4); bw = np.array(d['bwt']).reshape(-1, 4)
    def joint(n): return J[bones.index(f'mixamorig:{side}{n}')]
    hand = joint('Hand'); fore = joint('ForeArm')
    ch = {f: [joint(f'Hand{f}1'), joint(f'Hand{f}2'), joint(f'Hand{f}3'), np.array(tips[f'mixamorig:{side}Hand{f}3'])] for f in FINGERS}
    palm_n = norm(np.cross(ch['Index'][0] - hand, ch['Pinky'][0] - hand)) * (1 if side == 'Left' else -1)   # 손바닥 밖으로
    dorsal = -palm_n
    hand_len = np.linalg.norm(ch['Middle'][0] - hand)
    # 손 · 손가락 가중치(팔뚝과 가르는 데 씀)
    is_hand_bone = np.array([('Hand' in b) for b in bones])
    hw = (bw * is_hand_bone[bi]).sum(1)

    attrs = np.concatenate([V, N, hw[:, None]], 1)
    idx, val = rasterize(UV, T, attrs, 3.0)
    # 엄격히 덮는 텍셀 먼저, 가장자리 번짐은 빈 곳에만
    order = np.argsort(-idx[:, 2], kind='stable'); idx = idx[order]; val = val[order]
    yy = R - 1 - idx[:, 0]; xx = idx[:, 1]
    ok = (yy >= 0) & (yy < R) & (xx >= 0) & (xx < R)
    yy, xx, val, strict = yy[ok], xx[ok], val[ok], idx[ok, 2]
    flat = yy * R + xx
    _, first = np.unique(flat, return_index=True)
    yy, xx, val, strict = yy[first], xx[first], val[first], strict[first]
    free = strict.astype(bool) | ~covered[yy, xx]
    yy, xx, val, strict = yy[free], xx[free], val[free], strict[free]
    covered[yy[strict > 0], xx[strict > 0]] = True
    P = val[:, :3]; Nn = norm(val[:, 3:6]); HW = val[:, 6]
    skin = skinmask[yy, xx] > 0.5
    yy, xx, P, Nn, HW = yy[skin], xx[skin], P[skin], Nn[skin], HW[skin]
    n = len(yy); print(side, 'skin texels', n)

    # 텍셀 크기(m): 같은 섬 안 이웃 텍셀과의 3차원 거리
    posmap = np.full((R, R, 3), np.nan, np.float32); posmap[yy, xx] = P
    dx = np.linalg.norm(posmap[:, 2:] - posmap[:, :-2], axis=2) / 2; dy = np.linalg.norm(posmap[2:] - posmap[:-2], axis=2) / 2
    mx = np.full((R, R), np.nan, np.float32); mx[:, 1:-1] = dx; my = np.full((R, R), np.nan, np.float32); my[1:-1] = dy
    m_here = np.nanmean(np.stack([mx[yy, xx], my[yy, xx]]), 0)
    med = np.nanmedian(m_here); m_here = np.where(np.isfinite(m_here) & (m_here > med * 0.25) & (m_here < med * 4), m_here, med)
    print('  texel size mm median', med * 1000)
    mpp[yy, xx] = m_here

    h = np.zeros(n); dark = np.zeros(n); red = np.zeros(n); nail = np.zeros(n); nail_tip = np.zeros(n); lunula = np.zeros(n)
    dirt_bias = np.zeros(n); vein = np.zeros(n)
    back = smooth(0.0, 0.5, Nn @ dorsal)      # 손등 쪽
    palmar = smooth(0.0, 0.5, Nn @ palm_n)

    # ---- 손가락: 가장 가까운 마디 뼈 ----
    best = np.full(n, 1e9); seg_f = np.full(n, -1); seg_k = np.zeros(n, int); seg_t = np.zeros(n); seg_r = np.zeros(n)
    seg_theta = np.zeros(n); seg_a = np.zeros(n); seg_len = np.ones(n)
    for fi, f in enumerate(FINGERS):
        j = ch[f]
        # 등 방향: 손가락은 손등, 엄지는 굽는 쪽(집게손가락 가운데 마디)의 반대
        for k in range(3):
            a, b = j[k], j[k + 1]; ab = b - a; L = np.linalg.norm(ab); u = ab / L
            if f == 'Thumb':
                toward = ch['Index'][1] - a; toward = toward - (toward @ u) * u; dn = -norm(toward)
            else:
                dn = norm(dorsal - (dorsal @ u) * u)
            side_v = np.cross(u, dn)
            rel = P - a; t = rel @ u
            tc = np.clip(t, 0, L * (1.25 if k == 2 else 1.0))
            radial = rel - np.outer(tc, u); dist = np.linalg.norm(radial, axis=1)
            # 엄지 첫 뼈(손허리뼈)는 손바닥 살 안: 손가락 마디로 치지 않는다
            if f == 'Thumb' and k == 0: continue
            # 손가락 굵기 밖(손바닥 · 옆 손가락)은 빼고, 손 가중치가 있는 곳만
            pick = (dist < best) & (dist < 0.0135) & (t > -0.004) & (HW > 0.5)
            best[pick] = dist[pick]; seg_f[pick] = fi; seg_k[pick] = k; seg_t[pick] = (t / L)[pick]; seg_r[pick] = dist[pick]
            seg_theta[pick] = np.arctan2(radial @ side_v, radial @ dn)[pick]; seg_a[pick] = t[pick]; seg_len[pick] = L
    on_finger = seg_f >= 0
    th = seg_theta; ath = np.abs(th)
    rnd = fbm(P, 900, 3, 2) - 0.5          # 주름 흔들림용
    for fi, f in enumerate(FINGERS):
        thumb = f == 'Thumb'
        for k in range(3):
            if thumb and k == 0: continue
            m = on_finger & (seg_f == fi) & (seg_k == k)
            if not m.any(): continue
            a = seg_a[m]; L = seg_len[m]; t = seg_t[m]; ang = th[m]; aa = ath[m]; r0 = rnd[m]
            hh = np.zeros(m.sum()); dk = np.zeros(m.sum()); rd = np.zeros(m.sum())
            dors_w = smooth(1.45, 0.9, aa)          # 등 쪽 가운데 띠
            palm_w = smooth(1.75, 2.3, aa)          # 손바닥 쪽
            def lines(centre, offsets, width, depth, weight, wav=0.0003, bow=0.0, depth_span=True):
                """관절(centre, 뼈 위 m)의 가로 주름들. bow: 가운데가 손끝 쪽으로 휘는 정도"""
                out = np.zeros(len(a))
                for q, o in enumerate(offsets):
                    w = wav * np.sin(ang * (1.3 + q * 0.45) + q * 2.1 + fi) + r0 * 0.0012 + bow * np.cos(ang)
                    # 줄마다 길이 · 깊이가 다르다(가운데 줄이 가장 길고 깊다)
                    span = smooth(1.25 - 0.22 * abs(q - (len(offsets) - 1) / 2), 0.2, np.abs(ang + 0.25 * np.sin(q * 3.1 + fi * 1.7))) if depth_span else 1.0
                    g = np.exp(-((a - centre - o - w) ** 2) / (2 * width ** 2)) * span
                    out = np.maximum(out, g * depth * (0.7 + 0.3 * np.cos(q * 2.3 + fi * 1.1)))
                return out * weight
            mid_knuckle = (k == 1 and not thumb)    # PIP 는 가운데 마디 뼈의 시작, 엄지는 IP 가 끝 마디 뼈의 시작
            if k >= 1:
                # 이 뼈의 시작 관절: 손가락 k=1 PIP, k=2 DIP / 엄지 k=1 MCP, k=2 IP
                big = (k == 1) if not thumb else (k == 2)
                if big:
                    offs = [-0.0052, -0.0030, -0.0010, 0.0012, 0.0034]; dep = 1.0
                else:
                    offs = [-0.0022, -0.0004, 0.0016]; dep = 0.7
                g = lines(0.0, offs, 0.00042, dep, dors_w * smooth(1.3, 0.3, aa), bow=-0.0008)
                hh -= g * CREASE_DEPTH; dk = np.maximum(dk, g)
                # 마디가 살짝 솟고 붉다
                bump = np.exp(-(a ** 2) / (2 * (0.0055 if big else 0.004) ** 2)) * dors_w
                hh += bump * (0.00035 if big else 0.0002); rd += bump * (RED_KNUCKLE if big else RED_KNUCKLE * 0.6)
                # 손바닥 쪽 굽힘 주름(두 줄 / 한 줄)
                g = lines(0.0, [-0.0011, 0.0011] if big else [0.0], 0.0005, 0.9, palm_w, wav=0.0003)
                hh -= g * CREASE_DEPTH * 1.3; dk = np.maximum(dk, g * 0.8)
            else:
                # 첫 마디 뼈: 시작 쪽(MCP)에서 온 주름은 앞 뼈의 끝에서 그린다. 손가락 뿌리의 손바닥 쪽 주름
                g = lines(0.42 * np.median(L), [-0.0012, 0.0012], 0.00055, 0.9, palm_w, wav=0.0003)
                hh -= g * CREASE_DEPTH * 1.3; dk = np.maximum(dk, g * 0.8)
            # 다음 관절로 넘어가는 쪽의 주름(관절 앞쪽 절반은 이 뼈 위에 있다)
            if k <= 1:
                big = (k == 0) if not thumb else (k == 1)
                if big:
                    offs = [-0.0052, -0.0030, -0.0010, 0.0012, 0.0034]; dep = 1.0
                else:
                    offs = [-0.0022, -0.0004, 0.0016]; dep = 0.7
                Lm = np.median(L)
                g = lines(Lm, offs, 0.00042, dep, dors_w * smooth(1.3, 0.3, aa), bow=-0.0008)
                hh -= g * CREASE_DEPTH; dk = np.maximum(dk, g)
                bump = np.exp(-((a - Lm) ** 2) / (2 * (0.0055 if big else 0.004) ** 2)) * dors_w
                hh += bump * (0.00035 if big else 0.0002); rd += bump * (RED_KNUCKLE if big else RED_KNUCKLE * 0.6)
                g = lines(Lm, [-0.0011, 0.0011] if big else [0.0], 0.0005, 0.9, palm_w, wav=0.0003)
                hh -= g * CREASE_DEPTH * 1.3; dk = np.maximum(dk, g * 0.8)
            # 마디 사이 등 쪽의 잔주름(가늘게)
            fine = (np.sin(a * 3900 + r0 * 14 + np.sin(ang * 2) * 1.2) * 0.5 + 0.5) ** 4 * dors_w * 0.22
            hh -= fine * CREASE_DEPTH * 0.45; dk = np.maximum(dk, fine * 0.16)
            if k == 2:
                # ---- 손톱 ----
                y = (t - NAIL_FROM) / (NAIL_TO - NAIL_FROM)          # 0 뿌리 → 1 끝
                x = ang / NAIL_HALF_ANGLE                              # -1..1 가로
                # 뿌리는 둥글게(반달 모양), 끝은 조금 둥글게
                root = y - 0.16 * (1 - np.clip(1 - x * x, 0, 1) ** 0.5) * 1.2
                tipc = (1 - y) - 0.10 * x * x
                inside = np.minimum(np.minimum(root, tipc) * (NAIL_TO - NAIL_FROM) * np.median(L), (1 - np.abs(x)) * NAIL_HALF_ANGLE * 0.0068)   # 가장자리까지 m
                plate = smooth(-0.0001, 0.00035, inside)
                rim = np.exp(-(inside ** 2) / (2 * 0.00038 ** 2))      # 둘레 홈
                nail[m] = plate
                hh += plate * 0.00008 - rim * 0.00013   # (첫 판 0.22 / 0.42 mm 는 손톱이 깨진 유리처럼 각져 보였다)
                dk = np.maximum(dk * (1 - plate), rim * 0.85 * (1 - plate * 0.5))
                # 끝의 흰 띠와 그 밑에 낀 때
                free = plate * smooth(0.86, 0.91, y + 0.10 * x * x)
                nail_tip[m] = free
                lunula[m] = plate * smooth(0.22, 0.10, root) * smooth(0.75, 0.4, np.abs(x))
                dirt_bias[m] += rim * 0.9 + free * 0.5
                # 손끝 바닥(지문 쪽)은 붉다
                rd += palm_w * smooth(0.25, 0.8, t) * RED_PAD
                rd *= (1 - plate)
            # 손가락 옆면은 때가 잘 낀다
            dirt_bias[m] += smooth(0.9, 1.5, aa) * smooth(2.4, 1.8, aa) * 0.25
            h[m] += hh; dark[m] = np.maximum(dark[m], dk); red[m] += rd

    # ---- 손등: 주먹 마디(MCP), 힘줄, 핏줄 ----
    on_hand = (~on_finger) & (HW > 0.5)
    if on_hand.any():
        Ph = P[on_hand]; bk = back[on_hand]
        hh = np.zeros(len(Ph)); rd = np.zeros(len(Ph)); dk = np.zeros(len(Ph)); vn = np.zeros(len(Ph))
        for fi, f in enumerate(FINGERS[1:]):
            k1 = ch[f][0]; u = norm(k1 - hand); L = np.linalg.norm(k1 - hand)
            rel = Ph - k1; along = rel @ u; lat = rel - np.outer(along, u); lat = lat - np.outer(lat @ dorsal, dorsal); dl = np.linalg.norm(lat, axis=1)
            bump = np.exp(-(along ** 2) / (2 * 0.0075 ** 2) - (dl ** 2) / (2 * 0.0062 ** 2)) * bk
            hh += bump * KNUCKLE_HEIGHT; rd += bump * RED_KNUCKLE * 1.2
            # 마디 위의 잔주름(둥글게 퍼진 가로줄)
            rh = rnd[on_hand]
            w = (np.sin(along * 1500 + dl * 420 + rh * 16 + fi) * 0.5 + 0.5) ** 4 * bump
            hh -= w * CREASE_DEPTH * 0.7; dk = np.maximum(dk, w * 0.28)
            # 힘줄: 마디에서 손목 쪽으로 손등 길이의 65 %
            ten = np.exp(-(dl ** 2) / (2 * 0.0021 ** 2)) * smooth(-L * 0.72, -L * 0.35, along) * smooth(0.0, -0.012, along) * bk
            hh += ten * TENDON_HEIGHT
            # 마디 사이 골
            if fi < 3:
                k2 = ch[FINGERS[fi + 2]][0]; midp = (k1 + k2) / 2; rel2 = Ph - midp
                val = np.exp(-(np.linalg.norm(rel2, axis=1) ** 2) / (2 * 0.0055 ** 2)) * bk
                hh -= val * 0.0005; dk = np.maximum(dk, val * 0.18)
                # 핏줄: 골에서 손목 쪽으로 구불구불
                um = norm(midp - hand); al2 = rel2 @ um; lat2 = rel2 - np.outer(al2, um); side_dir = norm(np.cross(um, dorsal))
                off = lat2 @ side_dir - 0.0028 * np.sin(al2 * 95 + fi * 2.2) - 0.0015 * np.sin(al2 * 210 + fi)
                v = np.exp(-(off ** 2) / (2 * 0.0013 ** 2)) * smooth(-hand_len * 0.78, -hand_len * 0.55, al2) * smooth(-0.004, -0.02, al2) * bk
                vn = np.maximum(vn, v * (0.8 if fi != 1 else 1.0))
        hh += vn * 0.00035
        # 엄지 뿌리(손목 쪽 두툼한 살)와 손바닥의 큰 손금 세 줄
        pm = palmar[on_hand]
        if pm.max() > 0:
            c0 = hand + (ch['Middle'][0] - hand) * 0.5
            uL = norm(ch['Middle'][0] - hand); uS = norm(np.cross(uL, palm_n)) * (1 if side == 'Left' else -1)   # 엄지 쪽
            rel = Ph - c0; X = rel @ uS; Y = rel @ uL
            def crease(fn, width=0.0007):
                return np.exp(-(fn ** 2) / (2 * width ** 2))
            c1 = crease(Y - 0.018 + 0.25 * X + 6.0 * X * X) * smooth(-0.04, -0.03, X) * smooth(0.04, 0.03, X)        # 감정선
            c2 = crease(Y - 0.004 + 0.45 * X + 4.0 * X * X) * smooth(-0.03, -0.02, X) * smooth(0.04, 0.03, X)        # 두뇌선
            c3 = crease(X - 0.012 + 9.0 * (Y + 0.005) ** 2) * smooth(-0.045, -0.035, Y) * smooth(0.02, 0.012, Y)      # 생명선
            g = np.maximum(np.maximum(c1, c2), c3) * pm
            hh -= g * CREASE_DEPTH * 1.2; dk = np.maximum(dk, g * 0.45)
            rd += pm * 0.05
        h[on_hand] += hh; red[on_hand] += rd; dark[on_hand] = np.maximum(dark[on_hand], dk); vein[on_hand] = vn
        dirt_bias[on_hand] += bk * 0.12

    # ---- 손목의 가로 주름(손바닥 쪽 두 줄, 등 쪽은 잔주름) ----
    uF = norm(hand - fore); alongW = (P - hand) @ uF
    wr = np.zeros(n)
    for o, dpt in ((-0.004, 1.0), (0.0035, 0.8)):
        wr = np.maximum(wr, np.exp(-((alongW - o - rnd * 0.0016) ** 2) / (2 * 0.0006 ** 2)) * dpt)
    wr *= palmar * 0.9 + back * 0.25
    h -= wr * CREASE_DEPTH * 1.2; dark = np.maximum(dark, wr * 0.6)

    # ---- 색 ----
    c = lin[yy, xx] * TONE
    # 팔뚝 맨살(11-27 에 한 가지 색으로 칠한 곳)이 손보다 옅고 푸르게 보였다: 손등 피부의 중앙값 쪽으로 맞춘다
    fa0 = HW < 0.5; hd0 = (HW > 0.5) & (back > 0.5)
    if fa0.any() and hd0.any():
        ratio = np.median(c[hd0], 0) / np.maximum(np.median(c[fa0], 0), 1e-4)
        print('  forearm -> hand colour ratio', ratio)
        # 색조만 맞춘다(밝기는 올리지 않는다: 팔뚝은 달빛을 넓게 받아 화면에서 손보다 밝게 뜬다) + 팔뚝은 햇볕에 더 탔다
        ratio = ratio / ratio.mean()
        c[fa0] *= (1 + (ratio - 1) * FOREARM_MATCH) * FOREARM_TAN
    lum0 = c @ np.array([0.2126, 0.7152, 0.0722])
    # 낮은 주파수 얼룩(햇볕 · 핏기): 3~8 cm
    mott = fbm(P, 28, 11, 3) - 0.5
    c = c * (1 + mott[:, None] * np.array([0.20, 0.10, 0.06]))
    # 손등 · 팔뚝 바깥은 더 탔고 손바닥 쪽은 덜 탔다
    c = c * (1 - 0.10 * back[:, None]) * (1 + palmar[:, None] * np.array([0.08, 0.04, 0.02]) * (HW[:, None] > 0.5))
    # 손끝 바닥: 원본 스캔이 주황빛으로 짙다(방아쇠에 건 검지 끝이 녹슨 색으로 보였다) — 채도를 덜어 낸다
    padw = (palmar * (seg_k == 2) * on_finger * smooth(0.1, 0.6, seg_t))[:, None]
    grey = (c @ np.array([0.2126, 0.7152, 0.0722]))[:, None]
    c = c * (1 - 0.35 * padw) + (grey * np.array([1.25, 0.95, 0.80])) * 0.35 * padw
    # 붉은 기
    red = np.clip(red, 0, 0.35)
    c = c * (1 + red[:, None] * np.array([0.55, -0.55, -0.50]))
    # 핏줄: 푸르스름하게 조금 어둡게
    c = c * (1 - vein[:, None] * np.array([0.20, 0.10, 0.02]))
    # 주름 속
    c = c * (1 - np.clip(dark, 0, 1)[:, None] * CREASE_DARK * np.array([0.9, 1.0, 1.0]))
    # 손톱
    nail_c = NAIL_COLOR * (1 + mott[:, None] * 0.1)
    nail_c = nail_c * (1 - lunula[:, None] * 0) + lunula[:, None] * np.array([0.10, 0.09, 0.08])
    tip_c = np.array([0.40, 0.34, 0.25])
    nail_c = nail_c * (1 - nail_tip[:, None]) + tip_c * nail_tip[:, None]
    # 세로 줄(손톱 결)
    ridge = (np.sin(seg_theta * 46) * 0.5 + 0.5) * nail
    nail_c = nail_c * (1 - 0.05 * ridge[:, None])
    c = c * (1 - nail[:, None]) + nail_c * nail[:, None]
    # ---- 때 ----
    d1 = fbm(P, 55, 23, 4); d2 = fbm(P, 240, 41, 3); d3 = fbm(P, 14, 67, 2)
    grime = smooth(0.44, 0.86, d1 * 0.65 + d2 * 0.35 + (d3 - 0.5) * 0.5 + dirt_bias * 0.35) * 0.50
    grime = np.maximum(grime, np.clip(dark, 0, 1) * smooth(0.25, 0.6, d1 + dirt_bias) * 0.75)       # 주름 속에 낀 흙
    grime = np.maximum(grime, np.clip(dirt_bias, 0, 1) * smooth(0.3, 0.7, d2 * 0.6 + d1 * 0.5) * 0.9)
    # 팔뚝: 길게 쓸린 얼룩(팔 방향으로 늘인 잡음)과 드문 얼룩
    fa = HW < 0.5
    if fa.any():
        Pf = P[fa]; al = (Pf - fore) @ uF; lat = Pf - np.outer(al, uF)
        # (첫 판은 팔 방향으로 길게 늘인 얼룩이었는데 게임에서 솔잎 그림자처럼 줄무늬로 보였다: 부드러운 얼룩으로)
        st = fbm(np.concatenate([lat * 1.5, al[:, None] * 0.9], 1), 34, 91, 3)
        grime[fa] = smooth(0.42, 0.90, st * 0.8 + d2[fa] * 0.2) * 0.34
    grime = np.clip(grime * DIRT_AMOUNT / 0.6, 0, 0.9)
    grime *= (1 - nail * (1 - nail_tip) * 0.8)        # 손톱 판 위는 덜, 끝 밑은 그대로
    under = nail_tip * smooth(0.35, 0.65, d2 + 0.25)    # 손톱 밑 때
    grime = np.maximum(grime, under * 0.85)
    c = c * (1 - grime[:, None]) + (DIRT_COLOR * (0.8 + 0.6 * d2[:, None])) * grime[:, None]
    lin[yy, xx] = np.clip(c, 0, 1)
    tF = ((P - fore) @ uF) / np.linalg.norm(hand - fore)
    for nm, z in (('forearm t<.7', (tF < 0.7) & (HW < 0.5)), ('t .7-.78', (tF > 0.7) & (tF < 0.78)), ('wrist t .82-1', (tF > 0.82) & (tF < 1.0)), ('hand back', (HW > 0.5) & (back > 0.5)), ('hand palm', (HW > 0.5) & (palmar > 0.5))):
        if z.any(): print('   ', nm, 'after', np.round(np.median(c[z], 0), 3), 'orig', np.round(np.median(srgb2lin(base[yy[z], xx[z], :3]), 0), 3), 'smooth', round(float(np.median(smoothness[yy[z], xx[z]])), 3), 'n', int(z.sum()))
    # ---- 매끈함 ----
    s = SMOOTH_SKIN * (0.86 + 0.28 * fbm(P, 120, 5, 2)) * (1 - 0.35 * np.clip(dark, 0, 1)) * (1 - 0.25 * np.clip(red * 4, 0, 1) * back)
    s = s * (1 - nail) + SMOOTH_NAIL * nail * (1 - 0.5 * nail_tip)
    s = s * (1 - grime) + SMOOTH_DIRT * grime
    smoothness[yy, xx] = s
    height[yy, xx] = h
    painted[yy, xx] = True
    nailmap[yy, xx] = nail
    dbg[yy, xx, 0] = nail; dbg[yy, xx, 1] = np.clip(dark, 0, 1); dbg[yy, xx, 2] = grime

# ---- 높이 → 노멀(탄젠트 공간), 원래 노멀에 얹는다 ----
hp = np.where(painted, height, 0)
gx = np.zeros_like(hp); gy = np.zeros_like(hp)
both = painted[:, 2:] & painted[:, :-2]; gx[:, 1:-1] = np.where(both, (hp[:, 2:] - hp[:, :-2]) / 2, 0)
both = painted[2:] & painted[:-2]; gy[1:-1] = np.where(both, (hp[2:] - hp[:-2]) / 2, 0)     # 행은 아래로 = -v
sx = np.clip(-gx / mpp * NORMAL_GAIN, -1.2, 1.2); sy = np.clip(gy / mpp * NORMAL_GAIN, -1.2, 1.2)
n2 = norm(np.stack([nrm[..., 0] + sx, nrm[..., 1] + sy, np.maximum(nrm[..., 2], 0.05)], -1))
nrm_out = np.where(painted[..., None], n2, nrm)

# 칠한 색을 UV 섬 밖 빈 텍셀로 12 텍셀 번지게 한다(밉맵에서 옛 밝은 살색 테두리가 비치지 않게)
from scipy import ndimage as ndi
dist, (iy, ix) = ndi.distance_transform_edt(~painted, return_indices=True)
bleed = (~covered) & (~painted) & (dist <= 12)
lin[bleed] = lin[iy[bleed], ix[bleed]]; nrm_out[bleed] = nrm_out[iy[bleed], ix[bleed]]; smoothness[bleed] = smoothness[iy[bleed], ix[bleed]]
out_base = np.concatenate([lin2srgb(lin), base[..., 3:4]], -1)
Image.fromarray((out_base * 255 + 0.5).astype(np.uint8), 'RGBA').save(os.path.join(tex_dir, 'T_CH_ROK_Arms_Tripo_BaseColor_Human.png'))
Image.fromarray(((nrm_out * 0.5 + 0.5) * 255 + 0.5).astype(np.uint8), 'RGB').save(os.path.join(tex_dir, 'T_CH_ROK_Arms_Tripo_Normal_Human.png'))
ms_out = ms.copy(); ms_out[..., 3] = smoothness
# 피부는 금속이 아니다: 원본은 손 · 손목 텍셀의 금속 값이 0.15 안팎이라(팔뚝 맨살은 0) 손만 어둡고 누렇게, 팔뚝은 허옇게 보였고
# 손목에 소매 끝 같은 경계가 생겼다(게임 화면에서 확인, 2026-11-29)
ms_out[..., 0] = np.where(painted | bleed, 0, ms_out[..., 0])
# 피부결 디테일 마스크(URP 는 알파를 쓴다): 원본은 팔뚝 맨살의 알파가 0 이라 팔뚝에만 피부결이 없었다. 손톱 위는 뺀다
mask_im = np.asarray(Image.open(os.path.join(tex_dir, 'T_CH_ROK_Arms_Tripo_SkinMask.png')).convert('RGBA')).copy()
mask_im[..., 3] = np.where(painted, ((1 - nailmap) * 255).astype(np.uint8), mask_im[..., 3])
Image.fromarray(mask_im, 'RGBA').save(os.path.join(tex_dir, 'T_CH_ROK_Arms_Tripo_SkinMask_Human.png'))
Image.fromarray((ms_out * 255 + 0.5).astype(np.uint8), 'RGBA').resize((2048, 2048), Image.LANCZOS).save(os.path.join(tex_dir, 'T_CH_ROK_Arms_Tripo_MetallicSmoothness_Human.png'))
print('painted texels', int(painted.sum()))
if preview:
    os.makedirs(preview, exist_ok=True)
    ys, xs = np.where(painted)
    Image.fromarray((out_base[..., :3] * 255).astype(np.uint8)).save(os.path.join(preview, 'base_full.jpg'), quality=90)
    Image.fromarray((np.clip(dbg, 0, 1) * 255).astype(np.uint8)).save(os.path.join(preview, 'dbg_full.jpg'), quality=90)
    Image.fromarray(((nrm_out * 0.5 + 0.5) * 255).astype(np.uint8)).save(os.path.join(preview, 'normal_full.jpg'), quality=90)
    np.save(os.path.join(preview, 'painted.npy'), painted)
