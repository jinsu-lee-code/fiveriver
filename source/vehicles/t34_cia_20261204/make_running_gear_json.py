# CIA T-34 주행장치(t34cia_gear.py 로 만든 것)의 바퀴 · 궤도 고리를 게임 궤도 굴림(TankRunningGear.cs) JSON 으로 쓴다
# python make_running_gear_json.py <gear_loop.npy> <out json>
# 좌표: Unity 차체 공간 (z, y) = (-Blender y, Blender z). 고리 방향은 기존 JSON 과 같게(뒤 끝에서 아래로 → 바닥은 +z 쪽)
import sys, json
import numpy as np
Q = np.load(sys.argv[1])                      # Blender (y, z), 궤도 중심선
P = np.stack([-Q[:, 0], Q[:, 1]], 1)          # Unity (z, y)
area = np.sum(P[:, 0] * np.roll(P[:, 1], -1) - np.roll(P[:, 0], -1) * P[:, 1]) / 2
if area < 0: P = P[::-1]                      # 반시계 (z 오른쪽, y 위)
P = np.roll(P, -int(np.argmin(P[:, 0])), 0)   # 뒤 끝에서 시작
seg = np.diff(np.vstack([P, P[:1]]), axis=0); sl = np.hypot(seg[:, 0], seg[:, 1]); cum = np.concatenate([[0], np.cumsum(sl)])
D = np.linspace(0, cum[-1], 512, endpoint=False)
i = np.searchsorted(cum, D, side='right') - 1; t = (D - cum[i]) / sl[i]
L = P[i] + seg[i] * t[:, None]
loop = [round(float(v), 4) for v in L.ravel()]
# 바퀴: z, y, 도는 원판 반지름, 띠가 도는 반지름 (t34cia_gear.py: 큰 바퀴 r .40 중심 높이 .45, 유도륜 r .30, 기동륜 r .31)
wheels = []
for z, y, cut, run in [(2.30, .60, .315, .304)] + [(-wy, .45, .415, .404) for wy in (-1.56, -.735, .09, .915, 1.74)] + [(-2.38, .60, .30, .31)]:
    wheels += [z, y, cut, run]
side = {'length': round(float(cum[-1]), 4), 'loop': loop, 'beltFill': []}
data = {
    'TrackL': side, 'TrackR': side, 'wheels': wheels,
    # 띠: 중심선에서 안쪽 .022(마디 안쪽 면 .021, 바퀴 고무 .025) ~ 바깥 .05(바닥 돌기 .043), 차체에서 .94 바깥
    'beltHalf': .05, 'beltInside': .022, 'beltInner': .94, 'wheelInner': .93,
    # 안내 뿔: 궤도 가운데(x 1.17~1.24)에서 안쪽 .09 까지도 띠 (이중 바퀴 사이 빈 곳)
    'hornX0': 1.17, 'hornX1': 1.24, 'hornIn': .09,
    # 띠가 닫힌 상자라 바퀴와 붙은 구멍이 없다 → 속 채움 없음
    'coreIn': 0, 'coreOut': 0, 'coreX0': 0, 'coreX1': 0,
}
json.dump(data, open(sys.argv[2], 'w'), separators=(',', ':'))
print('length', side['length'], 'z', L[:, 0].min(), L[:, 0].max(), 'y', L[:, 1].min(), L[:, 1].max())
