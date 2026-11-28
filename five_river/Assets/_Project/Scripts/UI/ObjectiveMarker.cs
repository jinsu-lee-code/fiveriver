using FiveRivers.Combat;
using FiveRivers.Core;
using FiveRivers.Narrative;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FiveRivers.UI
{
    // 2026-11-28 (사용자 지시 "객관적으로 바위에 위치 안내 해주는 것"): 목표 위치를 화면에 직접 표시한다.
    // 왼쪽 위 글자(ObjectiveDisplay)만으로는 "정상 맨 위 바위"가 어디인지 알 수 없었다.
    // 화면 안이면 목표 약 1.5 m 위에 마름모 + 거리, 화면 밖 · 뒤쪽이면 화면 가장자리에 방향 화살표 + 거리.
    // 씬 · 프리팹을 건드리지 않고 로드 후 스스로 캔버스를 만든다. 쓰는 쪽은 Set / Clear 만 부른다.
    public sealed class ObjectiveMarker : MonoBehaviour
    {
        const float LiftMetres = 1.5f;      // 화면 안에서 목표 지점 위로 띄우는 높이
        const float FadeFar = 4f, FadeNear = 2f; // 4 m 안에서 흐려지기 시작해 2 m 에서 가장 옅다
        const float NearAlpha = 0.25f;
        const float EdgeMargin = 70f;       // 화면 가장자리에서 안쪽으로 (캔버스 단위)
        const float IconSize = 26f, ShadowSize = 34f, FadeSpeed = 4f;

        static Vector3? target;
        static ObjectiveMarker instance;

        // 목표 지점(월드 좌표)을 표시한다. 같은 목표를 매 프레임 다시 불러도 된다 (움직이는 목표용).
        public static void Set(Vector3 worldPoint) => target = worldPoint;
        public static void Clear() => target = null;
        public static bool Active => target.HasValue;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { target = null; instance = null; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (instance != null) return;
            var go = new GameObject("ObjectiveMarker");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<ObjectiveMarker>();
        }

        FlowDirector flowDirector;
        PlayerController player;
        Hud hud;
        UiFonts fonts;
        Camera view;

        Canvas canvas;
        RectTransform canvasRect;
        CanvasGroup group;
        RectTransform marker, iconRect;
        Image shadow, icon, band;
        TMP_Text label;
        Sprite diamond, arrow;
        bool showingArrow;
        float alpha;
        int shownMetres = -1;

        void Awake()
        {
            diamond = MakeSprite(false);
            arrow = MakeSprite(true);

            canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 5; // 주 HUD 캔버스(10) 아래
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            canvasRect = (RectTransform)transform;
            group = gameObject.AddComponent<CanvasGroup>();
            group.interactable = false;
            group.blocksRaycasts = false;
            group.alpha = 0f;

            var root = new GameObject("Marker", typeof(RectTransform));
            marker = (RectTransform)root.transform;
            marker.SetParent(transform, false);
            marker.anchorMin = marker.anchorMax = Vector2.zero; // 왼쪽 아래 기준, anchoredPosition = 화면 픽셀 / scaleFactor
            marker.pivot = new Vector2(0.5f, 0.5f);
            marker.sizeDelta = Vector2.zero;

            shadow = MakeImage("Shadow", marker, ShadowSize, new Color(0f, 0f, 0f, 0.55f));
            icon = MakeImage("Icon", marker, IconSize, UiStyle.Accent);
            iconRect = (RectTransform)icon.transform;

            band = MakeImage("LabelBand", marker, 0f, UiStyle.Band);
            var bandRect = (RectTransform)band.transform;
            bandRect.anchoredPosition = new Vector2(0f, -34f);
            bandRect.sizeDelta = new Vector2(84f, 28f);

            var textGo = new GameObject("Distance", typeof(RectTransform));
            var textRect = (RectTransform)textGo.transform;
            textRect.SetParent(bandRect, false);
            textRect.anchorMin = Vector2.zero; textRect.anchorMax = Vector2.one;
            textRect.offsetMin = textRect.offsetMax = Vector2.zero;
            var tmp = textGo.AddComponent<TextMeshProUGUI>();
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.fontSize = 20f;
            tmp.color = UiStyle.Text;
            tmp.raycastTarget = false;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            label = tmp;

            ApplyMode(false);
        }

        void OnDestroy()
        {
            if (instance == this) instance = null;
            if (diamond != null) { Destroy(diamond.texture); Destroy(diamond); }
            if (arrow != null) { Destroy(arrow.texture); Destroy(arrow); }
        }

        static Image MakeImage(string name, RectTransform parent, float size, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(size, size);
            var image = go.GetComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        // 위쪽을 가리키는 흰 도형 (색은 Image.color 로). 마름모 또는 화살촉, 가장자리는 부드럽게.
        static Sprite MakeSprite(bool arrowShape)
        {
            const int n = 64;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var pixels = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = (x + 0.5f) / n * 2f - 1f;  // -1..1, 오른쪽 +
                    float v = (y + 0.5f) / n * 2f - 1f;  // -1..1, 위쪽 +
                    float d; // 안쪽이 음수인 거리 비슷한 값
                    if (!arrowShape) d = (Mathf.Abs(u) + Mathf.Abs(v) - 0.92f) * 0.7f;
                    else
                    {
                        // 화살촉: 꼭짓점 (0, 0.9), 아래 양쪽 (+-0.85, -0.8)
                        float side = (Mathf.Abs(u) - (0.9f - v) * 0.5f) * 0.89f;
                        float bottom = -v - 0.8f;
                        d = Mathf.Max(side, bottom);
                    }
                    float a = Mathf.Clamp01(0.5f - d * n * 0.25f);
                    byte alphaByte = (byte)Mathf.RoundToInt(a * 255f);
                    pixels[y * n + x] = new Color32(255, 255, 255, alphaByte);
                }
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f);
        }

        void ApplyMode(bool useArrow)
        {
            showingArrow = useArrow;
            var sprite = useArrow ? arrow : diamond;
            icon.sprite = sprite;
            shadow.sprite = sprite;
            if (!useArrow) { iconRect.localRotation = Quaternion.identity; ((RectTransform)shadow.transform).localRotation = Quaternion.identity; }
        }

        // 2026-11-29 (사용자 지시 "참조가 없으면 매 프레임 Find 를 다시 부름"): 못 찾았을 때는 1초 간격으로만 다시 찾는다.
        const float RetryInterval = 1f;
        float nextFindAt;

        void FindReferences()
        {
            bool complete = flowDirector != null && player != null && hud != null && fonts != null && view != null;
            if (complete) return;
            if (Time.unscaledTime < nextFindAt) return;
            nextFindAt = Time.unscaledTime + RetryInterval;
            if (flowDirector == null) flowDirector = FindFirstObjectByType<FlowDirector>();
            if (player == null) player = FindFirstObjectByType<PlayerController>();
            if (hud == null) hud = FindFirstObjectByType<Hud>();
            if (fonts == null)
            {
                fonts = FindFirstObjectByType<UiFonts>();
                if (fonts != null && fonts.Ui != null) label.font = fonts.Ui;
            }
            if (view == null && player != null && player.CameraPivot != null)
                view = player.CameraPivot.GetComponentInChildren<Camera>();
            if (view == null) view = Camera.main;
        }

        // 컷신 · 일시정지 · 시작 · 결과 화면에서는 숨긴다.
        bool Suppressed()
        {
            if (flowDirector == null || flowDirector.Flow == null) return true;
            var flow = flowDirector.Flow;
            if (!flow.IsRunning || flow.Paused || flow.Section == FlowSection.Result) return true;
            if (CutsceneRig.Running > 0) return true;
            if (hud != null && hud.Cinematic) return true;
            return false;
        }

        void LateUpdate()
        {
            FindReferences();
            bool show = target.HasValue && view != null && player != null && !Suppressed();
            float goal = 0f;
            if (show)
            {
                goal = Place(target.Value);
                if (goal <= 0f) show = false;
            }
            alpha = Mathf.MoveTowards(alpha, show ? goal : 0f, FadeSpeed * Time.unscaledDeltaTime);
            group.alpha = alpha;
        }

        // 마커를 놓고, 목표 거리에 따른 최종 투명도를 돌려준다.
        float Place(Vector3 point)
        {
            var cam = view.transform.position;
            var flat = new Vector2(point.x - cam.x, point.z - cam.z);
            float metres = flat.magnitude;
            float near = Mathf.Lerp(NearAlpha, 1f, Mathf.InverseLerp(FadeNear, FadeFar, metres));

            float scale = canvas.scaleFactor > 0.01f ? canvas.scaleFactor : 1f;
            float w = Screen.width, h = Screen.height;
            var centre = new Vector2(w * 0.5f, h * 0.5f);
            var sp = view.WorldToScreenPoint(point + Vector3.up * LiftMetres);
            float margin = EdgeMargin * scale;
            bool inside = sp.z > 0.05f && sp.x >= margin && sp.x <= w - margin && sp.y >= margin && sp.y <= h - margin;

            Vector2 screenPos;
            if (inside)
            {
                screenPos = new Vector2(sp.x, sp.y);
                if (showingArrow) ApplyMode(false);
            }
            else
            {
                // 뒤쪽이면 화면 중심 기준 방향을 뒤집는다 (투영이 반대로 맺힌다)
                var dir = new Vector2(sp.x, sp.y) - centre;
                if (sp.z <= 0.05f) dir = -dir;
                if (dir.sqrMagnitude < 1f) dir = Vector2.down; // 정확히 뒤 · 정면 중심: 아래쪽 가장자리로
                dir.Normalize();
                float sx = dir.x != 0f ? (w * 0.5f - margin) / Mathf.Abs(dir.x) : float.MaxValue;
                float sy = dir.y != 0f ? (h * 0.5f - margin) / Mathf.Abs(dir.y) : float.MaxValue;
                screenPos = centre + dir * Mathf.Min(sx, sy);
                if (!showingArrow) ApplyMode(true);
                float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg - 90f; // 도형은 위쪽이 앞
                iconRect.localRotation = Quaternion.Euler(0f, 0f, angle);
                shadow.rectTransform.localRotation = Quaternion.Euler(0f, 0f, angle);
            }
            marker.anchoredPosition = screenPos / scale;
            int shown = Mathf.Max(1, Mathf.RoundToInt(metres));
            if (shown != shownMetres) { shownMetres = shown; label.text = shown + "m"; } // no new string every frame
            // over the crosshair (the goal straight ahead) it steps back so the aim point stays clear (final review)
            if (inside) near *= Mathf.Lerp(0.3f, 1f, Mathf.InverseLerp(20f * scale, 70f * scale, Vector2.Distance(screenPos, centre)));
            return near;
        }
    }
}
