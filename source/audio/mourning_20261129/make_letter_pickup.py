# 2026-11-29 (사용자 지시 "최만수가 죽었을때 … 슬픈감정이 느껴지게"): 접힌 한지 편지를 집어 드는 소리 — 바스락 두세 번, 가깝고 작게.
import numpy as np, wave, sys, os
from scipy.signal import butter, lfilter
SR=44100; rng=np.random.default_rng(1950)
def bp(x,lo,hi): b,a=butter(2,[lo/(SR/2),hi/(SR/2)],'band'); return lfilter(b,a,x)
n=int(0.75*SR); x=np.zeros(n)
for t0,dur,g in [(0.02,0.09,1.0),(0.16,0.14,0.7),(0.36,0.11,0.85),(0.52,0.16,0.45)]:
    m=int(dur*SR); i=int(t0*SR)
    grain=rng.standard_normal(m)*(rng.random(m)<0.18)                 # 섬유가 꺾이는 잔 딱딱 소리
    grain=bp(grain,1800,9000)*0.8+bp(rng.standard_normal(m),600,3000)*0.25   # 종이 몸통
    env=np.exp(-np.linspace(0,1,m)*4)*np.sin(np.linspace(0,np.pi,m))**0.3
    x[i:i+m]+=grain*env*g
x/=np.abs(x).max()+1e-9; x*=10**(-9/20)
out=sys.argv[1]
with wave.open(out,'wb') as w: w.setnchannels(1); w.setsampwidth(2); w.setframerate(SR); w.writeframes((x*32767).astype('<i2').tobytes())
print(out)
