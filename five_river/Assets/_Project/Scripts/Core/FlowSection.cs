namespace FiveRivers.Core
{
    // 값은 끝에만 추가한다 (에셋 · 기록이 정수로 저장함).
    public enum FlowSection
    {
        Title = 0,
        Tutorial = 1,    // S1 조작 학습
        Scout = 2,       // S2 첫 교전
        Assault = 3,     // S3 주 공세
        Silence = 4,     // S4 재정비와 정적
        Tank = 5,        // S5 전차전
        AllySupport = 6, // S5 아군 지원 (5초)
        Dawn = 7,        // S6 새벽
        Result = 8,      // S7 결과 화면
        Regroup = 9,
        WestAssault = 10,
        HillAssault = 11,
        // 2026-12-02 임무 2 「북으로」 (Docs/M2_북진_평양_틀_20261202.md): 다부동 결과 화면 다음에 이어진다
        M2Gasan = 12,    // 9.21 가산 산성
        M2Road = 13,     // 9.22 다부동 너머 길 · 투항병
        M2Imjin = 14,    // 10.11 새벽 고랑포 임진강 · 38선 진지
        M2Armor = 15,    // 10.15 미 전차와 북진 · 적 전차 매복
        M2Mines = 16,    // 10.19 아침 나무상자 지뢰 · 포로가 가리킨 길
        M2Airfield = 17, // 10.19 14:40 동평양 미림비행장
        M2City = 18,     // 10.20 평양 아침
        M2Result = 19,   // 임무 2 결말
        M2Incheon = 20,  // 9.15 인천 상륙 (국군 해병 신병 시점) — 임무 2 의 첫 구간 (2026-12-02, 값은 끝에 붙였고 차례는 Mission2Order)
    }

    public static class FlowSections
    {
        // 임무 2 의 플레이 차례: 인천 → 가산 … 평양 → 결말 → 시작 화면
        public static readonly FlowSection[] Mission2Order =
        {
            FlowSection.M2Incheon, FlowSection.M2Gasan, FlowSection.M2Road, FlowSection.M2Imjin, FlowSection.M2Armor,
            FlowSection.M2Mines, FlowSection.M2Airfield, FlowSection.M2City, FlowSection.M2Result,
        };
        public const FlowSection Mission2Entry = FlowSection.M2Incheon, Mission2Last = FlowSection.M2Result;
        public static bool IsMission2(this FlowSection s) => s >= FlowSection.M2Gasan && s <= FlowSection.M2Incheon;
        // 임무 2 문구 · 자리 배열의 칸 (enum 값 순서: 가산 0 … 결말 7, 인천 8). 임무 2 가 아니면 -1
        public static int Mission2Index(this FlowSection s) => s.IsMission2() ? s - FlowSection.M2Gasan : -1;
        // 다음 구간 (결말 다음은 시작 화면)
        public static FlowSection Mission2Next(this FlowSection s)
        {
            int i = System.Array.IndexOf(Mission2Order, s);
            return i >= 0 && i + 1 < Mission2Order.Length ? Mission2Order[i + 1] : FlowSection.Title;
        }
        // 적과 싸우는 임무 2 구간 (체크포인트 · 저장 대상)
        public static bool IsMission2Combat(this FlowSection s) =>
            s == FlowSection.M2Incheon || s == FlowSection.M2Gasan || s == FlowSection.M2Imjin || s == FlowSection.M2Armor || s == FlowSection.M2Mines || s == FlowSection.M2Airfield;
    }

    public enum TransitionReason
    {
        RunStart = 0,
        GoalMet = 1,      // 구간 완료 조건 충족 (씬이 보고)
        SectionCap = 2,   // 구간 상한 도달
        Timer = 3,        // 정해진 길이가 끝남 (강제 정적 · 아군 지원 · 새벽 · 결과)
        ForcedTank = 4,   // 7:00 강제 전환
        TankDeadline = 5, // 7:25 전차 진입 보장
        ForcedEnding = 6, // 8:15 강제 전환
        HardCap = 7,      // 9:00 절대 상한 (안전장치)
        Abort = 8,        // 운영자 재시작
        DebugJump = 9,    // 디버그 창 구간 바로가기 (에디터 · 개발 빌드) · 이어하기 (DemoFlow.ContinueFrom, 2026-12-02)
        TankFailed = 10,  // 전차 시도 기준 횟수 실패 → 아군 지원
    }

    public readonly struct FlowTransition
    {
        public readonly FlowSection From;
        public readonly FlowSection To;
        public readonly TransitionReason Reason;
        public readonly double Time;

        public FlowTransition(FlowSection from, FlowSection to, TransitionReason reason, double time)
        {
            From = from;
            To = to;
            Reason = reason;
            Time = time;
        }

        public override string ToString() => $"{From} -> {To} ({Reason}) @ {Time:0.###}";
    }
}
