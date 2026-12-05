# Varco 텍스처의 'AI 그림체' 1단계 정리 (UV 공간에서 할 수 있는 것만)
# python -I tex_clean.py <tex dir>  →  base_clean.png, rough_metal_clean.png
#  - 흰 · 검은 잡티: 중앙값 필터와 비교해 튀는 화소만 바꾼다
#  - 구워진 명암: 같은 부류(칠 · 쇠 · 고무) 평균 쪽으로 로그 밝기를 당겨 대비를 줄인다
#  - 노랗게 뜬 바퀴 · 과한 채도: 칠 부류는 게임 전차 칠 색(87,86,66) 쪽으로 색상 · 채도를 모은다
#  - 금속 0.2 · 거칠기 0.6 의 번들거림: 칠은 금속 0 · 거칠기 0.82 근처로
import sys, numpy as np
from PIL import Image, ImageFilter
d = sys.argv[1]
img = Image.open(d + '/Image_0.png').convert('RGB')
a = np.asarray(img).astype(np.float32) / 255
med = np.asarray(img.filter(ImageFilter.MedianFilter(5))).astype(np.float32) / 255
lum = lambda x: x[..., 0] * .2126 + x[..., 1] * .7152 + x[..., 2] * .0722
spike = np.abs(lum(a) - lum(med)) > .10
a[spike] = med[spike]
print('speckle px', round(spike.mean() * 100, 2), '%')

# HSV
mx, mn = a.max(-1), a.min(-1); v = mx; s = (mx - mn) / (mx + 1e-6)
r, g, b = a[..., 0], a[..., 1], a[..., 2]
c = mx - mn + 1e-6
h = np.where(mx == r, ((g - b) / c) % 6, np.where(mx == g, (b - r) / c + 2, (r - g) / c + 4)) / 6
paint = (s > .16) & (h > .115) & (h < .30) & ~((v < .32) & (h < .14))   # 노랑 ~ 올리브 ~ 녹색 (어두운 갈색 녹은 제외)
metal = (~paint) & (s < .16)                          # 회색 · 푸른 회색 (궤도 · 쇠)
other = ~(paint | metal)                              # 갈색 흙 · 녹 등
print('paint %.2f metal %.2f other %.2f' % (paint.mean(), metal.mean(), other.mean()))

L = lum(a) + 1e-4
out = a.copy()
def compress(mask, k, target=None):
    lg = np.log(L[mask]); mu = np.log(target) if target else np.median(lg)
    nl = np.exp(mu + (lg - mu) * k)
    out[mask] = a[mask] * (nl / L[mask])[:, None]
# 칠: 게임 칠 색으로 색상 · 채도 맞춤 + 명암 대비 0.6 배
tgt = np.array([87, 86, 66], np.float32) / 255
th = 0.1571; ts = 1 - tgt.min() / tgt.max()           # 목표 색상(약 57°) · 채도
hh = h[paint]; ss = s[paint]
nh = th + (hh - np.median(hh)) * .35                   # 색상 흩어짐을 1/3 로
ns = np.clip(ts + (ss - np.median(ss)) * .5, .05, .6)
vv = v[paint]
# HSV → RGB
i = np.floor(nh * 6).astype(int) % 6; f = nh * 6 - np.floor(nh * 6)
p_, q_, t_ = vv * (1 - ns), vv * (1 - f * ns), vv * (1 - (1 - f) * ns)
rgb = np.select([i[:, None] == k for k in range(6)],
                [np.stack(x, -1) for x in ((vv, t_, p_), (q_, vv, p_), (p_, vv, t_), (p_, q_, vv), (t_, p_, vv), (vv, p_, q_))])
out[paint] = rgb
a2 = out.copy(); L = lum(a2) + 1e-4; a = a2
compress(paint, .6, target=float(lum(tgt[None, None])[0, 0]))
# 쇠: 채도 더 빼고 어둡게, 대비 0.75
gm = lum(out)[metal][:, None]
out[metal] = (out[metal] * .5 + gm * .5) * .8
L = lum(out) + 1e-4; a = out.copy(); compress(metal, .75)
# 흙 · 녹: 대비만 0.7
L = lum(out) + 1e-4; a = out.copy(); compress(other, .7)
out = np.clip(out, 0, 1)
Image.fromarray((out * 255 + .5).astype(np.uint8)).save(d + '/base_clean.png')

# 거칠기(G) · 금속(B)
rm = np.asarray(Image.open(d + '/Image_1.png').convert('RGB')).astype(np.float32) / 255
rough = np.where(paint, .80 + (rm[..., 1] - .6) * .3, np.where(metal, .62 + (rm[..., 1] - .6) * .3, .9))
metal_v = np.where(metal, .10, 0.0)          # 흙 낀 쇠: 하늘 반사로 푸르게 뜨지 않게
o = np.stack([np.ones_like(rough), np.clip(rough, .4, .97), metal_v], -1)
Image.fromarray((o * 255 + .5).astype(np.uint8)).save(d + '/rough_metal_clean.png')
print('saved')
