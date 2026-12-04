namespace FiveRivers.Data
{
    public sealed partial class GameText
    {
        // 2026-12-02 임무 2 「북으로」 (Docs/M2_북진_평양_틀_20261202.md). 그레이박스 틀의 문구 · 대사.
        // 사실(날짜 · 장소 · 부대)은 문서 3장 출처 기준. 대사는 새로 쓴 것 — 기획(D) · 고증 확인 필요.
        // 배열은 구간 차례(FlowSections.Mission2Index): 가산 · 길 · 임진강 · 전차 · 지뢰 · 비행장 · 평양 · 결말

        // 2026-12-02 (사용자 "인천 상륙은 직접경험하게", "인천은 다부동에서 전환되는 새로운 미션으로 … 별도의 장면으로"): 칸 8 = 임무 2 인천 (국군 해병 신병 시점).
        // 칸 0~7 은 임무 3 북진 (다시 다부동의 오석구 · 1사단 11연대).
        [UnityEngine.Header("임무 날짜 카드 (칸: 가산 · 길 · 임진강 · 전차 · 지뢰 · 비행장 · 평양 · 결말 · 인천)")]
        public string[] m2Dates =
        {
            "1950년 9월 21일", "1950년 9월 22일", "1950년 10월 11일 새벽", "1950년 10월 15일",
            "1950년 10월 19일 아침", "1950년 10월 19일 오후", "1950년 10월 20일 아침", "",
            "1950년 9월 15일 오후",
        };
        public string[] m2Places =
        {
            "경상북도 칠곡 · 가산 산성", "다부동 너머", "경기도 고랑포 · 임진강", "황해도 신계에서 수안으로 가는 길",
            "평양 동쪽 길", "동평양 · 미림비행장", "평양", "",
            "인천 · 적색 해안",
        };
        public string[] m2Contexts =
        {
            "다시 다부동. 인천 상륙 엿새 뒤, 1사단이 반격에 나섰다.",
            "적은 차와 포를 버리고 북쪽으로 물러났다.",
            "38선. 사단은 강을 건너 북으로 간다.",
            "미군 전차 중대가 사단과 함께 간다. 밤낮없이 걸었다.",
            "밤새 비가 왔다. 길에는 나무상자 지뢰가 묻혀 있다.",
            "", "", "",
            "국군 해병대 신병. 오후 만조에 방파제로 간다.",
        };

        [UnityEngine.Header("임무 2 인천")]
        public string m2ObjIncheonRide = "상륙정이 방파제에 닿을 때까지 기다려라";
        public string m2ObjLadder = "사다리로 방파제를 넘어라 · F 길게";
        public string m2ObjIncheonNests = "방파제 뒤 진지를 제압하라";
        public string m2ObjIncheonAlley = "첫 골목으로 들어가라";
        public Line m2IncheonStart = new Line { speaker = "선임 해병", text = "고개 숙여! 함포 멎으면 바로 넘는다!", duration = 3.2f };
        public Line m2IncheonRamp = new Line { speaker = "해병 분대장", text = "램프 내린다! 사다리로 붙어!", duration = 2.6f };
        public Line m2IncheonTop = new Line { speaker = "해병 분대장", text = "방파제 뒤 진지다! 엎드려 쏴!", duration = 2.8f };
        public Line m2IncheonAlley = new Line { speaker = "선임 해병", text = "골목으로 들어간다. 해 떨어진다.", duration = 2.8f };
        public Line m2IncheonDone = new Line { speaker = "해병 분대장", text = "인천이다. 오늘 밤은 여기서 버틴다.", duration = 3.0f };

        [UnityEngine.Header("임무 2 목표")]
        public string m2ObjGasan = "무너진 성벽 틈으로 올라 산성을 되찾아라";
        public string m2ObjRoad = "길을 따라 북쪽으로 가라";
        public string m2ObjPrisoner = "손 든 인민군의 총을 거둬라 · F 길게";
        public string m2ObjImjinWade = "강을 걸어서 건너라";
        public string m2ObjImjinBunker = "철조망 틈으로 들어가 토치카를 제압하라";
        public string m2ObjArmor = "전차 뒤를 따라가라";
        public string m2ObjArmorDown = "엎드려라 · Z";
        public string m2ObjMines = "포로가 가리킨 표시를 따라가라 · 표시 밖으로 나가지 마라";
        public string m2ObjAirfield = "비행장 가장자리 진지를 제압하라";
        public string m2ObjHangar = "격납고 앞으로 가라";
        public string m2ObjCity = "시청 앞까지 걸어가라";
        public string m2EnemiesLeft = "적 {0}명";

        [UnityEngine.Header("임무 2 대사")]
        public Line m2GasanStart = new Line { speaker = "분대장", text = "산성에 남은 놈들이 있다. 경찰대가 왼쪽 성벽으로 붙는다. 우리는 무너진 틈으로 간다.", duration = 4.8f };
        public Line m2GasanDone = ParkLine("산성 찾았다잉. 다부동이 저 아래 다 보인다.");
        public Line m2RoadStart = ParkLine("봐라, 놈들이 포도 차도 다 버리고 갔다.");
        public Line m2Prisoner = new Line { speaker = "분대장", text = "쏘지 마라! 손 들었다. 총만 거둬.", duration = 3.0f };
        public Line m2RoadDone = new Line { speaker = "분대장", text = "기병대 놈들 저기 온다. 손 흔들어 줘라.", duration = 3.2f };
        public Line m2ImjinStart = new Line { speaker = "분대장", text = "물 허리까지다. 총 높이 들고 건너라.", duration = 3.2f };
        public Line m2ImjinWire = ParkLine("철조망 저 틈이다잉. 토치카 구멍에 대고 쏴라!");
        public Line m2ImjinDone = new Line { speaker = "분대장", text = "38선 넘었다. 이제부터 북이다.", duration = 3.0f };
        public Line m2ArmorStart = new Line { speaker = "윤태석", text = "형님, 발에 물집이 다 터졌습니다.", duration = 3.0f };
        public Line m2ArmorPark = ParkLine("걸어라. 평양까지 걸어야 집에 간다잉.");
        public Line m2ArmorAmbush = new Line { speaker = "분대장", text = "전차다! 굽은 길 앞! 엎드려!", duration = 2.4f };
        public Line m2ArmorKill = ParkLine("미군 전차가 잡았다! 저놈들 손 들고 나온다.");
        public Line m2MinesStart = new Line { speaker = "분대장", text = "나무상자 지뢰다. 탐지기에 안 걸린다. 저 포로가 가리키는 데만 밟아라.", duration = 4.4f };
        public Line m2MinesOff = new Line { speaker = "분대장", text = "표시 밖으로 나가지 마라!", duration = 2.0f };
        public Line m2MinesSmoke = ParkLine("저 연기, 평양 다리 쪽이다잉.");
        public Line m2AirfieldStart = new Line { speaker = "분대장", text = "전차 따라 비행장으로 들어간다. 가장자리 진지부터 털어라.", duration = 3.6f };
        public Line m2AirfieldDone = ParkLine("비행장 찾았다잉! 평양이다!");
        public Line m2CityStart = new Line { speaker = "윤태석", text = "종이 울립니다, 형님.", duration = 2.6f };
        public Line m2CityPark = ParkLine("만수가 이걸 봤어야 했는디.");
        public Line m2MineHit = new Line { speaker = "분대장", text = "지뢰다! 표시 밖으로 나가지 말랬지!", duration = 2.6f };

        [UnityEngine.Header("임무 2 결말")]
        public string m2EndTitle = "1950년 10월 20일, 평양";
        [UnityEngine.TextArea(4, 10)]
        public string m2EndFacts = "1950년 10월 19일, 국군 제1사단은 평양에 들어갔다.\n10월 20일 아침, 사단은 평양 시내를 장악했다.\n9월 16일 낙동강 반격에서 한 달 남짓 걸린 길이었다.";
        [UnityEngine.TextArea(4, 10)]
        public string m2EndLetter = "여보, 평양이오.\n다부동에서 같이 있던 만수의 편지는 아직 내 품에 있소.\n칠성이는 살아서 내려갔다 하오. 태석이는 내 옆에서 자고 있소.\n이 겨울이 가기 전에 집에 가겠소.\n\n평양에서, 석구";
        public string m2EndReturn = "[Enter]  처음 화면으로";
    }
}
