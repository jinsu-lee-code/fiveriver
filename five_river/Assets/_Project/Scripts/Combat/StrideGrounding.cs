using UnityEngine;

namespace FiveRivers.Combat
{
    // The riflemen's moving clips (Run_Rifle, CrouchRun_Rifle) carry the hips higher than their legs reach on these
    // rigs: measured 2026-11-17 frame by frame, the foot on the ground stayed 6-12 cm above the trench floor for the
    // whole run (toe joint 0.11-0.17 m up against 0.05 m standing), so the men ran on air. While he is moving, the
    // lowest point either toe reaches in a stride is followed, and the hips are set down (or lifted, on a rising
    // slope where the leading foot went under the ground) by the difference to the height the toe has when he
    // stands. Vertical only: stride length and foot speed are untouched. Runs before AllyCombatant.LateUpdate so
    // the rifle follows the lowered hands. Presentation only.
    [DefaultExecutionOrder(-60)]
    public sealed class StrideGrounding : MonoBehaviour
    {
        // seconds of running looked at (a stride of either foot is 0.35 s), how fast the offset moves (m/s), its limits
        // (the first look after he steps off is shorter, so he is not left in the air for his first strides)
        const float Window = 0.42f, FirstWindow = 0.24f, Rate = 0.8f, MaxDown = 0.22f, MaxUp = 0.10f;
        const float RestLow = 0.03f, RestHigh = 0.07f;
        // Coming up out of the trench (0.9 m in 0.8 s) the window still held what the ramp had taught (lift him: the
        // leading toe went into the rising ground), and on the level he ran 15-20 cm over the field for half a second
        // with his knees up (filmed 2026-11-17 evening). When the body's height has been changing faster than
        // SlopeRate and then runs level for LevelAfter, the window starts afresh (short), from the offset last
        // learned on level ground.
        const float SlopeRate = 0.3f, LevelAfter = 0.08f;
        // 2026-12-01 (12-01 동작 검수 "미뤄도 됨": 아군이 참호를 넘을 때 두 발 뜸 — 11-30 신체 점검 Temp/body_audit.txt, 고지 돌격
        // 출발 참호 출구에서 Ally_2 47 cm · Ally_3 36 cm · 박용팔 38 cm, 셋이 0.4초 간격으로 차례로): 위의 창(Window)은 0.42초마다 한 번
        // 배운 값을 0.8 m/s 로, 아래로는 MaxDown(0.22 m)까지만 따라가 몸 높이가 짧은 사이에 크게 바뀌는 참호 출구 비탈 · 둔덕에서는
        // 두 발이 다 공중에 떠 있는 채 남았다. 이제 매 프레임, 낮은 쪽 발끝도 쉴 때 높이(rest)보다 FloatAllow 넘게 떠 있으면 그 넘은
        // 만큼을 그 자리에서 내린다(CatchMost 까지). FloatAllow 는 달리기의 두 발 뜬 순간(디딘 발 위로 몇 cm)을 지우지 않을 만큼.
        // 반대로 이렇게 내려 둔 몸 때문에 낮은 쪽 발끝이 SinkAllow 넘게 묻히면 그만큼 바로 올린다(0 보다 위로는 안 올림 — 오르막에서
        // 앞발이 땅에 들어가는 것은 원래대로 창이 다룬다).
        public const float FloatAllow = 0.10f, CatchMost = 0.5f, SinkAllow = 0.04f;

        // 이번 프레임 몸 내림값: 창이 따라간 offset 에, 두 발이 다 뜬 만큼 · 내려서 묻힌 만큼을 바로 고친 값 (순수 계산, StrideGroundingTests).
        // lowestGap: 애니메이션 그대로(내리기 전) 낮은 쪽 발끝의 땅 위 높이, rest: 서 있을 때 발끝 높이.
        public static float CatchFloat(float offset, float lowestGap, float rest)
        {
            float over = lowestGap + offset - rest - FloatAllow;
            if (over > 0f) return Mathf.Max(offset - over, -CatchMost);
            float under = rest - SinkAllow - (lowestGap + offset);
            if (under > 0f && offset < 0f) return Mathf.Min(offset + under, 0f);
            return offset;
        }

        // Set by whoever moves him (HillAllies): true while he is stepping.
        public bool Active { get; set; }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public float Offset => offset;
#endif

        Transform body, hips, leftToes, rightToes;
        float rest = 0.05f, offset, target, learned, windowLow = float.MaxValue, windowTime, window = FirstWindow;
        bool hasLearned, wasActive;
        float lastBodyY, levelTime, levelLearned;
        bool onSlope, hasLevel, caught;   // caught: 이번 창 안에서 두 발 뜸을 바로 내린 적이 있다 (그러면 창도 MaxDown 보다 깊이 배운다)
        Vector3 written;
        bool wrote;

