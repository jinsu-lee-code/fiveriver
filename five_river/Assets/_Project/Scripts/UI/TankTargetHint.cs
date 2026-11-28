using FiveRivers.Combat;
using FiveRivers.Core;
using FiveRivers.Data;
using FiveRivers.Narrative;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FiveRivers.UI
{
    // 2026-11-29 (사용자 지시 "탱크 맞출 때 헷갈리지 않게 하기"): 바주카를 든 전차 구간에서 "어디서 쏘면 먹히는지"를 화면에 직접 보여 준다.
    // 실제 판정(TankHitJudge): 로켓이 전차 어디에 맞든 상관없고, 쏜 사람(카메라)이 전차 정면에서 수평으로 sideAngle(50도) 이상
    // 벗어난 자리에 있으면 옆면 명중, 그보다 정면 쪽이면 튕긴다. 뒤쪽도 옆면으로 친다 (높이는 무시).
    // 그래서 표시는 두 가지다 (같은 TankHitJudge · TankController.SideAngle 을 그대로 쓴다):
    //  - 쏘는 자리가 옆면 범위이면 전차 옆면(보이는 쪽)에 밝은 모서리 괄호 + "옆면 — 여기를 쏴라"
    //  - 정면 범위이면 같은 괄호를 흐리고 붉게 + "정면은 튕긴다 — 옆으로"
    // 맞은 순간에는 TankController 의 SideHit / Ricocheted 이벤트로 "옆면 명중 1/2" / "정면 — 튕김" 을 잠깐 띄운다
    // (남은 시간 줄의 "전차 옆면 명중 n/N" 과 같은 SideHits · HitsToStop 값). 점수 · 히트마커는 아니다. 소리 · 효과는 기존 것 그대로.
    // 씬 · 프리팹을 고치지 않고 로드 후 스스로 캔버스를 만든다.
    // 2026-11-29 (사용자 지시 "옆면을 쏘라고 하는 건 너무 UI가 촌스럽고 전쟁의 느낌이 약해 … 너무 가볍지 않으면서도 너무 무겁지도 않게"):
    //  - 전차 위 글자(옆면 — 여기를 쏴라 / 정면은 피해라)와 맞은 순간 가운데 글자(옆면 명중 1/2 · 튕김)를 뺐다. 횟수는 남은 시간 줄,
    //    튕김 · 정면은 분대장 외침(tankRicochet · tankFrontWarn)과 목표 줄이 말한다.
    //  - 금색 굵은 괄호 대신 바랜 흰색의 얇은 모서리 표시만: 로켓포로 조준(ADS)하고, 쏘는 자리가 옆면 범위일 때만 천천히 떠오른다.
    //    정면 범위에서는 아무것도 그리지 않는다 (표시가 없으면 "여기서는 안 먹힌다").
    public sealed class TankTargetHint : MonoBehaviour
    {
        const float HullHalfLength = 2.9f;   // 차체 옆면 앞뒤 반 길이 (T-34 차체 약 6 m)
        const float HullHalfWidth = 1.25f;   // 옆면까지 가로 거리 (궤도 폭 반)
        const float HullLow = 0.2f, HullHigh = 2.2f; // 옆면 아래 · 위 높이
        const float MinBox = 90f;            // 화면에서 괄호가 너무 작아지지 않게 (캔버스 단위)
        const float Corner = 11f, Thick = 1.5f;
        const float FadeSpeed = 2.2f, MessageSeconds = 2.2f;
        const float ShowAimBlend = 0.6f;     // 조준이 이만큼 올라와야 보인다
        const float MarkAlpha = 0.38f;
        const float CentreClear = 60f;       // 가늠자(화면 중앙) 주변은 글자를 비운다 (캔버스 단위)

        // 바랜 종이 · 뼈 빛 (HUD 글자보다 한 단계 어둡게)
        static readonly Color Good = new Color(0.86f, 0.83f, 0.74f);
        static readonly Color Bad = new Color(0.90f, 0.42f, 0.32f);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (FindFirstObjectByType<TankTargetHint>() != null) return;
            var go = new GameObject("TankTargetHint");
            DontDestroyOnLoad(go);
            go.AddComponent<TankTargetHint>();
        }

        // ---- 순수 규칙 (테스트용) ----
        // 쏘는 자리가 옆면 범위인가: TankHitJudge.Judge 와 같은 결과여야 한다.
        public static bool InSideZone(Vector3 tankPosition, Vector3 tankForward, Vector3 shooterPosition, float sideAngle)
            => TankHitJudge.Judge(tankPosition, tankForward, shooterPosition, sideAngle) == TankHitResult.Side;

        // 2026-11-29 (사용자 지시 "화면 문구가 코드에 박혀 있음"): 문구는 GameText(tankHintSide / Front / Hit / Ricochet) 에서 읽는다.
        // 서식이 깨진 문구가 HUD 를 죽이지 않게 원문을 그대로 돌려준다.
        public static string HitText(string pattern, int hits, int total)
        {
            if (string.IsNullOrEmpty(pattern)) return "";
            try { return string.Format(pattern, hits, total); }
            catch (System.FormatException) { return pattern; }
        }

        // 카메라(eye) 가 있는 쪽의 차체 옆면: 차체 오른쪽이면 +1, 왼쪽이면 -1 (정확히 정면 · 뒤면 +1)
        public static float VisibleSideSign(Vector3 bodyPosition, Vector3 bodyRight, Vector3 eye)
            => Vector3.Dot(bodyRight, eye - bodyPosition) >= 0f ? 1f : -1f;

        // 시선 검사 결과: 아무것도 안 맞았거나 전차 자기 몸에 맞았으면 보이는 것이다 (지형 · 나무에 맞으면 가려진 것).
        public static bool LineIsClear(bool hitAnything, bool hitIsTank) => !hitAnything || hitIsTank;

        // 두 점(옆면 중심 · 포탑 높이) 중 하나라도 보이면 보인다.
        public static bool AnyClear(bool faceClear, bool turretClear) => faceClear || turretClear;

        // 깜박임 방지: 보이는 상태가 바뀐 뒤 holdSeconds 가 지나기 전에는 다시 바꾸지 않는다.
        public static bool HoldState(bool shown, bool raw, float now, ref float changedAt, float holdSeconds)
        {
            if (raw == shown || now - changedAt < holdSeconds) return shown;
            changedAt = now;
            return raw;
        }

        const float CheckInterval = 0.1f, HoldSeconds = 0.3f, TurretHeight = 2.4f, RetryInterval = 1f;

        FlowDirector flowDirector;
        PlayerController player;
        WeaponHolder weapons;
        TankController tank;
        TankController subscribed;
        Hud hud;
        UiFonts fonts;
        Camera view;

        Canvas canvas;
        CanvasGroup group;
        RectTransform boxRect;
        Image[] pieces = new Image[8];
        TMP_Text aimLabel, hitLabel;
        RectTransform aimRect, hitRect;
        float alpha;
        string message;
        Color messageColor;
        float messageUntil = -1f;

        void Awake()
        {
            canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 6;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            group = gameObject.AddComponent<CanvasGroup>();
            group.interactable = false;
            group.blocksRaycasts = false;
            group.alpha = 1f;

            var box = new GameObject("Box", typeof(RectTransform), typeof(CanvasGroup));
            boxRect = (RectTransform)box.transform;
            boxRect.SetParent(transform, false);
            boxRect.anchorMin = boxRect.anchorMax = Vector2.zero;
            boxRect.pivot = new Vector2(0.5f, 0.5f);
            var boxGroup = box.GetComponent<CanvasGroup>();
            boxGroup.interactable = false; boxGroup.blocksRaycasts = false;
            for (int i = 0; i < pieces.Length; i++) pieces[i] = MakePiece(boxRect);

            aimLabel = MakeLabel("Aim", 24f, out aimRect);
            hitLabel = MakeLabel("Hit", 34f, out hitRect);
            boxRect.gameObject.SetActive(false);
            aimLabel.gameObject.SetActive(false);
            hitLabel.gameObject.SetActive(false);
        }

        void OnDestroy()
        {
            Unsubscribe();
            if (fallbackText != null) Destroy(fallbackText);
        }

        static Image MakePiece(RectTransform parent)
        {
            var go = new GameObject("Piece", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            var image = go.GetComponent<Image>();
            image.raycastTarget = false;
            return image;
        }

        TMP_Text MakeLabel(string name, float size, out RectTransform rect)
        {
            var go = new GameObject(name, typeof(RectTransform));
            rect = (RectTransform)go.transform;
            rect.SetParent(transform, false);
            rect.anchorMin = rect.anchorMax = Vector2.zero;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(640f, size + 14f);
            var tmp = go.AddComponent<TextMeshProUGUI>();
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.fontSize = size;
            tmp.color = UiStyle.Text;
            tmp.raycastTarget = false;
            tmp.richText = false;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.characterSpacing = 2f;
            return tmp;
        }

        GameText text, fallbackText;
        float nextFindAt;
        float nextCheckAt, changedAt = -999f;
        bool faceShown;

        GameText Texts()
        {
            if (text != null) return text;
            if (fallbackText == null) fallbackText = ScriptableObject.CreateInstance<GameText>();
            return fallbackText;
        }

        void FindReferences()
        {
            // 2026-11-29 (사용자 지시 "참조가 없으면 매 프레임 Find 를 다시 부름"): 못 찾았으면 1초 간격으로만 다시 찾는다.
            bool complete = flowDirector != null && player != null && tank != null && subscribed == tank
                && hud != null && fonts != null && view != null && text != null;
            if (complete || Time.unscaledTime < nextFindAt) return;
            nextFindAt = Time.unscaledTime + RetryInterval;
            if (text == null)
            {
                var narrative = FindFirstObjectByType<NarrativeDirector>();
                if (narrative != null) text = narrative.Text;
            }
            if (flowDirector == null) flowDirector = FindFirstObjectByType<FlowDirector>();
            if (player == null)
            {
                player = FindFirstObjectByType<PlayerController>();
                weapons = player != null ? player.GetComponent<WeaponHolder>() : null;
            }
            if (tank == null) tank = FindFirstObjectByType<TankController>(FindObjectsInactive.Include);
            if (tank != null && subscribed != tank)
            {
                Unsubscribe();
                subscribed = tank;
                tank.SideHit += OnSideHit;
                tank.Ricocheted += OnRicochet;
            }
            if (hud == null) hud = FindFirstObjectByType<Hud>();
            if (fonts == null)
            {
                fonts = FindFirstObjectByType<UiFonts>();
                if (fonts != null && fonts.Ui != null) { aimLabel.font = fonts.Ui; hitLabel.font = fonts.Ui; }
            }
            if (view == null && player != null && player.CameraPivot != null)
                view = player.CameraPivot.GetComponentInChildren<Camera>();
            if (view == null) view = Camera.main;
        }

        void Unsubscribe()
        {
            if (subscribed == null) { subscribed = null; return; }
            subscribed.SideHit -= OnSideHit;
            subscribed.Ricocheted -= OnRicochet;
            subscribed = null;
        }

        void OnSideHit(int hits) => Say(HitText(Texts().tankHintHit, hits, tank != null ? tank.HitsToStop : 2), Good);
        void OnRicochet() => Say(Texts().tankHintRicochet ?? "", Bad);

        void Say(string text, Color color)
        {
            message = text; messageColor = color;
            messageUntil = Time.unscaledTime + MessageSeconds;
        }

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
            bool ready = view != null && player != null && tank != null && !Suppressed();

            // 맞았을 때 글자 (전차를 잡은 뒤에도 잠깐 남는다)
            bool talking = false;   // 2026-11-29: 맞은 순간 가운데 글자는 쓰지 않는다 (위 머리 주석)
            hitLabel.gameObject.SetActive(talking);
            if (talking)
            {
                float left = messageUntil - Time.unscaledTime;
                hitLabel.text = message;
                var c = messageColor; c.a = Mathf.Clamp01(left / 0.5f);
                hitLabel.color = c;
                float scale = ScaleFactor();
                // 가늠자 위쪽 (가늠자를 가리지 않는다)
                hitRect.anchoredPosition = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f + 150f * scale) / scale;
            }

            // 약점 안내: 전차 구간 · 전차가 서 있거나 움직이는 중 · 바주카를 든 동안만
            bool aiming = ready && flowDirector.Flow.Section == FlowSection.Tank && tank.Visible && !tank.IsStopped
                && weapons != null && weapons.Current == WeaponSlot.Bazooka && tank.BodyTransform != null
                && weapons.Bazooka != null && weapons.Bazooka.AimBlend >= ShowAimBlend;
            bool placed = false;
            if (aiming) placed = Place();
            alpha = Mathf.MoveTowards(alpha, placed ? 1f : 0f, FadeSpeed * Time.unscaledDeltaTime);
            boxRect.gameObject.SetActive(alpha > 0.01f);
            aimLabel.gameObject.SetActive(false);
            if (alpha > 0.01f) ApplyAlpha();
        }

        Color boxColor;
        float boxAlpha;

        void ApplyAlpha()
        {
            var c = boxColor; c.a = boxAlpha * alpha;
            foreach (var p in pieces) p.color = c;
            aimLabel.color = new Color(c.r, c.g, c.b, Mathf.Min(1f, boxAlpha * 1.3f) * alpha);
        }

        float ScaleFactor() => canvas.scaleFactor > 0.01f ? canvas.scaleFactor : 1f;

        // 카메라에서 옆면 중심 · 포탑 높이까지 시선이 지형 · 나무에 막히지 않는가 (0.1초마다 검사, 바뀐 뒤 0.3초 유지).
        bool FaceVisible(Transform body, Vector3 eye, Vector3 faceMid)
        {
            float now = Time.unscaledTime;
            if (now >= nextCheckAt)
            {
                nextCheckAt = now + CheckInterval;
                bool raw = AnyClear(SightClear(eye, faceMid), SightClear(eye, body.position + body.up * TurretHeight));
                faceShown = HoldState(faceShown, raw, now, ref changedAt, HoldSeconds);
            }
            return faceShown;
        }

        bool SightClear(Vector3 eye, Vector3 point)
        {
            bool hit = Physics.Linecast(eye, point, out var info, WorldQuery.Solid, QueryTriggerInteraction.Ignore);
            return LineIsClear(hit, hit && info.collider.transform.IsChildOf(tank.transform));
        }

        // 전차 옆면 (플레이어 쪽 면) 에 괄호를 놓는다. 화면 밖이면 false.
        bool Place()
        {
            var body = tank.BodyTransform;
            var eye = view.transform.position;
            var forward = body.forward;
            bool sideZone = InSideZone(body.position, forward, eye, tank.SideAngle);
            if (!sideZone) return false;   // 정면 범위: 아무것도 그리지 않는다

            // 보이는 쪽 옆면: 카메라가 있는 쪽의 차체 오른쪽 / 왼쪽
            float sign = VisibleSideSign(body.position, body.right, eye);
            var faceCentre = body.position + body.right * (sign * HullHalfWidth);

            // 2026-11-29 (사용자 지시 "괄호가 지형 · 나무 너머로도 보임"): 숨은 적 위치 표시 금지. 가려졌으면 괄호를 보이지 않는다.
            if (!FaceVisible(body, eye, faceCentre + body.up * ((HullLow + HullHigh) * 0.5f))) return false;

            var fwd = body.forward * HullHalfLength;
            var low = body.up * HullLow;
            var high = body.up * HullHigh;
            var a = view.WorldToScreenPoint(faceCentre - fwd + low);
            var b = view.WorldToScreenPoint(faceCentre + fwd + low);
            var c = view.WorldToScreenPoint(faceCentre - fwd + high);
            var d = view.WorldToScreenPoint(faceCentre + fwd + high);
            if (a.z < 0.1f || b.z < 0.1f || c.z < 0.1f || d.z < 0.1f) return false;

            float minX = Mathf.Min(Mathf.Min(a.x, b.x), Mathf.Min(c.x, d.x));
            float maxX = Mathf.Max(Mathf.Max(a.x, b.x), Mathf.Max(c.x, d.x));
            float minY = Mathf.Min(Mathf.Min(a.y, b.y), Mathf.Min(c.y, d.y));
            float maxY = Mathf.Max(Mathf.Max(a.y, b.y), Mathf.Max(c.y, d.y));
            float scale = ScaleFactor();
            float w = Screen.width, h = Screen.height;
            if (maxX < 0f || minX > w || maxY < 0f || minY > h) return false;

            // 화면 가장자리 안쪽으로 잘라 괄호가 보이게
            minX = Mathf.Max(minX, 20f * scale); maxX = Mathf.Min(maxX, w - 20f * scale);
            minY = Mathf.Max(minY, 20f * scale); maxY = Mathf.Min(maxY, h - 20f * scale);
            if (maxX <= minX || maxY <= minY) return false;
            var centre = new Vector2((minX + maxX) * 0.5f, (minY + maxY) * 0.5f);
            float bw = Mathf.Max((maxX - minX) / scale, MinBox);
            float bh = Mathf.Max((maxY - minY) / scale, MinBox * 0.7f);

            boxColor = Good;
            boxAlpha = MarkAlpha;
            boxRect.anchoredPosition = centre / scale;
            boxRect.sizeDelta = new Vector2(bw, bh);
            LayoutCorners(bw, bh);

            var t = Texts();
            aimLabel.text = (sideZone ? t.tankHintSide : t.tankHintFront) ?? "";

            // 글자는 괄호 아래. 가늠자(화면 중앙) 가까이 오면 위쪽으로 옮긴다.
            var centreScreen = new Vector2(w * 0.5f, h * 0.5f);
            var below = new Vector2(centre.x, centre.y - bh * 0.5f * scale - 22f * scale);
            var above = new Vector2(centre.x, centre.y + bh * 0.5f * scale + 22f * scale);
            var pos = below;
            if (Vector2.Distance(below, centreScreen) < CentreClear * scale + 40f * scale) pos = above;
            if (Vector2.Distance(pos, centreScreen) < CentreClear * scale) pos.y = centreScreen.y + CentreClear * scale + 60f * scale;
            pos.y = Mathf.Clamp(pos.y, 30f * scale, h - 30f * scale);
            aimRect.anchoredPosition = pos / scale;
            return true;
        }

        // 네 모서리의 ㄱ 자 괄호 (조각 2개씩)
        void LayoutCorners(float w, float h)
        {
            float hw = w * 0.5f, hh = h * 0.5f;
            for (int i = 0; i < 4; i++)
            {
                float sx = (i & 1) == 0 ? -1f : 1f;
                float sy = (i & 2) == 0 ? -1f : 1f;
                SetPiece(pieces[i * 2], new Vector2(sx * (hw - Corner * 0.5f), sy * hh), new Vector2(Corner, Thick));
                SetPiece(pieces[i * 2 + 1], new Vector2(sx * hw, sy * (hh - Corner * 0.5f)), new Vector2(Thick, Corner));
            }
        }

        static void SetPiece(Image image, Vector2 pos, Vector2 size)
        {
            var r = image.rectTransform;
            r.anchoredPosition = pos;
            r.sizeDelta = size;
        }
    }
}
