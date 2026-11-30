namespace FiveRivers.Data
{
    public sealed partial class GameText
    {
        // 2026-11-30 전체판 30분 확장 (사용자: "추천 순서대로"): 신병 오석구가 정규군 분대원들과 함께 밤에 참호로 올라온다
        // (2026-11-30 사용자 지시 "처음에는 정규군이랑 같이 가는 식으로" — 학도병 보충은 결말의 윤태석 그대로). 새로 쓴 문구 · 대사: 기획(D) · 고증 확인 필요.
        [UnityEngine.Header("오프닝: 분대원들과 진지로 올라가기 (일반판)")]
        public string approachUp = "분대원들을 따라 참호로 올라가라";
        public string approachReport = "분대장 곁 제자리로 가라";
        public Line approachEscortQuiet = new Line { speaker = "인솔 병장", text = "말 줄이고 바짝 따라온나. 저 능선이 다부동이다.", duration = 3.8f };
        // 2026-11-30 기획 검토 문제 9: 부상병에게 이름 — 오프닝에서 이름을 대고(김칠성), 박격포 장면에서 그 이름으로 다친다
        public Line approachRecruitAsk = new Line { speaker = "김칠성", text = "나는 칠성이다. 포 소리에 놀라지 마라. 저건 아직 멀리 떨어진다.", duration = 4.6f };
        public Line approachEscortHead = new Line { speaker = "인솔 병장", text = "조명탄이다, 숙여라! 능선에 머리 내밀면 저쪽에서 다 보인다.", duration = 3.6f };
        // 2026-11-30 빌드 플레이: 참호 입구에서 30 m 밖 박용팔이 말하던 것을 → 곁의 인솔 병장이 말하고, 박용팔은 제자리(곁 6 m)에서 말한다
        public Line approachEscortArrive = new Line { speaker = "인솔 병장", text = "다 왔다. 신병, 분대장님 밑으로 가라. 나머지는 동쪽 끝이다.", duration = 3.6f };
        public Line approachParkMeets = new Line { speaker = "박용팔", text = "신병이가? 여기 붙어라. 고개 들지 말고.", duration = 3.6f };
        // 2026-11-30 기획 검토 문제 8: 만수는 먼저 와 있던 나이 어린 병사 — 석구를 형님으로 부르는 존댓말. 어머니께 갈 편지 대필 부탁
        public Line approachMansuMeets = new Line { speaker = "최만수", text = "최만수입니더. 형님, 글 쓸 줄 아십니꺼? 어무이한테 편지 한 장만 대신 써 주이소.", duration = 5.0f };
    }
}
