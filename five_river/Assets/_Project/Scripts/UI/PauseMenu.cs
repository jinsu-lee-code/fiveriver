using FiveRivers.Combat;
using FiveRivers.Core;
using FiveRivers.Data;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

namespace FiveRivers.UI
{
    // Esc 일시정지 메뉴. 게임 시간만 멈추고 회차 시계는 흐른다 (GDD 14번 9).
    // 7:00 · 8:15 강제 전환이 일시정지를 풀면 메뉴도 닫힌다.
    // 운영자 재시작: Ctrl + Shift + R (어디서든 시작 화면으로, GDD 14번 10 결정)
    // 2026-11-29 (사용자 지시 "빌드 했을때 게임내에서 게임 종료나 음향조절가능한 기능들을 집어넣고"): 줄 선택(↑↓ · W/S), 값 줄(←→ · A/D, 클릭 좌우 절반), 게임 종료(확인 후).
    // 새 줄은 장면 수정 없이 기존 줄을 복제해 만든다(GameSoundSetting.AddRowBelow).
    // 2026-12-02 (사용자 지시 "데모 버전으로 … 다시시작 같은 기본 ui", "저장 하고 불러올수있게도", "화면크기 조절은 넣었어야지",
    // "다른게임에 다 있는 기본 설정은 집어넣고"): 두 쪽으로 나눴다.
    //  - 메뉴: 계속하기 · 체크포인트에서 다시 · 처음으로 · 저장하기 · 설정 · 게임 종료
    //  - 설정: 소리 · 음량 3줄 · 화면 모드 · 해상도 · 그래픽 품질 · 수직 동기화 · 밝기 · 마우스 감도 · 마우스 상하 반전 · 돌아가기
    public sealed class PauseMenu : MonoBehaviour
    {
        const int RowResume = 0, RowRetry = 1, RowRestart = 2, RowSave = 3, RowSettings = 4, RowQuit = 5,
            RowMute = 6, RowMaster = 7, RowMusic = 8, RowSfx = 9, RowDisplay = 10, RowResolution = 11, RowQuality = 12,
            RowVSync = 13, RowBrightness = 14, RowSensitivity = 15, RowInvert = 16, RowBack = 17, RowCount = 18;
        static readonly int[] MainPage = { RowResume, RowRetry, RowRestart, RowSave, RowSettings, RowQuit };
        static readonly int[] SettingsPage = { RowMute, RowMaster, RowMusic, RowSfx, RowDisplay, RowResolution, RowQuality, RowVSync, RowBrightness, RowSensitivity, RowInvert, RowBack };
        const string MasterName = "전체 음량<pos=220>";
        const string MusicName = "음악<pos=220>";
        const string SfxName = "효과음<pos=220>";

        [SerializeField] FlowDirector director;
        [SerializeField] PlayerController player;
        [SerializeField] GameText text;
        [SerializeField] CanvasGroup group;
        [SerializeField] TMP_Text title;
        [SerializeField] TMP_Text resume;
        [SerializeField] TMP_Text restart;

        readonly TMP_Text[] rows = new TMP_Text[RowCount];
        readonly Color[] baseColors = new Color[RowCount];
        readonly float[] shownVolume = { -1f, -1f, -1f };
        int[] page = MainPage;
        float firstY, secondY, step;
        bool open, confirming, canRetry, canSave, saved, fromTitle;
        int selected, openedFrame;   // selected: page 안의 순번

        public bool IsOpen => open;

        // 시작 화면의 "[S] 설정": 게임을 멈추지 않고 설정 쪽만 연다 (돌아가기 · Esc 로 닫힘)
        public void OpenSettingsFromTitle()
        {
            open = true;
            fromTitle = true;
            confirming = false;
            openedFrame = Time.frameCount;
            ShowPage(SettingsPage);
        }

