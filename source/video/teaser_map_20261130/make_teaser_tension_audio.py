# 티저 소리 다시 입히기 (2026-12-01, 사용자 지시 "티저영상중에 총소리 안들리게 · 배경음에 긴장감이 넘치는 배경음으로").
# 먼 포성(AMB_Battle_Distant_Loop — 총소리가 섞여 있었다)과 회상 음악을 빼고, 긴장감 있는 배경음을 직접 합성해(외부 음악 없음)
# 바람 소리(AMB_Night_Hills_Loop, 이전과 같은 크기 곡선)와 섞는다. 영상은 다시 그리지 않고 소리만 바꿔 넣는다(영상 복사).
# 날카로운 타격음은 넣지 않는다(총 · 포 소리로 들리지 않게 모든 소리의 시작을 15 ms 이상 부드럽게).
#   uv run --with numpy --with imageio-ffmpeg python make_teaser_tension_audio.py <원본 teaser.mp4> <출력 mp4>
import os, subprocess, sys, wave
import numpy as np

SR = 48000
T_END, TITLE_AT = 46.0, 37.6           # make_teaser_gpt.py 와 같다
BPM = 96.0
HERE = os.path.dirname(os.path.abspath(__file__))
AUDIO = os.path.join(HERE, "..", "..", "..", "five_river", "Assets", "_Project", "Audio")
N = int(T_END * SR)
t = np.arange(N) / SR
rng = np.random.default_rng(1950)


def env(keys):
    """(초, 값) 직선 곡선"""
    ks = np.array(keys, dtype=float)
    return np.interp(t, ks[:, 0], ks[:, 1])


def hz(note):
    return 440.0 * 2 ** ((note - 69) / 12)


def lowpass(x, cutoff):
    # 한 극 저역 통과 (cutoff 는 상수 또는 시간 배열)
    c = np.broadcast_to(np.asarray(cutoff, dtype=float), x.shape)
    a = 1 - np.exp(-2 * np.pi * c / SR)
    y = np.empty_like(x); acc = 0.0
    for i in range(len(x)):
        acc += a[i] * (x[i] - acc); y[i] = acc
    return y


def saw(f, phase=0.0):
    p = (np.cumsum(np.broadcast_to(f, t.shape)) / SR + phase) % 1.0
    return 2 * p - 1


# 1) 저음 울림: D1 · D2 · A2 (조금씩 어긋난 두 줄로 맥놀이)
drone = sum(np.sin(2 * np.pi * hz(n) * (1 + d) * t) * g for n, g in ((26, .5), (38, .35), (45, .18)) for d in (-.0015, .0015))
drone *= env([(0, 0), (3.0, .9), (36.8, 1.0), (37.35, 0), (T_END, 0)])

