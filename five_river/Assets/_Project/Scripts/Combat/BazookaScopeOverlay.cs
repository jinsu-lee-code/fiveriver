using UnityEngine;
using UnityEngine.UI;

namespace FiveRivers.Combat
{
    // 2026-12-01 (사용자 지시 "바주카는 망원으로 보는 시점으로 고쳐놔"): M20 3.5인치 로켓포의 광학 조준경으로 보는 그림.
    // 조준하면 시야가 좁아지고(WeaponConfig.bazookaAimFov), 접안렌즈의 둥근 시야만 남고 바깥은 검다(가장자리는 부드럽게 어두워짐).
    // 조준선은 렌즈에 새긴 선(밤에도 보이게 옅은 회갈색): 가는 십자선, 아래로 거리 눈금(100 · 200 · 300 · 400 야드 — 멀수록 아래), 좌우에 움직이는 표적을
    // 앞질러 쏘는 리드 눈금. 숫자 · 점수 · 맞힘 표시는 없다(핵심 규칙 6). 눈을 댄 동안 발사관 모델은 숨긴다(WeaponHolder).
    // 화면 공간 오버레이 캔버스(HUD 아래)라 화면 캡처(ScreenCapture)에만 찍힌다.
    public sealed class BazookaScopeOverlay : MonoBehaviour
    {
        public static float EyeRadius = 0.47f;      // 둥근 시야 반지름 (화면 높이 비율)
        public static float EyeSoft = 0.05f;        // 가장자리가 어두워지는 폭
        public static float LineAlpha = 0.7f;
        public static Color32 LineGrey = new Color32(150, 140, 116, 255);
        public static float[] RangeDrops = { 0.035f, 0.075f, 0.12f, 0.17f };   // 거리 눈금이 십자선 아래로 내려간 정도 (화면 높이 비율)
        public static float[] Leads = { 0.06f, 0.12f };                        // 리드 눈금 (좌우)

        RawImage image;
        RectTransform rect, canvasRect;
        Texture2D texture;
        float builtAspect = -1f;

        void Awake()
        {
            var go = new GameObject("BazookaScopeOverlay", typeof(Canvas));
            go.transform.SetParent(transform, false);
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = -99;   // 가늠쇠 화면 위, HUD 아래
            canvasRect = (RectTransform)go.transform;
            var child = new GameObject("Scope", typeof(RectTransform), typeof(RawImage));
            child.transform.SetParent(go.transform, false);
            image = child.GetComponent<RawImage>();
            image.raycastTarget = false;
            rect = (RectTransform)child.transform;
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = rect.offsetMax = Vector2.zero;
            image.enabled = false;
        }

        void OnDestroy() { if (texture != null) Destroy(texture); }

        // strength 0..1: 눈이 조준경에 닿은 정도
        public void Show(float strength)
        {
            if (strength <= 0.001f) { image.enabled = false; return; }
            var size = canvasRect.rect.size;
            float aspect = size.y > 1f ? size.x / size.y : 16f / 9f;
            if (Mathf.Abs(aspect - builtAspect) > 0.01f) Build(aspect);
            image.color = new Color(1f, 1f, 1f, strength);
            image.enabled = true;
        }

        void Build(float aspect)
        {
            builtAspect = aspect;
            const int h = 720;
            int w = Mathf.RoundToInt(h * aspect);
            if (texture != null) Destroy(texture);
            texture = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[w * h];
            float cx = w * 0.5f, cy = h * 0.5f, R = EyeRadius * h, soft = EyeSoft * h;
            float line = 1.1f;   // 선 반폭 (픽셀, 720 기준)
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float dx = x + 0.5f - cx, dy = y + 0.5f - cy;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    // 바깥: 검게, 가장자리: 부드럽게 어두워짐(렌즈 테두리 그늘)
                    float dark = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(R - soft, R, d));
                    float a = dark;
                    bool inked = false;
                    if (d < R)
                    {
                        float ink = 0f;
                        float ax = Mathf.Abs(dx), ay = Mathf.Abs(dy);
                        // 가로선(가운데 작은 틈) · 세로선(위쪽은 짧게, 아래로 길게)
                        if (ay <= line && ax > 0.006f * h) ink = 1f;
                        if (ax <= line && (dy < -0.006f * h || (dy > 0.006f * h && dy < 0.09f * h))) ink = 1f;
                        // 거리 눈금: 아래로 갈수록 짧아지는 가로 눈금
                        for (int i = 0; i < RangeDrops.Length; i++)
                        {
                            float yy = -RangeDrops[i] * h, half = (0.05f - i * 0.009f) * h;
                            if (Mathf.Abs(dy - yy) <= line && ax <= half) ink = 1f;
                        }
                        // 리드 눈금: 가로선 위의 짧은 세로 눈금
                        foreach (var l in Leads)
                            if (Mathf.Abs(ax - l * h) <= line && ay <= 0.018f * h) ink = 1f;
                        if (ink > 0f && dark < 0.5f) { inked = true; a = LineAlpha; }
                    }
                    // 밤에는 검은 선이 어둠에 묻힌다 — 렌즈에 새긴 선이 남은 빛을 받아 희미하게 밝게 보이는 색으로
                    px[y * w + x] = inked ? new Color32(LineGrey.r, LineGrey.g, LineGrey.b, (byte)(a * 255)) : new Color32(6, 6, 7, (byte)(Mathf.Clamp01(a) * 255));
                }
            texture.SetPixels32(px);
            texture.Apply();
            image.texture = texture;
        }
    }
}
