# 2026-11-29: 인민군 돌격 신호(먼 호루라기 · 함성 "만세") 합성.
# 근거: Appleman, South to the Naktong 13 · 23장 — 인민군이 초록 신호탄과 호루라기를 울리며 공격, 진지마다 일제 함성.
# 거리감: 100 m 안팎 먼 소리 — 고음 감쇠(공기 흡수) + 긴 잔향(골짜기).
import numpy as np, sys, os
from scipy.signal import butter, lfilter, fftconvolve
import wave

SR = 44100
rng = np.random.default_rng(1950)
OUT = sys.argv[1] if len(sys.argv) > 1 else '.'

def write(name, x, peak_db=-4.0):
    x = x / (np.max(np.abs(x)) + 1e-9) * (10 ** (peak_db / 20))
    pcm = (np.clip(x, -1, 1) * 32767).astype('<i2')
    with wave.open(os.path.join(OUT, name), 'wb') as w:
        w.setnchannels(1); w.setsampwidth(2); w.setframerate(SR); w.writeframes(pcm.tobytes())
    print(name, f'{len(x)/SR:.2f}s')

def lp(x, fc, order=2): b, a = butter(order, fc / (SR / 2), 'low'); return lfilter(b, a, x)
def hp(x, fc, order=2): b, a = butter(order, fc / (SR / 2), 'high'); return lfilter(b, a, x)
def bp(x, lo, hi, order=2): b, a = butter(order, [lo / (SR / 2), hi / (SR / 2)], 'band'); return lfilter(b, a, x)

def reverb(x, seconds=1.8, decay=0.45, wet=0.7, predelay=0.03):
    n = int(seconds * SR)
    t = np.arange(n) / SR
    ir = rng.standard_normal(n) * np.exp(-t / decay)
    ir = lp(ir, 3500)                      # 흙 비탈 · 나무가 고음을 먹는다
    ir[: int(predelay * SR)] = 0
    ir /= np.sqrt(np.sum(ir ** 2))
    y = fftconvolve(x, ir)[: len(x) + n]
    y = np.pad(y, (0, len(x) + n - len(y)))
    dry = np.concatenate([x, np.zeros(n)])
    return (1 - wet) * dry + wet * y * 0.9

def env(n, attack, release):
    e = np.ones(n)
    a = max(1, int(attack * SR)); r = max(1, int(release * SR))
    e[:a] = np.linspace(0, 1, a) ** 1.5
    e[-r:] *= np.linspace(1, 0, r) ** 1.2
    return e

# ---------- 호루라기 (콩 호루라기: 3 kHz 안팎, 안의 콩이 초당 30~40번 소리를 떨게 한다) ----------
def whistle_blast(seconds, f0, trill=34.0, breath=1.0):
    n = int(seconds * SR); t = np.arange(n) / SR
    tr = trill * (1 + 0.08 * np.sin(2 * np.pi * 0.7 * t))            # 콩이 도는 속도도 조금씩 흔들린다
    ph_tr = 2 * np.pi * np.cumsum(tr) / SR
    blow = 1 + 0.02 * np.sin(2 * np.pi * 1.3 * t) + 0.015 * (t / max(seconds, 1e-3))   # 숨 세기에 따른 음높이
    f = f0 * blow * (1 + 0.035 * np.sin(ph_tr))
    ph = 2 * np.pi * np.cumsum(f) / SR
    am = 0.55 + 0.45 * (0.5 + 0.5 * np.sin(ph_tr + 0.6))
    tone = np.sin(ph) + 0.12 * np.sin(2 * ph + 0.3) + 0.04 * np.sin(3 * ph)
    air = bp(rng.standard_normal(n), f0 * 0.7, min(f0 * 1.6, 18000)) * 0.18   # 바람 새는 소리
    return (tone * am + air) * env(n, 0.025, 0.06) * breath

def whistle(pattern, f0, distance_lp=4200, wet=0.72):
    parts = []
    for kind, dur in pattern:
        if kind == 'b': parts.append(whistle_blast(dur, f0 * (1 + rng.uniform(-0.01, 0.01))))
        else: parts.append(np.zeros(int(dur * SR)))
    x = np.concatenate(parts)
    x = lp(x, distance_lp, 2)
    return reverb(x, seconds=1.4, decay=0.22, wet=wet)

