# truck_polish.py 의 뒷부분 (exec 로 이어 돈다): UV → 굽기(Cycles) → 텍스처 합성(numpy) → 바퀴 복제 · 내보내기 · 다시 읽어 확인
BODY_PX = 4096; WOOD_PX = 4096                      # 굽는 크기. 본체 BaseColor 는 4096 그대로, 나머지 본체 그림은 2048 로 줄여 쓴다
DENS = {0: 1.0, 1: 1.15, 2: .35}                      # 텍셀 밀도 등급 (1 = 운전석 · 지붕, 2 = 밑면 · 차대)


def select(objs):
    if bpy.context.mode != 'OBJECT': bpy.ops.object.mode_set(mode='OBJECT')
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs: o.select_set(True)
    vl.objects.active = objs[0]


def unwrap(o):
    select([o]); bpy.ops.object.mode_set(mode='EDIT'); sc.tool_settings.use_uv_select_sync = True; bpy.ops.mesh.select_mode(type='FACE'); bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(66), island_margin=0.0, area_weight=0.0, correct_aspect=True, scale_to_bounds=False)
    bpy.ops.uv.average_islands_scale()
    bm = bmesh.from_edit_mesh(o.data); dn = bm.faces.layers.int['dens']; uv = bm.loops.layers.uv.active
    for f in bm.faces:
        k = DENS[f[dn]]
        if k != 1:
            for l in f.loops: l[uv].uv *= k
    bmesh.update_edit_mesh(o.data)
    bpy.ops.uv.pack_islands(rotate=True, margin_method='FRACTION', margin=.0018, shape_method='AABB')
    bm = bmesh.from_edit_mesh(o.data); dn = bm.faces.layers.int['dens']; uv = bm.loops.layers.uv.active; a3 = a2 = 0.0
    for f in bm.faces:
        if f[dn] == 0:
            p = [l[uv].uv for l in f.loops]; a3 += f.calc_area(); a2 += abs(sum(p[i].x * p[(i + 1) % len(p)].y - p[(i + 1) % len(p)].x * p[i].y for i in range(len(p)))) / 2
    bpy.ops.object.mode_set(mode='OBJECT')
    return math.sqrt(a2 / a3)                                                                    # 등급 0 면의 UV 길이 / m


uvpm_body = unwrap(body); uvpm_wood = unwrap(racko)
log['texel'] = dict(body_px_per_m=round(uvpm_body * BODY_PX, 1), wood_px_per_m=round(uvpm_wood * WOOD_PX, 1))
print('UV', log['texel'], round(time.time() - T0, 1)); sys.stdout.flush()
# 굽는 동안 나머지 바퀴 자리를 채워 그늘이 맞게 한다 (굽는 대상은 아님)
occ_o = bpy.data.objects.new('wheel_occluder', body.data.copy()); sc.collection.objects.link(occ_o); place_wheels(occ_o)
_bm = bmesh.new(); _bm.from_mesh(occ_o.data); _tl = _bm.faces.layers.int['tpl']
bmesh.ops.delete(_bm, geom=[f for f in _bm.faces if f[_tl] < 10], context='FACES'); _bm.to_mesh(occ_o.data); _bm.free()

# ── 굽기 ──
sc.render.engine = 'CYCLES'
try:
    pref = bpy.context.preferences.addons['cycles'].preferences
    for tdev in ('OPTIX', 'CUDA'):
        try:
            pref.compute_device_type = tdev; pref.get_devices()
            if any(d.type == tdev for d in pref.devices):
                for d in pref.devices: d.use = True
                sc.cycles.device = 'GPU'; break
        except Exception: pass
except Exception: pass
log['bake_device'] = sc.cycles.device
if sc.world is None: sc.world = bpy.data.worlds.new('w')
bm_ = bpy.data.materials.new('bake'); bm_.use_nodes = True; nt = bm_.node_tree
for n in list(nt.nodes): nt.nodes.remove(n)
N = lambda tp, **kw: [n for n in [nt.nodes.new(tp)] if not [setattr(n, k, v) for k, v in kw.items()] or True][0]
n_out = N('ShaderNodeOutputMaterial'); n_em = N('ShaderNodeEmission'); n_pr = N('ShaderNodeBsdfPrincipled'); n_img = N('ShaderNodeTexImage'); n_geo = N('ShaderNodeNewGeometry')
n_bev = N('ShaderNodeBevel', samples=8); n_bev2 = N('ShaderNodeBevel', samples=8)
n_bev.inputs['Radius'].default_value = .022; n_bev2.inputs['Radius'].default_value = .007
n_pos = N('ShaderNodeVectorMath', operation='MULTIPLY_ADD'); n_pos.inputs[1].default_value = (.05, .05, .05); n_pos.inputs[2].default_value = (.5, .5, .5)
n_nrm = N('ShaderNodeVectorMath', operation='MULTIPLY_ADD'); n_nrm.inputs[1].default_value = (.5, .5, .5); n_nrm.inputs[2].default_value = (.5, .5, .5)
n_dot = N('ShaderNodeVectorMath', operation='DOT_PRODUCT')
nt.links.new(n_geo.outputs['Position'], n_pos.inputs[0]); nt.links.new(n_geo.outputs['Normal'], n_nrm.inputs[0])
nt.links.new(n_bev.outputs[0], n_dot.inputs[0]); nt.links.new(n_geo.outputs['Normal'], n_dot.inputs[1]); nt.links.new(n_bev2.outputs[0], n_pr.inputs['Normal'])
n_cmb = N('ShaderNodeCombineXYZ'); n_cmb2 = N('ShaderNodeCombineXYZ')                           # 면 속성 묶음: (part+1, wear, dens) · (pid, tpl, 0)
for i, a in enumerate(('part', 'wear', 'dens')):
    na = N('ShaderNodeAttribute', attribute_name=a, attribute_type='GEOMETRY')
    if a == 'part':
        ad = N('ShaderNodeMath', operation='ADD'); ad.inputs[1].default_value = 1; nt.links.new(na.outputs['Fac'], ad.inputs[0]); nt.links.new(ad.outputs[0], n_cmb.inputs[i])
    else: nt.links.new(na.outputs['Fac'], n_cmb.inputs[i])
for i, a in enumerate(('pid', 'tpl')):
    na = N('ShaderNodeAttribute', attribute_name=a, attribute_type='GEOMETRY'); nt.links.new(na.outputs['Fac'], n_cmb2.inputs[i])
