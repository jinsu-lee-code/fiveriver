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
        // 2026-12-05 기획안 2.1판 (Docs/기획안_7시간_통합_20261205.md 5장 M4): 만든 인천(20) 앞뒤에 붙이는 새 구간.
        // 아직 씬이 없다 — CampaignOrder 에 자리만 있고 IsBuilt 가 false 라 플레이 차례에서 건너뛴다. IsMission2 범위에 넣지 않는다 (문구 배열 칸이 바뀐다)
        M4Deck = 21,      // 9.15 새벽 수송선 갑판 · 월미도 포격을 바라봄
        M4Transfer = 22,  // 9.15 오후 상륙정으로 옮겨 타기
        M4Beachhead = 23, // 9.15 밤 교두보 지키기
        M4Rest = 24,      // 9.15 밤 휴식 (분대 이름이 처음 나옴)
        M4Streets = 25,   // 9.16 아침 시가 수색
        M4Hill = 26,      // 9.16 언덕 · 편지 (M4 대가 화면)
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
        // 2026-12-05 기획안 2.1판 캠페인 차례 (8-1). 다부동 1~11 은 DemoFlow 가 시간 · 목표로 진행하므로 결과 화면(8)부터 적는다.
        // 만든 구간(0~20)은 순서 · 내용을 바꾸지 않고, 새 구간은 그 앞뒤에 끼운다. 아직 만들지 않은 구간은 CampaignNext 가 건너뛴다
        public static readonly FlowSection[] CampaignOrder =
        {
            FlowSection.Result,
            FlowSection.M4Deck, FlowSection.M4Transfer, FlowSection.M2Incheon, FlowSection.M4Beachhead, FlowSection.M4Rest, FlowSection.M4Streets, FlowSection.M4Hill,
            FlowSection.M2Gasan, FlowSection.M2Road, FlowSection.M2Imjin, FlowSection.M2Armor,
            FlowSection.M2Mines, FlowSection.M2Airfield, FlowSection.M2City, FlowSection.M2Result,
        };
        // 씬 · 연출이 있어 플레이할 수 있는 구간. 새 구간을 만들면 여기서 켠다
        public static bool IsBuilt(this FlowSection s) => s <= FlowSection.M2Incheon;
        // 캠페인 차례의 다음 플레이 구간 (만들지 않은 구간은 건너뜀, 끝이나 차례 밖이면 시작 화면).
        // 지금은 만든 구간만 켜져 있어 결과 화면 → 인천 → … → 결말 → 시작 화면으로, Mission2Entry · Mission2Next 와 같다
        public static FlowSection CampaignNext(this FlowSection s)
        {
            int i = System.Array.IndexOf(CampaignOrder, s);
            if (i < 0) return FlowSection.Title;
            for (int j = i + 1; j < CampaignOrder.Length; j++)
                if (CampaignOrder[j].IsBuilt()) return CampaignOrder[j];
            return FlowSection.Title;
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
