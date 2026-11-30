namespace FiveRivers.Data
{
    public sealed partial class GameText
    {
        // 2026-11-30 전체판 30분 확장: 재정비의 진지 보강(FortifyDirector) · 정적 끝의 박격포와 부상병(MortarDirector).
        // 새로 쓴 문구 · 대사: 기획(D) · 고증 확인 필요.
        [UnityEngine.Header("진지 보강 (일반판)")]
        public string fortifyObjective = "포 맞아 무너진 흉벽을 메워라 · F 길게 ({0}/{1})";
        public Line fortifyPark = new Line { speaker = "박용팔", text = "포 맞은 데 흉벽 무너졌다. 모래주머니로 메워라.", duration = 3.8f };
        public Line fortifyDone = new Line { speaker = "박용팔", text = "됐다. 이만하면 머리는 가린다.", duration = 2.6f };

        [UnityEngine.Header("박격포와 부상병 (일반판)")]
        public string mortarObjective = "다친 분대원에게 가서 지혈하라 · F 길게";
        public Line mortarIncoming = new Line { speaker = "분대장", text = "박격포다! 엎드려!", duration = 2.2f };
        public Line mortarHurt = new Line { speaker = "분대원", text = "팔이… 피가 안 멈춘다!", duration = 2.8f };
        public Line mortarPark = new Line { speaker = "박용팔", text = "꽉 눌러라! 놓으면 안 된다!", duration = 2.6f };
        public Line mortarBound = new Line { speaker = "박용팔", text = "됐다. 니 혼자 뒤로 걸어갈 수 있겄나?", duration = 3.0f };
        public Line mortarRecruitGoes = new Line { speaker = "분대원", text = "…간다. 혼자 갈 수 있다.", duration = 2.4f };
    }
}
