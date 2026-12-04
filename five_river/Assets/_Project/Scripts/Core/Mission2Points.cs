using UnityEngine;

namespace FiveRivers.Core
{
    // 2026-12-02 임무 2 「북으로」 지역 (같은 씬, 다부동에서 멀리 떨어진 x+4000). Editor/Mission2MapBuilder 가 채운다.
    // 구간 차례(FlowSections.Mission2Index): 가산 · 길 · 임진강 · 전차 · 지뢰 · 비행장 · 평양 · 결말
    public sealed class Mission2Points : MonoBehaviour
    {
        public Terrain terrain;          // 임무 2 동안만 켠다 — Terrain.activeTerrain 을 쓰는 코드가 이 지형을 보게
        public Terrain homeTerrain;      // 다부동 지형 — 임무 2 동안 끈다
        public Transform[] starts = new Transform[9];   // 구간별 플레이어 시작 · 체크포인트 (8 = 인천, enum 값 순서)
        public Transform[] goals = new Transform[9];    // 구간별 도착 목표 (없으면 null)
        [Header("인천 (2026-12-02, 국군 해병 신병 시점)")]
        public Transform incheonBoat;       // 상륙정 (그레이박스) — 플레이어를 태우고 방파제까지 간다
        public Transform incheonRamp;       // 상륙정 앞 램프 (도착하면 내린다)
        public Transform incheonBoatStart;  // 상륙정 처음 자리
        public Transform incheonBoatEnd;    // 방파제 앞에 닿는 자리
        public Transform[] ladderBottoms, ladderTops;   // 방파제 사다리 (아래 · 위 짝)
        public Transform[] incheonCovers;   // 방파제 뒤 진지
        public Transform[] incheonShore;    // 함포 사격이 떨어지는 해안 쪽 자리
        public Transform[] gasanCovers, imjinCovers, airfieldCovers;
        public Transform[] prisoners;    // 다부동 너머: 투항병 자리
        public Transform usTank;         // 미 전차 (그레이박스)
        public Transform[] armorRoute;   // 미 전차가 가는 길
        public Transform enemyTank;      // 굽은 길의 적 전차 (그레이박스, 처음엔 숨김)
        public Transform[] mineLane;     // 안전한 길 가운데 점들 (포로가 가리킨 표시)
        public float mineLaneHalfWidth = 1.6f;
        public Transform guidePrisoner;  // 길을 가리키는 포로 (그레이박스)
        public BoxCollider imjinWater;   // 강물 영역 (트리거, 안에서 느리게 걷는다)
        public Transform bridgeSmoke;    // 멀리 대동교 쪽 연기
        public Transform bell;           // 평양 교회 종

        public Transform StartOf(FlowSection s) => At(starts, s);
        public Transform GoalOf(FlowSection s) => At(goals, s);
        static Transform At(Transform[] list, FlowSection s)
        {
            int i = s.Mission2Index();
            return list != null && i >= 0 && i < list.Length ? list[i] : null;
        }
    }
}
