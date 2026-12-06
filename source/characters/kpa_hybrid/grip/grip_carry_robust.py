# RightCarry solved against the run's own shoulders at once (clusters of them, rifle space), not one mean point.
#   python grip_carry_robust.py C:/경로/run_after.txt [clusters 7] [starts 4] [--min-only]
#   -> C:/sk_assets/capture/grip/grip_RightCarry_robust.npz, grips_robust.json (key RightCarry, grips.json format)
#   blender -b --factory-startup -P grip_render.py -- RightCarry_robust
# Each shoulder sample gets its own elbow swing (the one bending the wrist least, as the game is free to);
# the worst excess over the limits is the penalty. The game's FollowForearm rule is checked (and penalised) too
# unless --min-only.
import sys, json
import numpy as np
import grip_solve as gs
from grip_model import D, unit

LIM = (25.0, 15.0)                 # required, every frame: flex (front/back), dev (side), degrees
FL, DL = 22.0, 13.0                # solved to: 3 / 2 degrees inside, room for the game's own elbow rule
FL = next((float(a[5:]) for a in sys.argv if a.startswith('--fl=')), FL)   # --fl=16: more room (the stride's rock added up to 9 degrees in the game, 2026-12-06)
W = 1.0                            # residual per degree over (the max term x3)
argv = [a for a in sys.argv[1:] if not a.startswith('--')]
MIN_ONLY = '--min-only' in sys.argv
# --low=-0.16: the elbow no higher than this under the shoulder (metres, along the body's up). Each cm over counts as a
# degree over the wrist limits (2026-12-06: carried, the trigger elbow stood 12 cm under the shoulder and 19 cm out,
# and the game's elbow-lowering rule could swing it only 15-23 degrees before the wrist ran out). Needs the RUN lines'
# "up" (the body's up in rifle space).
# RightCarry 2026-12-06: --low=-0.16 --fl=16 (solved to -0.155: the elbow term stops ~0.5 cm short; -0.19 bent the wrist to the limit and lifted the little finger 21 mm)
LOW = next((float(a[6:]) for a in sys.argv if a.startswith('--low=')), None)
K = int(argv[1]) if len(argv) > 1 else 7
STARTS = int(argv[2]) if len(argv) > 2 else 4

old = json.load(open(D + 'grips.json'))['RightCarry']
x_old = np.load(D + 'grip_RightCarry.npz')['x']
A = np.array([l.split()[2:15] for l in open(argv[0], encoding='utf-8-sig') if l.startswith('RUN')], float)
full = np.linalg.norm(A[:, 6:9] - np.array(old['pos']), axis=1) < 0.005
U, E, Wr = A[full, 0:3], A[full, 3:6], A[full, 6:9]
L1 = float(np.median(np.linalg.norm(U - E, axis=1))); L2 = float(np.median(np.linalg.norm(E - Wr, axis=1)))
print('frames %d, carried %d | arm %.3f + %.3f m (game)' % (len(A), full.sum(), L1, L2))
UP = None
if LOW is not None:
    ups = np.array([l.split()[l.split().index('up') + 1:][:3] for l in open(argv[0], encoding='utf-8-sig') if l.startswith('RUN') and ' up ' in l], float)
    UP = unit(np.median(ups, 0)); print('body up (rifle) %s, elbow at most %.2f m under... over: 1 cm = 1 deg' % (np.round(UP, 3), LOW))


def clusters(P, k):
    c = [np.median(P, 0)]                                   # farthest-point start: the stray shoulders get their own
    for _ in range(k - 1):
        d = np.min([np.linalg.norm(P - q, axis=1) for q in c], 0); c.append(P[d.argmax()])
    c = np.array(c)
    for _ in range(30):
        lab = np.argmin(np.linalg.norm(P[:, None] - c[None], axis=2), 1)
        c = np.array([P[lab == j].mean(0) if (lab == j).any() else c[j] for j in range(k)])
    return c, np.bincount(lab, minlength=k)


