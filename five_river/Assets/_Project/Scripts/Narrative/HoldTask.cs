using UnityEngine;

namespace FiveRivers.Narrative
{
    // 2026-11-30 전체판 30분 확장: "F 길게 눌러 하기"(흉벽 메우기 · 지혈)의 진행 계산. 1인칭 손 동작 없이 진행 칸 · 결과물로 보인다.
    // 가까이(reach) 서서 F 를 누르고 있으면 차고, 떼면 천천히 준다. 화면 글은 ■■□□□ 다섯 칸.
    public sealed class HoldTask
    {
        public float Seconds = 2.5f, Reach = 2.2f, Decay = 0.5f;
        public float Progress { get; private set; }
        public bool Done => Progress >= 1f;

        public void Reset() => Progress = 0f;

        // true when the hold finished this frame
        public bool Tick(bool inReach, bool pressing, float dt)
        {
            if (Done) return false;
            if (inReach && pressing) Progress = Mathf.Min(1f, Progress + dt / Mathf.Max(.1f, Seconds));
            else Progress = Mathf.Max(0f, Progress - dt * Decay);
            return Done;
        }

        public string Bar()
        {
            int filled = Mathf.Clamp(Mathf.FloorToInt(Progress * 5f + .0001f), 0, 5);
            return new string('■', filled) + new string('□', 5 - filled);
        }
    }
}
