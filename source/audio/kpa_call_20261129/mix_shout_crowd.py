# 2026-11-29 (사용자 지시 "함성은 사람이 아닌거 맞고"): 인민군 "만세" 함성 — 합성 성대(포먼트) 대신 실제 남성 음성(신경망 TTS 두 목소리,
# 높이 · 빠르기 여러 벌)을 외침으로 다듬어(힘준 목 · 거친 배음 · 떨림) 수십 겹 쌓고, 먼 골짜기 거리감(고음 감쇠 · 잔향)을 준다.
import numpy as np, glob, os, subprocess, sys, wave, imageio_ffmpeg
from scipy.signal import butter, lfilter, fftconvolve
SR=44100; rng=np.random.default_rng(1950)
TTS=sys.argv[1]; OUT=sys.argv[2]; FF=imageio_ffmpeg.get_ffmpeg_exe()
def load(fn):
    raw=subprocess.run([FF,'-v','quiet','-i',fn,'-f','s16le','-ac','1','-ar',str(SR),'-'],capture_output=True).stdout
    x=np.frombuffer(raw,'<i2').astype(np.float32)/32768
    a=np.abs(x); thr=a.max()*0.04; idx=np.where(a>thr)[0]
    return x[max(0,idx[0]-200):idx[-1]+400] if len(idx) else x
def lp(x,fc,o=2): b,a=butter(o,fc/(SR/2),'low'); return lfilter(b,a,x)
def hp(x,fc,o=2): b,a=butter(o,fc/(SR/2),'high'); return lfilter(b,a,x)
def bp(x,lo,hi,o=2): b,a=butter(o,[lo/(SR/2),hi/(SR/2)],'band'); return lfilter(b,a,x)
def resample(x,f):  # f>1: 높게 · 짧게
    n=int(len(x)/f); return np.interp(np.arange(n)*f,np.arange(len(x)),x)
def stretch_tail(x,amount):  # 끝 모음을 늘인다(외침은 끝을 끈다) — 마지막 25% 를 겹쳐 이어 붙이는 그레인 늘이기
    cut=int(len(x)*0.7); tail=x[cut:]; g=int(0.04*SR); hop=int(g/2/amount) or 1
    win=np.hanning(g); out=np.zeros(int(len(tail)*amount)+g); pos=0; src=0.0
    while src+g<len(tail) and pos+g<len(out):
        out[pos:pos+g]+=tail[int(src):int(src)+g]*win; pos+=g//2; src+=g/2/amount
    out=out[:pos+g//2]; return np.concatenate([x[:cut],out*0.9])
def shout(x):
    x=x*(1+0.04*np.sin(2*np.pi*rng.uniform(5,7)*np.arange(len(x))/SR))   # 떨림
    x=x+bp(x,1200,3400)*1.6                                              # 힘준 목소리: 앞쪽 공명
    x=np.tanh(x/ (np.abs(x).max()+1e-9) * rng.uniform(2.2,3.6))          # 거칠게(목이 갈라지는 배음)
    return hp(x,140)
def reverb(x,seconds=2.6,decay=0.65,wet=0.6,predelay=0.05):
    n=int(seconds*SR); t=np.arange(n)/SR; ir=rng.standard_normal(n)*np.exp(-t/decay); ir=lp(ir,3200)
    ir[:int(predelay*SR)]=0; ir/=np.sqrt(np.sum(ir**2))
    y=np.pad(fftconvolve(x,ir),(0,1))[:len(x)+n]; dry=np.concatenate([x,np.zeros(n)]); return (1-wet)*dry+wet*y*0.9
takes={k:[load(f) for f in sorted(glob.glob(os.path.join(TTS,k+'_*.mp3')))] for k in ['manse','manse2','manse3','wa','wa2','dolgyeok','apuro']}
print({k:len(v) for k,v in takes.items()})
def voice(kind,tail=1.0):
    L=takes[kind]; x=L[rng.integers(len(L))]
    x=resample(x,rng.uniform(0.88,1.10))
    if tail>1: x=stretch_tail(x,tail)
    return shout(x)*rng.uniform(0.45,1.0)
def place(buf,x,t):
    i=int(t*SR); 
    if i>=len(buf): return
    m=min(len(x),len(buf)-i); buf[i:i+m]+=x[:m]
def crowd(total,events):
    far=np.zeros(int(total*SR)); near=np.zeros(int(total*SR))
    for kind,t0,count,spread,tail in events:
        for _ in range(count):
            k=str(rng.choice(['manse','manse2','manse3'])) if kind=='manse' else (str(rng.choice(['wa','wa2'])) if kind=='wa' else kind)
            v=voice(k,tail*rng.uniform(1.0,1.6))
            (near if kind in('dolgyeok','apuro') else far)[:]+=0
            place(near if kind in('dolgyeok','apuro') else far, v, max(0,t0+rng.normal(0,spread)))
    far=lp(far,2000,3); near=lp(near,2800,2)
    x=far/ (np.abs(far).max()+1e-9) + near/(np.abs(near).max()+1e-9)*0.35
    x=hp(x,110)
    return reverb(x)
def write(name,x,peak_db=-6):
    x=x/(np.abs(x).max()+1e-9)*10**(peak_db/20); pcm=(np.clip(x,-1,1)*32767).astype('<i2')
    with wave.open(os.path.join(OUT,name),'wb') as w: w.setnchannels(1); w.setsampwidth(2); w.setframerate(SR); w.writeframes(pcm.tobytes())
    print(name,f'{len(x)/SR:.2f}s')
# 01: 낮게 일어나는 "와아" → "만세!" 두 번 (두 번째가 더 크고 많다), 사이에 지휘자의 "돌격!" "앞으로!"
c1=crowd(5.0,[('wa',0.15,14,0.25,1.3),('dolgyeok',0.05,1,0.0,1.0),('manse',1.0,34,0.10,1.4),('apuro',2.05,1,0.0,1.0),('manse',2.55,46,0.11,1.6),('wa',3.4,12,0.25,1.4)])
write('SFX_KPA_Shout_Distant_01.wav',c1)
c2=crowd(3.6,[('wa',0.1,10,0.2,1.3),('manse',0.6,40,0.11,1.6),('wa',1.6,10,0.25,1.3)])
write('SFX_KPA_Shout_Distant_02.wav',c2)
