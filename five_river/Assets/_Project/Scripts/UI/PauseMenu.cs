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
    // 2026-11-29 (사용자 지시 "빌드 했을때 게임내에서 게임 종료나 음향조절가능한 기능들을 집어넣고"): 줄 선택(↑↓ · W/S), 음량 3줄(←→ · A/D, 클릭 좌우 절반), 게임 종료(확인 후).
    // 새 줄은 장면 수정 없이 기존 줄을 복제해 만든다(GameSoundSetting.AddRowBelow).
    public sealed class PauseMenu : MonoBehaviour
    {
        const int RowResume = 0, RowRestart = 1, RowMute = 2, RowMaster = 3, RowMusic = 4, RowSfx = 5, RowQuit = 6, RowCount = 7;
        const string MasterName = "전체 음량<pos=150>";
        const string MusicName = "음악<pos=150>";
        const string SfxName = "효과음<pos=150>";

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
        bool open;
        bool confirming;
        int selected;

        void Start()
        {
            title.text = text.pauseTitle;
            rows[RowResume] = resume;
            rows[RowRestart] = restart;
            rows[RowMute] = GameSoundSetting.AddRowBelow(restart);
            rows[RowMaster] = GameSoundSetting.AddRowBelow(rows[RowMute]);
            rows[RowMusic] = GameSoundSetting.AddRowBelow(rows[RowMaster]);
            rows[RowSfx] = GameSoundSetting.AddRowBelow(rows[RowMusic]);
            rows[RowQuit] = GameSoundSetting.AddRowBelow(rows[RowSfx]);
            rows[RowMaster].name = "VolumeMaster";
            rows[RowMusic].name = "VolumeMusic";
            rows[RowSfx].name = "VolumeSfx";
            rows[RowQuit].name = "QuitGame";
            // 줄이 넘어가 막대 · 숫자가 아래 줄과 겹쳤다(2026-11-29 화면 확인): 새 줄은 모두 한 줄 · 넓게
            for (int i = RowMute; i < RowCount; i++)
            {
                rows[i].textWrappingMode = TextWrappingModes.NoWrap;
                rows[i].rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 620f);
            }
            for (int i = 0; i < RowCount; i++) baseColors[i] = rows[i].color;
            RefreshLabels();
            group.alpha = 0f;
            group.blocksRaycasts = false;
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

            bool canPause = flow.IsRunning && (flow.IsExpanded || flow.Section <= FlowSection.Tank) && flow.Section != FlowSection.Result;
            if (open && (!flow.Paused || !canPause)) Close();

            if (player.Controls.Pause.WasPressedThisFrame())
            {
                // 종료 확인 중의 Esc 는 확인만 취소하고 메뉴는 그대로 둔다
                if (open && confirming) { confirming = false; RefreshLabels(); }
                else if (open) Close();
                else if (canPause) Open();
            }
            if (open) HandleMenu(kb);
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
                if (kb.upArrowKey.wasPressedThisFrame || kb.wKey.wasPressedThisFrame) selected = (selected + RowCount - 1) % RowCount;
                if (kb.downArrowKey.wasPressedThisFrame || kb.sKey.wasPressedThisFrame) selected = (selected + 1) % RowCount;
                int dir = 0;
                if (kb.leftArrowKey.wasPressedThisFrame || kb.aKey.wasPressedThisFrame) dir -= 1;
                if (kb.rightArrowKey.wasPressedThisFrame || kb.dKey.wasPressedThisFrame) dir += 1;
                if (dir != 0) AdjustVolume(selected, dir);
                if (kb.mKey.wasPressedThisFrame) UserAudioSettings.ToggleMuted();
            }

            if (enter) Activate(selected, false);
            else if (click && HitRow(mouse, out int hit, out bool rightHalf))
            {
                selected = hit;
                if (hit >= RowMaster && hit <= RowSfx) AdjustVolume(hit, rightHalf ? 1 : -1);
                else Activate(hit, true);
            }

            if (!open) return;
            if (before != selected) ApplyColors();
            RefreshLabels();
        }

        // 마우스 클릭이 어느 줄인지 (음량 줄은 가운데 기준 왼쪽 · 오른쪽 절반)
        bool HitRow(Mouse mouse, out int index, out bool rightHalf)
        {
            index = -1;
            rightHalf = false;
            if (mouse == null || rows[0] == null) return false;
            var canvas = rows[0].canvas;
            var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            var point = mouse.position.ReadValue();
            for (int i = 0; i < RowCount; i++)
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

        void AdjustVolume(int row, int direction)
        {
            if (row == RowMaster) UserAudioSettings.StepMaster(direction);
            else if (row == RowMusic) UserAudioSettings.StepMusic(direction);
            else if (row == RowSfx) UserAudioSettings.StepSfx(direction);
        }

        // Enter 로 누른 줄 하나. 클릭은 되돌릴 수 없는 재시작을 실행하지 않고 선택만 한다.
        void Activate(int row, bool byClick)
        {
            switch (row)
            {
                case RowResume:
                    Close();
                    break;
                case RowRestart:
                    if (byClick) break;
                    Close();
                    director.Flow.AbortToTitle();
                    break;
                case RowMute:
                    UserAudioSettings.ToggleMuted();
                    break;
                case RowQuit:
                    confirming = true;
                    break;
            }
        }

        // 글자는 값이 바뀔 때만 다시 만든다 (문자열 할당을 프레임마다 하지 않는다)
        void RefreshLabels()
        {
            var mute = GameSoundSetting.Label;
            if (rows[RowMute].text != mute) rows[RowMute].text = mute;
            RefreshVolume(0, RowMaster, MasterName, UserAudioSettings.Master);
            RefreshVolume(1, RowMusic, MusicName, UserAudioSettings.Music);
            RefreshVolume(2, RowSfx, SfxName, UserAudioSettings.Sfx);
            var quit = confirming ? GameQuit.ConfirmLabel : GameQuit.MenuLabel;
            if (rows[RowQuit].text != quit)
            {
                rows[RowQuit].text = quit;
                ApplyColors();
            }
        }

        void RefreshVolume(int slot, int row, string name, float value)
        {
            if (Mathf.Approximately(shownVolume[slot], value)) return;
            shownVolume[slot] = value;
            rows[row].text = name + UserAudioSettings.Bar(value);
        }

        void RefreshStaticLabels()
        {
            resume.text = $"{UiStyle.Key(player.Controls.Pause)} {text.resumeLabel}";
            restart.text = $"{UiStyle.Key("Ctrl+Shift+R")} {text.restartLabel}";
        }

        void ApplyColors()
        {
            for (int i = 0; i < RowCount; i++)
            {
                Color c = baseColors[i];
                if (i == selected) c = UiStyle.Accent;
                if (i == RowQuit && confirming) c = UiStyle.Warning;
                rows[i].color = c;
            }
        }

        void Open()
        {
            open = true;
            confirming = false;
            selected = RowResume;
            RefreshStaticLabels();
            RefreshLabels();
            ApplyColors();
            director.SetPaused(true);
            player.Gate.Block(this);
        }

        void Close()
        {
            if (!open) return;
            open = false;
            confirming = false;
            if (director.Flow.Paused) director.SetPaused(false);
            player.Gate.Unblock(this);
        }
    }
}