class Robust(gs.Problem):
    def circle(self, T, S):                                 # where the elbow can be, per shoulder
        d = T - S; L = np.linalg.norm(d, axis=1, keepdims=True); ax = d / L
        Dd = np.clip(L, abs(self.L1 - self.L2) + 1e-3, self.L1 + self.L2 - 1e-3)
        t = (self.L1 ** 2 - self.L2 ** 2 + Dd ** 2) / (2 * Dd)
        r = np.sqrt(np.maximum(self.L1 ** 2 - t * t, 0))
        b = self.hint - ax * (ax @ self.hint)[:, None]; b /= np.linalg.norm(b, axis=1, keepdims=True)
        return S, S + ax * t, r, b, np.cross(ax, b), np.abs(L - Dd)[:, 0]

    def bend(self, R, T, circ, ph):                         # ph (K, G) -> excess, flex, dev (K, G), elbow (K, G, 3)
        _, c0, r, b, c, _ = circ
        e = c0[:, None] + r[:, None] * (b[:, None] * np.cos(ph)[..., None] + c[:, None] * np.sin(ph)[..., None])
        f = T - e; f = (f / np.linalg.norm(f, axis=-1, keepdims=True)) @ R   # = R.T @ f, the forearm in the hand
        h = self.h
        fl = np.degrees(np.arctan2(f @ h.palm, f @ h.along))
        dv = np.degrees(np.arctan2(f @ h.radial, np.hypot(f @ h.along, f @ h.palm)))
        g = np.maximum(np.abs(fl) - FL, np.abs(dv) - DL)
        if UP is not None:
            g = np.maximum(g, (((e - circ[0][:, None]) @ UP) - LOW) * 100.0)
        return g, fl, dv, e

    def least(self, R, T, circ):                            # per shoulder, the swing with the least excess
        G, k = 96, len(circ[0])
        ph = np.linspace(-np.pi, np.pi, G, endpoint=False)
        g = self.bend(R, T, circ, np.broadcast_to(ph, (k, G)))[0]
        p = ph[g.argmin(1)]; a, b = p - 2 * np.pi / G, p + 2 * np.pi / G
        for _ in range(14):
            c, d = b - 0.618 * (b - a), a + 0.618 * (b - a)
            lo = self.bend(R, T, circ, c[:, None])[0][:, 0] < self.bend(R, T, circ, d[:, None])[0][:, 0]
            b = np.where(lo, d, b); a = np.where(lo, a, c)
        p = (a + b) / 2
        return (p,) + tuple(v[:, 0] for v in self.bend(R, T, circ, p[:, None]))

    def evaluate(self, x, S):
        R, T = self.place(x)
        circ = self.circle(T, S)
        p, g, fl, dv, e = self.least(R, T, circ)
        pr, _, _, _, er = self.least(R, T, self.circle(T, self.ref[None]))
        fore = unit(T - er[0])                              # what export puts in Hold.Fore (rifle space)
        # the game (FollowForearm, carried): hint toward the point L2 back from the hand along Fore
        _, _, _, b, c, over = circ
        hv = T - fore * self.L2 - S
        ph = np.arctan2((hv * c).sum(1), (hv * b).sum(1))
        gg, gfl, gdv, ge = (v[:, 0] for v in self.bend(R, T, circ, ph[:, None]))
        return dict(T=T, g=g, fl=fl, dv=dv, gg=gg, gfl=gfl, gdv=gdv, over=over, ref_swing=pr[0], fore=fore, e=e, ge=ge, S=S)

    def residual(self, x):
        m = self.evaluate(x, self.S)
        v = np.maximum(m['g'], 0)
        out = [super().residual(x), [3 * W * v.max()], W * v, m['over'] / 0.003,
               (m['T'] - self.T_old) / 0.008]               # the run's shoulders were taken with the wrist here
        if not MIN_ONLY:
            vg = np.maximum(m['gg'], 0); out += [[3 * W * vg.max()], W * vg]
        return np.concatenate([np.ravel(o) for o in out])


def score(m):
    s = np.maximum(np.abs(m['fl']) - LIM[0], np.abs(m['dv']) - LIM[1])
    if not MIN_ONLY:
        s = np.maximum(s, np.maximum(np.abs(m['gfl']) - LIM[0], np.abs(m['gdv']) - LIM[1]))
    return s


