# 3단계: 1단계 텍스처(base_clean) + Blender 에서 구운 실제 형상 마스크 → 최종 텍스처 (Unity URP Lit 용)
# python -I tex_compose.py <tex dir> <out dir>
#  T_VH_T34_85_CIA_BaseColor.png (4K) · _MetallicSmoothness.png (R 금속, A 매끈함) · _Occlusion.png · _Normal.png
#  T_VH_T34_85_CIA_Gun_BaseColor.png · _Gun_MetallicSmoothness.png (포신 전용 512)
import os, sys
os.environ['OPENCV_IO_ENABLE_OPENEXR'] = '1'
import cv2, numpy as np
from PIL import Image
td, od = sys.argv[1], sys.argv[2]
os.makedirs(od, exist_ok=True)
rd = lambda p: np.asarray(Image.open(p).convert('RGB')).astype(np.float32) / 255
def exr(name, size):
    m = cv2.imread(os.path.join(td, name), cv2.IMREAD_UNCHANGED)[..., :3][..., ::-1]   # BGR → RGB
    return cv2.resize(np.clip(m, 0, 1).astype(np.float32), (size, size), interpolation=cv2.INTER_LINEAR)
base = rd(os.path.join(td, 'base_clean.png')); H = base.shape[0]
rm = rd(os.path.join(td, 'rough_metal_clean.png'))
m1 = exr('mask1.exr', H); m2 = exr('mask2.exr', H)
ao, mud, wear = m1[..., 0], m1[..., 1], m1[..., 2]
dust, mott, cav = m2[..., 0], m2[..., 1], m2[..., 2]
lum = base @ np.array([.2126, .7152, .0722], np.float32)
c = base.copy()
c *= (.93 + .14 * mott)[..., None]                                  # 넓은 얼룩: 칠이 한 톤으로 매끈한 느낌 지우기
c *= (1 - .38 * (1 - ao))[..., None]                                # 실제 형상 그늘
c *= (1 - .22 * cav)[..., None]                                     # 틈 · 용접선 때
dust_col = np.array([.47, .44, .36], np.float32)
c = c + (dust_col - c) * (.20 * dust)[..., None]                    # 윗면 먼지
mud_col = np.array([.42, .36, .27], np.float32)   # 마른 황토 (칠 색과 구분되게) * (.85 + .3 * mott)[..., None]
c = c + (mud_col - c) * np.clip(.75 * mud, 0, .8)[..., None]        # 바퀴 · 아랫배 흙
worn = np.clip(c * 1.30 + .035, 0, 1)
c = c + (worn - c) * (.45 * wear * (1 - mud))[..., None]            # 모서리 닳음 (흙 묻은 곳 제외)
c = np.clip(c, 0, 1)
Image.fromarray((c * 255 + .5).astype(np.uint8)).save(os.path.join(od, 'T_VH_T34_85_CIA_BaseColor.png'))
rough = np.clip(rm[..., 1] + .12 * mud - .18 * wear + .05 * dust, .35, .98)
metal = rm[..., 2] * (1 - mud)
ms = np.dstack([metal, metal, metal, 1 - rough])
Image.fromarray((ms * 255 + .5).astype(np.uint8), 'RGBA').save(os.path.join(od, 'T_VH_T34_85_CIA_MetallicSmoothness.png'))
occ = np.clip(.25 + .75 * ao, 0, 1)
Image.fromarray((occ * 255 + .5).astype(np.uint8), 'L').save(os.path.join(od, 'T_VH_T34_85_CIA_Occlusion.png'))
Image.open(os.path.join(td, 'Image_2.png')).convert('RGB').save(os.path.join(od, 'T_VH_T34_85_CIA_Normal.png'))

# 포신: u = 둘레, v = 포방패 → 포구. 칠 색 + 세로 결 + 포구 그을음 + 포방패 고리 그늘
rng = np.random.default_rng(34)
paint = np.median(base.reshape(-1, 3)[(lum.ravel() > .25) & (lum.ravel() < .45)], 0)
G = 512
v = np.linspace(0, 1, G)[:, None]; u = np.linspace(0, 1, G)[None, :]
streak = cv2.GaussianBlur(rng.normal(0, 1, (G, G)).astype(np.float32), (0, 0), sigmaX=1.5, sigmaY=40)
blot = cv2.GaussianBlur(rng.normal(0, 1, (G, G)).astype(np.float32), (0, 0), 30)
g = np.ones((G, G, 3), np.float32) * paint
g *= (1 + .05 * streak / (streak.std() + 1e-6) + .06 * blot / (blot.std() + 1e-6))[..., None]
soot = np.clip((v - .95) / .05, 0, 1)                               # 포구 쪽 그을음
g = g * (1 - .55 * soot)[..., None] + np.array([.05, .05, .045]) * (.55 * soot)[..., None]
collar = np.exp(-((v - .096) / .01) ** 2)                            # 포방패 고리 턱 그늘
g *= (1 - .35 * collar)[..., None]
top = .5 + .5 * np.sin(2 * np.pi * u)                                # 윗면(둘레 1/4 지점) 먼지
g = g + (dust_col - g) * (.12 * np.clip(top, 0, 1) ** 4)[..., None]
g = np.clip(g, 0, 1)
Image.fromarray((g * 255 + .5).astype(np.uint8)).save(os.path.join(od, 'T_VH_T34_85_CIA_Gun_BaseColor.png'))
gs = np.zeros((G, G, 4), np.float32); gs[..., 3] = .22 + .05 * soot
Image.fromarray((gs * 255 + .5).astype(np.uint8), 'RGBA').save(os.path.join(od, 'T_VH_T34_85_CIA_Gun_MetallicSmoothness.png'))
print('saved', od, 'paint', (paint * 255).round())
