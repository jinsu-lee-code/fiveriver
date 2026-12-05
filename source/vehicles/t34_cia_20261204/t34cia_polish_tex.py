# t34cia_polish.py 의 뒷부분 (exec 로 이어 돈다): UV → 굽기(Cycles) → 텍스처 합성(numpy) → 조립 · 내보내기 · 확인
BODY = [hull, turret, gun]
vl = bpy.context.view_layer


def select(objs):
    if bpy.context.mode != 'OBJECT': bpy.ops.object.mode_set(mode='OBJECT')
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs: o.select_set(True)
    vl.objects.active = objs[0]


def unwrap(objs, u_scale):
    """fix 0 = 자동 펼침(면 방향별), 2 = 직접 편 섬(포탑 벽) → 함께 텍셀 밀도 맞추고 채워 넣기. fix 1 = 고정 칸이라 건드리지 않는다"""
    select(objs); bpy.ops.object.mode_set(mode='EDIT'); sc.tool_settings.use_uv_select_sync = True; bpy.ops.mesh.select_mode(type='FACE')
    def pick(fn):
        for o in objs:
            bm = bmesh.from_edit_mesh(o.data); fx = bm.faces.layers.int['fix']; pt = bm.faces.layers.int['part']; uv = bm.loops.layers.uv.active
            for f in bm.faces:
                f.select = bool(fn(f[fx], f[pt]))
            bm.select_flush_mode(); bmesh.update_edit_mesh(o.data)
    pick(lambda fx, pt: fx == 0)
    bpy.ops.uv.smart_project(angle_limit=math.radians(66), island_margin=0.0, area_weight=0.0, correct_aspect=True, scale_to_bounds=False)
    pick(lambda fx, pt: fx != 1)
    bpy.ops.uv.average_islands_scale()
    for o in objs:                                                                               # 밑면(그늘)은 텍셀을 덜 쓴다
        bm = bmesh.from_edit_mesh(o.data); fx = bm.faces.layers.int['fix']; pt = bm.faces.layers.int['part']; uv = bm.loops.layers.uv.active
        for f in bm.faces:
            if f[fx] == 0 and f[pt] == P_UNDER:
                for l in f.loops: l[uv].uv *= .45
        bmesh.update_edit_mesh(o.data)
    bpy.ops.uv.pack_islands(rotate=True, margin_method='FRACTION', margin=.0016, shape_method='AABB')
    a3 = a2 = 0.0
    for o in objs:
        bm = bmesh.from_edit_mesh(o.data); fx = bm.faces.layers.int['fix']; pt = bm.faces.layers.int['part']; uv = bm.loops.layers.uv.active
        for f in bm.faces:
            if f[fx] == 1: continue
            for l in f.loops: l[uv].uv.x *= u_scale
            if f[pt] != P_UNDER:
                p = [l[uv].uv for l in f.loops]; a3 += f.calc_area()
                a2 += abs(sum(p[i].x * p[(i + 1) % len(p)].y - p[(i + 1) % len(p)].x * p[i].y for i in range(len(p)))) / 2
        bmesh.update_edit_mesh(o.data)
    bpy.ops.object.mode_set(mode='OBJECT')
    return math.sqrt(a2 / u_scale / a3)                                                          # 펼친 정사각 기준 UV 길이 / m


uvpm_body = unwrap(BODY, BODY_W / AW); uvpm_trk = unwrap([tpl], 1.0)
trackL = add('TrackL', assemble_track(tpl.data, tparts, 'TrackL', False), mat_track); trackR = add('TrackR', assemble_track(tpl.data, tparts, 'TrackR', True), mat_track)
log['tris'].update(TrackL=tris(trackL), TrackR=tris(trackR))
log['texel'] = dict(body_px_per_m=round(uvpm_body * AW, 1), track_px_per_m=round(uvpm_trk * 2048, 1))
print('UV', log['texel'], round(time.time() - T0, 1))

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
n_out = N('ShaderNodeOutputMaterial'); n_em = N('ShaderNodeEmission'); n_pr = N('ShaderNodeBsdfPrincipled'); n_img = N('ShaderNodeTexImage')
n_geo = N('ShaderNodeNewGeometry'); n_att = N('ShaderNodeAttribute', attribute_name='part', attribute_type='GEOMETRY')
n_bev = N('ShaderNodeBevel', samples=8); n_bev2 = N('ShaderNodeBevel', samples=8)
n_bev.inputs['Radius'].default_value = .028; n_bev2.inputs['Radius'].default_value = .009
n_pos = N('ShaderNodeVectorMath', operation='MULTIPLY_ADD'); n_pos.inputs[1].default_value = (.05, .05, .05); n_pos.inputs[2].default_value = (.5, .5, .5)
n_nrm = N('ShaderNodeVectorMath', operation='MULTIPLY_ADD'); n_nrm.inputs[1].default_value = (.5, .5, .5); n_nrm.inputs[2].default_value = (.5, .5, .5)
n_prt = N('ShaderNodeMath', operation='ADD'); n_prt.inputs[1].default_value = 1
n_dot = N('ShaderNodeVectorMath', operation='DOT_PRODUCT')
nt.links.new(n_geo.outputs['Position'], n_pos.inputs[0]); nt.links.new(n_geo.outputs['Normal'], n_nrm.inputs[0]); nt.links.new(n_att.outputs['Fac'], n_prt.inputs[0])
nt.links.new(n_bev.outputs[0], n_dot.inputs[0]); nt.links.new(n_geo.outputs['Normal'], n_dot.inputs[1]); nt.links.new(n_bev2.outputs[0], n_pr.inputs['Normal'])
PASS = {'pos': (n_pos.outputs[0], 'EMIT', 1), 'nrm': (n_nrm.outputs[0], 'EMIT', 4), 'part': (n_prt.outputs[0], 'EMIT', 1), 'edge': (n_dot.outputs['Value'], 'EMIT', 12),
        'ao': (None, 'AO', 96), 'nmap': (None, 'NORMAL', 12)}


def bake_set(objs, size, hide):
    """objs 를 같은 그림에 굽는다. 돌려주는 값: {패스: (H,W,3) float32}"""
    for o in sc.objects: o.hide_render = o in hide
    saved = [(o, o.data.materials[0]) for o in objs]
    for o in objs: o.data.materials[0] = bm_
    out = {}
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
        for o in objs:
            select([o]); bpy.ops.object.bake(type=typ, margin=12, margin_type='EXTEND', use_clear=False)
        a = np.empty(size * size * 4, np.float32); img.pixels.foreach_get(a); out[name] = a.reshape(size, size, 4)[..., :3].copy(); bpy.data.images.remove(img)
        print('  bake', name, round(time.time() - T0, 1)); sys.stdout.flush()
    for o, m in saved: o.data.materials[0] = m
    for o in sc.objects: o.hide_render = False
    return out


try: sc.world.light_settings.distance = .7
except Exception: pass
MB = bake_set(BODY, AW, [tpl]); MT = bake_set([tpl], 2048, BODY + [trackL, trackR])


# ── 합성 ──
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
    for o in range(octs): a += amp * vnoise(P, freq * 2 ** o, seed + o * 7.3); tot += amp; amp *= .5
    return a / tot