        public static StrideGrounding Attach(Animator animator, Transform bodyRoot)
        {
            if (animator == null || !animator.isHuman) return null;
            var stride = animator.GetComponent<StrideGrounding>();
            if (stride == null) stride = animator.gameObject.AddComponent<StrideGrounding>();
            stride.body = bodyRoot;
            stride.hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            stride.leftToes = animator.GetBoneTransform(HumanBodyBones.LeftToes);
            stride.rightToes = animator.GetBoneTransform(HumanBodyBones.RightToes);
            if (stride.leftToes == null) stride.leftToes = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
            if (stride.rightToes == null) stride.rightToes = animator.GetBoneTransform(HumanBodyBones.RightFoot);
            if (stride.hips == null || stride.leftToes == null || stride.rightToes == null) { stride.enabled = false; return stride; }
            // how high the toe joint sits when the foot is on the ground: he is standing or kneeling at his post now
            float low = Mathf.Min(stride.Gap(stride.leftToes.position), stride.Gap(stride.rightToes.position));
            stride.rest = Mathf.Clamp(low, RestLow, RestHigh);
            stride.enabled = true;
            return stride;
        }

        void LateUpdate()
        {
            if (hips == null || body == null) return;
            // The animator did not pose him this frame (culled, paused): the bones still hold what was written last
            // frame, so writing again would add up.
            if (wrote && hips.localPosition == written) return;
            wrote = false;
            float lowNow = float.NaN;
            if (Active)
            {
                if (!wasActive)
                {
                    windowLow = float.MaxValue; windowTime = 0f; window = FirstWindow; target = hasLearned ? Mathf.Max(learned, -MaxDown) : 0f;   // 두 발 뜸으로 깊이 배운 값은 다음 출발에 그대로 쓰지 않는다
                    lastBodyY = body.position.y; onSlope = false; levelTime = 0f; caught = false;
                }
                float climb = Time.deltaTime > 0f ? Mathf.Abs(body.position.y - lastBodyY) / Time.deltaTime : 0f;
                lastBodyY = body.position.y;
                if (climb > SlopeRate) { onSlope = true; levelTime = 0f; }
                else if (onSlope && (levelTime += Time.deltaTime) >= LevelAfter)
                {
                    onSlope = false;
                    windowLow = float.MaxValue; windowTime = 0f; window = FirstWindow;
                    target = learned = hasLevel ? Mathf.Max(levelLearned, -MaxDown) : 0f;
                }
                lowNow = Mathf.Min(Gap(leftToes.position), Gap(rightToes.position));
                windowLow = Mathf.Min(windowLow, lowNow);
                windowTime += Time.deltaTime;
                if (windowTime >= window)
                {
                    window = Window;
                    target = learned = Mathf.Clamp(rest - windowLow, caught ? -CatchMost : -MaxDown, MaxUp);
                    hasLearned = true;
                    if (!onSlope) { levelLearned = learned; hasLevel = true; }
                    windowLow = float.MaxValue;
                    windowTime = 0f;
                    caught = false;
                }
            }
            else target = 0f;
            wasActive = Active;
            offset = Mathf.MoveTowards(offset, target, Rate * Time.deltaTime);
            if (!float.IsNaN(lowNow))
            {
                float fixedOffset = CatchFloat(offset, lowNow, rest);
                if (fixedOffset < offset) caught = true;
                offset = fixedOffset;
            }
            if (Mathf.Abs(offset) < 0.0005f) return;
            hips.position += Vector3.up * offset;
            written = hips.localPosition;
            wrote = true;
        }

        static readonly RaycastHit[] hits = new RaycastHit[8];

        // Height of a point over the ground he stands on: of the surfaces under it, the one nearest his own feet
        // (a sandbag wall or a truck beside him is not the ground).
        float Gap(Vector3 p)
        {
            int n = Physics.RaycastNonAlloc(p + Vector3.up * 0.7f, Vector3.down, hits, 2.2f, FiveRivers.Core.WorldQuery.Solid, QueryTriggerInteraction.Ignore);
            float best = body.position.y, bestGap = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                var c = hits[i].collider;
                if (c.transform.IsChildOf(body) || c.attachedRigidbody != null || c.GetComponentInParent<CharacterController>() != null
                    || c.GetComponentInParent<AllyCombatant>() != null || c.GetComponentInParent<EnemyAgent>() != null) continue;
                float gap = Mathf.Abs(hits[i].point.y - body.position.y);
                if (gap < bestGap) { bestGap = gap; best = hits[i].point.y; }
            }
            return p.y - best;
        }
    }
}
