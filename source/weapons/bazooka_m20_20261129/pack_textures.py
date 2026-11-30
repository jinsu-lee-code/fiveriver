# 구운 그림 5장을 Unity(URP Lit) 용 3장으로 묶는다: BaseColor(×AO), MetallicSmoothness(R 금속, A 매끈함), Normal.
# 2026-11-29 사용자 지시 "바주카 다시 만들고" — build_m20.py 다음에 실행 (python pack_textures.py)
import os, numpy as np
from PIL import Image
H = os.path.dirname(os.path.abspath(__file__)); O = os.path.join(H, "out")
D = "C:/team/five_river/Assets/_Project/Art/Models/Weapons/Bazooka/Textures"
col = np.asarray(Image.open(os.path.join(O, "bake_color.png")).convert("RGB")).astype(np.float32) / 255
ao = np.asarray(Image.open(os.path.join(O, "bake_ao.png")).convert("L")).astype(np.float32) / 255
rough = np.asarray(Image.open(os.path.join(O, "bake_rough.png")).convert("L")).astype(np.float32) / 255
metal = np.asarray(Image.open(os.path.join(O, "bake_metal.png")).convert("L")).astype(np.float32) / 255
occ = 0.22 + 0.78 * np.clip(ao * 1.12, 0, 1) ** 1.8      # 틈새의 때(검수 반영: 더 짙게)             # 틈새만 살짝 어둡게(구석의 때)
base = np.clip(col * occ[..., None], 0, 1)
Image.fromarray((base * 255 + 0.5).astype(np.uint8)).save(os.path.join(D, "T_WP_Bazooka_M20_BaseColor.png"))
ms = np.zeros(col.shape[:2] + (4,), np.float32); ms[..., 0] = metal; ms[..., 1] = occ; ms[..., 3] = np.clip(1 - rough, 0, 0.42) * (0.5 + 0.5 * occ)   # 매끈함 상한 0.42: 달빛에 흰 얼룩으로 번쩍이지 않게
Image.fromarray((ms * 255 + 0.5).astype(np.uint8), "RGBA").save(os.path.join(D, "T_WP_Bazooka_M20_MetallicSmoothness.png"))
Image.open(os.path.join(O, "bake_normal.png")).convert("RGB").save(os.path.join(D, "T_WP_Bazooka_M20_Normal.png"))
print("packed", base.shape)