sstep = lambda x, a, b: (lambda t: t * t * (3 - 2 * t))(np.clip((x - a) / (b - a), 0, 1))
lin = lambda rgb: np.array([(c / 255) ** 2.2 for c in rgb], np.float32)
srgb = lambda a: np.clip(a, 0, 1) ** (1 / 2.2)
PAINT = (79, 80, 56)                                                                             # 4BO 에 가까운 어두운 녹색
COL = {P_ROLLED: PAINT, P_CAST: (77, 78, 55), P_RUBBER: (40, 40, 38), P_STEEL: (45, 42, 38), P_WORN: (84, 81, 77), P_UNDER: (58, 60, 40), P_SOOT: (22, 21, 19)}
SMO = {P_ROLLED: .26, P_CAST: .24, P_RUBBER: .15, P_STEEL: .20, P_WORN: .30, P_UNDER: .21, P_SOOT: .04}
MET = {P_ROLLED: 0, P_CAST: 0, P_RUBBER: 0, P_STEEL: .45, P_WORN: .6, P_UNDER: 0, P_SOOT: 0}
DIRT = (100, 92, 75); BARE = (45, 43, 40); SOOT = (30, 28, 25); RUST = (90, 60, 40); SHINY = (88, 85, 81); WEARC = (95, 94, 70); WEARS = (102, 100, 76); GRIME = (55, 55, 42); DUST = (110, 100, 80); CHIPD = (70, 68, 60); TREAD = (85, 70, 55)


from mathutils.bvhtree import BVHTree
F_LO = np.array((-2.0, -5.5, -.5)); F_N = 4096


def f_keys(pts, cell):
    if len(pts) == 0: return np.zeros(0, np.int64)
    q = np.floor((np.asarray(pts) - F_LO) / cell).astype(np.int64); return np.unique(q[:, 0] + F_N * (q[:, 1] + F_N * q[:, 2]))


def f_has(keys, q):
    k = q[:, 0] + F_N * (q[:, 1] + F_N * q[:, 2]); pos = np.clip(np.searchsorted(keys, k), 0, max(len(keys) - 1, 0)); return keys[pos] == k if len(keys) else np.zeros(len(k), bool)


def f_tri(keys, P, cell):
    """희소 격자를 텍셀 위치에서 삼선형 보간 → 모서리에서 한 칸 안이 매끈한 띠가 된다"""
    out = np.zeros(len(P), np.float32)
    for c0 in range(0, len(P), 2000000):
        g = (P[c0:c0 + 2000000] - F_LO) / cell - .5; i0 = np.floor(g).astype(np.int64); f = (g - i0).astype(np.float32); acc = np.zeros(len(g), np.float32)
        for dx in (0, 1):
            for dy in (0, 1):
                for dz in (0, 1):
                    acc += f_has(keys, i0 + (dx, dy, dz)) * (f[:, 0] if dx else 1 - f[:, 0]) * (f[:, 1] if dy else 1 - f[:, 1]) * (f[:, 2] if dz else 1 - f[:, 2])
        out[c0:c0 + 2000000] = acc
    return out


def edge_field(objs):
    """날카로운 볼록 모서리를 종류별로 모은다: wear = 사람 · 장비가 닿아 칠이 닳는 곳, grime = 포탑 지붕 둘레 용접 비드(때), part = 작은 부품(그 아래로 때 자국이 흐른다).
    큰 장갑판끼리의 이음(용접선) · 볼트 · 큐폴라 관측창 테 · 환기구 테 · 포방패 옆과 위 모서리는 닳음에서 뺀다"""
    wear, grime, part, strong, chipd = [], [], [], [], []
    for o in objs:
        bm = bmesh.new(); bm.from_mesh(o.data); bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-4); bm.normal_update(); Mw = o.matrix_world; bvh = BVHTree.FromBMesh(bm)
        for ed in bm.edges:
            lf = ed.link_faces
            if len(lf) > 2 or len(lf) == 0: continue
            if len(lf) == 2 and not (ed.is_convex and lf[0].normal.angle(lf[1].normal, 0) > math.radians(28)): continue
            if len(lf) == 1:                                                                     # 판 끝: 같은 평면의 다른 면이 바로 이어지면 모서리가 아니다
                mid_ = (ed.verts[0].co + ed.verts[1].co) / 2; out_ = mid_ - lf[0].calc_center_median(); d_ = ed.verts[1].co - ed.verts[0].co
                out_ = out_ - d_ * (out_.dot(d_) / max(d_.length_squared, 1e-12))
                if out_.length > 1e-9:
                    hit = bvh.find_nearest(mid_ + out_.normalized() * .006)
                    if hit[0] is not None and hit[3] < .0015 and abs(hit[1].dot(lf[0].normal)) > .97 and hit[2] != lf[0].index: continue
            a, c = np.array(Mw @ ed.verts[0].co), np.array(Mw @ ed.verts[1].co); Ln = float(np.linalg.norm(c - a)); m = (a + c) / 2
            ar = [f.calc_area() for f in lf]; pts = a + (c - a) * np.linspace(0, 1, int(Ln / .002) + 2)[:, None]
            if max(ar) < .05: part.append(pts)
            if Ln < .02: continue                                                                # 볼트 같은 잔 모서리
            keep = True; fa = False
            if o.name == 'Hull':
                fender = abs(m[0]) > XL + .02 and abs(m[2] - ZS) < .26 and (abs(m[0]) > XO - .03 or m[1] < yg(ZS) - .15)      # 흙받기 앞끝 · 바깥 모서리
                fa = abs(m[0]) > XL + .02 and abs(m[2] - ZS) < .26                                                            # 흙받기의 모든 모서리
                nose = abs(m[2] - ZN) < .03 and m[1] < yg(ZN) + .05 and abs(m[0]) < XL                                       # 앞 경사판 아래 모서리
                if (min(ar) > .12 or (len(lf) == 1 and max(ar) > .12)) and not (fender or nose): keep = False                # 큰 판끼리의 이음 = 용접선
                if fender: strong.append(pts)                    # 흙받기 앞끝 · 바깥 모서리 = 더 닳는다
            elif o.name == 'Turret':
                zr = zroof(m[1])
                if m[2] > zr + .012: keep = m[2] > 2.60 or (m[0] < -.05 and m[1] < .5 and m[2] < zr + .08)                   # 지붕 위: 큐폴라 뚜껑 · 장전수 해치만
                elif m[2] > zr - .07 and Ln > .05:
                    keep = m[1] < -1.25                                                                                      # 지붕 둘레: 앞쪽 모서리만 닳음, 나머지 비드는 때
                    if keep: strong.append(pts)
                    if not keep and m[2] > zr - .004: grime.append(pts)
            elif o.name == 'Gun': keep = m[1] < GUN_O.y - .40                                                                # 방패는 앞쪽 포신 덮개 · 포구만
            if keep: wear.append(pts)
            if Ln >= .03 and (keep or fa or max(ar) < .05): chipd.append(pts)                    # 어두운 칠 벗겨짐 조각이 생길 수 있는 모서리
        bm.free()
    cat = lambda l: np.concatenate(l) if l else np.zeros((0, 3))
    F = dict(wear=f_keys(cat(wear), .01), grime=f_keys(cat(grime), .01), part=f_keys(cat(part), .03), strong=f_keys(cat(strong), .01), chipd=f_keys(cat(chipd), .01))
    print('edge_field', {k: len(v) for k, v in F.items()}); return F


