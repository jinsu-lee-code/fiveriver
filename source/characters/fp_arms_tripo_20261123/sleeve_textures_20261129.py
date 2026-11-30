# 2026-11-29 (사용자 지시 "소매를 차라리 집어넣어"): 바주카 1인칭 팔의 긴 소매 텍스처 *_Sleeve.png 를 만든다.
# 손 · 손목 맨살 = 오늘의 사람 손 텍스처(*_Human.png), 그 밖의 팔 = 소매를 걷기 전 Tripo 천 텍스처(어둡게 k 배, 금속 0, 매끈함 x smooth).
# 맨살 / 천은 소매 메시(SM_SK_CH_ROK_Arm_*_Tripo_Sleeve)의 삼각형으로 가른다: 손 뼈 가중치 > 0.5 이거나, 소매 끝단(t 0.80) 너머의 가는 손목(반지름 < 3 cm).
# 준비(작업 폴더에서):
#   git show "dea1249^:five_river/Assets/_Project/Art/Models/Characters/ROK_Arms/TripoArms/T_CH_ROK_Arms_Tripo_<BaseColor|Normal|MetallicSmoothness|SkinMask>.png" > 같은 이름
#   정점 · 삼각형 내보내기: Unity 에서 소매 메시의 uv, t(팔꿈치 0 → 손목 1), 반지름, 손 가중치, 팔 가중치를
#   C:/sk_assets/capture/bazooka_hands/sleeve_<Left|Right>_v.txt / _t.txt 로 (작업정리 78번)
# 실행: python sleeve_textures_20261129.py 0.36 0.6   그다음 Unity 메뉴 FiveRivers/Setup/Bazooka Long Sleeves 20261129
import sys
import sys
from PIL import Image, ImageDraw, ImageFilter
import numpy as np
k=float(sys.argv[1]); smooth_k=float(sys.argv[2])
D='C:/team/five_river/Assets/_Project/Art/Models/Characters/ROK_Arms/TripoArms/'
C='C:/sk_assets/capture/bazooka_hands/'
N=4096
# 정점마다 맨살 정도(0 천 · 1 맨살)를 주고 삼각형 안에서 무게중심 보간해 칠한다(삼각형 단위로 가르면 소매 끝 안쪽이 톱니가 됐다)
val=np.full((N,N),-1.0,np.float32)
for s_ in ['Left','Right']:
    d=np.loadtxt(C+'sleeve_%s_v.txt'%s_,delimiter=',')
    tri=np.array(open(C+'sleeve_%s_t.txt'%s_).read().split(','),int).reshape(-1,3)
    u,v,t,r,hw,aw=d.T
    sv=np.clip((t-0.80)/0.05,0,1)*np.clip((0.032-r)/0.006,0,1)
    sv=np.maximum(sv,np.clip((hw-0.35)/0.3,0,1))
    arm=aw>0.3
    X=u*N; Y=(1-v)*N
    for a_,b_,c_ in tri:
        if not (arm[a_] or arm[b_] or arm[c_]): continue
        xs=np.array([X[a_],X[b_],X[c_]]); ys=np.array([Y[a_],Y[b_],Y[c_]])
        x0,x1=int(max(0,np.floor(xs.min())-1)),int(min(N-1,np.ceil(xs.max())+1)); y0,y1=int(max(0,np.floor(ys.min())-1)),int(min(N-1,np.ceil(ys.max())+1))
        if x1<x0 or y1<y0: continue
        gx,gy=np.meshgrid(np.arange(x0,x1+1)+0.5,np.arange(y0,y1+1)+0.5)
        den=(ys[1]-ys[2])*(xs[0]-xs[2])+(xs[2]-xs[1])*(ys[0]-ys[2])
        if abs(den)<1e-9: continue
        l0=((ys[1]-ys[2])*(gx-xs[2])+(xs[2]-xs[1])*(gy-ys[2]))/den
        l1=((ys[2]-ys[0])*(gx-xs[2])+(xs[0]-xs[2])*(gy-ys[2]))/den
        l2=1-l0-l1
        inside=(l0>=-0.02)&(l1>=-0.02)&(l2>=-0.02)
        vv=l0*sv[a_]+l1*sv[b_]+l2*sv[c_]
        sub=val[y0:y1+1,x0:x1+1]
        sub[inside]=np.maximum(sub[inside],vv[inside])
covered=val>=0
# 덮이지 않은 이웃 텍셀로 조금 번지게(밉맵 가장자리)
from PIL import ImageFilter as _F
vimg=Image.fromarray((np.clip(val,0,1)*255).astype(np.uint8)); cimg=Image.fromarray((covered*255).astype(np.uint8))
vdil=np.asarray(vimg.filter(_F.MaxFilter(5))).astype(np.float32)/255; cdil=np.asarray(cimg.filter(_F.MaxFilter(5)))>0
old=np.asarray(Image.open('T_CH_ROK_Arms_Tripo_SkinMask.png').convert('L')).astype(np.float32)/255
old=np.clip((old-0.3)/0.4,0,1)
sm=lambda x: x*x*(3-2*x)
m=np.where(covered,sm(np.clip(val,0,1)),np.where(cdil,sm(vdil),old))
Image.fromarray((m*255).astype(np.uint8)).resize((1024,1024)).save('mask_preview.png')
m2=np.asarray(Image.fromarray((m*255).astype(np.uint8)).resize((2048,2048),Image.BILINEAR)).astype(np.float32)/255
for n,mode,mm in [('BaseColor','RGBA',m),('Normal','RGB',m),('MetallicSmoothness','RGBA',m2),('SkinMask','RGBA',m)]:
    o=np.asarray(Image.open('T_CH_ROK_Arms_Tripo_%s.png'%n).convert(mode)).astype(np.float32)
    h=np.asarray(Image.open(D+'T_CH_ROK_Arms_Tripo_%s_Human.png'%n).convert(mode)).astype(np.float32)
    if n=='BaseColor': o[...,:3]*=k
    if n=='MetallicSmoothness': o[...,0]*=0.0; o[...,3]*=smooth_k   # 천: 금속 0, 매끈함 낮춤
    r_=o*(1-mm[...,None])+h*mm[...,None]
    Image.fromarray(np.clip(r_+0.5,0,255).astype(np.uint8),mode).save(D+'T_CH_ROK_Arms_Tripo_%s_Sleeve.png'%n)
print('ok')
