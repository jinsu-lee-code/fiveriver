using UnityEngine;

namespace FiveRivers.Combat
{
    // 2026-12-01 (12-01 인물 동작 검수 "미뤄도 됨": 서 있기로 멈출 때 잠깐 미끄러짐 — 아군 · 박용팔 · 오프닝 분대원).
    // 걷기 · 달리기에서 서 있기로 섞는 동안(0.25~0.3초) 몸은 그 자리에 딱 섰는데(속도 0) 걸음 클립은 아직 화면에 남아
    // 디딘 발이 뒤로 끌렸고, 재생 빠르기도 그 순간 1로 돌아가 남은 걸음이 갑자기 빨라졌다.
    // 디딘 발이 땅에 머무는 조건: 몸 속도 = (화면에 남은 걸음의 비중) × (그 걸음 클립의 디딘 발 속도) × (재생 빠르기).
    // 섞기 동안 몸을 이만큼 계속 밀고(비중이 0 이 되면 멈춤), 재생 빠르기는 섞기가 끝날 때까지 그대로 둔다.
    // 순수 계산 (테스트 StopGlideTests). 엔진 쪽은 HillAllies · ApproachDirector.
    public static class StopGlide
    {
        // 섞기가 끝나지 않고 다른 연출에 끊겨도 몸이 계속 미끄러지지 않게, 미끄러짐을 이 시간(초) 뒤에는 무조건 끝낸다
        public const float MostSeconds = 0.8f;

        // 걸음이 서서히 빠지는 동안 몸이 갈 속도 (m/s). gaitWeight: 화면에 남은 걸음 비중(0~1),
        // clipFootSpeed: 그 걸음의 1배속 디딘 발 속도(m/s, 몸 크기 반영), playbackRate: animator.speed
        public static float BodySpeed(float gaitWeight, float clipFootSpeed, float playbackRate)
            => Mathf.Clamp01(gaitWeight) * Mathf.Max(0f, clipFootSpeed) * Mathf.Max(0f, playbackRate);

        // 화면에 남은 걸음 비중: 애니메이터의 지금 상태 · 다음 상태가 걸음인지와 섞기 진행(0~1)으로.
        // Unity 의 상태 섞기는 진행에 비례(선형)한다.
        public static float GaitWeight(bool currentIsGait, bool inTransition, bool nextIsGait, float normalizedTime)
        {
            if (!inTransition) return currentIsGait ? 1f : 0f;
            float t = Mathf.Clamp01(normalizedTime);
            return currentIsGait ? (nextIsGait ? 1f : 1f - t) : nextIsGait ? t : 0f;
        }

        // 다 섰을 때까지 몸이 더 가는 거리 (m): speed 에서 섞기 fadeSeconds(애니메이터 시간) 동안 선형으로 0 까지.
        // 애니메이터 시간은 재생 빠르기만큼 빨리 흐르므로 실제 섞기 시간은 fadeSeconds ÷ playbackRate.
        public static float Distance(float speed, float fadeSeconds, float playbackRate)
            => Mathf.Max(0f, speed) * Mathf.Max(0f, fadeSeconds) / Mathf.Max(0.01f, playbackRate) * 0.5f;
    }
}