def streaks(F, P, Nn, sel):
    """세운 면에서 면을 따라 위로 올라가며 작은 부품을 찾는다. 부품 아래 10~60 cm 에만 가는 때 자국(폭 3 cm 칸의 절반만)"""
    out = np.zeros(len(P), np.float32); ii = np.nonzero(sel)[0]
    for c0 in range(0, len(ii), 1500000):
        j = ii[c0:c0 + 1500000]; p = P[j].astype(np.float64); n = Nn[j].astype(np.float64); n /= np.linalg.norm(n, axis=1)[:, None] + 1e-9
        up = -n * n[:, 2:3]; up[:, 2] += 1; up /= np.linalg.norm(up, axis=1)[:, None] + 1e-9
        hd = np.stack([-n[:, 1], n[:, 0]], 1); hd /= np.linalg.norm(hd, axis=1)[:, None] + 1e-9
        hc = p[:, 0] * hd[:, 0] + p[:, 1] * hd[:, 1]; col_ = np.floor(hc / .03); fr = hc / .03 - col_
        key = col_ * 7.13 + np.round(n[:, 0] * 6) * 91.7 + np.round(n[:, 1] * 6) * 37.3
        r1 = np.modf(np.abs(np.sin(key * 12.9898) * 43758.5453))[0]; r2 = np.modf(np.abs(np.sin(key * 78.233) * 12543.123))[0]
        d = np.full(len(j), 9.0)
        for t in np.arange(.03, .62, .025):
            q = np.floor((p + up * t + n * .012 - F_LO) / .03).astype(np.int64); h = f_has(F['part'], q) & (d > 8); d[h] = t
        Lg = .10 + .50 * r2
        out[j] = (r1 < .5) * (d < Lg) * np.clip(1 - d / Lg, 0, 1) ** .7 * np.sin(np.pi * fr) ** 1.5
    return out



EDGEF = None; MASKS = {}


