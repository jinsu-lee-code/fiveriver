using System.Collections.Generic;
using UnityEngine;

namespace FiveRivers.UI
{
    // 2026-12-02 (사용자 지시 "화면크기 조절은 넣었어야지"): 일시정지 메뉴의 화면 모드(전체 화면 · 창) · 해상도.
    // 해상도는 이 모니터가 지원하는 크기 중 가로 1280 이상, 같은 크기는 한 번만. 바꾼 값은 Unity 가 다음 실행에도 기억한다.
    public static class ScreenSetting
    {
        static List<Vector2Int> sizes;

        static List<Vector2Int> Sizes()
        {
            if (sizes != null) return sizes;
            sizes = new List<Vector2Int>();
            foreach (var r in Screen.resolutions)
            {
                var s = new Vector2Int(r.width, r.height);
                if (s.x >= 1280 && !sizes.Contains(s)) sizes.Add(s);
            }
            if (sizes.Count == 0) sizes.Add(new Vector2Int(Screen.width, Screen.height));
            sizes.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y));
            return sizes;
        }

        public static bool Fullscreen => Screen.fullScreenMode != FullScreenMode.Windowed;

        public static void ToggleMode() =>
            Screen.SetResolution(Screen.width, Screen.height, Fullscreen ? FullScreenMode.Windowed : FullScreenMode.FullScreenWindow);

        // direction: -1 작게, +1 크게 (끝에서 멈춘다)
        public static void StepSize(int direction)
        {
            var list = Sizes();
            int now = list.FindIndex(s => s.x == Screen.width && s.y == Screen.height);
            if (now < 0) now = list.FindLastIndex(s => s.x <= Screen.width);
            int next = Mathf.Clamp((now < 0 ? 0 : now) + direction, 0, list.Count - 1);
            Screen.SetResolution(list[next].x, list[next].y, Screen.fullScreenMode);
        }

        public static string SizeText => $"{Screen.width} × {Screen.height}";
    }
}
