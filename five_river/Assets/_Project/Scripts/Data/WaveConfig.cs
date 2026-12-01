using UnityEngine;

namespace FiveRivers.Data
{
    // 적 구성 · 행동. BALANCE.md 2-1번.
    [CreateAssetMenu(fileName = "WaveConfig", menuName = "FiveRivers/Wave Config")]
    public sealed class WaveConfig : ScriptableObject
    {
        [Header("구성 : BALANCE 2-1")]
        public int scouts;
        public int mainAssault;
        [Min(1)] public int westAssault = 4;
        public int maxActive;
        public float spawnInterval;

        [Header("적 개체")]
        public float health;
        public float moveSpeed;
        public float retreatSpeed;
        public float coverHoldMin;
        public float coverHoldMax;

        [Header("사격")]
        public float fireIntervalMin;
        public float fireIntervalMax;
        public float accuracyDark;      // 어두울 때 명중률
        public float accuracyLit;       // 조명탄 아래 명중률
        public float crouchedFactor;    // 플레이어가 Z 자세면 곱함
        public float damage;
        [Min(1f)] public float expandedDamage = 50f; // 2026-11-18 사용자 지시 "총알 두 대 맞으면 죽는 걸로": 체력 100에서 두 발
        public float sightRange;

        // 2026-11-18 (사용자 지시 "동시활동은 5명 규칙으로 하지말고 유연하게 만들어 그당시에 상황이 느껴질수있는 선에서"):
        // 일반판은 구간마다 총수 · 동시 활동 상한을 따로 둔다. 전시용 짧은 흐름은 위의 mainAssault · westAssault ·
        // maxActive(5명)를 그대로 쓴다. BALANCE.md 2-1b.
        [Header("일반판 밀도 : BALANCE 2-1b")]
        // 2026-12-01 (사용자 지시 "당시기록에 인민군 몇명이 투입되었는지 … 그숫자에 맞춰서"): 다부동 일대 인민군 2군단 약 21,500 대
        // 국군 1사단 + 미 27연대 약 7,600~8,200 — 공격 쪽 약 2.7 배. 화면의 참호 한 토막을 지키는 아군(플레이어 + 분대원 3 + 소총수)에
        // 같은 비율: 주 공세 8명 × 2.7 ≈ 22, 서쪽 7명 × 2.7 ≈ 19. 동시 활동 상한(9 · 6)은 그대로라 쓰러지면 계속 채워진다.
        [Min(1)] public int expandedMainAssault = 22;
        [Min(1)] public int expandedMainMaxActive = 9;
        [Min(1)] public int expandedWestAssault = 19;
        [Min(1)] public int expandedWestMaxActive = 6;
        [Min(0.2f)] public float expandedSpawnInterval = 1.5f;
        // 2026-11-24 (사용자 지시 "방어공세는 조금 짧아도 되지만 그래도 이건 너무짧다"): 일반판 주 공세는 조명탄
        // 리듬(첫 조명탄 5초 뒤 · 24초마다)에 맞춘 물결로 나온다. 물결마다 인원 · 시작 시각(공세 시작부터 초) ·
        // 방향(-1 왼쪽 비탈, 0 정면, 1 오른쪽 비탈). 세 배열의 길이는 같아야 한다. BALANCE.md 2-1c.
        [Header("일반판 주 공세 물결 : BALANCE 2-1c")]
        // 2026-11-29 (사용자 지시 "방어구간 줄이고 … 스토리 몰입 위해 방어전 길이 줄이기"): 6 · 6 · 6 → 5 · 5 · 5, 시작 0 · 24 · 48 →
        // 0 · 20 · 40. 조명탄 간격도 24 → 20초(FlareConfig)로 함께 당겨, 물결마다 어둠 속에서 나와 5초 뒤 조명탄 아래 드러나는
        // 리듬은 그대로다(조명탄 5 · 25 · 45초). BALANCE.md 1-6 · 2-1c.
        public int[] expandedMainWaveCounts = { 7, 7, 8 };   // 2026-12-01 기록 비율(위) — 시작 시각은 조명탄 리듬 그대로
        // 2026-11-28 (사용자 지시 "지금은 조금 스토리에 몰입감이 없이 루즈한 경향이 있어서 좀 더 급박한 설계로 바꿈과 동시에 얼마나
        // 버텨야 하는지를 보여주고"): 0 · 30 · 60 → 0 · 24 · 48. 조명탄 간격(24초)과 같게 당겨, 물결 사이 소강이 6 · 12초 짧고
        // 다음 물결은 어둠 속에서 나와 5초 뒤 조명탄(29 · 53초) 아래 드러난다. BALANCE.md 2-1c.
        public float[] expandedMainWaveStarts = { 0f, 20f, 40f };
        public int[] expandedMainWaveSides = { 0, 1, -1 };
        [Tooltip("고지 탈환: 엄폐 지점마다 곁에 더 서는 수비병 수")] [Min(0)] public int hillExtraDefenders = 1;
        [Tooltip("동시에 플레이어를 겨누는 적의 최대 수. 나머지는 참호의 아군과 교전한다(플레이어 피해 없음)")]
        [Min(1)] public int aimAtPlayerMax = 2;
        [Tooltip("살아 있는 적이 이 수보다 많을 때만 아군 사격이 적을 쓰러뜨린다 (이 수는 플레이어의 몫)")]
        [Min(0)] public int allyFloorMain = 4;
        [Min(0)] public int allyFloorWest = 3;
        [Min(0)] public int allyFloorHill = 1;
        [Range(0f, 1f)] [Tooltip("아군의 한 발이 겨눈 적을 쓰러뜨릴 확률")] public float allyKillChance = 0.2f;
        [Tooltip("출현 지점에서 옆으로 흩어지는 거리 m · 이동 속도 차이 (줄지어 같은 걸음으로 오지 않게)")]
        public float spawnSpread = 5f;
        [Range(0f, 0.3f)] public float speedSpread = 0.1f;