def compose(M, ppm_u, ppm_v, track):
    H, W = M['part'].shape[:2]; val = M['part'][..., 0] > .5; idx = np.nonzero(val.ravel())[0]
    part = np.rint(M['part'][..., 0].ravel()[idx] - 1).astype(np.int8)
    P = (M['pos'].reshape(-1, 3)[idx] - .5) / .05; Nn = M['nrm'].reshape(-1, 3)[idx] * 2 - 1
    E2 = M['edge'][..., 0]; vf = val.astype(np.float32); R5 = (-1, 0, 1)                 # 모서리 마스크 흐림(5×5, 유효 텍셀만 평균 → 얇은 면에서도 끊기지 않는다)
    Eb = E2.copy(); den = sum(vf[2 + a:H - 2 + a, 2 + b:W - 2 + b] for a in R5 for b in R5); print('edge', np.percentile(1 - E2[val], [50, 80, 90, 95, 98]).round(4))
    Eb[2:-2, 2:-2] = np.where(den > 0, sum((E2 * vf)[2 + a:H - 2 + a, 2 + b:W - 2 + b] for a in R5 for b in R5) / np.maximum(den, 1), 1)
    ao = np.clip(M['ao'].reshape(-1, 3)[idx, 0], 0, 1); e = np.clip(1 - Eb.ravel()[idx], 0, 1)
    nb = M['nmap'].reshape(-1, 3)[idx] * 2 - 1
    paint = (part == P_ROLLED) | (part == P_CAST) | (part == P_UNDER); cast = part == P_CAST; metal = (part == P_STEEL) | (part == P_WORN)
    n1 = fbm(P, 1.1, 2, 1); n2 = fbm(P, 4.5, 3, 2); n3 = fbm(P, 19, 2, 3); n4 = vnoise(P, 75, 4); n5 = fbm(P, 2.2, 2, 5)
    col = np.zeros((len(idx), 3), np.float32); sm = np.zeros(len(idx), np.float32); mt = np.zeros(len(idx), np.float32)
    for k, c in COL.items(): m = part == k; col[m] = lin(c); sm[m] = SMO[k]; mt[m] = MET[k]
    tone = 1 + 1.1 * (n1 - .5) + .22 * (n2 - .5) + .08 * (n3 - .5)                               # 넓은 얼룩 · 칠 두께 차이
    if not track:                                                                                # 9차: 앞 경사판 위쪽 1/3 은 얼룩 대비를 30% 줄인다(판 전체가 구름 무늬로 보이지 않게)
        hg_ = (P[:, 2] - ZN) / (ZC - ZN); gl_ = (Nn[:, 2] > .80) & (Nn[:, 2] < .95) & (Nn[:, 1] < -.3) & (np.abs(Nn[:, 0]) < .2) & (np.abs(P[:, 1] - yg(P[:, 2])) < .02) & (P[:, 2] > ZN - .02) & (P[:, 2] < ZC + .02)   # 12차: 앞 경사판 본체(법선 위 성분 약 0.87, 경사판 평면 위). 옆판 · 판 위 부품은 들어가지 않는다
        brl = (np.abs(P[:, 0] - GUN_O.x) < .16) & (np.abs(P[:, 2] - GUN_O.z) < .16) & (P[:, 1] < GUN_O.y - .3)       # 포신
        yy_ = P[np.abs(P[:, 0]) > XL + .02, 1]; YC_ = float(yy_.min() + yy_.max()) / 2; YH_ = float(yy_.max() - yy_.min()) / 2; ey_ = sstep(np.abs(P[:, 1] - YC_), YH_ - 1.3, YH_ - .25)
        sdf_ = (np.abs(Nn[:, 0]) > .5) & (np.abs(P[:, 0]) > .9) & (P[:, 2] > ZS - .03) & (P[:, 2] < ZC + .02) & (P[:, 1] < YC_)   # 11차: 앞쪽 상부 옆판(좌우)
        gk_ = (1 - float(os.environ.get('T34_GLACIS_CUT', .5)) * gl_ * sstep(hg_, .58, .66)) * (1 - .5 * sdf_ * sstep(-P[:, 1], .3, .9))        # 앞쪽 옆판(y < −0.9 m 는 전부)은 얼룩 · 빗물 대비 절반                                                 # 10차: 경사판 위 1/3 의 얼룩 · 빗물 진폭 0.45
        tone = np.where(brl, 1 + .55 * (fbm(P, 6, 2, 1) - .5) + .22 * (n2 - .5) + .08 * (n3 - .5), 1 + (tone - 1) * gk_)   # 10차: 포신은 큰 얼룩 절반 + 무늬를 둘레 크기(약 0.15 m)로 잘게 → 길이 방향 띠가 안 생긴다
    col *= tone[:, None]; sm0 = sm.copy()
    if not track: col *= (1 + np.where(brl, .13 * (sstep(fbm(P, 6, 2, 52), .40, .60) - .5), .26 * gk_ * (sstep(fbm(P, 1.4, 2, 52), .40, .60) - .5)))[:, None]         # 0.5~1 m 큰 얼룩(밝기 ±8 쯤)
    gkf_ = 1 if track else gk_ * np.where(brl, .5, 1)
    fade = np.clip(sstep(n5, .40, .75) * .3 * gkf_ + .6 * np.clip(Nn[:, 2], 0, 1) ** 2, 0, 1) * paint                                                       # 햇볕에 바랜 곳(누르스름)
    col = col * (1 - fade[:, None]) + col * np.array([1.30, 1.25, 1.08], np.float32) * fade[:, None]
    vert = 1 - np.abs(Nn[:, 2])                                                                  # 빗물 줄 (세운 면)
    if not track:
        stk = streaks(EDGEF, P, Nn, (vert > .35) & paint); col *= (1 - .11 * stk)[:, None]                 # 부품 아래로만 흐르는 가는 때 자국
        rain = sstep(vnoise(P, (9, 9, .9), 61), .60, .72) * (.8 + .4 * vnoise(P, (3, 3, 1.7), 62)) * sstep(vert, .30, .45) * paint * ~brl   # 세로 빗물 자국: 폭 3~5 cm, 위치 · 길이 불규칙(값 잡음), 8~12%
        col *= (1 - .10 * rain * gk_)[:, None]
    # 모서리: 칠 벗겨짐(볼록) · 용접 비드(판 이음)
    conv = sstep(ao, .55, .82); ec = e * conv; pm = paint & (part != P_UNDER)                  # 볼록 모서리 닳은 칠: 칠 면적의 4.5% 가 밝은 띠가 되게 문턱을 분포에서 잡는다
    if track: w0 = sstep(ec, .12, .25)
    else:                                                                                        # 차체: 3D 모서리 띠. 폭 0.5~1.5 cm 로 들쭉날쭉, 모서리 길이의 1/3 쯤만 남긴다
        dens = f_tri(EDGEF['wear'], P, .01); nk = fbm(P, 3.6, 2, 31) * .7 + n3 * .3; thr = float(np.quantile(nk[dens > .3], .50)) if (dens > .3).any() else .5
        wid = np.clip(.20 - 1.4 * (fbm(P, 9, 2, 32) - .5), .03, .6)                                # 문턱이 높을수록 띠가 가늘다
        stg = sstep(f_tri(EDGEF['strong'], P, .01), .05, .3); wid = np.where(stg > .5, np.minimum(wid, .10), wid)      # 흙받기 끝 · 지붕 앞 모서리: 조각이 굵다(1~2 cm)
        w0 = sstep(dens, wid, wid + .25) * sstep(nk, thr, thr + .05) * sstep(ao, .45, .72)
    wear = w0 * pm
    print('wear', dict(area=round(float((wear > .5).mean()), 4), of_paint=round(float((wear[pm] > .5).mean()), 4))); log['wear_area_track' if track else 'wear_area_body'] = round(float((wear > .5).mean()), 4)
    chip = wear * (sstep(dens, .7, .9) if not track else 1) * sstep(vnoise(P, 14, 33), .62, .72)                  # 닳은 띠의 약 20% 는 가운데에 어두운 쇠가 드러난다(두 겹)
    weld = sstep(e, .12, .27) * (part == P_ROLLED) * (1 - .6 * chip)
    col *= (1 - .06 * weld)[:, None]; sg_ = (stg if not track else np.zeros(len(idx), np.float32))[:, None]; wk = np.clip((.67 + .08 * sg_[:, 0]) * wear, 0, 1)[:, None]; col = col * (1 - wk) + (lin(WEARC) * (1 - sg_) + lin(WEARS) * sg_) * wk; sm = sm + (.35 - sm) * wk[:, 0]
    dchip = np.zeros(len(idx), np.float32)
    if not track:                                                                                # 어두운 칠 벗겨짐 조각(1~2 cm): 흙받기 · 해치 · 손잡이 모서리 길이의 6~10% 만
        densd = np.maximum(dens, f_tri(EDGEF['chipd'], P, .01)); cand = (densd > .4) & pm; clus = sstep(fbm(P, 3.1, 2, 73), .44, .56)
        nq = vnoise(P, 38, 71) * .65 + vnoise(P, 90, 72) * .35; thd = float(np.quantile(nq[cand & (clus > .5)], .60)) if (cand & (clus > .5)).any() else .9
        dchip = sstep(densd, .4, .6) * sstep(nq, thd - .012, thd + .012) * clus * pm * sstep(ao, .40, .65)
        log['dark_chip_body'] = dict(area=round(float((dchip > .5).mean()), 4), of_paint=round(float((dchip[pm] > .5).mean()), 4), of_edge=round(float((dchip[cand] > .5).mean()), 3)); print('dark_chip', log['dark_chip_body'])
    # 흙 · 먼지: 아래쪽일수록, 윗면, 구석에
    up = np.clip(Nn[:, 2], 0, 1) ** 2; cav = sstep(.9 - ao, .0, .55)
    if track:
        rust = np.clip(.8 * cav + .5 * (n2 - .42), 0, .75) * metal                                # 오목한 곳 녹
        col = col * (1 - rust[:, None]) + lin(RUST) * (.8 + .4 * n3)[:, None] * rust[:, None]
        rw = np.hypot(P[:, 1] - np.rint(P[:, 1]), P[:, 2]) * (P[:, 1] < 3.5)                      # 바퀴 본: 축에서 잰 거리 → 둘레 쪽에 흙
        spr_ = (P[:, 1] > 2.5) & (P[:, 1] < 3.5)                                                  # 기동륜 본: 흙은 아래쪽 1/3 에만 옅게(큰 바퀴와 같은 칠로 보이게)
        dirt = np.clip(.5 * cav + .35 * (n2 - .42) + .08 * up + .22 * paint * (.5 + n1) + np.where(spr_, .25 * sstep(-P[:, 2], .07, .2), .5 * sstep(rw, .16, .36)) * (.5 + n2), 0, .7)   # 바퀴 원판에도 흙먼지
    else: dirt = np.clip(.70 * sstep(.60 - (P[:, 2] + .20 * (n2 - .5) + .14 * (n1 - .5)), 0, .50) * (.8 + .4 * n3) + .36 * up * (1 + (n1 - .5) * gk_) + .40 * cav * (.5 + n3), 0, .8)   # 월드 높이 기준: 0.4 m 아래 45% → 0.75 m 에서 0 (0.5 m 위는 녹색이 비친다)
    if not track:                                                                                # 위를 향한 면의 먼지 얼룩(0.3~0.6 m, 가장자리 부드럽게): 흙받기 · 엔진 덮개 · 지붕, 경사판은 위쪽 1/3 만
        nz_ = Nn[:, 2]; fd_ = (np.abs(P[:, 0]) > XL + .02) & (np.abs(P[:, 2] - ZS) < .10) & (nz_ > .75); yy_ = P[np.abs(P[:, 0]) > XL + .02, 1]; YC_ = float(yy_.min() + yy_.max()) / 2; YH_ = float(yy_.max() - yy_.min()) / 2
        ey_ = sstep(np.abs(P[:, 1] - YC_), YH_ - 1.3, YH_ - .25)                                    # 앞뒤 끝에서 1 (흙받기 앞 · 뒤 구간)
        dz_ = sstep(nz_, .75, .9) * np.where(fd_, .70 + .80 * ey_, 1) * ~gl_ + gl_ * 1.25 * (1 - sstep(hg_, .10, .66))      # 경사판: 아래(앞 끝)쪽에 몰고 위로 갈수록 옅게
        sd_ = (np.abs(Nn[:, 0]) > .5) & (np.abs(P[:, 0]) > .9) & (P[:, 2] > ZS - .03) & (P[:, 2] < ZC + .02) & paint      # 차체 옆판(흙받기 위 경사 측판)
        frn_ = P[:, 1] < YC_                                                                       # 11차: 경계 잡음을 월드 기준 둥근 무늬(약 20 cm)로 — 세로로 긴 잡음이 기운 판에서 붓 자국 같은 줄무늬가 됐다
        top_ = ZS + .33 + .13 * ey_ * ~frn_ + .16 * (n2 - .5) + .16 * (fbm(P, 4.5, 2, 91) - .5)
        fr_ = sstep(-P[:, 1], .3, .9); dirt = np.clip(dirt + sd_ * (.58 + .10 * ey_ * ~frn_ - .28 * fr_) * sstep(top_ - P[:, 2], 0, .10) * (1 + (.5 * fbm(P, 5, 2, 93) - .25) * (1 - .6 * fr_)), 0, .8)   # 앞쪽 옆판은 흙 30%, 농담도 약하게           # 9차: 옆판 아래 0.3 m 에 흙 15%(앞뒤 흙받기 근처 25%)
        for nm_, mk_ in (('glacis_body_top_third_open', gl_ & (hg_ > 2 / 3) & paint & (ao > .85) & (wear < .1) & (dchip < .1)), ('glacis_body_top_third_all', gl_ & (hg_ > 2 / 3) & paint), ('glacis_body_mid_third', gl_ & (hg_ > 1 / 3) & (hg_ <= 2 / 3) & paint), ('glacis_body_low_third', gl_ & (hg_ <= 1 / 3) & paint), ('side_low_0p3', sd_ & (P[:, 2] < ZS + .30)), ('side_upper', sd_ & (P[:, 2] >= ZS + .50) & (ey_ < .05)), ('barrel', brl & paint), ('side_front_panel', sd_ & (P[:, 1] < -.9))):
            a_ = np.zeros(H * W, bool); a_[idx[mk_]] = True; MASKS[nm_] = a_
        MASKS['_barrel_y'] = (idx[brl & paint], P[brl & paint, 1].copy())
        dust = .33 * np.clip(dz_, 0, 1.5) * np.where(gl_, sstep(fbm(P, 4.5, 2, 43), .38, .68), sstep(fbm(P, 2.3, 2, 41), .46, .60)) * paint * (1 - dirt)   # 경사판 먼지 얼룩은 약 22 cm 둥근 무늬
    else: dust = .25 * sstep(fbm(P, 6, 2, 81), .40, .60) * paint * (P[:, 1] < 3.5) * (1 - .5 * dirt)                # 바퀴 면 먼지 얼룩
    dirt *= (part != P_SOOT) * np.where(part == P_RUBBER, .05, 1); dust = dust * (part != P_SOOT)
    if not track: gm = np.clip(f_tri(EDGEF['grime'], P, .01) * 1.4, 0, 1)[:, None] * .6; col = col * (1 - gm) + lin(GRIME) * gm   # 지붕 둘레 용접 비드 = 어두운 때
    bare = lin(BARE) * (.85 + .3 * n3)[:, None]
    col = col * (1 - (chip * .8)[:, None]) + bare * (chip * .8)[:, None]
    dcol = lin(DIRT) * (.78 + .4 * n3)[:, None]
    col = col * (1 - dirt[:, None]) + dcol * dirt[:, None]
    col = col * (1 - dust[:, None]) + lin(DUST) * (.85 + .3 * n3)[:, None] * dust[:, None]; dd = np.clip(dirt + dust, 0, 1)
    if not track:                                                                                # 포구 · 배기관 그을음
        so = sstep(P[:, 1], MUZZLE_Y + .30, MUZZLE_Y) * (np.hypot(P[:, 0] - GUN_O.x, P[:, 2] - GUN_O.z) < .12) * .65
        for sx in (-1, 1): so = np.maximum(so, sstep(np.minimum(np.linalg.norm(P - np.array(EXH[sx > 0]), axis=1), np.linalg.norm(P - np.array(EXH0[sx > 0]), axis=1)), .34, .10) * (.85 + .3 * (n2 - .5)) * (P[:, 1] > 1.7))   # 배기관 둘레 반지름 0.3 m
        col = col * (1 - so[:, None]) + lin(SOOT) * so[:, None]; sm *= 1 - .7 * so
    if track:                                                                                    # 땅 닿는 면 · 뿔 끝 · 롤러 = 닳아 빛나는 강철
        lk = (P[:, 1] > LINK_Y[0] - .25) & metal; shiny = np.clip((lk & ((P[:, 2] > .036) | (P[:, 2] < -.074))) + (part == P_WORN) * 1., 0, 1) * sstep(fbm(P, 3.3, 2, 14), .40, .62)   # 0.3 m 얼룩으로 흙이 덮어 일부만 드러난다
        col = col * (1 - shiny[:, None]) + lin(SHINY) * shiny[:, None]; sm = sm * (1 - shiny) + .3 * shiny; mt = mt * (1 - shiny) + .6 * shiny; dirt = dirt * (1 - .8 * shiny) + .5 * (1 - shiny) * lk
        gnd = (.30 * (lk & (P[:, 2] > .010)))[:, None]; col = col * (1 - gnd) + lin(TREAD) * gnd                    # 접지면 흙갈색 30%
    aof = .30 + .70 * ao ** 1.25; col *= (aof + (1 - aof) * .3 * np.clip(wear, 0, 1) * (1 - dirt))[:, None]                                                     # 오목한 곳 · 부품 둘레를 어둡게                                                      # 형상 그늘을 색에도 약하게
    if not track:                                                                                # 마지막에 명암 대비를 넓힌다(밤 장면에서도 얼룩 · 닳음 · 흙이 읽히게). 색상은 그대로
        Lm_ = col.mean(1) + 1e-6; rr = Lm_ / np.median(Lm_); sub = slice(None, None, 7)                # 대비 지수는 차체 밝기 표준편차가 17.5 가 되게 고른다
        ks = np.linspace(0, 1.0, 21); sd = [float((srgb(col[sub] * (rr[sub] ** k)[:, None]).mean(1) * 255).std()) for k in ks]; kk = .55                                              # 9차: 8차에서 자동으로 고른 값으로 고정(닳음 · 벗겨짐 밝기가 8차와 같게)
        col *= (rr ** kk)[:, None]; print('contrast', dict(k=kk, std_by_k=[round(v, 1) for v in sd]))
        gt_ = gl_ & (hg_ > 2 / 3) & paint; _Lg = srgb(col[gt_]).mean(1) * 255; _r = aof[gt_] / aof[gt_].mean(); _cl = (wear[gt_] < .1) & (dchip[gt_] < .1) & (ao[gt_] > .85)
        log['glacis_top_diag'] = dict(std_all=round(float(_Lg.std()), 2), std_shade_only=round(float((srgb(col[gt_].mean(0)[None, :] * (_r ** (1 + kk))[:, None]).mean(1) * 255).std()), 2), std_open_flat_only=round(float(_Lg[_cl].std()), 2), open_flat_share=round(float(_cl.mean()), 3),
                                      ao_p5_p50_p95=[round(float(v), 3) for v in np.percentile(ao[gt_], [5, 50, 95])], wear_share=round(float((wear[gt_] > .5).mean()), 4), dark_chip_share=round(float((dchip[gt_] > .5).mean()), 4)); print('GLACIS_DIAG', log['glacis_top_diag'])
        dk = (.78 * dchip * (1 - .7 * dd))[:, None]; col = col * (1 - dk) + lin(CHIPD) * (.9 + .2 * n3)[:, None] * dk       # 어두운 조각은 대비 단계 뒤에 넣어 색이 지시 값 그대로 남게
    sm = np.clip((sm + .06 * (n2 - .5) + .1 * chip) * (1 - .8 * dirt), .02, .3 if track else .6); mt = np.clip(mt * (1 - .8 * dirt) + .55 * chip * (1 - dirt), 0, .6 if track else 1)
    if not track:
        bare_m = np.clip(np.maximum(np.maximum(wear, chip), dchip) * (1 - dd), 0, 1)                                    # 칠이 벗겨져 쇠 · 밑칠이 드러난 곳만 반짝인다
        sm = np.where(paint, np.clip(sm0 + .06 * (n2 - .5) - .06 * dd, .20, .30) * (1 - bare_m) + np.clip(.55 + .12 * (n3 - .5), .50, .60) * bare_m, sm) * (1 - .7 * so)
        mt = np.clip(mt + .4 * dchip * (1 - dd), 0, 1); q_ = lambda a_: [round(float(v), 3) for v in np.percentile(a_, [5, 50, 95])] if len(a_) else []
        log['smooth_body'] = dict(all=q_(sm), paint=q_(sm[paint & (bare_m < .05)]), bare=q_(sm[bare_m > .8]), bare_share=round(float((bare_m > .5).mean()), 4)); print('smooth', log['smooth_body'])
    else:                                                                                        # 궤도 안쪽 면 · 기동륜 테 바깥 면 = 밝기 26 이하(띠와 기동륜 사이 틈이 그림자로 읽히게)
        SR_ = math.hypot(SPR[0] - WY[-1], SPR[1] - WZ) - .419
        dkm = (lk & (P[:, 2] < -.012) & (P[:, 2] > -.074)) | (spr_ & (np.hypot(P[:, 1] - 3.0, P[:, 2]) > SR_ - .003))
        Ls = srgb(col).mean(1) * 255 + 1e-6; col *= np.where(dkm, np.minimum(1, 26 / Ls) ** 2.2, 1)[:, None]; sm = np.where(dkm, .05, sm); mt = np.where(dkm, 0, mt)
        wf = paint & (P[:, 1] < 3.5) & (part != P_UNDER); _L = srgb(col).mean(1) * 255
        log['track_tex'] = dict(wheel_dirt_mean=round(float(dirt[wf].mean()), 3), wheel_dust_mean=round(float(dust[wf].mean()), 3), dark_zone_max=round(float(_L[dkm].max()), 1) if dkm.any() else None, dark_zone_share=round(float(dkm.mean()), 4), rubber_mean=round(float(_L[part == P_RUBBER].mean()), 1), wheel_paint_mean=round(float(_L[wf].mean()), 1)); print('track_tex', log['track_tex'])
    # 높이 → 노멀 (주조 = 거칠다, 압연 = 거의 매끈, 용접 비드, 흙)
    h = np.where(cast, .0008 * (fbm(P, 75, 2, 8) - .5) + .0004 * (vnoise(P, 170, 9) - .5), .00030 * (n3 - .5))   # 주조 곰보는 잘고 약하게
    if not track: h += .0022 * cast * sstep(np.abs(P[:, 1] + .30 + .007 * (vnoise(P, (1, 1, 38), 21) - .5) + .004 * (vnoise(P, (1, 1, 110), 22) - .5)), .010, .003) * (np.abs(P[:, 0]) > .70) * sstep(P[:, 2], 1.80, 1.93) * sstep(2.25 - P[:, 2], 0, .10) * (.6 + .8 * vnoise(P, (1, 1, 25), 23))   # 포탑 옆 주조 이음선(세로 1줄)
    h += .0018 * weld * (.6 + .4 * vnoise(P, 48, 10)) - .00035 * chip + .0011 * dirt * (fbm(P, 55, 2, 11) - .5)
    h += metal * .0012 * (fbm(P, 60, 2, 12) - .5)
    Hm = np.zeros(H * W, np.float32); Hm[idx] = h; Hm = Hm.reshape(H, W)
    gx = np.zeros_like(Hm); gy = np.zeros_like(Hm); gx[:, 1:-1] = (Hm[:, 2:] - Hm[:, :-2]) / 2; gy[1:-1] = (Hm[2:] - Hm[:-2]) / 2
    okx = np.zeros_like(val); oky = np.zeros_like(val); okx[:, 1:-1] = val[:, 2:] & val[:, :-2]; oky[1:-1] = val[2:] & val[:-2]
    gx = (gx * okx * ppm_u).ravel()[idx]; gy = (gy * oky * ppm_v).ravel()[idx]
    nn = np.stack([nb[:, 0] - gx, nb[:, 1] - gy, np.maximum(nb[:, 2], .2)], 1); nn /= np.linalg.norm(nn, axis=1)[:, None]

    def full(v, fill):
        c = v.shape[1] if v.ndim > 1 else 1; A = np.empty((H * W, c), np.float32); A[:] = fill; A[idx] = v.reshape(len(idx), c); return A.reshape(H, W, c)
    base = full(srgb(col), srgb(lin(PAINT) * .6)); ms = np.concatenate([np.repeat(full(mt, 0), 3, 2), full(sm, .15)], 2)
    return base, ms, full(nn * .5 + .5, (.5, .5, 1)), full(ao ** .9, 1), val


