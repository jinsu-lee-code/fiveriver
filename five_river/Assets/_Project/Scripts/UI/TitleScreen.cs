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
        TMP_Text quitHint;
        // 2026-12-02 (사용자 지시 "저장 하고 불러올수있게도"): 저장이 있으면 "[C] 이어하기 · 구간" (SaveSlot)
        TMP_Text continueRow;
        Core.FlowSection continueFrom;
        // 2026-12-02 (사용자 지시 "다른게임에 다 있는 기본 설정은 집어넣고"): "[S] 설정" — 일시정지 메뉴의 설정 쪽을 그대로 연다
        TMP_Text settingsRow;
        PauseMenu settings;
        bool confirmingQuit;
        IntroCard intro;
        TeaserVideo teaser;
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
            settingsRow = GameSoundSetting.AddRowBelow(soundSetting);   // 이어하기는 저장이 있을 때만 보여 맨 아래에 둔다
            settingsRow.name = "Settings";
            settingsRow.text = $"{UiStyle.Key("S")} {text.settingsLabel}";
            continueRow = GameSoundSetting.AddRowBelow(settingsRow);
            continueRow.name = "ContinueSave";
            continueRow.textWrappingMode = TextWrappingModes.NoWrap;
            continueRow.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 620f);
            settings = FindFirstObjectByType<PauseMenu>();
            AddTagline();
            AddQuitHint();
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

        // 2026-11-29 (사용자 지시 "빌드 했을때 게임내에서 게임 종료나 음향조절가능한 기능들을 집어넣고"): 오른쪽 아래 구석의 조용한 "Esc 게임 종료" 안내.
        // Esc 를 누르면 같은 자리에 확인 문구가 뜨고, Enter 는 종료 · Esc 는 취소.
        void AddQuitHint()
        {
            quitHint = Instantiate(subtitle, subtitle.transform.parent);
            quitHint.name = "QuitHint";
            quitHint.fontStyle = FontStyles.Normal;
            quitHint.fontSize = 20f;
            quitHint.characterSpacing = 1f;
            quitHint.alignment = TextAlignmentOptions.BottomRight;
            quitHint.textWrappingMode = TextWrappingModes.NoWrap;
            quitHint.color = UiStyle.Dim;
            var rect = quitHint.rectTransform;
            rect.anchorMin = new Vector2(1f, 0f);
            rect.anchorMax = new Vector2(1f, 0f);
            rect.pivot = new Vector2(1f, 0f);
            rect.sizeDelta = new Vector2(620f, 40f);
            rect.anchoredPosition = new Vector2(-40f, 30f);
            quitHint.text = HintText;
        }

        static readonly string HintText = UiStyle.Key("Esc") + " 게임 종료";

        void SetQuitConfirm(bool on)
        {
            if (confirmingQuit == on) return;
            confirmingQuit = on;
            if (quitHint == null) return;
            quitHint.text = on ? GameQuit.ConfirmLabel : HintText;
            quitHint.color = on ? UiStyle.Accent : UiStyle.Dim;
        }

        // 2026-11-29: 시작 화면 시선 — 참호를 따라 오른쪽 앞(소총수 · 분대장이 들판을 겨누는 쪽)과 들판, 조명탄이 함께 보이게.
        // 시작 화면에서는 입력이 잠겨 있고, 회차가 시작되면 시작 위치 · 방향으로 돌아간다(RunCoordinator.Restore).
        public static readonly Vector3 TitleLook = new Vector3(9f, 0.4f, 7f);
        FiveRivers.Combat.PlayerController titlePlayer;
        LevelPoints titlePoints;

        // 저장한 구간 시작부터. 시작 화면에서 돌려 둔 시점(하늘 쪽)이 남지 않게 들판 쪽 정면 수평으로 (사진, 12-02)
        void Continue()
        {
            director.Flow.ContinueFrom(continueFrom);
            if (titlePlayer == null) titlePlayer = FindFirstObjectByType<FiveRivers.Combat.PlayerController>();
            if (titlePoints == null) titlePoints = FindFirstObjectByType<LevelPoints>();
            if (titlePlayer != null && titlePoints != null && titlePoints.playerSpawn != null)
                titlePlayer.LookToward(titlePlayer.transform.position + Vector3.up * 1.5f + titlePoints.playerSpawn.forward * 20f, 360f);
        }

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

            group.alpha = Mathf.MoveTowards(group.alpha, isTitle && !(settings != null && settings.IsOpen) ? 1f : 0f, Time.unscaledDeltaTime * (isTitle ? 6f : 2f));   // 설정이 열리면 시작 화면 글자를 감춘다
            group.blocksRaycasts = isTitle;
            if (!isTitle) { SetQuitConfirm(false); return; }
            if (settings != null && (settings.IsOpen || settings.ClosedFrame == Time.frameCount)) { SetQuitConfirm(false); return; }   // 설정이 입력을 받는다 (닫은 프레임의 Enter · Esc 도 설정 몫)
            if (intro != null && intro.Playing) { SetQuitConfirm(false); return; } // 컷씬이 시작 키를 받는다
            if (teaser != null && teaser.Playing) { SetQuitConfirm(false); return; } // 2026-11-30 티저가 건너뛰기 키를 받는다
            var quitKb = Keyboard.current;
            if (confirmingQuit)
            {
                // 확인 중에는 시작 키가 시작이 아니라 종료 · 취소다
                if (quitKb != null && (quitKb.enterKey.wasPressedThisFrame || quitKb.numpadEnterKey.wasPressedThisFrame)) GameQuit.Quit();
                else if (quitKb != null && quitKb.escapeKey.wasPressedThisFrame) SetQuitConfirm(false);
                return;
            }
            if (quitKb != null && quitKb.escapeKey.wasPressedThisFrame && Time.unscaledTime - shownAt >= inputDelay) { SetQuitConfirm(true); return; }   // 2026-12-05: 막 돌아온 순간의 Esc · Enter 연타로 꺼지지 않게
            if (GameSoundSetting.HandleInput(soundSetting)) return;

            // 2026-11-30: 티저 · 날짜 카드가 도는 동안은 시작 화면이 입력을 받지 않는다(티저 건너뛰기 Enter 가 한 번 더 시작으로 읽히지 않게)
            if ((teaser != null && teaser.Playing) || (intro != null && intro.Playing)) return;
            float pulse = 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 2.4f);
            startPrompt.alpha = pulse;

            // 저장은 메뉴에서 새로 생길 수 있으니 시작 화면이 보일 때마다 다시 읽는다
            bool hasSave = SaveSlot.TryLoad(out continueFrom);
            if (continueRow.gameObject.activeSelf != hasSave) continueRow.gameObject.SetActive(hasSave);
            if (hasSave)
            {
                var label = $"{UiStyle.Key("C")} {string.Format(text.continueLabel, text.SectionName(continueFrom))}";
                if (continueRow.text != label) continueRow.text = label;
            }

            if (Time.unscaledTime - shownAt < inputDelay) return;
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            if (hasSave && kb != null && kb.cKey.wasPressedThisFrame) { Continue(); return; }
            if (settings != null && kb != null && kb.sKey.wasPressedThisFrame) { settings.OpenSettingsFromTitle(); return; }
            bool start = (kb != null && (kb.enterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame))
                         || (mouse != null && mouse.leftButton.wasPressedThisFrame);
            if (!start) return;
            System.Action showIntro = () =>
            {
                if (intro != null) intro.Play(() => director.Flow.StartRun(), director.InputGate);
                else director.Flow.StartRun();
            };
            // 2026-11-30: 실행 후 처음 시작할 때만 티저(왜 이 능선에서 싸우는가) → 날짜 카드
            if (!TeaserVideo.PlayedThisLaunch && (teaser = TeaserVideo.Create()) != null) teaser.Play(showIntro);
            else showIntro();
        }
    }
}
