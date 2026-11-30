namespace FiveRivers.Data
{
    public sealed partial class GameText
    {
        // 2026-11-30 전체판 30분 확장: 정적 끝의 참호 안 침투 (InfiltrationDirector). 새로 쓴 문구 · 대사: 기획(D) · 고증 확인 필요.
        [UnityEngine.Header("참호 안 침투 (일반판)")]
        public string infiltrationObjective = "서쪽 끝으로 가서 참호에 들어온 적을 막아라";
        public string infiltrationCount = "{0} · 적 {1}명";
        public Line infiltrationHush = new Line { speaker = "분대장", text = "쉿… 서쪽 끝에서 뭔가 기어 온다.", duration = 3.0f };
        public Line infiltrationShout = new Line { speaker = "박용팔", text = "참호 안이다! 서쪽 끝, 들어온다!", duration = 2.8f };
        public Line infiltrationAfter = new Line { speaker = "분대장", text = "참호 밑까지 기어 왔었다… 눈 떼지 마라.", duration = 3.4f };
    }
}
