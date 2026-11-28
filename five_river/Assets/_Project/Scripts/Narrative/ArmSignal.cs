using System.Collections.Generic;
using FiveRivers.Combat;
using UnityEngine;

namespace FiveRivers.Narrative
{
    // 2026-11-29 (사용자 지시 "손짓 애니메이션도 만들어서 넣어" · "글이나 대사 없어도 이해가 되는 부분으로 구성해"):
    // 국군이 당시 쓰던 미군 교범(FM 7-10 Rifle Company, 1949년 10월판, 부록 III)의 수신호를 왼팔로 한다.
    // 소총은 오른손에 그대로 둔다(실제 병사가 그렇게 한다).
    //  JoinMe    "이리 와": 팔을 상대 쪽으로 수평으로 뻗고 손바닥을 위로, 팔뚝과 손을 자기 쪽으로 세 번 까딱인다.
    //  Direction "저쪽": 손을 머리 위로 끝까지 올리고(손바닥이 그 방향) 그 방향으로 수평이 될 때까지 내린다. 두 번.
    //  Down      "엎드려": 몸 평면에서 팔을 옆으로 45도 위로 뻗었다가 옆구리까지 내리기를 세 번.
    //  Welcome   보충병 맞이(교범에 없음, JoinMe 응용): 팔을 높이 들어 자기 쪽으로 세 번 부른다.
    //  Hail      맞이에 답하는 손(교범에 없음): 손을 머리 위로 들어 보인다.
    // ENEMY IN SIGHT(소총을 두 손으로 머리 위에)은 소총과 두 팔 자세를 함께 바꿔야 해서 넣지 않았다.
    public enum ArmSignalKind { JoinMe, Direction, Down, Welcome, Hail }

    // 왼팔의 한 자세. 방향은 신호 기준 틀(+Z 신호 방향, +X 오른쪽, +Y 위)의 단위 벡터, 각도는 도.
    public struct ArmPose
    {
        public Vector3 upper;      // 어깨에서 팔꿈치로
        public Vector3 bend;       // 팔꿈치 안쪽이 향하는 쪽(팔뚝이 굽는 방향)
        public float elbow;        // 팔꿈치 굽힘 (0 = 편 팔)
        public float supination;   // 팔뚝 돌림: + 손바닥이 팔꿈치 안쪽을 향함(뒤침), - 엎침
        public float wrist;        // 손목: + 손바닥 쪽으로 굽힘, - 젖힘

        public ArmPose(Vector3 upper, Vector3 bend, float elbow, float supination, float wrist)
        {
            this.upper = upper.normalized; this.bend = bend.normalized;
            this.elbow = elbow; this.supination = supination; this.wrist = wrist;
        }
    }

    public struct ArmKey
    {
        public float time;
        public ArmPose pose;
        public ArmKey(float time, ArmPose pose) { this.time = time; this.pose = pose; }
    }

    // 가슴 기준 틀에서 푼 팔의 축들 (모두 단위 벡터)
    public struct ArmAxes
    {
        public Vector3 upper, hinge;      // 위팔 방향, 팔꿈치 경첩 축
        public Vector3 fore, foreUp;      // 팔뚝 방향, 팔뚝 뼈가 맡는 손바닥 방향
        public Vector3 finger, palm;      // 손가락 방향, 손바닥이 향하는 쪽
    }

    // 순수 계산: 키프레임 보간과 관절 제한 (EditMode 테스트 ArmSignalTests)
    public static class ArmSignalMath
    {
        // 사람 팔의 범위(도). 팔꿈치 0~145, 팔뚝 엎침 75 · 뒤침 85, 손목 젖힘 60 · 굽힘 70.
        public const float ElbowMost = 145f, PronationMost = 75f, SupinationMost = 85f, WristBackMost = 60f, WristFlexMost = 70f;
        // 시작과 끝에 원래 애니메이션과 섞는 시간(초)
        public const float BlendIn = 0.3f, BlendOut = 0.3f;
        // 왼팔이 닿는 방향(가슴 정면 기준, + 오른쪽): 가슴을 가로질러 30도까지, 왼쪽 뒤로 120도까지.
        // 오른쪽 뒤(110도 넘게)는 가슴을 가로지르지 않고 왼쪽 뒤로 가리킨다.
        public const float YawAcross = 30f, YawOut = 120f, YawBehind = 110f;
        // 팔을 높이 들 때 위팔이 머리(귀)를 뚫지 않게: 어깨에서 바깥으로 이만큼은 벌린다
        public const float HeadClear = 0.12f, AcrossMost = 0.6f;
        // 팔뚝 돌림 가운데 팔뚝 뼈가 맡는 몫(나머지는 손목)
        public const float ForearmShare = 0.7f;