PASS = {'pos': (n_pos.outputs[0], 'EMIT', 1), 'nrm': (n_nrm.outputs[0], 'EMIT', 4), 'attr': (n_cmb.outputs[0], 'EMIT', 1), 'attr2': (n_cmb2.outputs[0], 'EMIT', 1), 'edge': (n_dot.outputs['Value'], 'EMIT', 12),
        'ao': (None, 'AO', 96), 'nmap': (None, 'NORMAL', 12)}


def bake_set(o, size):
    saved = o.data.materials[0]; o.data.materials[0] = bm_; out = {}
    for name, (sock, typ, spp) in PASS.items():
        img = bpy.data.images.new('bake_' + name, size, size, alpha=False, float_buffer=True); img.colorspace_settings.name = 'Non-Color'
        n_img.image = img
        for n in nt.nodes: n.select = False
        n_img.select = True; nt.nodes.active = n_img
        for l in list(n_out.inputs['Surface'].links): nt.links.remove(l)
        if sock is not None:
            nt.links.new(sock, n_em.inputs[0]); nt.links.new(n_em.outputs[0], n_out.inputs['Surface'])
        else: nt.links.new(n_pr.outputs[0], n_out.inputs['Surface'])
        sc.cycles.samples = spp
        select([o]); bpy.ops.object.bake(type=typ, margin=10, margin_type='EXTEND', use_clear=True)
        a = np.empty(size * size * 4, np.float32); img.pixels.foreach_get(a); out[name] = a.reshape(size, size, 4)[..., :3].copy(); bpy.data.images.remove(img)
        print('  bake', o.name, name, round(time.time() - T0, 1)); sys.stdout.flush()
    o.data.materials[0] = saved
    return out


try: sc.world.light_settings.distance = .6
except Exception: pass
MB = bake_set(body, BODY_PX); MW = bake_set(racko, WOOD_PX)
bpy.data.objects.remove(occ_o)


# ── 합성 도구 ──
def hash3(ix, iy, iz, seed):
    h = np.sin(ix * 127.1 + iy * 311.7 + iz * 74.7 + seed * 19.19) * 43758.5453
    return (h - np.floor(h)).astype(np.float32)


def vnoise(P, freq, seed=0.0):
    """값 잡음 0~1. P (N,3) 미터, freq = 스칼라 또는 (fx,fy,fz) [1/m]"""
    out = np.empty(len(P), np.float32)
    for s in range(0, len(P), 1 << 21):
        Q = P[s:s + (1 << 21)].astype(np.float64) * freq + 100.0; I = np.floor(Q); F = (Q - I).astype(np.float32); F = F * F * (3 - 2 * F)
        acc = np.zeros(len(Q), np.float32)
        for dx in (0, 1):
            wx = F[:, 0] if dx else 1 - F[:, 0]
            for dy in (0, 1):
                wy = F[:, 1] if dy else 1 - F[:, 1]
                for dz in (0, 1):
                    acc += wx * wy * (F[:, 2] if dz else 1 - F[:, 2]) * hash3(I[:, 0] + dx, I[:, 1] + dy, I[:, 2] + dz, seed)
        out[s:s + (1 << 21)] = acc
    return out


def fbm(P, freq, octs, seed=0.0):
    a = np.zeros(len(P), np.float32); amp = 1.0; tot = 0.0
    for o in range(octs): a += amp * vnoise(P, np.asarray(freq) * 2 ** o, seed + o * 7.3); tot += amp; amp *= .5
    return a / tot


sstep = lambda x, a, b: (lambda t: t * t * (3 - 2 * t))(np.clip((x - a) / (b - a), 0, 1))
lin = lambda rgb: np.array([(c / 255) ** 2.2 for c in rgb], np.float32)
srgb = lambda a: np.clip(a, 0, 1) ** (1 / 2.2)
mix = lambda col, c2, w: col * (1 - w[:, None]) + (c2 if np.ndim(c2) == 2 else np.asarray(c2, np.float32)[None, :]) * w[:, None]


def unpack(M):
    H, W = M['attr'].shape[:2]; val = M['attr'][..., 0] > .5; idx = np.nonzero(val.ravel())[0]
    A = M['attr'].reshape(-1, 3)[idx]; A2 = M['attr2'].reshape(-1, 3)[idx]
    part = np.rint(A[:, 0] - 1).astype(np.int16); wear = np.rint(A[:, 1]).astype(np.int8); dens = np.rint(A[:, 2]).astype(np.int8); pid = np.rint(A2[:, 0]).astype(np.int32); tpl = np.rint(A2[:, 1]).astype(np.int8)
    P = (M['pos'].reshape(-1, 3)[idx] - .5) / .05; Nn = M['nrm'].reshape(-1, 3)[idx] * 2 - 1; Nn /= np.linalg.norm(Nn, axis=1)[:, None] + 1e-9
    E2 = M['edge'][..., 0]; vf = val.astype(np.float32); R5 = (-1, 0, 1)                          # 모서리 마스크 흐림 (유효 텍셀만 평균)
    Eb = E2.copy(); den = sum(vf[2 + a:H - 2 + a, 2 + b:W - 2 + b] for a in R5 for b in R5)
    Eb[2:-2, 2:-2] = np.where(den > 0, sum((E2 * vf)[2 + a:H - 2 + a, 2 + b:W - 2 + b] for a in R5 for b in R5) / np.maximum(den, 1), 1)
    ao = np.clip(M['ao'].reshape(-1, 3)[idx, 0], 0, 1); e = np.clip(1 - Eb.ravel()[idx], 0, 1); nb = M['nmap'].reshape(-1, 3)[idx] * 2 - 1
    return H, W, val, idx, part, wear, dens, pid, tpl, P, Nn, ao, e, nb


