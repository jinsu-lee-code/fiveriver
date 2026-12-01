# 2026-12-01 VARCO 총알 · 흙 · 기관단총 생성음을 게임용으로 자른다. 사용: python cut_bullet_sfx.py <원본폴더> <출력폴더>
# 단발(흙 탄착 · 총알 스침)은 소리가 시작하는 순간(5 ms 음량이 바닥보다 18 dB 이상 오르는 곳)을 찾아 0.02초 앞부터 자르고 끝을 부드럽게.
import sys, os, wave, numpy as np
src, out = sys.argv[1], sys.argv[2]
def rd(f):
    w = wave.open(os.path.join(src, f)); sr = w.getframerate()
    return sr, np.frombuffer(w.readframes(w.getnframes()), np.int16) / 32768
def wr(name, sr, y, peak_db):
    y = y / max(1e-9, np.abs(y).max()) * 10 ** (peak_db / 20)
    o = wave.open(os.path.join(out, name), 'wb'); o.setnchannels(1); o.setsampwidth(2); o.setframerate(sr)
    o.writeframes((y * 32767).astype(np.int16).tobytes()); o.close(); print(name, round(len(y) / sr, 2), 's')
def onsets(sr, a, gap=0.3):
    n = int(0.005 * sr); env = np.sqrt(np.convolve(a * a, np.ones(n) / n, 'same')) + 1e-9
    db = 20 * np.log10(env); floor = np.percentile(db, 30); hits = []; i = 0
    while i < len(db):
        if db[i] > floor + 18 and (not hits or i - hits[-1] > gap * sr): hits.append(i); i += int(gap * sr)
        else: i += 1
    return hits
def cut(sr, a, at, length, fade):
    s = max(0, at - int(0.02 * sr)); y = a[s:s + int(length * sr)].copy()
    fi = int(0.004 * sr); y[:fi] *= np.linspace(0, 1, fi)
    fo = int(fade * sr); y[-fo:] *= np.linspace(1, 0, fo) ** 1.5
    return y
# 흙 탄착
sr, a = rd('bullet_thwack_GEN_3.wav'); wr('SFX_Impact_Dirt_01.wav', sr, cut(sr, a, onsets(sr, a)[0], 0.5, 0.18), -2)
sr, a = rd('bullet_thwack_GEN_2.wav'); wr('SFX_Impact_Dirt_02.wav', sr, cut(sr, a, onsets(sr, a)[0], 0.48, 0.16), -2)
sr, a = rd('bullet_thwack_GEN_1.wav'); wr('SFX_Impact_Dirt_03.wav', sr, cut(sr, a, onsets(sr, a)[0], 0.45, 0.16), -2)
# 총알 스침: 세 후보에서 가장 센 "딱" 봉우리(5 ms 음량 봉우리, 0.4초 이상 떨어진)를 골라 그 0.12초 앞부터 — 스치기 전 쉭 소리가 앞에 온다
def peaks(sr, a, gap=0.4):
    n = int(0.005 * sr); env = np.sqrt(np.convolve(a * a, np.ones(n) / n, 'same'))
    order = np.argsort(env)[::-1]; got = []
    for i in order:
        if env[i] < env[order[0]] * 0.3: break
        if all(abs(i - g) > gap * sr for g in got): got.append(i)
        if len(got) >= 6: break
    return [(env[i], i) for i in got]
cands = []
for f in ('bullet_pass_GEN_2.wav', 'bullet_pass_GEN_1.wav', 'bullet_pass_GEN_3.wav'):
    sr, a = rd(f)
    for e, i in peaks(sr, a):
        seg = a[max(0, i - int(0.12 * sr)): i + int(0.33 * sr)]
        X = np.abs(np.fft.rfft(seg * np.hanning(len(seg)))); fr = np.fft.rfftfreq(len(seg), 1 / sr)
        bright = (X[fr > 1500] ** 2).sum() / (X ** 2).sum()   # 낮은 웅웅거림이 아니라 날카로운 소리
        cands.append((bright, f, i, sr, a))
cands.sort(key=lambda c: -c[0])
print('whiz picks', [(c[1], round(c[2] / c[3], 2), round(c[0], 2)) for c in cands[:4]])
for k, (b, f, i, sr, a) in enumerate(cands[:4]): wr(f'SFX_Bullet_Whiz_{k + 1:02d}.wav', sr, cut(sr, a, i - int(0.10 * sr), 0.45, 0.2), -2)
# 먼 기관단총: 연사 전체, 처음부터(시작부터 소리가 크다), 끝만 부드럽게, 예전 크기(-6 dB)
for k, f in enumerate(('ppsh_burst_GEN_2.wav', 'ppsh_burst_GEN_1.wav')):
    sr, a = rd(f); y = a.copy(); fo = int(0.25 * sr); y[-fo:] *= np.linspace(1, 0, fo) ** 1.5
    fi = int(0.003 * sr); y[:fi] *= np.linspace(0, 1, fi)
    wr(f'SFX_Enemy_SMG_{k + 1:02d}.wav', sr, y, -6)
# 3 · 4번 후보는 낮은 웅웅거림 · 한 음이라(밝기 0.09 · 0.06) 쓰지 않고, 날카로운 1 · 2번을 높낮이만 바꾼 변형으로 채운다(소리 목록의 네 칸 유지)
def repitch(name, newname, ratio):
    w = wave.open(os.path.join(out, name)); sr = w.getframerate(); a = np.frombuffer(w.readframes(w.getnframes()), np.int16) / 32768
    idx = np.arange(0, len(a) - 1, ratio); y = np.interp(idx, np.arange(len(a)), a)
    wr(newname, sr, y, -2)
repitch('SFX_Bullet_Whiz_01.wav', 'SFX_Bullet_Whiz_03.wav', 1.06)
repitch('SFX_Bullet_Whiz_02.wav', 'SFX_Bullet_Whiz_04.wav', 0.94)