# 2) 낮은 현 8분음 반복 (톱니파 + 저역 통과, 박마다 부드러운 시작 · 감쇠). 6초부터, 17 · 30초에 한 단계씩 커짐
step = 60.0 / BPM / 2
pos = (t % step) / step
pluck = np.minimum(pos / .06, 1.0) * np.exp(-pos * 2.2)                       # 시작 약 20 ms
accent = np.where(((t // step) % 4) == 0, 1.0, .72)
bass_notes = np.where((t // (step * 16)) % 2 == 0, hz(38), hz(37))            # D2 ↔ C#2 반음 흔들림
ost = (saw(bass_notes) + .5 * saw(bass_notes * 2.003)) * pluck * accent
ost = lowpass(ost, env([(0, 300), (17, 500), (30, 900), (37.4, 1400), (T_END, 1400)]))
ost *= env([(0, 0), (5.8, 0), (7.5, .35), (16.5, .45), (18, .6), (29.5, .7), (31, .85), (37.3, 1.0), (37.4, 0), (T_END, 0)])

# 3) 높은 음 떨림 (A4 · Bb4 단2도, 빠른 떨림) — 11초부터 커지며 끝으로 갈수록 날카로워진다
trem = .5 + .5 * np.sin(2 * np.pi * 9.0 * t)
high = (np.sin(2 * np.pi * hz(69) * t) + .8 * np.sin(2 * np.pi * hz(70) * t) + .3 * saw(hz(81)) * .3) * trem
high *= env([(0, 0), (11, 0), (16, .08), (24, .14), (31, .22), (37.3, .3), (37.4, 0), (T_END, 0)])

# 4) 심장 박동 (낮은 사인 두 번, 부드러운 시작) — 23초부터 72 bpm → 37초에 100 bpm
bpm = env([(0, 72), (23, 72), (37.4, 100), (T_END, 100)])
beat_phase = np.cumsum(bpm / 60.0) / SR % 1.0
def thump(ph, at):
    x = (ph - at) * (60.0 / 80.0)          # 초 단위 대략
    x = np.where(x < 0, 1e9, x)
    return np.sin(np.minimum(x / .035, 1.0) * np.pi / 2) ** 2 * np.exp(-x * 14)
heart = (thump(beat_phase, 0.0) + .7 * thump(beat_phase, .28)) * np.sin(2 * np.pi * 52 * t)
heart *= env([(0, 0), (22.5, 0), (24, .55), (37.3, .75), (37.4, 0), (T_END, 0)])

# 5) 끌어올림: 30초부터 위로 미끄러지는 음 + 걸러 낸 바람결 잡음
rise_f = env([(0, 110), (30, 110), (37.4, 880), (T_END, 880)])
riser = np.sin(2 * np.pi * np.cumsum(rise_f) / SR) * .6 + lowpass(rng.standard_normal(N), rise_f * 2) * .8
riser *= env([(0, 0), (30, 0), (37.25, .55), (37.4, 0), (T_END, 0)])

# 6) 제목: 깊은 단조 화음(D2 · F2 · A2 · E3)이 부풀었다 사라짐 (0.25초 들어옴 — 쾅 하는 소리가 아니다)
chord = sum(np.sin(2 * np.pi * hz(n) * t) * g + .25 * np.sin(2 * np.pi * hz(n) * 2.001 * t) * g for n, g in ((38, .55), (41, .4), (45, .4), (52, .25)))
chord = lowpass(chord, 900)
chord *= env([(0, 0), (TITLE_AT, 0), (TITLE_AT + .25, .9), (TITLE_AT + 3.5, .75), (T_END - .3, 0), (T_END, 0)])

music = .30 * drone + .32 * ost + .10 * high + .42 * heart + .16 * riser + .36 * chord
# 오른쪽 · 왼쪽을 조금 다르게 (떨림과 끌어올림만 넓게)
left = music + .04 * high
right = music - .04 * high + .03 * riser


def read_wav(path):
    with wave.open(path) as w:
        ch, sw, sr, n = w.getnchannels(), w.getsampwidth(), w.getframerate(), w.getnframes()
        raw = w.readframes(n)
    a = np.frombuffer(raw, dtype={2: np.int16, 4: np.int32}[sw]).astype(np.float64) / (2 ** (8 * sw - 1))
    a = a.reshape(-1, ch)
    if sr != SR:   # 선형 보간으로 맞춘다
        src = np.arange(len(a)) / sr
        a = np.stack([np.interp(np.arange(int(len(a) * SR / sr)) / SR, src, a[:, c]) for c in range(ch)], 1)
    if ch == 1: a = np.repeat(a, 2, 1)
    return a


wind = read_wav(os.path.join(AUDIO, "AMB", "AMB_Night_Hills_Loop.wav"))
reps = int(np.ceil(N / len(wind))) + 1
wind = np.tile(wind, (reps, 1))[:N]
wind *= env([(0, 0), (1.5, .55), (T_END - 2, .45), (T_END, 0)])[:, None] * .8

mix = np.stack([left, right], 1) + wind
peak = np.max(np.abs(mix))
mix *= .89 / peak
wav_path = os.path.join(HERE, "teaser_tension_audio.wav")
with wave.open(wav_path, "wb") as w:
    w.setnchannels(2); w.setsampwidth(2); w.setframerate(SR)
    w.writeframes((mix * 32767).astype(np.int16).tobytes())
print("audio", wav_path, "peak before normalise", round(float(peak), 3))

if len(sys.argv) >= 3:
    import imageio_ffmpeg
    ff = imageio_ffmpeg.get_ffmpeg_exe()
    src, out = sys.argv[1], sys.argv[2]
    subprocess.run([ff, "-y", "-i", src, "-i", wav_path, "-map", "0:v:0", "-map", "1:a:0", "-c:v", "copy", "-c:a", "aac", "-b:a", "192k",
                    "-shortest", "-movflags", "+faststart", out], check=True)
    print("video", out)
