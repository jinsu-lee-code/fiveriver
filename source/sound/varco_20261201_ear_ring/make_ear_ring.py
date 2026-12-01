# VARCO 2차 1번(r2_GEN_1.wav)의 두 번째 덩어리에서 이명을 잘라 다듬는다.
# 2026-12-01 사용자 지시 "이명소리 조금더 짧게 … 1초~2초 정도": 1.6초, 0.25초에 가장 크고 끝 0.5초에 사라짐.
import sys,wave,numpy as np
src,out=sys.argv[1],sys.argv[2]
LEN,PEAK,FADE=1.6,0.25,0.5
w=wave.open(src);sr=w.getframerate();a=np.frombuffer(w.readframes(w.getnframes()),np.int16)/32768
i0=int(3.8*sr); n=int(0.01*sr)
while np.sqrt((a[i0:i0+n]**2).mean())<10**(-50/20): i0+=n
start=i0+int(0.6*sr)                        # 덩어리 안쪽, 소리가 고르게 선 곳
seg=a[start:start+int(LEN*sr)].copy(); L=len(seg); t=np.arange(L)/sr
k=int(0.2*sr); rms=np.sqrt(np.convolve(seg**2,np.ones(k)/k,'same'))+1e-6; seg=seg/rms*np.median(rms)
env=np.where(t<PEAK, 0.7+0.3*np.sin(np.pi/2*t/PEAK), 1.0)
env*=np.where(t>PEAK, 10**(-6*(t-PEAK)/(LEN-PEAK)/20), 1.0)
env*=np.where(t>LEN-FADE, 0.5*(1+np.cos(np.pi*(t-(LEN-FADE))/FADE)), 1.0)
fi=int(0.008*sr); env[:fi]*=np.linspace(0,1,fi)
y=seg*env; y=y/np.abs(y).max()*10**(-1/20)
o=wave.open(out,'wb');o.setnchannels(1);o.setsampwidth(2);o.setframerate(sr);o.writeframes((y*32767).astype(np.int16).tobytes());o.close()
print("cut from",round(start/sr,2),"s; wrote",round(L/sr,2),"s")