def finish(H, W, val, idx, col, sm, mt, h, nb, ao, dens, ppm, fill):
    Hm = np.zeros(H * W, np.float32); Hm[idx] = h; Hm = Hm.reshape(H, W)
    gx = np.zeros_like(Hm); gy = np.zeros_like(Hm); gx[:, 1:-1] = (Hm[:, 2:] - Hm[:, :-2]) / 2; gy[1:-1] = (Hm[2:] - Hm[:-2]) / 2
    okx = np.zeros_like(val); oky = np.zeros_like(val); okx[:, 1:-1] = val[:, 2:] & val[:, :-2]; oky[1:-1] = val[2:] & val[:-2]
    k = ppm * np.array([DENS[i] for i in range(3)], np.float32)[dens]
    gx = (gx * okx).ravel()[idx] * k; gy = (gy * oky).ravel()[idx] * k
    nn = np.stack([nb[:, 0] - gx, nb[:, 1] - gy, np.maximum(nb[:, 2], .2)], 1); nn /= np.linalg.norm(nn, axis=1)[:, None]

    def full(v, f):
        c = v.shape[1] if v.ndim > 1 else 1; A = np.empty((H * W, c), np.float32); A[:] = f; A[idx] = v.reshape(len(idx), c); return A.reshape(H, W, c)
    return full(srgb(col), fill), np.concatenate([np.repeat(full(mt, 0), 3, 2), full(sm, .15)], 2), full(nn * .5 + .5, (.5, .5, 1)), full(ao ** .9, 1)


def stats(base, val):
    g = (base[..., :3].mean(2) * 255)[val]
    return dict(p5=round(float(np.percentile(g, 5)), 1), p50=round(float(np.percentile(g, 50)), 1), p95=round(float(np.percentile(g, 95)), 1), std=round(float(g.std()), 1), mean_rgb=[round(float(base[..., i][val].mean() * 255), 1) for i in range(3)])


# ── 본체 합성 ──
PAINT = (80, 84, 58)
PAINT_TARGET = (78, 80, 58)                                                                      # 칠한 쇠 평균 sRGB 목표 (미군 올리브 도장)                                                                             # 올리브 드랩 (먼지가 앉아 카키로 보인다)
COL = {P_PAINT: PAINT, P_CANVAS: (104, 99, 86), P_RUBBER: (42, 40, 38), P_TREAD: (40, 38, 36), P_DARK: (46, 45, 39), P_STEEL: (86, 84, 78), P_SEAT: (106, 98, 72), P_GLASS: (112, 120, 116),
       P_BLACK: (30, 29, 28), P_UNDER: (64, 66, 48), P_RED: (112, 26, 20), P_GAUGE: (22, 22, 21), P_MIRROR: (128, 138, 146), P_CORE: (24, 24, 23)}
SMO = {P_PAINT: .22, P_CANVAS: .05, P_RUBBER: .12, P_TREAD: .10, P_DARK: .16, P_STEEL: .38, P_SEAT: .07, P_GLASS: .85, P_BLACK: .42, P_UNDER: .10, P_RED: .7, P_GAUGE: .7, P_MIRROR: .92, P_CORE: .1}
MET = {P_STEEL: .55, P_MIRROR: .9}
DUST = (122, 118, 98); MUD = (104, 90, 68); BARE = (52, 50, 47); WORN = (124, 124, 98); RUST = (98, 64, 42)


