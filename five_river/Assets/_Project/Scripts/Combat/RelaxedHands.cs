using System.Collections.Generic;
using UnityEngine;

namespace FiveRivers.Combat
{
    // 2026-12-01 (12-01 동작 검수 "미뤄도 됨": 정규군이 서 있을 때 먼 쪽 손이 빈 주먹). 오프닝 분대원은 소총을 등에 메어(ApproachDirector
    // .SlingRifle) 두 손이 비었는데, 서 있기 클립(A_ROK_Idle_Stand)은 손가락을 소총 쥔 모양 그대로 말아 쥐고 있어 빈손이 허공에서
    // 주먹을 쥐었다. 서 있기가 화면에 있는 만큼, 손가락 마디마다 클립의 굽힘 가운데 Share 만 남겨(아바타의 편 손 → 클립 굽힘 사이)
    // 반쯤 편, 힘 뺀 손으로 둔다. 굽히는 방향은 클립 그대로라 손등 쪽으로 꺾이는 일은 없다. 걷는 동안(행군 클립)은 손대지 않는다.
    // Share 0.4 · ThumbShare 0.6: 사람이 팔을 늘어뜨리고 힘을 뺐을 때 손가락 마디가 대략 주먹의 1/3~1/2 만큼 굽는다는 데서 잡은 첫 값
    // (Unity 에서 가까이 보고 고친다). 순수 계산 Relax 는 RelaxedHandsTests.
    [DefaultExecutionOrder(140)]   // 애니메이터 평가 뒤 · 발 맞춤(AlliedTerrainFootPlacement, 130) 뒤
    public sealed class RelaxedHands : MonoBehaviour
    {
        public static float Share = 0.4f, ThumbShare = 0.6f;
        static readonly int IdleStandState = Animator.StringToHash("Idle_Stand");

        Animator animator;
        readonly List<Transform> joints = new List<Transform>();
        readonly List<Quaternion> rests = new List<Quaternion>();
        readonly List<float> shares = new List<float>();
        Quaternion written;
        bool wrote;
        // 2026-12-01 (화면 확인 B2_squad2_full_front): 서 있기 클립은 소총을 두 손으로 든 자세라, 소총을 등에 멘 분대원은 두 손이 배 앞
        // 벨트 위에 떠 있었다. hangArms 로 켜면 새벽 고지의 소총 멘 아군과 같은 자세(AllyRiflePose.ApplySlungArms: 두 팔을 몸 옆으로
        // 내리고 힘 뺀 손)를 서 있기 비중만큼 섞는다 — 걷기(행군)와 섞이는 동안 튀지 않게 클립 자세에서 비중대로 넘어간다.
        AllyRiflePose slung;
        readonly List<Transform> blended = new List<Transform>();
        Quaternion[] clipPose = new Quaternion[0];

        // 클립 자세(clip)에서 내린 팔 자세(hung)로, 서 있기 비중만큼 (순수 계산, RelaxedHandsTests)
        public static Quaternion Hang(Quaternion clip, Quaternion hung, float standWeight)
        {
            float w = Mathf.Clamp01(standWeight);
            return Quaternion.Slerp(clip, hung, w * w * (3f - 2f * w));
        }

public static RelaxedHands On(Animator animator, bool hangArms = false)
        {
            if (animator == null || !animator.isHuman || animator.avatar == null) return null;
            var hands = animator.GetComponent<RelaxedHands>();
            if (hands == null) hands = animator.gameObject.AddComponent<RelaxedHands>();
            hands.Bind(animator, hangArms);
            return hands;
        }

void Bind(Animator a, bool hangArms)
        {
            animator = a;
            joints.Clear(); rests.Clear(); shares.Clear();
            var rest = new Dictionary<Transform, Quaternion>();
            var skeleton = a.avatar.humanDescription.skeleton;
            foreach (bool left in new[] { true, false })
            {
                foreach (var chain in AllyRiflePose.Fingers(a, left)) Add(chain, skeleton, rest, Share);
                Add(AllyRiflePose.Thumb(a, left), skeleton, rest, ThumbShare);
            }
            wrote = false;
            slung = null; blended.Clear();
            if (!hangArms || joints.Count == 0) return;
            foreach (var bone in new[] { HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand })
            {
                var t = a.GetBoneTransform(bone);
                if (t == null) { blended.Clear(); return; }
                blended.Add(t);
            }
            blended.AddRange(joints);
            clipPose = new Quaternion[blended.Count];
            slung = new AllyRiflePose(a, a.transform, null);
        }

        void Add(Transform[] chain, SkeletonBone[] skeleton, Dictionary<Transform, Quaternion> rest, float share)
        {
            AllyRiflePose.CacheRest(chain, skeleton, rest);
            foreach (var bone in chain)
            {
                if (bone == null) continue;
                joints.Add(bone); rests.Add(rest[bone]); shares.Add(share);
            }
        }

        // 클립 굽힘(animated) 가운데 share 만 남긴 손(편 손 rest 쪽으로), weight 만큼 섞는다 (0: 클립 그대로)
        public static Quaternion Relax(Quaternion rest, Quaternion animated, float share, float weight)
            => Quaternion.Slerp(animated, Quaternion.Slerp(rest, animated, Mathf.Clamp01(share)), Mathf.Clamp01(weight));

        void LateUpdate()
        {
            if (animator == null || !animator.isActiveAndEnabled || joints.Count == 0) return;
            // 애니메이터가 이번 프레임 뼈를 쓰지 않았으면(화면 밖 등) 지난 프레임에 쓴 값이 남아 있다: 두 번 펴지 않는다
            if (wrote && joints[0].localRotation == written) return;
            wrote = false;
            bool inTransition = animator.IsInTransition(0);
            float weight = StopGlide.GaitWeight(animator.GetCurrentAnimatorStateInfo(0).shortNameHash == IdleStandState, inTransition,
                inTransition && animator.GetNextAnimatorStateInfo(0).shortNameHash == IdleStandState,
                inTransition ? animator.GetAnimatorTransitionInfo(0).normalizedTime : 0f);   // 서 있기가 화면에 있는 비중
            if (weight <= 0f) return;
            if (slung != null)
            {
                // 클립 자세를 적어 두고 → 팔을 내린 자세(손가락도 반쯤 편다)를 쓴 뒤 → 뼈마다 서 있기 비중만큼만 넘긴다
                for (int i = 0; i < blended.Count; i++) clipPose[i] = blended[i].localRotation;
                slung.ApplySlungArms();
                if (weight < 1f)
                    for (int i = 0; i < blended.Count; i++) blended[i].localRotation = Hang(clipPose[i], blended[i].localRotation, weight);
            }
            else
                for (int i = 0; i < joints.Count; i++)
                    joints[i].localRotation = Relax(rests[i], joints[i].localRotation, shares[i], weight);
            written = joints[0].localRotation;
            wrote = true;
        }
    }
}