# 돌격 신호: 길게 · 길게 · 짧게 셋 (두 번째 호루라기가 다른 자리에서 받는다)
p1 = [('b', 0.95), ('s', 0.32), ('b', 0.95), ('s', 0.34), ('b', 0.16), ('s', 0.14), ('b', 0.16), ('s', 0.14), ('b', 0.22)]
w1 = whistle(p1, 3150, wet=0.38)
w2 = whistle([('s', 3.75)] + [('b', 1.1), ('s', 0.34), ('b', 0.2), ('s', 0.15), ('b', 0.2), ('s', 0.15), ('b', 0.28)], 2820, distance_lp=3300, wet=0.45)   # 다른 자리에서 받는다
n = max(len(w1), len(w2)); a = np.zeros(n); a[: len(w1)] += w1; a[: len(w2)] += w2 * 0.55
write('SFX_KPA_Whistle_Distant_01.wav', a, -5)
w3 = whistle([('b', 1.3), ('s', 0.34), ('b', 0.18), ('s', 0.15), ('b', 0.18), ('s', 0.15), ('b', 0.3)], 2950, distance_lp=3600, wet=0.4)
write('SFX_KPA_Whistle_Distant_02.wav', w3, -5)

# ---------- 함성 "만세!" (먼 골짜기의 수십 명) ----------
FORM = {  # (주파수, 대역폭, 무게) — 성인 남성
    'a': [(750, 120, 1.0), (1220, 140, 0.55), (2550, 220, 0.22), (3500, 300, 0.08)],
    'e': [(530, 100, 1.0), (1850, 160, 0.5), (2600, 220, 0.2), (3600, 300, 0.07)],
    'n': [(260, 80, 1.0), (1100, 200, 0.12), (2400, 300, 0.05)],
}

def formant(x, which):
    y = np.zeros_like(x)
    for f, bw, g in FORM[which]:
        y += bp(x, max(60, f - bw), f + bw, 2) * g
    return y

def crowd_manse(voices=46, total=5.6, words=((0.35, 1.0), (2.15, 1.25))):
    n = int(total * SR); t = np.arange(n) / SR
    S = {k: np.zeros(n) for k in FORM}
    sib = np.zeros(n)
    for v in range(voices):
        f0 = rng.uniform(105, 185)
        vib = 1 + 0.018 * np.sin(2 * np.pi * rng.uniform(4.5, 6.0) * t + rng.uniform(0, 6.28))
        jitter = 1 + 0.006 * lp(rng.standard_normal(n), 40) * 8
        strain = 1 + 0.12 * np.clip((t - 1.8) / 2.5, 0, 1)                   # 두 번째 외침은 더 높고 거칠게
        f = f0 * vib * jitter * strain
        ph = 2 * np.pi * np.cumsum(f) / SR
        src = np.zeros(n)
        for h in range(1, 26):                                                # 성대 울림(톱니파에 가까운 배음)
            src += np.sin(h * ph + rng.uniform(0, 6.28)) / (h ** 1.05)
        src *= 1 + 0.25 * lp(rng.standard_normal(n), 300)                    # 거친 목소리
        gain = rng.uniform(0.5, 1.0)
        for start, length in words:
            s0 = start + rng.normal(0, 0.11)                                 # 저마다 조금씩 어긋난다
            man = (s0, s0 + 0.42 * length)
            se = (man[1] + 0.06, man[1] + 0.06 + rng.uniform(0.55, 0.95) * length)
            def mask(a, b, att, rel):
                m = np.zeros(n); i0 = max(0, int(a * SR)); i1 = min(n, int(b * SR))
                if i1 <= i0: return m
                m[i0:i1] = env(i1 - i0, att, rel); return m
            S['n'] += src * mask(man[0], man[0] + 0.07, 0.01, 0.03) * gain * 0.5
            S['a'] += src * mask(man[0] + 0.05, man[1], 0.05, 0.05) * gain
            S['e'] += src * mask(se[0] + 0.05, se[1], 0.03, rng.uniform(0.15, 0.3)) * gain
            sib += mask(se[0], se[0] + 0.09, 0.01, 0.04) * gain
    x = formant(S['a'], 'a') + formant(S['e'], 'e') + formant(S['n'], 'n') * 0.6
    x += hp(rng.standard_normal(n), 3800) * sib * 0.12                       # "세"의 ㅅ
    x = lp(x, 1900, 3)                                                       # 먼 거리: 고음이 먼저 사라진다
    return reverb(x, seconds=2.8, decay=0.7, wet=0.74, predelay=0.05)

c1 = crowd_manse()
write('SFX_KPA_Shout_Distant_01.wav', c1, -6)
c2 = crowd_manse(voices=38, total=4.2, words=((0.3, 1.1),))
write('SFX_KPA_Shout_Distant_02.wav', c2, -6)