EXH = {}; EXH0 = {}
for su in (-1, 1):                                                                               # 배기관 끝 위치(그을음 중심) — build_hull 과 같은 식
    FR_ = Frame((0, YB, ZC), (1, 0, 0), np.cross(nr, (1, 0, 0)) * (-1 if np.cross(nr, (1, 0, 0))[2] < 0 else 1), nr)
    EXH0[su > 0] = tuple(FR_.p(su * .62, (1.36 - ZC) / FR_.ev.z - .03, 0)); EXH[su > 0] = tuple(FR_.p(su * .62, (1.36 - ZC) / FR_.ev.z - .03, .07) + V((0, .8, -.6)).normalized() * .2)
ppm = uvpm_body * AW
EDGEF = edge_field(BODY)
base, ms, nrm, occ, val = compose(MB, ppm * BODY_W / AW, ppm, False)
_g = (base[..., :3].mean(2) * 255)[val]; log['body_brightness'] = dict(p5=round(float(np.percentile(_g, 5)), 1), p50=round(float(np.percentile(_g, 50)), 1), p95=round(float(np.percentile(_g, 95)), 1), std=round(float(_g.std()), 1)); print('BRIGHT', log['body_brightness'])
print('compose body', round(time.time() - T0, 1)); del MB
# 포신 칸은 직접 편 UV 라 텍셀 밀도가 다르다 → 그 칸만 노멀 기울기 다시 (잔 요철만이라 그대로 두어도 차이가 작다)
k = AW // AW; dh = DARK_H; bw = BODY_W
dark = np.array([c / 255 for c in DARK_RGB], np.float32); steel = np.array([c / 255 for c in STEEL_RGB], np.float32)
base[:dh, bw:] = dark; base[:dh, bw:bw + STEEL_W] = steel
ms[:dh, bw:] = (0, 0, 0, .06); ms[:dh, bw:bw + STEEL_W] = (.3, .3, .3, .22)
nrm[:dh, bw:] = (.5, .5, 1); occ[:dh, bw:] = .3; occ[:dh, bw:bw + STEEL_W] = .7