        static readonly ArmKey[][] clips = new ArmKey[5][];
        static readonly float[] beats = new float[5];
        static readonly int[] repeats = new int[5];

        static ArmSignalMath()
        {
            Vector3 up = Vector3.up, forward = Vector3.forward;
            Add(ArmSignalKind.JoinMe,
                new ArmPose(new Vector3(-0.10f, -0.22f, 1f), up, 18f, 80f, -5f),
                new ArmPose(new Vector3(-0.12f, -0.42f, 1f), up, 100f, 85f, 30f),
                0.55f, 0.30f, 0f, 0.35f, 3, 0.2f, false);
            Add(ArmSignalKind.Direction,
                new ArmPose(new Vector3(-0.16f, 1f, 0.10f), new Vector3(0.77f, 0f, 0.64f), 8f, 40f, 0f),
                new ArmPose(new Vector3(-0.08f, -0.04f, 1f), new Vector3(0.6f, 0.8f, 0f), 6f, 0f, 0f),
                0.60f, 0.55f, 0.45f, 0.45f, 2, 0.5f, true);
            Add(ArmSignalKind.Down,
                new ArmPose(new Vector3(-0.707f, 0.707f, 0f), forward, 8f, 0f, 0f),
                new ArmPose(new Vector3(-0.26f, -0.96f, 0.06f), forward, 14f, -25f, -10f),
                0.45f, 0.35f, 0.05f, 0.30f, 3, 0.1f, true);
            Add(ArmSignalKind.Welcome,
                new ArmPose(new Vector3(-0.20f, 0.60f, 0.77f), new Vector3(0.1f, 1f, -0.5f), 15f, 70f, 0f),
                new ArmPose(new Vector3(-0.25f, 0.50f, 0.83f), new Vector3(0.1f, 1f, -0.5f), 80f, 80f, 20f),
                0.60f, 0.32f, 0f, 0.38f, 3, 0.25f, false);
            Add(ArmSignalKind.Hail,
                new ArmPose(new Vector3(-0.32f, 0.85f, 0.40f), new Vector3(0.7f, 0f, 0.6f), 35f, 35f, 0f),
                new ArmPose(new Vector3(-0.32f, 0.85f, 0.40f), new Vector3(0.7f, 0f, 0.6f), 22f, 35f, 0f),
                0.70f, 0.25f, 0f, 0.25f, 2, 0.5f, false);
        }

        // rest 자세로 들어가 lead 동안 보여 주고, (go 동안 stroke로, stay 동안 머물고, back 동안 rest로)를 count번.
        // endAway면 마지막에는 stroke 자세에서 끝낸다. tail 동안 마지막 자세를 보여 준다.
        static void Add(ArmSignalKind kind, ArmPose rest, ArmPose stroke, float lead, float go, float stay, float back, int count, float tail, bool endAway)
        {
            var keys = new List<ArmKey>();
            float t = 0f;
            keys.Add(new ArmKey(t, rest));
            t += lead; keys.Add(new ArmKey(t, rest));
            for (int i = 0; i < count; i++)
            {
                t += go; keys.Add(new ArmKey(t, stroke));
                if (stay > 0f) { t += stay; keys.Add(new ArmKey(t, stroke)); }
                if (i < count - 1 || !endAway) { t += back; keys.Add(new ArmKey(t, rest)); }
            }
            t += tail; keys.Add(new ArmKey(t, keys[keys.Count - 1].pose));
            clips[(int)kind] = keys.ToArray();
            beats[(int)kind] = go + stay + back;
            repeats[(int)kind] = count;
        }

        public static ArmKey[] Clip(ArmSignalKind kind) => clips[(int)kind];
        public static float Beat(ArmSignalKind kind) => beats[(int)kind];
        public static int Repeats(ArmSignalKind kind) => repeats[(int)kind];
        // 섞여 나가는 시간까지 포함한 전체 길이(초)
        public static float Duration(ArmSignalKind kind)
        {
            var keys = clips[(int)kind];
            return keys[keys.Length - 1].time + BlendOut;
        }

