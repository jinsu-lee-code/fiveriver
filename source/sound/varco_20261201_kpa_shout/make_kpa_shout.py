# VARCO 함성 원본에 먼 거리감(높은 소리 조금 깎기 · 골짜기 메아리 한 번)을 입히고 최대 -6 dB 로 맞춘다.
import sys,wave,numpy as np
src,out=sys.argv[1],sys.argv[2]
w=wave.open(src);sr=w.getframerate();a=np.frombuffer(w.readframes(w.getnframes()),np.int16)/32768
def onepole(x,fc):
    k=np.exp(-2*np.pi*fc/sr);y=np.empty_like(x);s=0.0
    for i,v in enumerate(x): s=(1-k)*v+k*s; y[i]=s
    return y
dry=onepole(onepole(a,4200),4200)            # 공기 흡수: 4 kHz 위를 부드럽게 깎음
d=int(0.42*sr); echo=np.zeros(len(dry)+d); echo[d:]=onepole(dry,1800)*0.22   # 앞 능선 메아리 0.42초 뒤 -13 dB
y=np.zeros(len(dry)+d); y[:len(dry)]+=dry; y+=echo
fi=int(0.12*sr); y[:fi]*=np.linspace(0,1,fi)
fo=int(0.6*sr); y[-fo:]*=np.linspace(1,0,fo)
y=y/np.abs(y).max()*10**(-6/20)
o=wave.open(out,'wb');o.setnchannels(1);o.setsampwidth(2);o.setframerate(sr);o.writeframes((y*32767).astype(np.int16).tobytes());o.close()
print(out, round(len(y)/sr,2),"s")
