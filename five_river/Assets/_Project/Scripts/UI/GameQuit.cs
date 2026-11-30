using UnityEngine;

namespace FiveRivers.UI
{
    // 2026-11-29 (사용자 지시 "빌드 했을때 게임내에서 게임 종료나 음향조절가능한 기능들을 집어넣고"): 게임 종료. 일시정지 메뉴와 시작 화면이 같이 쓴다.
    internal static class GameQuit
    {
        public const string ConfirmLabel = "정말 종료할까요?  Enter 예 · Esc 아니오";
        public const string MenuLabel = "게임 종료";

        public static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#endif
            Application.Quit();
        }
    }
}
