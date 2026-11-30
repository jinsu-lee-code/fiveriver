namespace FiveRivers.Data
{
    public sealed partial class GameText
    {
        // 2026-11-30 전체판 30분 확장 (사용자: "추천 순서대로"): 신병 오석구가 학도병 보충 행렬과 함께 밤에 참호로 올라온다.
        // 결말에서 윤태석이 새벽에 보충병으로 올라오는 장면과 짝을 이룬다. 새로 쓴 문구 · 대사: 기획(D) · 고증 확인 필요.
        [UnityEngine.Header("오프닝: 보충병과 진지로 올라가기 (일반판)")]
        public string approachUp = "보충병들을 따라 참호로 올라가라";
        public string approachReport = "분대장 곁 제자리로 가라";
        public Line approachEscortQuiet = new Line { speaker = "인솔 병장", text = "말 줄이고 바짝 따라온나. 저 능선이 다부동이다.", duration = 3.8f };
        public Line approachRecruitAsk = new Line { speaker = "보충병", text = "포 소리가… 바로 앞에서 나는 것 같습니다.", duration = 3.2f };
        public Line approachEscortHead = new Line { speaker = "인솔 병장", text = "고개 숙여라. 능선에 머리 내밀면 저쪽에서 다 보인다.", duration = 3.6f };
        public Line approachParkMeets = new Line { speaker = "박용팔", text = "신병이가? 이리 온나. 분대장님은 저 앞에 계신다.", duration = 3.6f };
        public Line approachMansuMeets = new Line { speaker = "최만수", text = "나 최만수다. 니 글 쓸 줄 아나? 나중에 편지 좀 봐도.", duration = 3.8f };
    }
}
