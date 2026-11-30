using UnityEngine;

namespace FiveRivers.Data
{
    public sealed partial class GameText
    {
        // 2026-11-29 (사용자 지시 "스토리가 있는지 안 느껴지는 부분을 고쳐놓기 … 얼마나 버텨야 하는지 설명해주기"):
        // 왜 여기서 싸우는지(대구로 가는 길목, 날이 밝으면 보충병), 누구와 함께인지(박용팔 · 최만수), 무엇을 지키는지를
        // 짧게 드러내는 대사 · 해설 · 남은 시간 아래 이유 줄. 새로 쓴 문구: 기획(D) 확인 필요.
        // 근거: 1950년 8월 다부동 — 국군 제1사단이 대구 북쪽 능선에서 북한군 야간 공격을 막았다(HISTORY_CHECK §8, 시작 컷씬 문구와 같은 범위).
        // 에셋(GameText.asset)에 아직 없으므로 코드의 초기값이 쓰인다.
        // 2026-11-29 (사용자 지시 "새로 들어간 이야기 대사를 다듬어라"): 부산까지 걸린 싸움임을 분대장이 한 번 말하고,
        // 전차 줄은 "정면은 안 뚫린다" 단정을 뺐다(HISTORY_CHECK §8: 정면 불가 근거는 2.36인치 평가) · 용어는 "옆면"으로 통일.
        [Header("이야기 (2026-11-29)")]
        // 학습 첫머리, "정신 차려라" 다음: 왜 이 능선을 지키는지
        // 2026-11-29 (사용자 지시 "빌드 실행했을 때의 화면이 … 어떤 게임인지 감이 안 와"): 시작 화면 부제 아래 한 줄 — 무엇을 하는 게임인지
        public string gameTagline = "낙동강 방어선의 마지막 능선. 날이 밝을 때까지 버텨라.";
        public Line introLeaderWhy = new Line { speaker = "분대장", text = "여기 뚫리면 대구고, 그다음은 부산이다. 날 샐 때까지 지킨다.", duration = 4.2f };
        // 2026-11-30 (기획 검토 문제 5 "같은 말이 다섯 번"): 티저(대구 · 부산 자막)를 방금 본 회차에는 큰 이유 대신 작은 말
        public Line introLeaderWhyAfterTeaser = new Line { speaker = "분대장", text = "날 샐 때까지만 버티면 된다. 아침이면 보충병이 온다.", duration = 3.8f };
        // 주 공세 첫 어둠(조명탄이 꺼진 뒤): 박용팔이 최만수를 챙긴다 — 편지(재정비) · 전사(서쪽 공세)로 이어진다
        public Line assaultParkToMansu = new Line { speaker = "박용팔", text = "만수야, 고개 숙여라잉. 편지는 살아서 부쳐야제.", duration = 3.2f };
        public Line assaultMansuReply = new Line { speaker = "최만수", text = "예, 형님.", duration = 1.5f };
        // 일반판 재정비 시작: 주 공세가 끝난 순간이 말없이 지나갔다 (해설 한 줄 + 분대장)
        public Line regroupNarration = new Line { speaker = "", text = "첫 공세를 넘겼다. 날이 밝으려면 아직 멀었다.", duration = 3.2f };
        public Line regroupLeader = new Line { speaker = "분대장", text = "물러갔다. 금방 다시 온다. 탄부터 채워라.", duration = 3.0f };
        // 재정비 상한(서쪽 공세)이 15초 남았는데 아직 보충 · 최만수에게 가는 중이면: 화면의 남은 시간과 소리가 맞물린다
        public Line regroupHurry = new Line { speaker = "분대장", text = "놈들 다시 온다! 서둘러!", duration = 2.2f };

        // 2026-11-29 (사용자 지시 "최만수가 죽었을때 지금 별감정이 안느껴지니까 슬픈감정이 느껴지게 설계해놔"): 서쪽 공세가 멎은 뒤
        // 바닥에 떨어진 그의 편지를 줍는 순간. 박용팔의 한 줄은 주 공세 때 그가 만수에게 한 말("편지는 살아서 부쳐야제")을 받는다.
        // 새로 쓴 문구: 기획(D) 확인 필요.
        public string objectiveMansuLetter = "만수의 편지";
        public Line parkLetterLine = new Line { speaker = "박용팔", text = "…그 편지, 니가 살아서 부쳐라.", duration = 3.4f };

        [Header("전차: 쏜 자리가 정면에서 50° 밖이어야 옆면 (TankHitJudge)")]
        public string objectiveTankFront = "아직 전차 정면이다 · 옆으로 더 돌아라";
        public Line tankFrontWarn = new Line { speaker = "분대장", text = "아직 정면이다! 더 돌아! 옆구리가 보일 때까지!", duration = 3.0f };

        // 2026-11-29 (사용자 지시 "화면 문구가 코드에 박혀 있음"): TankTargetHint 의 괄호 안내 · 명중 글자
        [Header("전차 옆면 안내 (TankTargetHint)")]
        public string tankHintSide = "옆면 — 여기를 쏴라";
        public string tankHintFront = "정면은 피해라 — 옆으로";
        [Tooltip("{0} = 옆면 명중 수, {1} = 멈추는 데 필요한 명중 수")]
        public string tankHintHit = "옆면 명중 {0}/{1}";
        public string tankHintRicochet = "정면 — 튕김";

        [Header("남은 시간 아래 이유 줄 · 조명탄 (HoldTimerDisplay)")]
        [Tooltip("{0} = 다음 조명탄이 뜨기까지 (FlareDirector 의 실제 발사 예정 시각)")]
        public string holdFlare = "조명탄 {0}";
        public string holdWhyScout = "정찰병 뒤로 놈들 본대가 따라온다";
        // 2026-11-30 (기획 검토 문제 5): "대구"는 티저 · 분대장이 이미 말했다 — 이유 줄은 사람 쪽으로
        public string holdWhyAssault = "만수 쪽 비탈을 막아라 · 날이 밝으면 보충병이 온다";
        public string holdWhyRegroup = "놈들이 다시 오기 전에 탄을 채워라";
        public string holdWhyWest = "참호 왼쪽이 뚫리면 능선을 잃는다";
        public string holdWhyTank = "전차가 넘어오면 참호 안 모두가 깔린다";
    }
}
