using UnityEngine;

namespace FiveRivers.Core
{
    // 2026-12-02 (사용자 지시 "저장 하고 불러올수있게도 해놓고"): 저장 한 칸. 지금 구간의 시작 지점을 이 PC 에 남기고(PlayerPrefs),
    // 시작 화면의 이어하기가 그 구간 시작부터 다시 연다(DemoFlow.DebugJumpTo — 구간 바로가기와 같은 길, 릴리스에서도 동작).
    // 저장할 수 있는 구간: 조작 학습 뒤 ~ 고지 탈환 (연출만 있는 지원 · 새벽 · 결과는 안 됨).
    public static class SaveSlot
    {
        const string Key = "fiverivers.save.section";

        public static bool CanSave(FlowSection section) =>
            section == FlowSection.Scout || section == FlowSection.Assault || section == FlowSection.Regroup || section == FlowSection.WestAssault
            || section == FlowSection.Silence || section == FlowSection.Tank || section == FlowSection.HillAssault
            || section.IsMission2() && section != FlowSection.M2Result;   // 임무 2 (2026-12-02)

        public static bool Save(FlowSection section)
        {
            if (!CanSave(section)) return false;
            PlayerPrefs.SetInt(Key, (int)section);
            PlayerPrefs.Save();
            return true;
        }

        public static bool TryLoad(out FlowSection section)
        {
            section = (FlowSection)PlayerPrefs.GetInt(Key, 0);
            return CanSave(section);
        }

        public static void Clear() => PlayerPrefs.DeleteKey(Key);
    }
}
