using FiveRivers.Core;
using FiveRivers.Data;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

namespace FiveRivers.UI
{
    // 시작 화면. 회차가 없을 때(Title) 보이고, Enter · Space · 좌클릭으로 새 회차를 시작한다.
    // 2026-11-26: 시작하면 먼저 검은 화면 컷씬(IntroCard: 날짜 · 장소)을 보이고, 그 끝에서 회차를 시작한다.
    public sealed class TitleScreen : MonoBehaviour
    {
        [SerializeField] FlowDirector director;
        [SerializeField] GameText text;
        [SerializeField] CanvasGroup group;
        [SerializeField] TMP_Text title;
        [SerializeField] TMP_Text subtitle;
        [SerializeField] TMP_Text startPrompt;
        [SerializeField] TMP_Text operatorHint;
        [SerializeField] float inputDelay = 1.5f; // 결과 화면에서 막 돌아왔을 때 실수로 시작하지 않게

        TMP_Text soundSetting;
        IntroCard intro;
        float shownAt;
        bool wasTitle;

        // The "operator restart Ctrl + Shift + R" line under the title: only on the exhibition run (legacyExhibitMode),
        // never on the general release (DemoFlow.IsExpanded)
        public static bool ShowsOperatorHint(bool expandedRun) => !expandedRun;

        void Start()
        {
            title.text = text.gameTitle;
            subtitle.text = text.gameSubtitle;
            startPrompt.text = text.startPrompt;
            operatorHint.text = text.operatorHint;
            // 2026-11-27 (검수 itch_20261126/06_title_a): the operator's restart key belongs to the exhibition stand; the
            // general release does not show it (the words stay in GameText.operatorHint, the key itself still works)
            operatorHint.gameObject.SetActive(ShowsOperatorHint(director != null && director.Flow != null && director.Flow.IsExpanded));
            soundSetting = GameSoundSetting.AddRowBelow(startPrompt);
            AddTagline();
            var canvas = GetComponentInParent<Canvas>();
            if (canvas != null) intro = IntroCard.Create(canvas.rootCanvas.transform, canvas.rootCanvas.GetComponent<UiFonts>(), text);
        }

        // 2026-11-29 (사용자 지시 "빌드 실행했을 때의 화면이 눈에 안 띄고 어떤 게임인지 감이 안 와"): 제목을 굵게, 부제 아래에
        // 무엇을 하는 게임인지 한 줄. 배경에는 조명탄이 오른다(FlareDirector.TitleFlareTick).
        // 밝아진 들판 위에서도 글자가 읽히게: 글자 뒤 왼쪽에 은은한 어둠 그라데이션 (오른쪽의 참호 · 병사는 가리지 않는다)
        void AddShade()
        {
            var parent = title.transform.parent as RectTransform;
            if (parent == null) return;
            var tex = new Texture2D(256, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "TitleShade" };
            for (int x = 0; x < 256; x++)
            {
                float t = x / 255f;
                float a = 0.62f * (1f - Mathf.SmoothStep(0f, 1f, t));
                tex.SetPixel(x, 0, new Color(0.02f, 0.025f, 0.035f, a));
            }
            tex.Apply();
            var go = new GameObject("TitleShade", typeof(RectTransform), typeof(CanvasRenderer), typeof(UnityEngine.UI.RawImage));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.SetAsFirstSibling();
            rect.anchorMin = new Vector2(0f, 0f); rect.anchorMax = new Vector2(0.62f, 1f);
            rect.offsetMin = Vector2.zero; rect.offsetMax = Vector2.zero;
            var image = go.GetComponent<UnityEngine.UI.RawImage>();
            image.texture = tex;
            image.raycastTarget = false;
        }

        void AddTagline()
        {
            AddShade();
            title.fontStyle |= FontStyles.Bold;
            title.characterSpacing = Mathf.Max(title.characterSpacing, 4f);
            if (string.IsNullOrEmpty(text.gameTagline)) return;
            var line = Instantiate(subtitle, subtitle.transform.parent);
            line.name = "Tagline";
            line.text = text.gameTagline;
            line.fontStyle = FontStyles.Normal;
            line.fontSize = subtitle.fontSize * 1.05f;
            line.characterSpacing = 1f;
            line.color = new Color(subtitle.color.r, subtitle.color.g, subtitle.color.b, 0.92f);
            line.textWrappingMode = TextWrappingModes.NoWrap;
            var rect = line.rectTransform;
            rect.sizeDelta = new Vector2(Mathf.Max(rect.sizeDelta.x, 1100f), rect.sizeDelta.y);
            rect.anchoredPosition = subtitle.rectTransform.anchoredPosition + new Vector2(0f, -subtitle.fontSize * 2.1f);
        }

        // 2026-11-29: 시작 화면 시선 — 참호를 따라 오른쪽 앞(소총수 · 분대장이 들판을 겨누는 쪽)과 들판, 조명탄이 함께 보이게.
        // 시작 화면에서는 입력이 잠겨 있고, 회차가 시작되면 시작 위치 · 방향으로 돌아간다(RunCoordinator.Restore).
        public static readonly Vector3 TitleLook = new Vector3(9f, 0.4f, 7f);
        FiveRivers.Combat.PlayerController titlePlayer;
        LevelPoints titlePoints;

        void FaceTitleView()
        {
            if (titlePlayer == null) titlePlayer = FindFirstObjectByType<FiveRivers.Combat.PlayerController>();
            if (titlePoints == null) titlePoints = FindFirstObjectByType<LevelPoints>();
            if (titlePlayer == null || titlePoints == null || titlePoints.playerSpawn == null) return;
            // 결과 화면에서 돌아와 다른 자리(새벽 고지)에 있으면 건드리지 않는다
            if ((titlePlayer.transform.position - titlePoints.playerSpawn.position).sqrMagnitude > 9f) return;
            titlePlayer.LookToward(TitleLook, 360f);
        }

        void Update()
        {
            bool isTitle = !director.Flow.IsRunning;
            if (isTitle && !wasTitle) shownAt = Time.unscaledTime;
            if (isTitle && Time.unscaledTime - shownAt < 1f) FaceTitleView();
            wasTitle = isTitle;

            group.alpha = Mathf.MoveTowards(group.alpha, isTitle ? 1f : 0f, Time.unscaledDeltaTime * 2f);
            group.blocksRaycasts = isTitle;
            if (!isTitle) return;
            if (intro != null && intro.Playing) return; // 컷씬이 시작 키를 받는다
            if (GameSoundSetting.HandleInput(soundSetting)) return;

            float pulse = 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 2.4f);
            startPrompt.alpha = pulse;

            if (Time.unscaledTime - shownAt < inputDelay) return;
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            bool start = (kb != null && (kb.enterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame))
                         || (mouse != null && mouse.leftButton.wasPressedThisFrame);
            if (!start) return;
            if (intro != null) intro.Play(() => director.Flow.StartRun(), director.InputGate);
            else director.Flow.StartRun();
        }
    }
}