        // 원래 애니메이션 위에 얹는 정도: 시작과 끝에서 0, 가운데 1
        public static float Weight(float time, float duration)
        {
            if (time <= 0f || time >= duration) return 0f;
            return Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(Mathf.Min(time / BlendIn, (duration - time) / BlendOut)));
        }

        public static ArmPose Lerp(ArmPose a, ArmPose b, float t)
        {
            ArmPose p;
            p.upper = Vector3.Slerp(a.upper, b.upper, t);
            p.bend = Vector3.Slerp(a.bend, b.bend, t);
            p.elbow = Mathf.Lerp(a.elbow, b.elbow, t);
            p.supination = Mathf.Lerp(a.supination, b.supination, t);
            p.wrist = Mathf.Lerp(a.wrist, b.wrist, t);
            return p;
        }

        // 키 사이를 천천히 출발해 천천히 멈추게 잇는다. 처음 전과 끝 뒤는 양 끝 자세.
        public static void Sample(ArmKey[] keys, float time, out ArmPose pose)
        {
            int last = keys.Length - 1;
            if (time <= keys[0].time) { pose = keys[0].pose; return; }
            if (time >= keys[last].time) { pose = keys[last].pose; return; }
            int i = 1;
            while (i < last && keys[i].time < time) i++;
            float span = keys[i].time - keys[i - 1].time;
            float t = span > 1e-5f ? (time - keys[i - 1].time) / span : 1f;
            pose = Lerp(keys[i - 1].pose, keys[i].pose, Mathf.SmoothStep(0f, 1f, t));
        }

        // 가슴 정면에서 신호 방향까지의 각(+ 오른쪽)을 왼팔이 닿는 범위로
        public static float ClampYaw(float yaw)
        {
            if (yaw > YawBehind) return -YawOut;
            return Mathf.Clamp(yaw, -YawOut, YawAcross);
        }

        // 위팔(가슴 기준)이 높이 올라갈수록 머리 쪽(+X)으로 못 넘어오게 한다
        public static Vector3 KeepOffHead(Vector3 upper)
        {
            float most = Mathf.Lerp(AcrossMost, -HeadClear, Mathf.InverseLerp(0.3f, 0.7f, upper.y));
            if (upper.x <= most) return upper;
            // 높이(y)는 그대로 두고 옆으로만 비킨다
            upper.x = most;
            upper.z = (upper.z < 0f ? -1f : 1f) * Mathf.Sqrt(Mathf.Max(0f, 1f - upper.y * upper.y - most * most));
            return upper.normalized;
        }