def compose_body(M):
    H, W, val, idx, part, wear, dens, pid, tpl, P, Nn, ao, e, nb = unpack(M)
    x, y, z = P[:, 0], P[:, 1], P[:, 2]; nz = Nn[:, 2]
    paint = (part == P_PAINT) | (part == P_UNDER); canvas = (part == P_CANVAS) | (part == P_SEAT); rubber = (part == P_RUBBER) | (part == P_TREAD)
    n1 = fbm(P, .9, 2, 1); n2 = fbm(P, 4.0, 3, 2); n3 = fbm(P, 18, 2, 3); n5 = fbm(P, 2.0, 2, 5)
    col = np.zeros((len(idx), 3), np.float32); sm = np.zeros(len(idx), np.float32); mt = np.zeros(len(idx), np.float32)
    for k, c in COL.items(): m = part == k; col[m] = lin(c); sm[m] = SMO[k]; mt[m] = MET.get(k, 0)
    col *= (1 + .46 * (n1 - .5) + .14 * (n2 - .5) + .05 * (n3 - .5))[:, None]                    # 넓은 색 차이(칠 두께 · 바램). 잔 반점은 만들지 않는다
    up = np.clip(nz, 0, 1); vert = 1 - np.abs(nz)
    fade = np.clip(.55 * up ** 2 + .25 * sstep(n5, .45, .75), 0, 1) * paint                      # 위를 보는 면은 햇볕에 바랜다
    col = mix(col, col * np.array([1.10, 1.10, 1.05], np.float32), fade)
    # 캔버스: 이음선 · 넓은 물 얼룩 · 접힌 단 닳음
    cv = part == P_CANVAS
    stain = sstep(fbm(P, (1.6, 1.6, 3.0), 3, 21), .50, .72)
    col[cv] *= (1 - .22 * stain[cv])[:, None]; col[cv] *= (1 + .10 * sstep(fbm(P[cv], (.8, .8, 2), 2, 22), .5, .8))[:, None]
    hem = cv * sstep(e, .05, .15) * .22; col *= (1 - hem)[:, None]
    seam = (sstep(.012, .004, np.abs(np.abs(x) - .36)) if False else np.clip(1 - np.abs(np.abs(x) - .36) / .006, 0, 1)) * cv * (nz > .5)
    col *= (1 - .28 * seam)[:, None]
    st = part == P_SEAT
    sit = st * sstep(nz, .6, .9) * sstep(fbm(P, 5, 2, 23), .35, .6); col = mix(col, col * .78, sit * .6); sm += .10 * sit   # 앉는 자리는 눌려 어둡고 반들
    # 닳음: 손 · 발 · 짐이 닿는 부품의 볼록 모서리만, 길이의 일부만 (잡음으로 끊는다)
    conv = sstep(ao, .55, .80); ec = e * conv
    gate = sstep(fbm(P, 4.2, 2, 31) * .7 + n3 * .3, .50, .56); wid = np.clip(.16 - .9 * (fbm(P, 9, 2, 32) - .5), .05, .5)
    wq = float(np.quantile(ec[(wear > 0) & paint][::5], .88)); print('edge q88', round(wq, 4), np.percentile(ec[::50], [50, 90, 97]).round(4))
    ew = sstep(ec, wq * (.7 + 2.2 * wid), wq * (1.5 + 2.2 * wid)) * gate * (wear > 0) * (paint | (part == P_BLACK))
    scuff = (wear == 2) * sstep(nz, .7, .9) * sstep(fbm(P, (5, 2.2, 5), 3, 33) + .25 * (1 - ao), .52, .70) * paint   # 발판 · 바닥 · 문턱: 밟혀 벗겨진 얼룩 (길이 방향으로 늘어진다)
    wr = np.clip(ew + .8 * scuff, 0, 1)
    chip = wr * sstep(vnoise(P, 16, 34), .58, .70)                                               # 닳은 곳 일부는 쇠가 드러난다
    col = mix(col, lin(WORN) * (.9 + .2 * n3)[:, None], wr * .62 * paint); col = mix(col, lin(BARE) * (.85 + .3 * n3)[:, None], chip * .8 * paint)
    bw = ew * (part == P_BLACK); col = mix(col, lin((70, 66, 60)), bw * .5); sm += .15 * bw      # 운전대 · 손잡이는 손때로 반들
    rust = sstep(fbm(P, 7, 3, 36), .60, .78) * ((part == P_STEEL) | (part == P_DARK)) * .5 + chip * sstep(vnoise(P, 9, 37), .6, .8) * .5
    col = mix(col, lin(RUST) * (.8 + .4 * n3)[:, None], np.clip(rust, 0, .6))
    # 빗물 자국: 세운 칠 면에 가는 세로 줄 (일부 칸만)
    hd = x * .7 + y; stk = sstep(vnoise(np.stack([hd, np.zeros_like(hd), z], 1), (31, 1, .9), 41) * .6 + vnoise(np.stack([hd, np.zeros_like(hd), z], 1), (83, 1, 1.7), 42) * .4, .64, .80) * sstep(vert, .6, .9) * (paint | cv)
    stk *= sstep(fbm(P, (1.1, 1.1, .6), 2, 44), .48, .66)                                         # 넓은 칸으로 가려 줄이 군데군데만 남게
    col *= (1 - .13 * stk)[:, None]
    # 그릴 심 · 통풍 덮개 안 · 휠 구멍 · 계기 · 전조등 유리
    cm = part == P_CORE; col[cm] *= (.75 + .5 * (np.sin(x[cm] * 2 * pi / .012) > 0))[:, None]
    h = np.zeros(len(idx), np.float32)
    for k, cy in ((1, AX[0]), (2, AX[1]), (3, AX[1])):
        m = np.nonzero(tpl == k)[0]
        if not len(m): continue
        r = np.hypot(y[m] - cy, z[m] - ZC); a = np.arctan2(z[m] - ZC, y[m] - cy)
        if k < 3:
            da = (a + pi / 6) % (pi / 3) - pi / 6; q = ((r - .243) / .020) ** 2 + (da * r / .050) ** 2
            hole = sstep(1.25 - q, 0, .3) * (part[m] == P_PAINT) * (r > .2) * (np.abs(Nn[m, 0]) > .3)       # 휠 원판의 길쭉한 구멍 6개
            col[m] = mix(col[m], lin((16, 16, 15)), hole); sm[m] *= 1 - .8 * hole; h[m] -= .004 * hole
        rb = (part[m] == P_RUBBER)
        h[m] += rb * .0012 * (sstep(np.abs(r - .47), .006, .002) + sstep(np.abs(r - .525), .005, .002))     # 옆면 돌림 띠
        col[m] *= (1 - .10 * rb * sstep(np.abs(r - .40), .03, .0))[:, None]
    for gx_, gz_, gr in GAUGES:
        m = np.nonzero((part == P_GAUGE) & (np.hypot(x - gx_, z - gz_) < gr + .004))[0]
        if not len(m): continue
        r = np.hypot(x[m] - gx_, z[m] - gz_) / gr; a = np.arctan2(z[m] - gz_, x[m] - gx_)
        arc = (a > -pi * .25) | (a < -pi * .75); tick = (np.abs((a * 180 / pi) % 22.5 - 11.25) < 1.8 * (.08 / max(gr, .04)) * 3) & (r > .70) & (r < .88) & arc
        aneed = pi * (.62 - .9 * ((gx_ * 3.1 + gz_ * 1.7) % 1)); dn = np.abs(np.sin(a - aneed)) * r * gr; need = (dn < .0022) & (np.cos(a - aneed) > 0) & (r < .82)
        col[m] = mix(col[m], lin((176, 172, 150)), (tick | need | (r < .09)).astype(np.float32) * .9)
    gm = np.nonzero(part == P_GLASS)[0]
    if len(gm):
        for sx in (-1, 1):
            for cx_, cz_, rr in ((sx * .705, 1.715, .108), (sx * .93, 1.63, .036)):
                r = np.hypot(x[gm] - cx_, z[gm] - cz_) / rr; s_ = r < 1.15
                col[gm[s_]] = (lin((70, 76, 74))[None, :] * (1 - .0 * r[s_][:, None]) + lin((150, 156, 148))[None, :] * (sstep(r[s_], .85, .2) * .55)[:, None])
                h[gm[s_]] += .0009 * np.sin((x[gm[s_]] - cx_) * 2 * pi / .014)                              # 세로 주름 유리
    # 흙 · 먼지: 윗면에 앉은 먼지(구석에 더), 아래쪽 흙탕, 바퀴
    cav = sstep(.92 - ao, 0, .5)
    low = sstep(1.25 - (z + .25 * (n2 - .5) + .18 * (n1 - .5)), 0, .85)                                     # 세계 높이: 1.25 m 아래로 갈수록
    dust = np.clip(.40 * up ** 2 * (.45 + n1) * sstep(fbm(P, 2.4, 2, 43), .28, .60) + .42 * cav * (.5 + n3) + .08 * up + .08 * paint * (.4 + n5), 0, .7)
    mud = np.clip(low ** 1.3 * (.45 + .6 * n2) * 1.0 + .25 * low * sstep(fbm(P, (9, 9, 3), 2, 45), .55, .75), 0, .85)
    tw = np.nonzero(tpl > 0)[0]
    if len(tw):
        r = np.hypot(y[tw] - np.where(tpl[tw] == 1, AX[0], AX[1]), z[tw] - ZC)
        mud[tw] = np.clip(.30 * sstep(r, .36, .60) * (.5 + n2[tw]) + .55 * (part[tw] == P_TREAD) * (.3 + .7 * n2[tw]) + .30 * cav[tw] + .28 * (part[tw] == P_PAINT) * (.4 + n1[tw]) * sstep(r, .10, .33), 0, .8)
        dust[tw] = .12
    dust *= ~np.isin(part, (P_GLASS, P_MIRROR, P_GAUGE, P_RED)); mud *= ~np.isin(part, (P_GLASS, P_MIRROR, P_GAUGE)); mud[part == P_RED] *= .5
    dust[canvas] *= .55; mud[np.isin(part, (P_DARK, P_UNDER))] = np.maximum(mud[np.isin(part, (P_DARK, P_UNDER))], .35 + .3 * n2[np.isin(part, (P_DARK, P_UNDER))])
    col = mix(col, lin(DUST) * (.86 + .28 * n3)[:, None], dust * (1 - .5 * wr)); col = mix(col, lin(MUD) * (.80 + .4 * n3)[:, None], mud)
    dirt = np.clip(dust + mud, 0, 1)
    # 그늘은 색에 굽지 않는다 (Occlusion 그림에만). 칠한 쇠의 평균색을 목표에 맞춘다 (앞 · 옆 · 뒤 판 모두 같은 칠)
    pm_ = part == P_PAINT; before = (srgb(col[pm_][::7]).mean(0) * 255)
    for _ in range(3):
        g_ = (np.array(PAINT_TARGET, np.float32) / (srgb(col[pm_][::7]).mean(0) * 255)) ** 2.2; col[paint] *= g_[None, :]
    after = (srgb(col[pm_][::7]).mean(0) * 255); log['paint_mean'] = dict(iter1_all_texels=[104.8, 96.6, 74.0], before_gain=before.round(1).tolist(), after=after.round(1).tolist(), target=list(PAINT_TARGET))
    fr = pm_ & (y < -1.8) & (z > 1.2); sd = pm_ & (y > -1.5) & (z > 1.1)
    log['paint_mean'].update(front_panels=(srgb(col[fr][::7]).mean(0) * 255).round(1).tolist(), side_rear_panels=(srgb(col[sd][::7]).mean(0) * 255).round(1).tolist(), canvas=(srgb(col[part == P_CANVAS][::7]).mean(0) * 255).round(1).tolist(),
                             canvas_smooth=round(float(np.clip(sm[part == P_CANVAS], 0, 1).mean()), 3)); print('PAINT', log['paint_mean'])
    sm = np.clip((sm + .05 * (n2 - .5) + .12 * chip) * (1 - .75 * dirt), .02, .95); mt = np.clip(mt * (1 - .7 * dirt) + .5 * chip * (1 - dirt), 0, 1)
    # 높이 → 노멀: 캔버스 올, 발판 미끄럼막이 무늬, 고무 · 칠 잔 요철, 흙
    wv = np.sin(x * 2 * pi / .009) * np.sin((y + z) * 2 * pi / .009)
    h += canvas * (.00022 * wv + .0006 * (fbm(P, (14, 14, 30), 2, 51) - .5)) - .0007 * seam
    rb_ = (wear == 2) * (np.abs(z - RUNZ) < .01) * (nz > .8)
    u1 = (x + y) / .034; u2 = (x - y) / .034; dia = np.maximum(sstep(.16, .08, np.abs(u1 % 1 - .5)) * (np.abs(u2 % 1 - .5) < .36) * (np.floor(u1) % 2 == 0), sstep(.16, .08, np.abs(u2 % 1 - .5)) * (np.abs(u1 % 1 - .5) < .36) * (np.floor(u2) % 2 == 0))
    h += rb_ * .0011 * dia
    h += paint * .00022 * (n3 - .5) + rubber * .0005 * (fbm(P, 60, 2, 52) - .5) + .0010 * dirt * (fbm(P, 50, 2, 53) - .5) - .0003 * chip
    return (H, W, val, idx, col, sm, mt, h, nb, ao, dens)