        void Start()
        {
            rows[RowResume] = resume;
            rows[RowRetry] = restart;
            var last = restart;
            for (int i = RowRestart; i < RowCount; i++)
            {
                rows[i] = last = GameSoundSetting.AddRowBelow(last);
                rows[i].name = "PauseRow" + i;
                rows[i].textWrappingMode = TextWrappingModes.NoWrap;   // 줄이 넘어가 막대가 아래 줄과 겹쳤다(2026-11-29)
                rows[i].rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 620f);
            }
            step = restart.rectTransform.anchoredPosition.y - rows[RowRestart].rectTransform.anchoredPosition.y;
            // 설정 쪽 12줄이 화면에 들어가게 제목 · 줄을 위로 (예전 7줄 기준, 화면 가득 채운 배경은 그대로)
            float lift = (SettingsPage.Length - 7) * step;
            foreach (RectTransform child in title.transform.parent)
                if (child.anchorMin == child.anchorMax) child.anchoredPosition += Vector2.up * lift;
            firstY = resume.rectTransform.anchoredPosition.y;
            secondY = restart.rectTransform.anchoredPosition.y;
            for (int i = 0; i < RowCount; i++) baseColors[i] = rows[i].color;
            ShowPage(MainPage);
            group.alpha = 0f;
            group.blocksRaycasts = false;
        }

        void ShowPage(int[] shown)
        {
            page = shown;
            selected = 0;
            for (int i = 0; i < RowCount; i++) rows[i].gameObject.SetActive(System.Array.IndexOf(page, i) >= 0);
            for (int k = 0; k < page.Length; k++)
            {
                var rect = rows[page[k]].rectTransform;
                rect.anchoredPosition = new Vector2(rect.anchoredPosition.x, k == 0 ? firstY : secondY - step * (k - 1));
            }
            title.text = page == MainPage ? text.pauseTitle : text.settingsLabel;
            RefreshStaticLabels();
            RefreshLabels();
            ApplyColors();
        }

        void Update()
        {
            var flow = director.Flow;
            var kb = Keyboard.current;

            if (kb != null && kb.rKey.wasPressedThisFrame && kb.ctrlKey.isPressed && kb.shiftKey.isPressed)
            {
                Close();
                flow.AbortToTitle();
                return;
            }

            // 2026-12-05 (API 코드 리뷰): 임무 2 결말도 결과 화면처럼 메뉴를 열지 않는다 — 메뉴의 Enter 를 결말이 같은 프레임에 받아 편지가 바로 넘어갔다
            bool canPause = flow.IsRunning && (flow.IsExpanded || flow.Section <= FlowSection.Tank) && flow.Section != FlowSection.Result && flow.Section != FlowSection.M2Result;
            if (open && (fromTitle ? flow.IsRunning : !flow.Paused || !canPause)) Close();

            if (player.Controls.Pause.WasPressedThisFrame())
            {
                // 종료 확인 중의 Esc 는 확인만, 설정 쪽의 Esc 는 메뉴 쪽으로 돌아간다
                if (open && confirming) { confirming = false; RefreshLabels(); }
                else if (open && page == SettingsPage && !fromTitle) ShowPage(MainPage);
                else if (open) Close();
                else if (canPause) Open();
            }
            if (open && Time.frameCount != openedFrame) HandleMenu(kb);
            group.alpha = Mathf.MoveTowards(group.alpha, open ? 1f : 0f, Time.unscaledDeltaTime * 8f);
        }

        void HandleMenu(Keyboard kb)
        {
            var mouse = Mouse.current;
            bool enter = kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame);
            bool click = mouse != null && mouse.leftButton.wasPressedThisFrame;

            if (confirming)
            {
                if (enter) { GameQuit.Quit(); return; }
                // 종료 줄 밖을 누르면 확인을 취소한다 (종료 줄 클릭은 무시: 종료는 Enter 로만)
                if (click && !(HitRow(mouse, out int clicked, out _) && clicked == RowQuit))
                {
                    confirming = false;
                    RefreshLabels();
                }
                return;
            }

