using UnityEngine;

namespace FiveRivers.Data
{
    // 회차 진행 시간 값. BALANCE.md 1-1 · 1-3번과 1:1. 값은 FlowConfig.asset에만 둔다.
    [CreateAssetMenu(fileName = "FlowConfig", menuName = "FiveRivers/Flow Config")]
    public sealed class FlowConfig : ScriptableObject
    {
        [Tooltip("기존 9분 시연 전용 진행 규칙을 사용합니다.")]
        public bool legacyExhibitMode;

        [Header("구간 상한 (초) : BALANCE 1-1")]
        public float s1Cap;
        public float s2Cap;
        public float s3Cap;
        public float s4Min;
        public float s4Max;
        public float s5Cap;
        public float dawnDuration;
        public float resultDuration;

        [Header("기준 길이 (초) : BALANCE 1-1, 디버그 구간 바로가기의 기준 시각")]
        public float s1Base;
        public float s2Base;
        public float s3Base;
        public float s4Base;
        public float s5Base;

        [Header("전체 상한 · 강제 전환 (회차 시각, 초) : BALANCE 1-3")]
        public float forceTankAt;
        public float forcedSilence;
        public float tankEntryDeadline;
        public float forceEndingAt;
        public float allySupportDuration;
        public float hardCap;

        [Header("확장 흐름 안전 상한 (초) : 장면 사건이 오지 않아도 결말까지 가도록. 정상 플레이보다 넉넉하게")]
        public float regroupCap;
        public float westAssaultCap;
        public float dawnCap;
        public float hillAssaultCap;
        public float resultCap;
        [Tooltip("임무 2 구간 하나의 안전 상한(초). 행동으로 끝나지 않을 때만 다음 구간으로 (2026-12-02)")]
        public float mission2SectionCap = 900f;

        // 2026-11-29 (사용자 지시 "방어구간 줄이고 … 스토리 몰입 위해 방어전 길이 줄이기"): 일반판 정찰 · 주 공세 상한.
        // s2Cap · s3Cap 은 전시판 검산(BALANCE 1-2 T1~T7)이 함께 쓰므로 그대로 두고, 일반판만 이 값을 쓴다. 0 이하면 s2Cap · s3Cap.
        [Header("일반판 정찰 · 주 공세 상한 (초) : BALANCE 1-6")]
        // 2026-11-30 전체판 오프닝(보충병과 참호로 올라오기, 약 1분)이 조작 학습 구간 안에 들어가 상한을 늘린다. 0 이하면 s1Cap.
        public float expandedTutorialCap = 210f;
        // 2026-11-30 전체판 정적 끝의 참호 안 침투와 박격포 · 부상병이 정적 구간 안에 들어가 상한을 늘린다. 0 이하면 s4Max.
        public float expandedSilenceMax = 260f; // 침투(최대 75초) + 박격포 · 부상병(약 1분)
        public float expandedScoutCap = 45f;
        public float expandedAssaultCap = 90f;
    }
}