        // 자세를 가슴 기준 틀(+Z 가슴 정면)의 축들로 푼다. yaw: 가슴 정면에서 신호 방향까지(+ 오른쪽, 도).
        // 팔꿈치 · 팔뚝 돌림 · 손목은 사람 범위로 자른다.
        public static void Solve(ArmPose pose, float yaw, out ArmAxes axes)
        {
            Vector3 a = pose.upper, hint = pose.bend;
            if (yaw != 0f)
            {
                var turn = Quaternion.AngleAxis(yaw, Vector3.up);
                a = turn * a; hint = turn * hint;
            }
            a = KeepOffHead(a.normalized);
            var b = Vector3.ProjectOnPlane(hint, a);
            if (b.sqrMagnitude < 1e-4f) b = Vector3.ProjectOnPlane(Vector3.forward, a);
            if (b.sqrMagnitude < 1e-4f) b = Vector3.ProjectOnPlane(Vector3.up, a);
            b.Normalize();
            float e = Mathf.Clamp(pose.elbow, 0f, ElbowMost) * Mathf.Deg2Rad;
            float s = Mathf.Clamp(pose.supination, -PronationMost, SupinationMost) * Mathf.Deg2Rad;
            float w = Mathf.Clamp(pose.wrist, -WristBackMost, WristFlexMost) * Mathf.Deg2Rad;
            var h = Vector3.Cross(a, b);                       // T 자세의 왼팔에서 위(+Y)
            var f = a * Mathf.Cos(e) + b * Mathf.Sin(e);
            var q = Vector3.Cross(h, f);                       // 팔꿈치 안쪽이 향하는 쪽
            var p = -h * Mathf.Cos(s) + q * Mathf.Sin(s);      // 돌림 0 = T 자세의 손바닥 아래
            float sf = s * ForearmShare;
            axes.upper = a;
            axes.hinge = h;
            axes.fore = f;
            axes.foreUp = -h * Mathf.Cos(sf) + q * Mathf.Sin(sf);
            axes.finger = f * Mathf.Cos(w) + p * Mathf.Sin(w);
            axes.palm = p * Mathf.Cos(w) - f * Mathf.Sin(w);
        }
    }

    // 휴머노이드의 왼쪽 어깨 · 위팔 · 아래팔 · 손 · 손가락을 애니메이터와 소총 자세(AllyRiflePose)가 끝난 뒤 덮어쓴다.
    // HeadBow처럼 필요할 때 붙는다(ArmSignal.On). 몸통은 건드리지 않는다. 보여 주기만 한다.
    // 렉 방지(사용자 지시 "코드 너무 많이 길게 써서 렉 걸리는 거 방지해 줘"): 뼈와 기준 자세는 처음 한 번만 찾아 두고,
    // 신호가 없을 때는 컴포넌트를 꺼 둔다(LateUpdate가 불리지 않는다). 매 프레임 할당 없음.
    [DefaultExecutionOrder(210), DisallowMultipleComponent]
    public sealed class ArmSignal : MonoBehaviour
    {
        // 팔을 높이 들 때 어깨(빗장뼈)가 따라 올라가는 각(도)
        public static float ShoulderLift = 14f;
        // 몸이 돌거나 상대가 움직일 때 신호 방향이 따라가는 빠르기(도/초)
        public static float YawSpeed = 180f;

        Transform shoulder, upper, fore, hand, otherUpper;
        Quaternion upperBind, foreBind, handBind;
        Transform[] fingers;
        Quaternion[] fingerRest;
        readonly Transform[] bones = new Transform[4];
        readonly Quaternion[] before = new Quaternion[4], written = new Quaternion[4];
        int boneCount;
        bool bound, valid, wrote, aimed, yawSet;
        ArmKey[] keys;
        float time, duration, yaw;
        Vector3 point;

        public bool Playing { get; private set; }
        public ArmSignalKind Kind { get; private set; }
        public float Weight { get; private set; }   // 확인용: 지금 얹힌 정도

        // 이 애니메이터의 손짓(없으면 붙인다). 휴머노이드가 아니거나 기준 자세를 읽지 못하면 null.
        public static ArmSignal On(Animator animator)
        {
            if (animator == null || !animator.isHuman || animator.avatar == null) return null;
            if (!animator.TryGetComponent<ArmSignal>(out var signal))
            {
                signal = animator.gameObject.AddComponent<ArmSignal>();
                signal.enabled = false;
            }
            if (!signal.bound) signal.Bind(animator);
            return signal.valid ? signal : null;
        }

        public static ArmSignal On(Transform root) => root != null ? On(root.GetComponentInChildren<Animator>()) : null;

        // 신호를 시작한다. toward: 부르거나 가리키는 곳(월드). Down은 몸 평면에서 하므로 쓰지 않는다.
        // 돌려주는 값: 전체 길이(초). 할 수 없으면 0.
        public float Play(ArmSignalKind kind, Vector3 toward)
        {
            if (!valid || !gameObject.activeInHierarchy) return 0f;
            keys = ArmSignalMath.Clip(kind);
            duration = ArmSignalMath.Duration(kind);
            Kind = kind;
            point = toward;
            aimed = kind != ArmSignalKind.Down;
            time = 0f; Weight = 0f;
            wrote = false; yawSet = false;
            Playing = true;
            enabled = true;
            return duration;
        }

        // 하던 신호를 섞여 나가는 시간에 걸쳐 거둔다
        public void Release()
        {
            if (Playing && time < duration - ArmSignalMath.BlendOut) time = duration - ArmSignalMath.BlendOut;
        }

        // 바로 끝낸다 (다음 프레임부터 애니메이터의 팔 그대로)
        public void Stop()
        {
            Playing = false;
            wrote = false;
            Weight = 0f;
            enabled = false;
        }

        void OnDisable()
        {
            Playing = false;
            wrote = false;
            Weight = 0f;
        }

        void Bind(Animator animator)
        {
            bound = true;
            upper = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            fore = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
            hand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
            otherUpper = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            shoulder = animator.GetBoneTransform(HumanBodyBones.LeftShoulder);
            if (upper == null || fore == null || hand == null || otherUpper == null) return;
            // 아바타의 기준 자세(T 자세: 팔은 옆으로 수평, 손바닥은 아래)를 모델 공간으로 읽는다.
            // 뼈의 로컬 축이 리그마다 달라도 이 기준에서 목표 방향으로 돌리면 팔꿈치 경첩과 손바닥 방향이 맞는다.
            var skeleton = animator.avatar.humanDescription.skeleton;
            if (skeleton == null || skeleton.Length == 0) return;
            var root = animator.transform;
            var upperRest = RestInModel(upper, root, skeleton);
            var foreRest = RestInModel(fore, root, skeleton);
            var handRest = RestInModel(hand, root, skeleton);
            var a0 = (RestInModel(fore.parent, root, skeleton) * fore.localPosition).normalized;
            var f0 = (RestInModel(hand.parent, root, skeleton) * hand.localPosition).normalized;
            var g0 = f0;
            var middle = animator.GetBoneTransform(HumanBodyBones.LeftMiddleProximal);
            if (middle != null && middle.parent != null)
            {
                var along = RestInModel(middle.parent, root, skeleton) * middle.localPosition;
                if (along.sqrMagnitude > 1e-8f) g0 = along.normalized;
            }
            // 왼팔이 모델의 왼쪽(-X)으로 뻗은 기준 자세가 아니면 틀린 팔을 만드느니 하지 않는다
            if (a0.x > -0.7f || f0.x > -0.7f || g0.x > -0.5f)
            {
                Debug.LogWarning($"ArmSignal: {animator.name}의 기준 자세가 T 자세가 아니어서 손짓을 하지 않는다 (위팔 {a0}, 팔뚝 {f0}).", animator);
                return;
            }
            upperBind = Quaternion.Inverse(Quaternion.LookRotation(a0, Vector3.up)) * upperRest;
            foreBind = Quaternion.Inverse(Quaternion.LookRotation(f0, Vector3.down)) * foreRest;
            handBind = Quaternion.Inverse(Quaternion.LookRotation(g0, Vector3.down)) * handRest;
            // 손가락은 기준 자세(펴서 붙인 손)로. 손가락 뼈가 없는 리그는 그대로 둔다.
            var list = new List<Transform>(15);
            for (int b = (int)HumanBodyBones.LeftThumbProximal; b <= (int)HumanBodyBones.LeftLittleDistal; b++)
            {
                var t = animator.GetBoneTransform((HumanBodyBones)b);
                if (t != null) list.Add(t);
            }
            fingers = list.ToArray();
            fingerRest = new Quaternion[fingers.Length];
            for (int i = 0; i < fingers.Length; i++) fingerRest[i] = RestLocal(fingers[i], skeleton);
            boneCount = 0;
            if (shoulder != null) bones[boneCount++] = shoulder;
            bones[boneCount++] = upper; bones[boneCount++] = fore; bones[boneCount++] = hand;
            valid = true;
        }

        static Quaternion RestLocal(Transform bone, SkeletonBone[] skeleton)
        {
            string name = bone.name;
            for (int i = 0; i < skeleton.Length; i++)
                if (skeleton[i].name == name) return skeleton[i].rotation;
            return bone.localRotation;
        }

        // 기준 자세에서 이 뼈의 회전(애니메이터가 붙은 트랜스폼의 공간)
        static Quaternion RestInModel(Transform bone, Transform root, SkeletonBone[] skeleton)
        {
            if (bone == null || bone == root) return Quaternion.identity;
            var q = RestLocal(bone, skeleton);
            for (var p = bone.parent; p != null && p != root; p = p.parent) q = RestLocal(p, skeleton) * q;
            return q;
        }

        void LateUpdate()
        {
            if (!Playing) { enabled = false; return; }
            float dt = Time.deltaTime;
            if (dt <= 0f) return;   // 멈춤: 애니메이터도 쉬므로 지난 프레임의 팔 그대로
            if (CutsceneRig.Running > 0) Release();   // 컷신이 시작되면 거둔다
            time += dt;
            if (time >= duration) { Stop(); return; }
            // 애니메이터가 이번 프레임에 쓰지 않은 뼈(화면 밖 컬링 등)는 지난 프레임에 덮어쓴 값 그대로다: 덮기 전 값으로 되돌린다
            if (wrote)
                for (int i = 0; i < boneCount; i++)
                    if (bones[i].localRotation == written[i]) bones[i].localRotation = before[i];
            for (int i = 0; i < boneCount; i++) before[i] = bones[i].localRotation;
            float w = ArmSignalMath.Weight(time, duration);
            Weight = w;
            if (w > 0f) Apply(w, dt);
            for (int i = 0; i < boneCount; i++) written[i] = bones[i].localRotation;
            wrote = true;
        }

        void Apply(float w, float dt)
        {
            // 가슴 틀: 두 어깨를 잇는 선에서 (서 있는 자세는 가슴이 발에서 40도쯤 돌아가 있다)
            var across = otherUpper.position - upper.position; across.y = 0f;
            if (across.sqrMagnitude < 1e-6f) return;
            var forward = Vector3.Cross(across, Vector3.up).normalized;
            var frame = Quaternion.LookRotation(forward, Vector3.up);
            if (aimed)
            {
                var to = point - upper.position; to.y = 0f;
                float want = to.sqrMagnitude > 1e-4f ? ArmSignalMath.ClampYaw(Vector3.SignedAngle(forward, to, Vector3.up)) : 0f;
                yaw = yawSet ? Mathf.MoveTowards(yaw, want, YawSpeed * dt) : want;
                yawSet = true;
            }
            else yaw = 0f;
            ArmSignalMath.Sample(keys, time, out var pose);
            ArmSignalMath.Solve(pose, yaw, out var x);
            if (shoulder != null)
            {
                float lift = ShoulderLift * Mathf.Clamp01((x.upper.y - 0.2f) / 0.7f) * w;
                if (lift > 0.01f) shoulder.rotation = Quaternion.AngleAxis(-lift, forward) * shoulder.rotation;
            }
            upper.rotation = Quaternion.Slerp(upper.rotation, frame * Quaternion.LookRotation(x.upper, x.hinge) * upperBind, w);
            fore.rotation = Quaternion.Slerp(fore.rotation, frame * Quaternion.LookRotation(x.fore, x.foreUp) * foreBind, w);
            hand.rotation = Quaternion.Slerp(hand.rotation, frame * Quaternion.LookRotation(x.finger, x.palm) * handBind, w);
            for (int i = 0; i < fingers.Length; i++)
                fingers[i].localRotation = Quaternion.Slerp(fingers[i].localRotation, fingerRest[i], w);
        }
    }

    // 이름 있는 아군에게 수신호를 시키는 짧은 입구. 아군 목록은 한 번 찾아 두고, 누가 없어졌을 때만 다시 찾는다.
    public static class AllySignals
    {
        public const string Park = "ParkYongpal";

        static AllyCombatant[] all;

        static AllyCombatant[] All()
        {
            bool stale = all == null || all.Length == 0;
            if (!stale)
                for (int i = 0; i < all.Length; i++)
                    if (all[i] == null) { stale = true; break; }
            if (stale) all = Object.FindObjectsByType<AllyCombatant>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            return all;
        }

        public static AllyCombatant Named(string name)
        {
            var list = All();
            for (int i = 0; i < list.Length; i++)
                if (list[i] != null && list[i].gameObject.name == name) return list[i];
            return null;
        }

        // 그 이름의 아군이 지금 손짓할 수 있으면 한다
        public static bool Signal(string name, ArmSignalKind kind, Vector3 toward, Transform lookAt = null)
        {
            var ally = Named(name);
            return ally != null && ally.Signal(kind, toward, lookAt);
        }

        // point에서 within 미터 안, 지금 손짓할 수 있는 가장 가까운 아군. viewer가 있으면 그 시야 앞쪽 사람을 먼저 고른다.
        public static AllyCombatant Nearest(Vector3 point, float within, Transform viewer = null)
        {
            var list = All();
            AllyCombatant best = null;
            float bestScore = float.PositiveInfinity;
            for (int i = 0; i < list.Length; i++)
            {
                var ally = list[i];
                if (ally == null || !ally.CanSignal) continue;
                var at = ally.transform.position;
                float d = Vector3.Distance(at, point);
                if (d > within) continue;
                if (viewer != null && Vector3.Dot(viewer.forward, (at - viewer.position).normalized) < 0.2f) d *= 3f;
                if (d < bestScore) { bestScore = d; best = ally; }
            }
            return best;
        }

        public static bool SignalNearest(Vector3 point, float within, ArmSignalKind kind, Vector3 toward, Transform lookAt = null, Transform viewer = null)
        {
            var ally = Nearest(point, within, viewer);
            return ally != null && ally.Signal(kind, toward, lookAt);
        }
    }
}