def save(arr, name, gray=False):
    h, w = arr.shape[:2]
    if arr.shape[2] == 3: arr = np.concatenate([arr, np.ones((h, w, 1), np.float32)], 2)
    elif arr.shape[2] == 1: arr = np.concatenate([np.repeat(arr, 3, 2), np.ones((h, w, 1), np.float32)], 2)
    im = bpy.data.images.new(name, w, h, alpha=True); im.colorspace_settings.name = 'Non-Color'
    im.pixels.foreach_set(np.ascontiguousarray(arr, np.float32).ravel()); p = os.path.join(OUT, name)
    if gray:
        s = sc.render.image_settings; s.file_format = 'PNG'; s.color_mode = 'BW'; s.color_depth = '8'
        sc.view_settings.view_transform = 'Raw'; sc.view_settings.look = 'None'; im.save_render(p, scene=sc)
    else:
        im.filepath_raw = p; im.file_format = 'PNG'; im.save()
    bpy.data.images.remove(im)


half = lambda a: (a[0::2, 0::2] + a[1::2, 0::2] + a[0::2, 1::2] + a[1::2, 1::2]) / 4


def half_n(a):
    n = half(a) * 2 - 1; n /= np.maximum(np.linalg.norm(n, axis=2, keepdims=True), 1e-6); return n * .5 + .5