        [Header("쓰러진 적 : 그 회차 동안 남는다")]
        // 2026-11-24 24 → 40: 밤의 결과가 새벽 고지 · 들판까지 보이게 (사용자 지시 "쌓이는 흔적"). 쓰러진 뒤 5초면 자세를 굳혀 애니메이터가 꺼지므로 가볍다. 실측: 29구에서 새벽 61.6fps(0구 67.4fps, 구당 약 0.05ms). 40을 넘기면 60fps 목표가 위험해 40으로 정했다(EnemyDensityTests 상한 40).
        [Tooltip("이 수를 넘으면 화면 밖 · 먼 것부터 치운다")] [Min(1)] public int maxBodies = 40;

        [Header("드러낸 플레이어 (2026-12-01, 사용자 지시 \"총알 한발도 안맞는것도 이상한데 행동에\", \"행동을 안하면 죽는다는 걸 몸으로\")")]
        [Tooltip("플레이어가 일어서 있으면 엄폐한 적은 다음 사격까지 이 시간(초)보다 오래 기다리지 않는다 (0.6~이 값 사이에 일어나 쏜다)")] public float exposedMaxWait = 1.6f;
        [Tooltip("일어선 플레이어를 쏠 때 명중률 배율 (숙이면 crouchedFactor 가 그대로)")] public float exposedAccuracyScale = 1.4f;

        [Header("전진하며 쏨 (2026-12-01): 엄폐물에 닿기 전에 다 쓰러져 주 공세 · 서쪽 공세 내내 적이 한 발도 쏘지 않았다(완주 봇 실측)")]
        [Tooltip("전진 중 멈춰 쏘는 간격 s (플레이어가 일어서 있으면 0.6 배)")] public float advanceFireMin = 3f;
        public float advanceFireMax = 6f;
        [Tooltip("이 거리(m) 안에 플레이어가 있을 때만 / 멈춰 서는 시간 s")] public float advanceFireRange = 90f;
        public float advanceHaltSeconds = 0.7f;
        [Tooltip("달리다 멈춰 쏜 한 발의 명중률 배율 (엄폐 사격 대비)")] public float advanceAccuracyScale = 0.6f;

        [Header("기관단총수 (2026-12-01, 사용자 지시 \"ppsh-41소리 만들면 그 총도 적군 몇명에게 들려줄 거\")")]
        // 1950년 인민군 보병 분대(9~10명)는 PPSh-41 기관단총수 2~3명과 소총수로 이뤄졌다 — 나오는 적 셋에 한 명꼴
        [Tooltip("나오는 적 이 수마다 한 명이 PPSh-41 을 든다 (0 이면 없음). 쏠 때 기관단총 연사 소리")] [Min(0)] public int smgEvery = 3;
        [Tooltip("화면 안의 몸은 이 거리보다 멀 때만 치운다 (m)")] public float bodyCullDistance = 55f;
        [Tooltip("쓰러진 뒤 이 시간이 지나면 자세를 굳혀 계산을 멈춘다 (초)")] public float bodySettleAfter = 5f;
    }
}
