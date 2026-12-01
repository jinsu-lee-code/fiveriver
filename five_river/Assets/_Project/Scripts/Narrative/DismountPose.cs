using UnityEngine;

namespace FiveRivers.Narrative
{
    // The jump down off the dawn truck's tailgate (2026-11-16): there is no dismount clip, so the crouch, the tuck in the
    // air and the squat on landing are laid over the animated pose here. The hips drop by Crouch, each leg is bent with
    // a two-bone solve so its foot stays where the animation put it (knees forward), Tuck draws the feet up toward the
    // body in the air, and Lean tips the spine forward over the knees. Presentation only; set by DawnTruckSequence.
    [DefaultExecutionOrder(130)]
    public sealed class DismountPose : MonoBehaviour
    {
        public float Crouch { get; set; } // 0..1, 1 = a deep squat
        public float Tuck { get; set; }   // 0..1, feet drawn up (in the air)
        public float Lean { get; set; }   // 0..1
        // 2026-12-01 (AA 검수 반려 "트럭 하차: 앉은 채로 공중을 이동"): 짐칸 끝에 걸터앉기. Sit 1 = 골반이 발 디딘 면(뿌리) 위
        // SitHeight, 뿌리 앞 SitForward 에 앉고, 두 다리는 허벅지를 앞으로 · 정강이를 아래로 내려뜨린다(무릎 약 90°).
        // Hands 1 = 두 손이 골반 옆 바닥(뿌리 높이)을 짚는다(팔꿈치는 뒤로). 뿌리를 움직이는 것은 DawnTruckSequence.
        public float Sit { get; set; }
        public float Hands { get; set; }
        public bool Dropping { get; set; }
        public const float SitHeight = .12f, SitForward = .10f, HandSide = .24f;
        // 애니메이션 그대로일 때 골반이 뿌리 위로 얼마나 높은가 (지난 프레임 값, m) — 내려올 때 골반을 중력으로 떨어뜨리는 계산에 쓴다
        public float StandHips { get; private set; } = .8f;
        const float MaxDrop = .46f, MaxTuck = .32f, MaxLean = 28f;

        Animator animator;
        Transform hips, spine, lUpper, lLower, lFoot, rUpper, rLower, rFoot, lArm, lFore, lHand, rArm, rFore, rHand;

        public void Configure(Animator actorAnimator)
        {
            animator = actorAnimator;
            if (animator == null || !animator.isHuman) { enabled = false; return; }
            hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            spine = animator.GetBoneTransform(HumanBodyBones.Spine);
            lUpper = animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
            lLower = animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
            lFoot = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
            rUpper = animator.GetBoneTransform(HumanBodyBones.RightUpperLeg);
            rLower = animator.GetBoneTransform(HumanBodyBones.RightLowerLeg);
            rFoot = animator.GetBoneTransform(HumanBodyBones.RightFoot);
            lArm = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            lFore = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
            lHand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
            rArm = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            rFore = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
            rHand = animator.GetBoneTransform(HumanBodyBones.RightHand);
            enabled = false;
        }

        void LateUpdate() => Apply();

        // public so an editor check can pose a sampled frame
        public void Apply()
        {
            if (hips == null) return;
            StandHips = hips.position.y - transform.position.y;
            if (Crouch <= 0f && Tuck <= 0f && Lean <= 0f && Sit <= 0f && Hands <= 0f) return;
            // the body's own facing from the hip joints (the model may be turned inside its prefab)
            var forward = Vector3.Cross(rUpper.position - lUpper.position, Vector3.up); forward.y = 0f; forward.Normalize();
            var right = Vector3.Cross(Vector3.up, forward);
            if (Sit > 0f || Hands > 0f) { ApplySit(forward, right); return; }
            // where the animation planted the feet, and how they are turned
            Vector3 lTarget = lFoot.position, rTarget = rFoot.position;
            Quaternion lRot = lFoot.rotation, rRot = rFoot.rotation;
            // in the air the feet come up under the body, the left a little ahead
            float tuck = Tuck * MaxTuck;
            lTarget += Vector3.up * tuck + forward * (Tuck * .10f);
            rTarget += Vector3.up * tuck * .85f - forward * (Tuck * .04f);
            hips.position -= Vector3.up * (Crouch * MaxDrop);
            // the hips go back as they go down, the chest comes over the knees
            hips.position -= forward * (Crouch * .10f);
            if (spine != null && Lean > 0f) spine.rotation = Quaternion.AngleAxis(Lean * MaxLean, right) * spine.rotation;
            Solve(lUpper, lLower, lFoot, lTarget, forward);
            Solve(rUpper, rLower, rFoot, rTarget, forward);
            lFoot.rotation = lRot; rFoot.rotation = rRot;
        }

