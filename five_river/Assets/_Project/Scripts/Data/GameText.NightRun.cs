namespace FiveRivers.Data
{
    public sealed partial class GameText
    {
        // 2026-11-30 전체판 밤 이동 (기획 검토 결정 8 ⓐ, 사용자: "일단 밤 이동으로"): 정적 끝, 침투 전에 참호 앞 청음초로 탄 상자를
        // 가지러 기어 나갔다 온다. 새로 쓴 문구 · 대사: 기획(D) · 고증 확인 필요.
        [UnityEngine.Header("밤 이동: 청음초 탄 상자 (일반판)")]
        public Line nightRunOrder = new Line { speaker = "박용팔", text = "석구야, 앞 청음초에 탄 상자 하나 두고 왔다. 기어가서 가져온나.", duration = 4.4f };
        public Line nightRunHow = new Line { speaker = "박용팔", text = "조명탄 뜨면 숙이고 꼼짝 마라. 움직이는 놈부터 맞는다.", duration = 4.0f };
        public string nightRunGo = "둔덕으로 나가 앞 청음초까지 가라 · 조명탄이 뜨면 Z 로 숙이고 멈춰라";
        public string nightRunTake = "청음초의 탄 상자를 챙겨라 · F 길게";
        // 2026-12-01: 돌아오는 길은 적이 눈치채 일어서면 어둠 속에서도 맞는다
        public string nightRunBack = "참호로 돌아가라 · Z 로 숙여서 · 조명탄 아래선 멈춰라";
        public Line nightRunAlert = new Line { speaker = "박용팔", text = "놈들이 눈치챘다! 숙여서 기어 와라!", duration = 2.4f };
        public Line nightRunFreeze = new Line { speaker = "박용팔", text = "멈춰라! 숙여!", duration = 1.6f };
        public Line nightRunHome = new Line { speaker = "박용팔", text = "됐다, 들어와라. 고개 숙이고.", duration = 2.6f };
    }
}
