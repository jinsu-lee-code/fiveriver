namespace FiveRivers.Data
{
    public sealed partial class GameText
    {
        // 2026-12-02 (사용자 지시 "데모 버전으로 보여줄 걸로 … 다시시작 같은 기본 ui", "저장 하고 불러올수있게도"): 일시정지 메뉴 · 시작 화면
        [UnityEngine.Header("메뉴: 다시 시작 · 저장 · 이어하기")]
        public string retryLabel = "체크포인트에서 다시";
        public string retryUnavailableLabel = "체크포인트에서 다시 (이 구간은 없음)";
        public string saveLabel = "저장하기";
        public string savedLabel = "저장했습니다 · {0}";
        public string saveUnavailableLabel = "저장하기 (이 구간은 안 됨)";
        public string continueLabel = "이어하기 · {0}";
        // 2026-12-02 (사용자 지시 "화면크기 조절은 넣었어야지"): 화면 모드 · 해상도 줄 (←→ 로 바꿈)
        public string displayModeName = "화면";
        public string resolutionName = "해상도";
        public string fullscreenLabel = "전체 화면";
        public string windowedLabel = "창 모드";
        // 2026-12-02 (사용자 지시 "다른게임에 다 있는 기본 설정은 집어넣고"): 설정 쪽
        public string settingsLabel = "설정";
        public string backLabel = "돌아가기";
        public string qualityName = "그래픽 품질";
        public string[] qualityNames = { "낮음", "중간", "높음" };
        public string vsyncName = "수직 동기화";
        public string brightnessName = "밝기";
        public string sensitivityName = "마우스 감도";
        public string invertYName = "마우스 상하 반전";
        public string onLabel = "켜짐";
        public string offLabel = "꺼짐";
        // FlowSection 순서 (Title 0, Tutorial 1, Scout 2, Assault 3, Silence 4, Tank 5, AllySupport 6, Dawn 7, Result 8, Regroup 9, WestAssault 10, HillAssault 11)
        public string[] sectionNames = { "", "조작 학습", "첫 교전", "주 공세", "정적 · 밤", "전차", "", "새벽", "", "재정비", "서쪽 공세", "고지 탈환",
            "가산 산성", "다부동 너머", "임진강", "전차와 북진", "평양 앞 길", "미림비행장", "평양", "", "인천" };

        public string SectionName(Core.FlowSection section)
        {
            int i = (int)section;
            return sectionNames != null && i >= 0 && i < sectionNames.Length ? sectionNames[i] : "";
        }
    }
}