        void ApplySit(Vector3 forward, Vector3 right)
        {
            float sit = Mathf.Clamp01(Sit);
            Vector3 lStand = lFoot.position, rStand = rFoot.position;
            Quaternion lRot = lFoot.rotation, rRot = rFoot.rotation;
            // 골반: 서 있는 자리에서 짐칸 끝 걸터앉은 자리로 (내려가며 조금 앞으로)
            var seat = transform.position + Vector3.up * SitHeight + forward * SitForward;
            hips.position = Vector3.Lerp(hips.position, seat, sit);
            // 상체: 앉을 때 무릎 위로 조금 숙인다 (Lean 은 따로 더한다)
            float lean = Lean * MaxLean + 12f * Mathf.Sin(sit * Mathf.PI);
            if (spine != null && lean > 0f) spine.rotation = Quaternion.AngleAxis(lean, right) * spine.rotation;
            // 다리: 엉덩이가 모서리에 거의 닿을 때까지(sit 0.6) 발은 짐칸 바닥에 둔다(쪼그려 앉음) — 받침 없이 두 발을 먼저 들면
            // 공중에 앉는 셈이다. 그다음 허벅지 앞으로, 정강이 아래로 모서리 너머로 내려뜨린다(모서리를 긁지 않게 조금 들며)
            // 떨어지는 동안(Dropping)은 다리가 sit 에 비례해 천천히 펴진다 — 0.6 문턱을 그대로 쓰면 공중에서 한꺼번에 펴졌다(재검수)
            float legs = Dropping ? sit : Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.6f, 1f, sit));
            float lift = .05f * Mathf.Sin(legs * Mathf.PI);
            Solve(lUpper, lLower, lFoot, Vector3.Lerp(lStand, Hang(lUpper, lLower, lFoot, forward, -.03f), legs) + Vector3.up * lift, forward);
            Solve(rUpper, rLower, rFoot, Vector3.Lerp(rStand, Hang(rUpper, rLower, rFoot, forward, .03f), legs) + Vector3.up * lift, forward);
            lFoot.rotation = lRot; rFoot.rotation = rRot;
            // 손: 골반 옆 짐칸 바닥을 짚는다 (팔꿈치는 뒤 · 바깥)
            float hands = Mathf.Clamp01(Hands);
            if (hands > 0f)
            {
                var floor = transform.position + Vector3.up * .03f - forward * .02f;
                if (lHand != null) { var from = lHand.position; Solve(lArm, lFore, lHand, Vector3.Lerp(from, floor - right * HandSide, hands), -forward - right * .4f); }
                if (rHand != null) { var from = rHand.position; Solve(rArm, rFore, rHand, Vector3.Lerp(from, floor + right * HandSide, hands), -forward + right * .4f); }
            }
        }

        // 걸터앉아 내려뜨린 발 자리: 엉덩관절에서 허벅지 길이만큼 앞, 거기서 정강이 길이만큼 아래 (side: 발을 조금 벌림)
        static Vector3 Hang(Transform hip, Transform knee, Transform foot, Vector3 forward, float side)
        {
            float thigh = Vector3.Distance(hip.position, knee.position), shin = Vector3.Distance(knee.position, foot.position);
            var right = Vector3.Cross(Vector3.up, forward);
            return hip.position + forward * (thigh * .92f) + right * side - Vector3.up * (shin * .97f);
        }

        // two-bone solve with the knee bending toward 'pole'
        static void Solve(Transform a, Transform b, Transform c, Vector3 target, Vector3 pole)
        {
            if (a == null || b == null || c == null) return;
            float ab = Vector3.Distance(a.position, b.position), bc = Vector3.Distance(b.position, c.position);
            Vector3 toTarget = target - a.position;
            float d = Mathf.Clamp(toTarget.magnitude, Mathf.Abs(ab - bc) + 1e-3f, ab + bc - 1e-3f);
            Vector3 dir = toTarget.normalized;
            // the knee: in the plane of the leg and the pole, at the law-of-cosines angle from the hip
            Vector3 bendAxis = Vector3.Cross(dir, pole).normalized;
            if (bendAxis.sqrMagnitude < 1e-6f) bendAxis = Vector3.Cross(dir, Vector3.forward).normalized;
            float cosA = Mathf.Clamp((ab * ab + d * d - bc * bc) / (2f * ab * d), -1f, 1f);
            float angleA = Mathf.Acos(cosA) * Mathf.Rad2Deg;
            Vector3 kneeDir = Quaternion.AngleAxis(angleA, bendAxis) * dir; // bendAxis = dir x pole, so + turns toward the pole
            Vector3 knee = a.position + kneeDir * ab;
            // rotate the thigh so the knee goes there, then the shin so the foot reaches the target
            a.rotation = Quaternion.FromToRotation(b.position - a.position, knee - a.position) * a.rotation;
            b.rotation = Quaternion.FromToRotation(c.position - b.position, target - b.position) * b.rotation;
        }
    }
}
