using System;
using UnityEngine;

namespace FiveRivers.Core
{
    // 2026-11-29 (사용자 지시 "5분판으로 따로 하나 만들고 그걸 영상하고 소개할 걸로 하나 빌드해"): 5분 시연판 스위치와 구간 상한.
    // 처음 해 본 사람들이 5분 안에 전차까지 가지 못했다(사람 속도로 전차는 5~6분째). 시연판은 일반판(확장 흐름) 그대로에서
    //  - 조작 학습 · 정찰 · 주 공세 · 재정비 · 서쪽 공세를 짧게 자르고
    //  - 서쪽 공세 다음 정적(재정비와 정적) 구간을 건너뛰어 바로 전차로 간다.
    // 전체판(약 10분)은 그대로다. 수치는 BALANCE.md 1-7.
    // 켜는 법: 시연판 빌드(FiveRivers/Build/Windows Demo 5min, 빌드 정의 FIVERIVERS_DEMO5) · 실행 인자 -fiverivers-demo5 ·
    // 에디터 메뉴 FiveRivers/Demo 5min/Play As Demo (이 에디터 세션 동안).
    public static class DemoCut
    {
        public const string Argument = "-fiverivers-demo5";
        public const string EditorKey = "FiveRivers.Demo5";

        // 회차 시작 전에 정해진다. DemoFlow 는 매번 이 값을 읽는다(테스트에서 바꿀 수 있게).
        public static bool Active { get; set; }

        // ---- 구간 상한 (초) ----
        public static float TutorialCap = 20f;   // 분대장 대사 + 조작 안내만 보고 정찰로 (일반판 105초)
        public static float ScoutCap = 25f;      // 일반판 45초
        public static float AssaultCap = 60f;    // 일반판 90초 (물결 0 · 20 · 40초는 그대로 다 나온다)
        public static float RegroupCap = 35f;    // 일반판 60초 (최만수의 편지 장면은 남긴다)
        public static float WestAssaultCap = 45f; // 일반판 60초 (최만수 전사 30초 + 장면이 끝날 시간)

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Boot() => Active = Detect(System.Environment.GetCommandLineArgs());

        public static bool Detect(string[] args)
        {
#if FIVERIVERS_DEMO5
            return true;
#else
            if (args != null)
                foreach (var a in args)
                    if (string.Equals(a, Argument, StringComparison.OrdinalIgnoreCase)) return true;
#if UNITY_EDITOR
            return UnityEditor.SessionState.GetBool(EditorKey, false);
#else
            return false;
#endif
#endif
        }
    }
}