ppm = uvpm_body * BODY_PX
R_ = compose_body(MB); del MB
base, ms, nrm, occ = finish(*R_, ppm, srgb(lin(PAINT) * .6)); valb = R_[2]
log['body_brightness'] = stats(base, valb); print('BRIGHT body', log['body_brightness'], round(time.time() - T0, 1)); sys.stdout.flush()


def save(arr, name, gray=False, jpg=False):
    h, w = arr.shape[:2]
    if arr.shape[2] == 3: arr = np.concatenate([arr, np.ones((h, w, 1), np.float32)], 2)
    elif arr.shape[2] == 1: arr = np.concatenate([np.repeat(arr, 3, 2), np.ones((h, w, 1), np.float32)], 2)
    im = bpy.data.images.new(name, w, h, alpha=not jpg); im.colorspace_settings.name = 'Non-Color'
    im.pixels.foreach_set(np.ascontiguousarray(arr, np.float32).ravel()); p = os.path.join(OUT, name)
    if gray:
        s = sc.render.image_settings; s.file_format = 'PNG'; s.color_mode = 'BW'; s.color_depth = '8'
        sc.view_settings.view_transform = 'Raw'; sc.view_settings.look = 'None'; im.save_render(p, scene=sc)
    elif jpg:
        s = sc.render.image_settings; s.file_format = 'JPEG'; s.color_mode = 'RGB'; s.quality = 95
        sc.view_settings.view_transform = 'Raw'; sc.view_settings.look = 'None'; im.save_render(p, scene=sc)
    else:
        im.filepath_raw = p; im.file_format = 'PNG'; im.save()
    bpy.data.images.remove(im)


half = lambda a: (a[0::2, 0::2] + a[1::2, 0::2] + a[0::2, 1::2] + a[1::2, 1::2]) / 4


def half_n(a):
    n = half(a) * 2 - 1; n /= np.maximum(np.linalg.norm(n, axis=2, keepdims=True), 1e-6); return n * .5 + .5


