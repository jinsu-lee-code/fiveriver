using UnityEngine;

namespace FiveRivers.Data
{
    public sealed partial class GameText
    {
        // 2026-11-28 (사용자 지시 "지금은 조금 스토리에 몰입감이 없이 루즈한 경향이 있어서 좀 더 급박한 설계로 바꿈과 동시에
        // 얼마나 버텨야 하는지를 보여주고"): 목표 바로 아래 남은 시간 · 남은 공세 줄(UI/HoldTimerDisplay).
        // 시간은 진행 규칙이 실제로 다음 구간으로 넘기는 시각, 공세는 출현 계획의 남은 몫이다. {시간}은 "1:32" 꼴.
        [Header("남은 시간 · 남은 공세 (HoldTimerDisplay)")]
        [Tooltip("정찰: {0} = 정찰 상한까지 (넘으면 남은 정찰병이 주 공세에 합류)")]
        public string holdScout = "늦어도 {0} 뒤 적 주 공세";
        [Tooltip("주 공세 이름: {0} = 지금 물결, {1} = 물결 수")]
        public string holdMainWaves = "적 공세 {0}/{1}";
        public string holdMainName = "적 공세";
        public string holdWestName = "서쪽 공세";
        [Tooltip("{0} = 공세 이름, {1} = 구간 상한까지 (넘으면 적이 물러간다)")]
        public string holdFight = "{0} · 격퇴하거나 {1} 버텨라";
        [Tooltip("{0} = 공세 이름, {1} = 다음 물결이 나오기까지")]
        public string holdNextWave = "{0} · 다음 물결 {1}";
        [Tooltip("재정비: {0} = 재정비 상한까지 (넘으면 서쪽 공세가 시작된다)")]
        public string holdRegroup = "늦어도 {0} 뒤 적 재공세";
        [Tooltip("전차: {0} = 옆면 명중, {1} = 멈추는 데 드는 명중, {2} = 이번 시도의 남은 시간 (넘으면 다시 시도)")]
        public string holdTank = "전차 옆면 명중 {0}/{1} · 남은 시간 {2}";
    }
}