pb = Robust('RightCarry_robust', dict(gs.SPECS['RightCarry'], wrist=(FL, DL), swing=180))
C, n = clusters(U, K)
pb.L1, pb.L2 = L1, L2
pb.ref = pb.shoulder = np.median(U, 0)
pb.S, pb.T_old = C, np.array(old['pos'])
tags, counts = ['c%d' % j for j in range(K)], list(n)
rng = np.random.default_rng(5); x0 = x_old.copy(); cost = 0.0
for rnd in range(3):                                        # then the worst frames themselves join the samples
    found = []
    for i in range(STARTS):
        x = x0.copy()
        if i:
            x[3:6] += rng.normal(0, 0.12, 3); x[6:27] += rng.normal(0, 0.15, 21) * pb.sd; x[27] = rng.normal(0, 0.5)
        found.append(pb.solve(x, 25))
    x0, cost = pb.solve(min(found, key=lambda c: c[1])[0], 40)
    s = score(pb.evaluate(x0, U))
    print('round %d: cost %.1f | frames over %d / %d (worst %+.1f deg)' % (rnd, cost, (s > 0).sum(), len(s), s.max()))
    if s.max() <= 0 or rnd == 2:
        break
    add = [int(i) for i in np.argsort(-s)[:3] if s[i] > 0]
    pb.S = np.vstack([pb.S, U[add]]); tags += ['f%d' % i for i in add]; counts += [1] * len(add)

x = x0.copy(); x[27] = pb.evaluate(x, pb.S)['ref_swing']   # npz elbow: the median shoulder, its least-bend swing
res = pb.report(x, cost)                                   # -> grip_RightCarry_robust.npz (grip_render format)
json.dump({'RightCarry': res}, open(D + 'grips_robust.json', 'w'), indent=1)

m = pb.evaluate(x, pb.S)
ok = lambda f, d: abs(f) <= LIM[0] and abs(d) <= LIM[1]
print('\n표본    n   어깨 (총 좌표)              어깨-손목  최소swing 앞뒤/옆   게임규칙 앞뒤/옆')
for j, t in enumerate(tags):
    print('%-4s %4d  %+.3f %+.3f %+.3f   %.3f    %+6.1f %+6.1f %-4s  %+6.1f %+6.1f %s'
          % (t, counts[j], *pb.S[j], np.linalg.norm(m['T'] - pb.S[j]), m['fl'][j], m['dv'][j],
             'ok' if ok(m['fl'][j], m['dv'][j]) else 'OVER', m['gfl'][j], m['gdv'][j],
             'ok' if ok(m['gfl'][j], m['gdv'][j]) else 'OVER'))
a = pb.evaluate(x, U)
for name, f_, d_ in (('최소 swing', 'fl', 'dv'), ('게임 규칙 ', 'gfl', 'gdv')):
    bad = (np.abs(a[f_]) > LIM[0]) | (np.abs(a[d_]) > LIM[1])
    print('전 프레임 %s: 앞뒤 평균 %+.0f (%+.0f ~ %+.0f) · 옆 평균 %+.0f (%+.0f ~ %+.0f) | 위반 %d/%d'
          % (name, a[f_].mean(), a[f_].min(), a[f_].max(), a[d_].mean(), a[d_].min(), a[d_].max(), bad.sum(), len(bad)))
s = score(a)
for i in np.argsort(-s)[:5]:
    print('  최악 프레임 %3d 어깨 %s  최소 %+.0f/%+.0f  게임 %+.0f/%+.0f'
          % (i, np.round(U[i], 3), a['fl'][i], a['dv'][i], a['gfl'][i], a['gdv'][i]))
R0, T0 = pb.place(x); R, T, J = pb.h.fk(x[6:27])
d = gs.field(pb.h.skin(R, T) @ R0.T + T0)[pb.h.in_hand > 0.6]
pen = max(0.0, -d.min()) * 1000
print('관통 최대 %.1f mm %s' % (pen, 'ok' if pen <= 1.0 else '-> 1 mm 초과: SPECS 의 pen 을 올려 다시'))
print('손목 이동 %.1f mm | Fore %s | 손목 꺾임 한도 위반 최대 %+.1f deg'
      % (np.linalg.norm(T0 - pb.T_old) * 1000, np.round(m['fore'], 4), s.max()))
if UP is not None:
    eh = (a['e'] - U) @ UP; gh = (a['ge'] - U) @ UP
    print('elbow under the shoulder (m): least-bend mean %+.3f (%+.3f ~ %+.3f) | game rule mean %+.3f (%+.3f ~ %+.3f)'
          % (eh.mean(), eh.min(), eh.max(), gh.mean(), gh.min(), gh.max()))