save(base, 'T_GMC_Truck_BaseColor.jpg', jpg=True); save(half_n(nrm), 'T_GMC_Truck_Normal.jpg', jpg=True); save(half(ms), 'T_GMC_Truck_MetallicSmoothness.png'); save(half(occ), 'T_GMC_Truck_Occlusion.png', True)
log['tex'] = dict(body_base=[BODY_PX, BODY_PX], body_other=[BODY_PX // 2] * 2, body_fill=round(float(valb.mean()), 3))
del base, ms, nrm, occ, R_

# ── 짐칸 나무 합성 ──
WPAINT = (100, 100, 70); WOOD_L = (150, 132, 104); WOOD_D = (98, 82, 62); WGREY = (128, 122, 110); IRON = (72, 72, 54)
RAIL_Z = [float(cen(r)[2]) for r in M['rails']]; POST_Y = [float(cen(p)[1]) for p in M['posts']]; FPOST_X = [float(cen(p)[0]) for p in M['fposts']]
BEAM_Y = (-.42, .14, .68, 1.34, 2.04, 2.72, float(M['floor'][1][1]) - .03)


def compose_wood(Mx):
    H, W, val, idx, part, wear, dens, pid, tpl, P, Nn, ao, e, nb = unpack(Mx)
    n = len(idx); npl = max(PLANKS) + 1
    T_ax = np.zeros(npl, np.int8); T_lo = np.zeros((npl, 3), np.float32); T_hi = np.ones((npl, 3), np.float32)
    for k, (ax, lo, hi, kind) in PLANKS.items(): T_ax[k] = ax; T_lo[k] = lo; T_hi[k] = hi
    pid = np.clip(pid, 0, npl - 1); ax = T_ax[pid]; lo = T_lo[pid]; hi = T_hi[pid]; ar = np.arange(n)
    hsh = lambda k: np.modf(np.abs(np.sin(pid * (12.9898 + k * 3.7) + k * 78.233) * 43758.5453))[0].astype(np.float32)   # 판마다 다른 값 0~1
    r1, r2, r3, r4, r5 = hsh(1), hsh(2), hsh(3), hsh(4), hsh(5)
    al = P[ar, ax]; c1i = np.where(ax == 0, 1, 0); c2i = np.where(ax == 2, 1, 2); c1 = P[ar, c1i]; c2 = P[ar, c2i]                  # 결 방향 · 가로 두 축
    L0 = lo[ar, ax]; L1 = hi[ar, ax]; end = np.minimum(al - L0, L1 - al)                                                             # 판 끝까지 거리
    m1 = (lo[ar, c1i] + hi[ar, c1i]) / 2; m2 = (lo[ar, c2i] + hi[ar, c2i]) / 2
    # 통나무에서 켠 판: 나이테 중심(수심)은 판 밖 어딘가, 결은 판마다 조금 비스듬하다 → 넓은 면은 산 무늬 · 곧은결, 끝면은 둥근 나이테
    o1 = m1 + (r1 - .5) * .22 + (al - L0) * (r3 - .5) * .012; o2 = m2 - .05 - r2 * .16 + (al - L0) * (r4 - .5) * .010
    Q = np.stack([al * .7 + r5 * 37, (c1 - m1) * 9 + r1 * 11, (c2 - m2) * 9 + r2 * 13], 1)
    rr = np.hypot(c1 - o1, c2 - o2) + .012 * (fbm(Q, 1.0, 2, 61) - .5)
    ring = .5 + .5 * np.sin(rr * 2 * pi / (.0075 + .004 * r3)); late = sstep(ring, .55, .95)                                         # 늦은재(어두운 줄)
    fib = fbm(np.stack([al * 2.5 + r5 * 9, c1 * 170, c2 * 170], 1), 1.0, 2, 62)                                                      # 가는 섬유 줄
    tone = 1 + .26 * (r1 - .5) + .10 * (fbm(Q, .35, 2, 63) - .5); warm = (r2 - .5) * .10
    wood = (lin(WOOD_L)[None, :] * (1 - late[:, None] * .75) + lin(WOOD_D)[None, :] * late[:, None] * .75) * (.86 + .28 * fib)[:, None]
    wood = wood * (1 - .45) + lin(WGREY)[None, :] * .45 * (.8 + .4 * fib)[:, None]                                                    # 비바람에 잿빛으로 바랜 나무
    wood *= np.stack([tone * (1 + warm), tone, tone * (1 - warm)], 1)
    crack = sstep(fbm(np.stack([al * 1.3 + r4 * 5, c1 * 60 + r1 * 7, c2 * 60 + r2 * 7], 1), 1.0, 2, 64), .70, .76) * sstep(fib, .35, .6)   # 결 따라 갈라진 틈
    crack = np.maximum(crack, sstep(.10 - end, 0, .10) * sstep(vnoise(np.stack([al * 3, c1 * 90 + r3 * 5, c2 * 90], 1), 1.0, 65), .60, .70))   # 판 끝 갈라짐
    isw = part != W_IRON
    # 칠: 올리브 드랩이 결을 따라 벗겨진다. 밟는 곳(바닥 가운데 · 뒤끝) · 앉는 곳 · 손 닿는 위 가로대 · 모서리 · 판 끝일수록 더
    x, y, z = P[:, 0], P[:, 1], P[:, 2]; nz = Nn[:, 2]; up = nz > .7
    pn = fbm(np.stack([al * 1.6 + r5 * 21, c1 * 26 + r1 * 3, c2 * 26 + r2 * 3], 1), 1.0, 3, 66) * .75 + .25 * fbm(P, 2.2, 2, 67)
    keep = np.full(n, .80, np.float32)
    fl = (part == W_FLOOR) & up; aisle = sstep(.85 - np.abs(x), 0, .5); rear_ = sstep(y, 2.2, 3.2)
    keep[fl] = .50 - .22 * aisle[fl] - .16 * rear_[fl]
    keep[(part == W_SILL) & up] = .30; keep[(part == W_BENCH) & up] = .38; keep[(part == W_BENCH) & ~up] = .75
    top_rail = (part == W_RAIL) & (z > RAIL_Z[-1] + .04) & up; keep[top_rail] = .35
    keep[part == W_POST] = .74; keep[part == W_UNDER] = .9; keep[(part == W_RAIL) & ~up] = .70
    keep = keep + .22 * (r3 - .5) - .30 * sstep(e * sstep(ao, .5, .8), .10, .35) - .22 * sstep(.14 - end, 0, .14)
    pm = sstep(keep - pn, -.04, .04) * isw                                                                                           # 1 = 칠 남음
    thin = sstep(keep - pn, .0, .22)                                                                                                 # 남은 칠도 가장자리는 얇아 결이 비친다
    pcol = lin(WPAINT)[None, :] * np.stack([tone * (1 + warm * .5), tone, tone * (1 - warm * .5)], 1) * (1 - .10 * late * (1 - thin))[:, None]
    pcol *= (1 + .16 * (fbm(P, 1.3, 2, 68) - .5))[:, None]
    col = wood * (1 - pm[:, None]) + pcol * pm[:, None]
    col *= (1 - .55 * crack * isw * (1 - .65 * pm))[:, None]
    # 못 머리(바닥 판 · 가로 보 자리마다 2개) · 볼트 아래 녹물
    nail = np.zeros(n, np.float32); rust = np.zeros(n, np.float32)
    f_ = np.nonzero(fl)[0]
    if len(f_):
        w_lo = lo[f_, 0]; w_hi = hi[f_, 0]
        for by in BEAM_Y:
            for cxn in (w_lo + .032, w_hi - .032):
                d = np.hypot(x[f_] - cxn, y[f_] - by - (r4[f_] - .5) * .02)
                nail[f_] = np.maximum(nail[f_], sstep(.0065, .0045, d)); rust[f_] = np.maximum(rust[f_], sstep(.035, .0, np.hypot((x[f_] - cxn) * 2.2, y[f_] - by)) * .45)
    rl = np.nonzero((part == W_RAIL) & (np.abs(nz) < .4))[0]
    if len(rl):
        side = ax[rl] == 1; a_ = np.where(side, y[rl], x[rl])
        for zc_ in RAIL_Z:
            for pv in POST_Y + FPOST_X:
                ok = np.isin(pv, POST_Y) == side if False else (side if pv in POST_Y else ~side)
                dz_ = zc_ - z[rl]; s_ = ok & (np.abs(a_ - pv) < .012) & (dz_ > .0) & (dz_ < .07)
                rust[rl[s_]] = np.maximum(rust[rl[s_]], (1 - dz_[s_] / .07) * (1 - np.abs(a_[s_] - pv) / .012) * .55)
    col = mix(col, lin(RUST) * (.8 + .4 * fib)[:, None], rust * isw); col = mix(col, lin((34, 31, 29)), nail)
    # 쇠붙이(볼트 · 너트 · 기둥 꽂이)
    ir = ~isw; n3 = fbm(P, 22, 2, 69)
    col[ir] = lin(IRON)[None, :] * (.8 + .4 * n3[ir])[:, None]; col = mix(col, lin((84, 60, 44)) * (.8 + .4 * n3)[:, None], ir * sstep(fbm(P, 5, 3, 70) + .5 * (fbm(P, .9, 1, 72) - .5), .52, .74) * .55)   # 칠한 쇠, 녹은 군데군데만
    # 흙: 바닥 틈 · 구석에 쌓인 흙, 군홧발 자국 얼룩, 아래쪽
    cav = sstep(.90 - ao, 0, .5); n2 = fbm(P, 3.2, 3, 71)
    dirt = np.clip(.55 * cav * (.5 + n3) + fl * .38 * sstep(n2, .42, .68) + .12 * up + .25 * sstep(1.5 - z, 0, .25) * (~fl), 0, .8)
    col = mix(col, lin((118, 104, 80)) * (.82 + .36 * n3)[:, None], dirt)
    col *= (.50 + .50 * ao ** 1.15)[:, None]                                                                                         # 나무 재질에는 Occlusion 칸을 안 쓰므로 그늘을 색에 넣는다
    sm = np.clip(.07 + .12 * pm * (1 - dirt) + .25 * ir, .02, .5); mt = ir * .5 * (1 - dirt)
    h = isw * ((1 - pm * .75) * (.00045 * (ring - .5) + .00030 * (fib - .5)) - .0012 * crack) + .0005 * pm * (pn - .5) - .0006 * nail + .0008 * dirt * (n3 - .5)
    return (H, W, val, idx, col, sm, mt, h, nb, ao, dens)


R_ = compose_wood(MW); del MW
base, ms, nrm, occ = finish(*R_, uvpm_wood * WOOD_PX, srgb(lin(WPAINT) * .6)); valw = R_[2]
log['wood_brightness'] = stats(base, valw); print('BRIGHT wood', log['wood_brightness'], round(time.time() - T0, 1))
save(base, 'T_DawnTruck_Wood.png'); save(nrm, 'T_DawnTruck_Wood_Normal.png')
log['tex'].update(wood_base=[WOOD_PX, WOOD_PX], wood_fill=round(float(valw.mean()), 3)); del base, ms, nrm, occ, R_
print('textures', round(time.time() - T0, 1)); sys.stdout.flush()

# ── 바퀴 복제 · 재질 · 내보내기 ──
place_wheels(body); shade(body, 38)
_bm = bmesh.new(); _bm.from_mesh(body.data); _tl = _bm.faces.layers.int['tpl']; wl = {}
for k in (1, 2, 3, 11, 12, 13):
    co = np.array([v.co for f in _bm.faces if f[_tl] == k for v in f.verts]); cy = np.round(co[:, 1] / .01) * .01
    for yv in np.unique(np.round((co[:, 1].min() + co[:, 1].max()) / 2, 3)):
        wl[str(k)] = dict(x=[round(float(co[:, 0].min()), 4), round(float(co[:, 0].max()), 4)], y=round(float((co[:, 1].min() + co[:, 1].max()) / 2), 4), z=round(float((co[:, 2].min() + co[:, 2].max()) / 2), 4),
                          r=round(float((co[:, 2].max() - co[:, 2].min()) / 2), 4), ground=round(float(co[:, 2].min()), 4), y_span=[round(float(co[:, 1].min()), 3), round(float(co[:, 1].max()), 3)])
_bm.free(); log['wheels'] = wl
log['tris'] = dict(GMC_Body=tris(body), CargoRack=tris(racko))
strip_attrs(); add_glass()


def build_mat(m, base, nrm_, occ_, ms_, smooth):
    m.use_nodes = True; nt = m.node_tree
    for n in list(nt.nodes): nt.nodes.remove(n)
    out = nt.nodes.new('ShaderNodeOutputMaterial'); p = nt.nodes.new('ShaderNodeBsdfPrincipled'); nt.links.new(p.outputs[0], out.inputs['Surface'])

    def tex(n, cs):
        t = nt.nodes.new('ShaderNodeTexImage'); t.image = bpy.data.images.load(os.path.join(OUT, n), check_existing=True); t.image.colorspace_settings.name = cs; return t
    tb = tex(base, 'sRGB')
    if occ_:
        mul = nt.nodes.new('ShaderNodeMix'); mul.data_type = 'RGBA'; mul.blend_type = 'MULTIPLY'; mul.inputs['Factor'].default_value = .6
        ci = [s for s in mul.inputs if s.type == 'RGBA']; co = [s for s in mul.outputs if s.type == 'RGBA'][0]
        nt.links.new(tb.outputs[0], ci[0]); nt.links.new(tex(occ_, 'Non-Color').outputs[0], ci[1]); nt.links.new(co, p.inputs['Base Color'])
    else: nt.links.new(tb.outputs[0], p.inputs['Base Color'])
    if ms_:
        t2 = tex(ms_, 'Non-Color'); sep = nt.nodes.new('ShaderNodeSeparateColor'); nt.links.new(t2.outputs[0], sep.inputs[0]); nt.links.new(sep.outputs[0], p.inputs['Metallic'])
        inv = nt.nodes.new('ShaderNodeMath'); inv.operation = 'SUBTRACT'; inv.inputs[0].default_value = 1; nt.links.new(t2.outputs['Alpha'], inv.inputs[1]); nt.links.new(inv.outputs[0], p.inputs['Roughness'])
    else: p.inputs['Roughness'].default_value = 1 - smooth
    nm = nt.nodes.new('ShaderNodeNormalMap'); nt.links.new(tex(nrm_, 'Non-Color').outputs[0], nm.inputs['Color']); nt.links.new(nm.outputs[0], p.inputs['Normal'])


build_mat(mat_body, 'T_GMC_Truck_BaseColor.jpg', 'T_GMC_Truck_Normal.jpg', 'T_GMC_Truck_Occlusion.png', 'T_GMC_Truck_MetallicSmoothness.png', .28)
build_mat(mat_wood, 'T_DawnTruck_Wood.png', 'T_DawnTruck_Wood_Normal.png', None, None, .12)
mat_glass.use_nodes = True; _p = mat_glass.node_tree.nodes.get('Principled BSDF')
if _p: _p.inputs['Base Color'].default_value = (.55, .62, .60, 1); _p.inputs['Roughness'].default_value = .08; _p.inputs['Alpha'].default_value = .25
bpy.data.materials.remove(bm_)
export(FBX)
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, 'truck_polish.blend'))