            int before = selected;
            if (kb != null)
            {
                if (kb.upArrowKey.wasPressedThisFrame || kb.wKey.wasPressedThisFrame) selected = (selected + page.Length - 1) % page.Length;
                if (kb.downArrowKey.wasPressedThisFrame || kb.sKey.wasPressedThisFrame) selected = (selected + 1) % page.Length;
                int dir = 0;
                if (kb.leftArrowKey.wasPressedThisFrame || kb.aKey.wasPressedThisFrame) dir -= 1;
                if (kb.rightArrowKey.wasPressedThisFrame || kb.dKey.wasPressedThisFrame) dir += 1;
                if (dir != 0) Adjust(page[selected], dir);
                if (kb.mKey.wasPressedThisFrame) UserAudioSettings.ToggleMuted();
            }

            if (enter) Activate(page[selected], false);
            else if (click && HitRow(mouse, out int hit, out bool rightHalf))
            {
                selected = System.Array.IndexOf(page, hit);
                if (IsValueRow(hit)) Adjust(hit, rightHalf ? 1 : -1);
                else Activate(hit, true);
            }

            if (!open) return;
            if (before != selected) ApplyColors();
            RefreshLabels();
        }

        static bool IsValueRow(int row) => row >= RowMaster && row <= RowInvert;

        // 마우스 클릭이 어느 줄인지 (값 줄은 가운데 기준 왼쪽 · 오른쪽 절반)
        bool HitRow(Mouse mouse, out int index, out bool rightHalf)
        {
            index = -1;
            rightHalf = false;
            if (mouse == null || rows[0] == null) return false;
            var canvas = rows[0].canvas;
            var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            var point = mouse.position.ReadValue();
            foreach (int i in page)
            {
                var rect = rows[i].rectTransform;
                if (!RectTransformUtility.RectangleContainsScreenPoint(rect, point, camera)) continue;
                index = i;
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, point, camera, out var local))
                    rightHalf = local.x >= rect.rect.center.x;
                return true;
            }
            return false;
        }

        // ←→ 로 바꾸는 값 줄
        void Adjust(int row, int direction)
        {
            switch (row)
            {
                case RowMaster: UserAudioSettings.StepMaster(direction); break;
                case RowMusic: UserAudioSettings.StepMusic(direction); break;
                case RowSfx: UserAudioSettings.StepSfx(direction); break;
                case RowDisplay: ScreenSetting.ToggleMode(); break;
                case RowResolution: ScreenSetting.StepSize(direction); break;
                case RowQuality: UserGameSettings.StepQuality(direction); break;
                case RowVSync: UserGameSettings.ToggleVSync(); break;
                case RowBrightness: UserGameSettings.StepBrightness(direction); break;
                case RowSensitivity: UserGameSettings.StepSensitivity(direction); break;
                case RowInvert: UserGameSettings.ToggleInvertY(); break;
            }
        }

        // Enter 로 누른 줄 하나. 클릭은 되돌릴 수 없는 재시작을 실행하지 않고 선택만 한다.
        void Activate(int row, bool byClick)
        {
            switch (row)
            {
                case RowResume: Close(); break;
                case RowRetry:
                    if (byClick || !canRetry) break;
                    Close();
                    director.Flow.RetryFromMenu();
                    break;
                case RowRestart:
                    if (byClick) break;
                    Close();
                    director.Flow.AbortToTitle();
                    break;
                case RowSave:
                    if (canSave && SaveSlot.Save(director.Flow.Section)) { saved = true; RefreshStaticLabels(); }
                    break;
                case RowSettings: ShowPage(SettingsPage); break;
                case RowBack: if (fromTitle) Close(); else ShowPage(MainPage); break;
                case RowMute: UserAudioSettings.ToggleMuted(); break;
                case RowDisplay: case RowVSync: case RowInvert: Adjust(row, 1); break;
                case RowQuit: confirming = true; break;
            }
        }

        // 글자는 값이 바뀔 때만 다시 만든다 (문자열 할당을 프레임마다 하지 않는다)
        void RefreshLabels()
        {
            if (page == SettingsPage)
            {
                SetText(RowMute, GameSoundSetting.Label);
                RefreshVolume(0, RowMaster, MasterName, UserAudioSettings.Master);
                RefreshVolume(1, RowMusic, MusicName, UserAudioSettings.Music);
                RefreshVolume(2, RowSfx, SfxName, UserAudioSettings.Sfx);
                SetValue(RowDisplay, text.displayModeName, ScreenSetting.Fullscreen ? text.fullscreenLabel : text.windowedLabel);
                SetValue(RowResolution, text.resolutionName, ScreenSetting.SizeText);
                SetValue(RowQuality, text.qualityName, text.qualityNames[UserGameSettings.Quality]);
                SetValue(RowVSync, text.vsyncName, UserGameSettings.VSync ? text.onLabel : text.offLabel);
                SetValue(RowBrightness, text.brightnessName, UserGameSettings.Brightness.ToString("+0;-0;0"));
                SetValue(RowSensitivity, text.sensitivityName, UserGameSettings.Sensitivity.ToString("0.0") + "×");
                SetValue(RowInvert, text.invertYName, UserGameSettings.InvertY ? text.onLabel : text.offLabel);
                return;
            }
            var quit = confirming ? GameQuit.ConfirmLabel : GameQuit.MenuLabel;
            if (rows[RowQuit].text != quit)
            {
                rows[RowQuit].text = quit;
                ApplyColors();
            }
        }

        void SetText(int row, string value) { if (rows[row].text != value) rows[row].text = value; }
        void SetValue(int row, string name, string value) => SetText(row, $"{name}<pos=220>◀ {value} ▶");

        void RefreshVolume(int slot, int row, string name, float value)
        {
            if (Mathf.Approximately(shownVolume[slot], value) && rows[row].text.Length > 0) return;
            shownVolume[slot] = value;
            rows[row].text = name + UserAudioSettings.Bar(value);
        }

        void RefreshStaticLabels()
        {
            resume.text = $"{UiStyle.Key(player.Controls.Pause)} {text.resumeLabel}";
            rows[RowRetry].text = canRetry ? text.retryLabel : text.retryUnavailableLabel;
            rows[RowRestart].text = $"{UiStyle.Key("Ctrl+Shift+R")} {text.restartLabel}";
            rows[RowSave].text = saved ? string.Format(text.savedLabel, text.SectionName(director.Flow.Section)) : canSave ? text.saveLabel : text.saveUnavailableLabel;
            rows[RowSettings].text = text.settingsLabel;
            rows[RowBack].text = $"{UiStyle.Key(player.Controls.Pause)} {text.backLabel}";
        }

        void ApplyColors()
        {
            for (int k = 0; k < page.Length; k++)
            {
                int i = page[k];
                Color c = baseColors[i];
                if (k == selected) c = UiStyle.Accent;
                if (i == RowQuit && confirming) c = UiStyle.Warning;
                if ((i == RowRetry && !canRetry) || (i == RowSave && !canSave)) c = new Color(c.r, c.g, c.b, 0.4f);   // 할 수 없는 줄은 흐리게
                rows[i].color = c;
            }
        }

        void Open()
        {
            open = true;
            confirming = false;
            canRetry = director.Flow.CanRetryFromMenu;
            canSave = SaveSlot.CanSave(director.Flow.Section);
            saved = false;
            ShowPage(MainPage);
            director.SetPaused(true);
            player.Gate.Block(this);
        }

        // 메뉴를 닫은 프레임 (시작 화면이 닫는 키를 시작 · 종료로 다시 읽지 않게)
        public int ClosedFrame { get; private set; } = -1;

        void Close()
        {
            if (!open) return;
            open = false;
            ClosedFrame = Time.frameCount;
            confirming = false;
            if (fromTitle) { fromTitle = false; return; }
            if (director.Flow.Paused) director.SetPaused(false);
            player.Gate.Unblock(this);
        }
    }
}
