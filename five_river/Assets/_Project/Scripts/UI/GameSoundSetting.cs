using FiveRivers.Core;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

namespace FiveRivers.UI
{
    // M 음소거 줄. 2026-11-29: 저장 · 적용은 UserAudioSettings 가 맡는다(전체 음량과 같은 AudioListener.volume 을 한 곳에서 다룬다).
    internal static class GameSoundSetting
    {
        static readonly string OnLabel = UiStyle.Key("M") + " 전체 소리: 켜짐";
        static readonly string OffLabel = UiStyle.Key("M") + " 전체 소리: 꺼짐";

        public static string Label => UserAudioSettings.Muted ? OffLabel : OnLabel;

        public static TMP_Text AddRowBelow(TMP_Text previous)
        {
            var row = Object.Instantiate(previous, previous.transform.parent);
            row.name = "GameSoundSetting";
            var rect = row.rectTransform;
            rect.anchoredPosition += Vector2.down * (rect.sizeDelta.y + 10f);
            rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 360f);
            row.fontSize = 26f;
            row.color = UiStyle.Text;
            row.text = Label;
            return row;
        }

        public static bool HandleInput(TMP_Text row)
        {
            var text = Label;
            if (row.text != text) row.text = text;
            var keyboard = Keyboard.current;
            var mouse = Mouse.current;
            bool pressed = keyboard != null && keyboard.mKey.wasPressedThisFrame;
            if (!pressed && mouse != null && mouse.leftButton.wasPressedThisFrame)
            {
                var canvas = row.canvas;
                var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
                pressed = RectTransformUtility.RectangleContainsScreenPoint(row.rectTransform, mouse.position.ReadValue(), camera);
            }
            if (!pressed) return false;

            Toggle();
            row.text = Label;
            return true;
        }

        internal static void Toggle() => UserAudioSettings.ToggleMuted();
    }
}