# ── 확인: FBX 를 다시 읽어 이름 · 재질 칸 · 크기 · 짐칸 높이 · 바퀴를 원본과 견준다 ──
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=FBX); sc2 = bpy.context.scene; bpy.context.view_layer.update()
chk = {}; allv = []
for o in sorted(sc2.objects, key=lambda o: o.name):
    Wd = np.array([o.matrix_world @ v.co for v in o.data.vertices]); allv.append(Wd); o.data.calc_loop_triangles(); uv = np.array([d.uv for d in o.data.uv_layers.active.data])
    chk[o.name] = dict(mesh=o.data.name, parent=o.parent.name if o.parent else None, slots=[s.material.name if s.material else None for s in o.material_slots],
                       origin=[round(v_, 5) for v_ in o.matrix_world.translation], identity=bool(max(abs(a - b) for ra, rb in zip(o.matrix_world, Matrix.Identity(4)) for a, b in zip(ra, rb)) < 1e-4),
                       bmin=Wd.min(0).round(4).tolist(), bmax=Wd.max(0).round(4).tolist(), tris=len(o.data.loop_triangles), uv_min=uv.min(0).round(4).tolist(), uv_max=uv.max(0).round(4).tolist())
allv = np.concatenate(allv); rk = sc2.objects['CargoRack']
up_z = sorted({round(float((rk.matrix_world @ p.center).z), 3) for p in rk.data.polygons if p.normal.z > .99 and p.area > .02})
src = log['measure']
cmp_ = dict(size_new=(allv.max(0) - allv.min(0)).round(4).tolist(), size_src=(np.array(src['all_hi']) - np.array(src['all_lo'])).round(4).tolist(), bmin_new=allv.min(0).round(4).tolist(), bmax_new=allv.max(0).round(4).tolist(),
            bmin_src=src['all_lo'], bmax_src=src['all_hi'], rack_up_faces_z=up_z, floor_top_src=round(src['floor'][1][2], 4), bench_top_src=round(src['bench'][1][2], 4), rail_top_src=src['rails_z'][-1][1],
            rack_rear_y_new=chk['CargoRack']['bmax'][1], rack_rear_y_src=round(src['floor'][1][1], 4), wheel_axles_src=src['axles_y'], wheel_zc_src=src['wheel_zc'], wheel_r_src=src['wheel_r'], ground_src=src['ground_z'])