log['iter9_change'] = {}; _b1 = (base[..., :3].reshape(-1, 3).mean(1) * 255); _bi, _by = MASKS.pop('_barrel_y'); _bin = np.floor((_by - _by.min()) / .02).astype(int); _cnt = np.maximum(np.bincount(_bin), 1); _ok = np.bincount(_bin) > 50
for _ref in ('iter8', 'iter11'):                                                                  # 전후 측정: 앞선 차례 텍스처와 같은 텍셀끼리
    _prev = os.path.join(os.path.dirname(os.path.abspath(OUT)), _ref, 'T_VH_T34_Body_BaseColor.png')
    if not os.path.exists(_prev): continue
    _im = bpy.data.images.load(_prev); _im.colorspace_settings.name = 'Non-Color'; _a = np.empty(_im.size[0] * _im.size[1] * 4, np.float32); _im.pixels.foreach_get(_a)
    _b0 = (_a.reshape(-1, 4)[:, :3].mean(1) * 255); bpy.data.images.remove(_im); _c = log['iter9_change'][_ref] = {}
    _c['barrel_band_std'] = dict(before=round(float((np.bincount(_bin, _b0[_bi]) / _cnt)[_ok].std()), 2), after=round(float((np.bincount(_bin, _b1[_bi]) / _cnt)[_ok].std()), 2))
    for _k, _m in MASKS.items(): _c[_k] = dict(texels=int(_m.sum()), before_mean=round(float(_b0[_m].mean()), 1), before_std=round(float(_b0[_m].std()), 2), after_mean=round(float(_b1[_m].mean()), 1), after_std=round(float(_b1[_m].std()), 2))
print('ITER9', json.dumps(log['iter9_change']))
save(base, 'T_VH_T34_Body_BaseColor.png'); save(ms, 'T_VH_T34_Body_MetallicSmoothness.png'); save(nrm, 'T_VH_T34_Body_Normal.png'); save(occ, 'T_VH_T34_Body_Occlusion.png', True)
log['tex'] = dict(body_base=list(base.shape), body_normal=[AW, AW], body_fill=round(float(val[:, :bw].mean()), 3))
del base, ms, nrm, occ
ppm = uvpm_trk * 2048
base, ms, nrm, occ, val = compose(MT, ppm, ppm, True); del MT
save(base, 'T_VH_T34_Track_BaseColor.png'); save(ms, 'T_VH_T34_Track_MetallicSmoothness.png'); save(nrm, 'T_VH_T34_Track_Normal.png'); save(occ, 'T_VH_T34_Track_Occlusion.png', True)
log['tex'].update(track_base=list(base.shape), track_fill=round(float(val.mean()), 3)); del base, ms, nrm, occ
print('textures', round(time.time() - T0, 1))

# ── 물체 구성 · 재질 ──
bpy.data.objects.remove(tpl)
for o, p in ((turret, TURRET_O), (gun, GUN_O)): o.data.transform(Matrix.Translation(-p)); o.matrix_world = Matrix.Translation(p)
gun.parent = turret; gun.matrix_parent_inverse = Matrix.Identity(4); gun.location = GUN_O - TURRET_O
parts = [hull, turret, gun, trackL, trackR]
for o in parts:
    for a in ('part', 'fix', 'pid'):
        if a in o.data.attributes: o.data.attributes.remove(o.data.attributes[a])
    o.data.name = o.name
vl.update()


def build_mat(m, pre):
    m.use_nodes = True; nt = m.node_tree
    for n in list(nt.nodes): nt.nodes.remove(n)
    out = nt.nodes.new('ShaderNodeOutputMaterial'); p = nt.nodes.new('ShaderNodeBsdfPrincipled'); nt.links.new(p.outputs[0], out.inputs['Surface'])

    def tex(n, cs):
        t = nt.nodes.new('ShaderNodeTexImage'); t.image = bpy.data.images.load(os.path.join(OUT, pre + n + '.png'), check_existing=True)
        t.image.colorspace_settings.name = cs; return t
    mul = nt.nodes.new('ShaderNodeMix'); mul.data_type = 'RGBA'; mul.blend_type = 'MULTIPLY'; mul.inputs['Factor'].default_value = .6     # Unity 의 Occlusion 칸 흉내(렌더용)
    ci = [s for s in mul.inputs if s.type == 'RGBA']; co = [s for s in mul.outputs if s.type == 'RGBA'][0]
    nt.links.new(tex('_BaseColor', 'sRGB').outputs[0], ci[0]); nt.links.new(tex('_Occlusion', 'Non-Color').outputs[0], ci[1]); nt.links.new(co, p.inputs['Base Color'])
    t2 = tex('_MetallicSmoothness', 'Non-Color'); sep = nt.nodes.new('ShaderNodeSeparateColor'); nt.links.new(t2.outputs[0], sep.inputs[0]); nt.links.new(sep.outputs[0], p.inputs['Metallic'])
    inv = nt.nodes.new('ShaderNodeMath'); inv.operation = 'SUBTRACT'; inv.inputs[0].default_value = 1
    nt.links.new(t2.outputs['Alpha'], inv.inputs[1]); nt.links.new(inv.outputs[0], p.inputs['Roughness'])
    nm = nt.nodes.new('ShaderNodeNormalMap'); nt.links.new(tex('_Normal', 'Non-Color').outputs[0], nm.inputs['Color']); nt.links.new(nm.outputs[0], p.inputs['Normal'])


