using FiveRivers.Core;
using UnityEditor;

namespace FiveRivers.EditorTools
{
    // 2026-11-29 (사용자 지시 "5분판으로 따로 하나 만들고"): 에디터에서 5분 시연판으로 플레이해 보기 (이 에디터 세션 동안만).
    static class Demo5Menu
    {
        const string Path = "FiveRivers/Demo 5min/Play As Demo";

        [MenuItem(Path)]
        static void Toggle()
        {
            bool on = !SessionState.GetBool(DemoCut.EditorKey, false);
            SessionState.SetBool(DemoCut.EditorKey, on);
            DemoCut.Active = on;
        }

        [MenuItem(Path, true)]
        static bool Check()
        {
            Menu.SetChecked(Path, SessionState.GetBool(DemoCut.EditorKey, false));
            return true;
        }
    }
}