dsz = np.abs(np.array(cmp_['size_new']) - np.array(cmp_['size_src']))
cmp_['ok'] = bool(sorted(chk) == ['CargoRack', 'GMC_Body'] and chk['GMC_Body']['slots'] == SLOTS['GMC_Body'] + ['Glass'] and chk['CargoRack']['slots'] == SLOTS['CargoRack'] and all(chk[k]['identity'] for k in chk)
                  and dsz.max() <= .02 and cmp_['floor_top_src'] in [round(v_, 2) for v_ in up_z] or False)
cmp_['ok'] = bool(cmp_['ok'] and round(cmp_['bench_top_src'], 2) in [round(v_, 2) for v_ in up_z] and round(cmp_['rail_top_src'], 2) in [round(v_, 2) for v_ in up_z] and abs(cmp_['rack_rear_y_new'] - cmp_['rack_rear_y_src']) < .002
                  and chk['GMC_Body']['tris'] <= 45000 and chk['CargoRack']['tris'] <= 6000
                  and all(abs(w['z'] - src['wheel_zc']) < .002 and abs(w['r'] - src['wheel_r']) < .002 and abs(w['ground'] - src['ground_z']) < .002 for w in log['wheels'].values()))
log['reimport'] = chk; log['compare'] = cmp_; log['options'] = dict(keep_wheel_x=KEEP_WHEEL_X); log['seconds'] = round(time.time() - T0, 1)
json.dump(log, open(os.path.join(OUT, 'truck_polish_log.json'), 'w'), indent=1, default=float)
print('LOG', json.dumps({k: log[k] for k in ('tris', 'glass_tris', 'slots_new', 'paint_mean', 'texel', 'tex', 'body_brightness', 'wood_brightness', 'wheels', 'bake_device', 'seconds')}, default=float))
print('CHECK', json.dumps(cmp_, default=float))