build_mat(mat_body, 'T_VH_T34_Body'); build_mat(mat_track, 'T_VH_T34_Track')
bpy.data.materials.remove(bm_)
select(parts); vl.objects.active = hull
fbx = os.path.join(OUT, 'SM_VH_T34_85.fbx')
bpy.ops.export_scene.fbx(filepath=fbx, use_selection=True, object_types={'MESH'}, apply_unit_scale=True, axis_forward='-Z', axis_up='Y',
                         add_leaf_bones=False, bake_anim=False, use_mesh_modifiers=False, path_mode='STRIP', mesh_smooth_type='OFF')
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, 't34_cia_polish.blend'))

# ── 확인: 궤도 굴림 허용 범위 (한쪽 |x| 기준) ──
co = np.array([v.co for v in trackL.data.vertices]); ax, y, z = np.abs(co[:, 0]), co[:, 1], co[:, 2]
seg = np.diff(np.vstack([LOOP, LOOP[:1]]), axis=0); tn_ = seg / np.linalg.norm(seg, axis=1)[:, None]; nrm_ = np.c_[tn_[:, 1], -tn_[:, 0]]
d2 = (y[:, None] - LOOP[None, ::4, 0]) ** 2 + (z[:, None] - LOOP[None, ::4, 1]) ** 2; j = d2.argmin(1) * 4
outw = (y - LOOP[j, 0]) * nrm_[j, 0] + (z - LOOP[j, 1]) * nrm_[j, 1]
horn = (ax > 1.17) & (ax < 1.24); E = 1e-4
zone = ((outw <= .05 + E) & (outw >= -.022 - E) & (ax > .94 - E)) | (horn & (outw <= .05 + E) & (outw >= -.09 - E))      # 게임이 '띠'로 떼는 범위
RMAX = dict(wheel=.415, idler=.315, sprocket=.30); gr = dict(verts=len(co), belt_verts=0, belt_out_of_range=0, wheel_verts=0, wheel_out_of_rule=0, r_max={})
inst = TRK['inst'] + [(None, len(co), 0, 0)]
DISCS = [(IDL[0], IDL[1], .315)] + [(wy, WZ, .415) for wy in WY] + [(SPR[0], SPR[1], .30)]; gr['in_other_disc'] = 0
for (nm, a, cy, cz), (_, b_, _, _) in zip(inst, inst[1:]):
    sl = slice(a, b_)
    if nm.startswith('link'):
        gr['belt_verts'] += b_ - a; gr['belt_out_of_range'] += int((~zone[sl]).sum())
    else:
        key = nm.split('_')[0]; r = np.hypot(y[sl] - cy, z[sl] - cz); gr['r_max'][key] = round(max(gr['r_max'].get(key, 0), float(r.max())), 4)
        bad = (r > RMAX[key] + E) | zone[sl] | (ax[sl] < .93)
        if key == 'wheel': bad |= horn[sl] & (r > .30 + E)
        for cy2, cz2, r2 in DISCS[:[abs(d_[0] - cy) + abs(d_[1] - cz) < 1e-6 for d_ in DISCS].index(True)]:      # 절단 순서(유도륜 → 큰 바퀴 앞에서 뒤로 → 기동륜)에서 자기보다 앞선 원만
            other = np.hypot(y[sl] - cy2, z[sl] - cz2) < r2 + .002; gr['in_other_disc'] += int(other.sum()); bad |= other
        gr['wheel_verts'] += b_ - a; gr['wheel_out_of_rule'] += int(bad.sum())
isb = np.zeros(len(co), bool); isb[inst[[n for n, *_ in inst].index('linkA')][1]:] = True
gr.update(belt_outward=[round(float(outw[isb].min()), 4), round(float(outw[isb].max()), 4)], wheel_x=[round(float(ax[~isb].min()), 4), round(float(ax[~isb].max()), 4)])
log['gear_rules'] = gr

# ── 확인: FBX 를 다시 읽어 이름 · 부모 · 원점 · 슬롯 · 크기 ──
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=fbx); sc2 = bpy.context.scene; bpy.context.view_layer.update()
chk = {}; allv = []
for o in sorted(sc2.objects, key=lambda o: o.name):
    Wd = np.array([o.matrix_world @ v.co for v in o.data.vertices]); allv.append(Wd); o.data.calc_loop_triangles()
    uv = np.array([d.uv for d in o.data.uv_layers.active.data])
    chk[o.name] = dict(mesh=o.data.name, parent=o.parent.name if o.parent else None, slots=[s.material.name if s.material else None for s in o.material_slots],
                       origin=[round(x, 4) for x in o.matrix_world.translation], bmin=Wd.min(0).round(3).tolist(), bmax=Wd.max(0).round(3).tolist(),
                       tris=len(o.data.loop_triangles), uv_min=uv.min(0).round(4).tolist(), uv_max=uv.max(0).round(4).tolist())
allv = np.concatenate(allv)
chk['_all'] = dict(names=sorted(o.name for o in sc2.objects), width=round(float(allv[:, 0].max() - allv[:, 0].min()), 3), muzzle_y=round(float(allv[:, 1].min()), 3),
                   z=[round(float(allv[:, 2].min()), 3), round(float(allv[:, 2].max()), 3)], body_tris=sum(chk[n]['tris'] for n in ('Hull', 'Turret', 'Gun')))
A = chk['_all']
chk['_ok'] = bool(A['names'] == ['Gun', 'Hull', 'TrackL', 'TrackR', 'Turret'] and chk['Gun']['parent'] == 'Turret' and all(chk[n]['parent'] is None for n in ('Hull', 'Turret', 'TrackL', 'TrackR'))
                  and all(chk[n]['slots'] == ['M_VH_T34_Body'] for n in ('Hull', 'Turret', 'Gun')) and all(chk[n]['slots'] == ['M_VH_T34_Track'] for n in ('TrackL', 'TrackR'))
                  and all(chk[n]['mesh'] == n for n in A['names']) and abs(A['width'] - 3.0) < .3 and abs(A['muzzle_y'] - MUZZLE_Y) < .005
                  and chk['Turret']['origin'] == [0.0, -0.25, 1.72] and chk['Gun']['origin'] == [0.0111, -1.35, 2.0479]
                  and A['body_tris'] <= 40000 and chk['Hull']['tris'] + chk['Turret']['tris'] <= 40000)
log['reimport'] = chk; log['seconds'] = round(time.time() - T0, 1)
json.dump(log, open(os.path.join(OUT, 'polish_log.json'), 'w'), indent=1, default=float)
print('LOG', json.dumps({k: log[k] for k in ('tris', 'texel', 'tex', 'gear_rules', 'turret_ring', 'bake_device', 'seconds')}, indent=1, default=float))
print('CHECK', json.dumps(chk, default=float))
