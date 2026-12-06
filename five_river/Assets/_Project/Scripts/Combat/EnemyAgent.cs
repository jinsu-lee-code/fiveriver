using System;
using FiveRivers.Data;
using UnityEngine;
using UnityEngine.AI;
using Random = UnityEngine.Random;

namespace FiveRivers.Combat
{
    // 북한군 보병 하나. 엄폐 지점으로 달려가 숨었다가 일어나 쏘고, 철수 명령이면 뒤로 달린다.
    // Animator가 있으면 ANIM_SPEC 1-5 매개변수(AC_KPA)를 채운다. 그레이박스에서는 모델 높이로 자세를 보인다.
    [RequireComponent(typeof(NavMeshAgent))]
    public sealed class EnemyAgent : MonoBehaviour, IDamageable
    {
        enum State { Advance, Cover, Retreat, Dead }

        static readonly int SpeedId = Animator.StringToHash("Speed");
        static readonly int CrouchId = Animator.StringToHash("Crouch");
        static readonly int AimId = Animator.StringToHash("Aim");
        static readonly int FireId = Animator.StringToHash("Fire");
        static readonly int HitId = Animator.StringToHash("Hit");
        static readonly int DieId = Animator.StringToHash("Die");
        static readonly int DieIndexId = Animator.StringToHash("DieIndex");
        static readonly int RetreatId = Animator.StringToHash("Retreat");
        static readonly int RunStateId = Animator.StringToHash("Run");
        // A_KPA_Run_Rifle의 디딘 발은 사람 크기 1인 리그 기준 약 5.2 m/s로 움직인다 (2026-11-10 플레이 중 측정,
        // HillAllies.RunClipSpeed와 같은 값. 적 리그 0.88에서는 약 4.6 m/s). 전진(3.4 m/s)을 원래 속도로 재생하면
        // 디딘 발이 초당 1.4 m씩 뒤로 미끄러졌다. 지면 속도에 재생 속도를 맞춘다.
        // 2026-11-17 밤 다시 측정 (11-16 애니메이션 병합 뒤의 클립): 적 리그 0.876에서 디딘 발은 약 3.0 m/s (사람 크기 1 기준 3.4).
        // 5.2로 두었더니 후퇴(4.8 m/s)에서 디딘 발이 걸음마다 초당 1.6 m씩 앞으로 미끄러졌다. 재생 속도 상한도 1.3 → 1.45
        // (그 이상은 다리가 헛도는 것처럼 보인다. 4.8 m/s에서 남는 미끄러짐은 초당 0.4 m쯤).
        const float RunClipSpeed = 3.4f, MinRunAnimSpeed = 0.72f, MaxRunAnimSpeed = 1.45f;
        float runFootSpeed = RunClipSpeed;
        // Advancing on the trench (2026-11-13): the upright sprint clip, slowed to 0.75 to keep its feet from
        // sliding, read as a slow-motion hop with the rifle held across the chest like a bar. Coming forward
        // under fire they now run crouched with the rifle at the shoulder (A_KPA_CrouchRun, already in AC_KPA but
        // only reached from crouched cover). A retreat stays the upright run. CrouchRunClipSpeed is how fast its
        // planted foot travels at a human scale of 1, measured in play like RunClipSpeed.
        public static bool CrouchAdvance = true;
        // The enemies play A_KPA_CrouchRun_Charge (shorter contact, longer flight; source/animation/kpa_crouch_run),
        // so the 3.4 m/s advance plays at about 1.27x. The allies keep A_KPA_CrouchRun for their slower advance.
        public static float CrouchRunClipSpeed = 3.61f; // measured in play 2026-11-15: at 3.06 the planted foot slid back 0.8 m/s
        const float MinCrouchAnimSpeed = 0.7f, MaxCrouchAnimSpeed = 2.0f;
        // MoveBlend is in seconds: as a share of the state he leaves (CrossFade), 0.2 of the 3.1 s aiming idle took 0.6 s,
        // and he slid off at 3.5 m/s still half in the aim
        const float MoveFrom = 0.15f, StopBelow = 1.0f, MoveBlend = 0.2f;
        // 2026-12-02 엄폐 도착: 감속 시작 거리(m) · 마지막 걸음 속도(m/s) · 달리기 → 조준 섞기(초) · 자리 잡은 뒤 총을 어깨로 올리기까지(초)
        public static float BrakeFrom = 2.5f, BrakeSpeed = 1.2f, CoverSettleBlend = 0.45f, CoverSettle = 0.3f;
        float coverAt = -99f;
        static readonly int WalkStateId = Animator.StringToHash("Walk"), IdleAimStateId = Animator.StringToHash("Idle_Aim");
        float stridePhase; // where in the stride this man's run begins (0-1), his own
        // 2026-11-27 (검수 reveal/s0.6_022_cut: the same beat, the same pose): his own pace in the states that are not fitted
        // to the ground speed (aim, crouched aim, walk, fire), and his own start in the idle he spawns in and in the cover
        // aims. EnemyPoseVariety.
        public static float PaceSpread = 0.08f;
        float pace = 1f;
        bool phaseSeeded;
        const float CoverAimPhaseSeconds = 2f; // A_KPA_Crouch_Aim is 2.0 s, A_KPA_Idle_Aim 3.1 s; both loop
        // Waiting at his cover (not about to fire) he hunches behind it with the muzzle down instead of kneeling bolt
        // upright over the sandbags; he comes up as before to fire. Degrees: spine (shared with the chest), head, muzzle.
        public static bool CoverHunch = true;
        public static float HunchSpine = 16f, HunchHead = 10f, HunchMuzzle = 22f, HunchRate = 2.5f;
        float hunch;
        static readonly int CrouchRunStateId = Animator.StringToHash("CrouchRun");
        static readonly int CrouchAimStateId = Animator.StringToHash("Crouch_Aim");
        static readonly int FireCrouchStateId = Animator.StringToHash("Fire_Crouch");
        static readonly int FireStandStateId = Animator.StringToHash("Fire_Stand");
        float crouchFootSpeed = 2.55f;
        // Advancing, the rifle is carried at port arms by code (CrouchCarryEuler); the clip's own hand line arrives
        // almost level through the humanoid retarget.
        public static bool CrouchCarryOverride = true;
        // crouched run: rock of the carried rifle in degrees (x nod at each footfall, y swing and z roll once a stride)
        public static Vector3 CrouchRock = new Vector3(4f, 3f, 2f);
        // crouched run: where the trigger wrist goes from the right shoulder joint (agent axes: right, up, forward).
        // Measured in play 2026-11-15: this rig's arm is only 0.35 m from shoulder to wrist, so the rifle has to lie
        // close in and across the body or neither hand reaches it (the support hand hung in the air above it).
        // 2026-12-02 (사진: 총이 가슴에서 떨어져 개머리판이 몸 밖으로 나왔다): 손을 가운데 · 뒤로, 총은 더 비스듬히. 이전 (0, -0.27, 0.08) · (-22, -35, 0)
        public static Vector3 CrouchTriggerHand = new Vector3(-0.05f, -0.27f, 0.05f);
        public static float CrouchTriggerWeight = 0.85f;
        public static Vector3 CrouchCarryEuler = new Vector3(-30f, -50f, 0f); // port arms: across the body, butt by the right hip, muzzle up and left (2026-11-15)
        float crouchTurn, advanceCarry;
        bool firstPosed;

        [SerializeField] Transform model;
        [SerializeField] Transform muzzle;
        [SerializeField] Animator animator;
        [SerializeField] float standUpBeforeShot = 0.7f;
        [SerializeField] float stayUpAfterShot = 0.6f;

        EnemyDirector owner;
        WaveConfig config;
        NavMeshAgent agent;
        Collider body;
        State state;
        float health;
        float nextShot;
        float coverUntil;
        float standUntil;
        bool shotPending;
        float baseSpeed;   // 생성 때 정한 전진 속도 (SpeedScale 포함)
        float deathTime;

        // The Mosin used to sit on a fixed chest socket, so it hung in the air when the rifleman crouched or fell.
        // It now rides in the hands (right hand on the wrist, left hand forward on the stock) and is dropped on death.
        public static float GripForward = 0.07f;   // wrist -> grip, along the rifle
        public static float GripBehindCentre = 0.17f; // grip sits this far behind the rifle's mesh centre
        public static float MuzzleAhead = 0.6f;
        public static float AimAhead = 0.5f;          // barrel passes this far ahead of the left hand       // barrel end ahead of the mesh centre
        public static Vector3 RunCarryEuler = new Vector3(18f, -32f, 0f); // low ready while running, relative to the body
        public static Vector3 TriggerWrist = new Vector3(0.03f, -0.05f, 0f); // trigger wrist from the grip point, rifle space
        Transform rifle, rightHand, leftHand;
        EnemyHandIK handIK;

        // Feet on the ground (2026-11-13). The agent walks on the NavMesh, which lies 13-21 cm above the slopes
        // (it is a simplified surface), and the run clip itself carries the body a little high: measured in play,
        // the lowest foot never came within 24 cm of the ground, so every rifleman ran on air. Each frame the
        // model is lowered (or raised) so the lower sole sits on the real ground under it.
        public static bool GroundFeet = true;
        const float GroundRate = 14f, GroundLowest = -0.6f, GroundHighest = 0.25f;
        public static float FlightAllow = 0.06f, SinkAllow = 0.03f;   // 달리며 두 발이 다 뜬 순간 낮은 쪽 발이 땅 위로 이보다 높이 뜨지 않게 · 착지한 발이 이보다 묻히지 않게 (2026-12-02)
        Transform leftFoot, rightFoot, leftToes, rightToes, leftKnee, rightKnee;
        // the knee joint sits this far above the ground when the knee rests on it (kneeling to aim and fire)
        const float KneeClear = 0.07f;
        float lastKneel; // how much of a kneeling state was on last frame (a man hit kneeling goes down from there)
        float footSole, toeSole, groundOffset;
        Vector3 modelRest;
        Terrain ground;
        Vector3 rifleCentreLocal;
        bool rifleDropped;

        // (2026-11-19) Aiming from cover the rifle was held level at the chest, the butt under the arm: the clips'
        // hands are low and the rifle was placed from them. The Soviet manual for the Mosin (НСД-38, arts. 128, 131,
        // 142) has the butt-plate firm in the hollow of the right shoulder, the cheek on the stock, the body turned
        // half right so the left shoulder is forward (this rig's arms, 0.41 m shoulder to wrist, cannot otherwise
        // reach the support hand under the magazine - 0.58 m from a square-on left shoulder). While he is in cover
        // the body is turned, the rifle is set from the shoulder toward what he aims at, and the hands follow it.
        public static bool ShoulderAim = true;
        public static float BladeYaw = 35f, ShoulderRate = 3f, HeadDown = 6f, HeadToStock = 8f, CheekAbove = 0.07f;
        // (2026-12-06, API lead review 3: the butt sat in front of the chest over the upper arm and the eye stood ~10 cm
        // over the sights) butt-plate centre from the right upper-arm joint in the turned-in chest's axes: 4.5 cm in (the
        // hollow under the collarbone), 1.5 cm down, 7.5 cm out (skin + tunic)
        // (2026-12-07, API 5차 b) z 7.5 cm: 개머리판이 깃·어깨 속 17~23 mm(모신) / 29~30 mm(PPSh), 모든 표본.
        // 어깨 앞으로 2 cm 낸다. PPSh 는 1 cm 더(개머리판과 올림이 더 높다)
        public static Vector3 ShoulderPocket = new Vector3(-0.045f, -0.015f, 0.095f);
        // (API 9차) SMG 옆 +0.75 cm, 9차 실측(뺨붙임 253표본): 얼굴 1.2 / 2.1 mm, 1mm초과 4정점, 눈 옆 -0.23 cm,
        // 완전 견착 오른옆15초과 2.4 %, 전환 58 %. +1.5 cm(8차)는 눈 옆 -0.35, 완전 견착 10.7 %, 전환 76 % 로 거절.
        // 744행 combY 는 .z 만 쓰므로 eyeAim 9.25 cm 는 그대로다
        public static Vector3 SmgPocketShift = new Vector3(0.0075f, 0f, 0.01f);
        // (API 9차) 소총은 6차 "앞 2 cm"를 되돌린 값, 8차 실측. 0(9차) 대비 얼굴 2.0 -> 0.3 / 3.9 -> 3.6 mm,
        // 전환 오른옆 36 -> 16 %, 완전 견착 3 -> 1프레임. 비용 깃 +3.6, 오른팔 +1.6 mm(중앙)는 메시 최악값(SMG 25.4 / 19.3) 안.
        // 소총 경로는 SmgPocketShift 를 읽지 않으므로 8차 소총 + 9차 SMG 조합이 유효하다
        public static Vector3 RiflePocketShift = new Vector3(0f, 0f, -0.02f);
        // (API 6차 b) 측정 전용: 주머니 옆 이동(가슴 축, m). 도구가 0 / (-0.015,0,0) / (+0.015,0,0) 으로 바꾼다. 기본 0
        public static Vector3 PocketProbe = Vector3.zero;
        public const float PocketZSolved = 0.075f;   // 뺨 자리(총 뒤 13 cm)를 잰 주머니
        public static Vector3 EyeFromHead = new Vector3(0.032f, 0.07f, 0.085f);   // right eye from the head joint, agent axes
        // how far the cheek weld may bend the head (each a total, degrees): chin tuck, neck, tilt toward the stock.
        // Uncapped the loop buried the face in the rifle and laid the ear on the shoulder (2026-12-06 photos)
        public static float HeadPitchMost = 15f, NeckPitchMost = 10f, HeadRollMost = 12f, NeckRollMost = 8f;
        // the face looks along the barrel, at most this far below it (standing, the clip's bowed head plus the weld had
        // him looking 58 degrees down at the ground); the eye still over the sights goes up with the rifle instead
        public static bool LogSights;   // check runs: one line per weapon with its sight height
        public static float FaceDownMost = 20f, RifleRaiseMost = 0.03f, RifleLowerMost = 0.02f;
        // the PPSh's comb sits lower under its sights than the Mosin's: with the eye on the sights the mouth and chin went
        // 8 mm into the wood (rifle raised 5.5 cm to get it there, API review 4). The eye aims this far above them instead
        public static float SmgEyeAbove = 0.025f;   // combY 를 못 읽을 때만 쓰는 예비값
        // SMG 눈 목표 = 뺨 자리 빗 윗면 + (EyeOverComb + SmgCombMargin).
        // 6.25 cm: 소총 선 실측(눈 7.18 - 빗 0.93, 얼굴 중앙 1.1 mm). 0.8 cm: PPSh 는 같은 6.3 cm 에서 얼굴 최대 5.5 mm - 그 깊이 + 2.5 mm
        // (API 6차 a) 0.008 -> 0.014: 주머니 고정 상태에서 눈 높이 = 얼굴 1:1. SMG 얼굴 최대 5.6 mm + 0.4 -> eyeAim 9.25 cm
        public static float EyeOverComb = 0.0625f, SmgCombMargin = 0.014f;
        // (API 6차 a) 소총: 주머니 2 cm 앞으로 얼굴이 빗 뒤(z -16.8)에 앉아 1.1 -> 2.3 mm, 최대 3.9. 2 mm 올린다
        public static float RifleEyeLift = 0.002f;
        public float EyeAimNow => eyeAim + (Smg ? 0f : RifleEyeLift / Mathf.Max(1e-4f, rifle.lossyScale.y));   // 측정 도구도 이 값과 비교
        float weldSmooth; public static float WeldRate = 4f;
        float weldHead, weldNeck, weldRifle, weldW;   // last frame's cheek weld: head / neck pitch (deg), rifle moved up (m) - check values
        // and not off to the side of it: standing, the face looked 40 degrees right of the barrel (kneeling 3). Turned
        // back to this, the neck taking 40 % of it
        public static float FaceSideMost = 8f;
        float sightY, combY, eyeAim; Vector3 eyeInHead, faceInHead; Transform rightEye;   // faceInHead: the face's front in the head (check values)
        Vector3 buttLocal;
        float shoulderTurn;
        Transform rightShoulder, bladeSpine, bladeChest, bladeNeck, bladeHead;

        // the middle of the butt-plate in rifle space: the mean of the rifle's points within 1.5 cm of its back end
        Vector3 ButtPlate(MeshFilter mesh)
        {
            if (!mesh.sharedMesh.isReadable) return rifleCentreLocal + Vector3.back * 0.6f;
            var toRifle = rifle.worldToLocalMatrix * mesh.transform.localToWorldMatrix;
            var vs = mesh.sharedMesh.vertices; float back = float.MaxValue;
            foreach (var v in vs) back = Mathf.Min(back, toRifle.MultiplyPoint3x4(v).z);
            var sum = Vector3.zero; int n = 0;
            foreach (var v in vs) { var p = toRifle.MultiplyPoint3x4(v); if (p.z < back + 0.015f) { sum += p; n++; } }
            return n > 0 ? sum / n : rifleCentreLocal + Vector3.back * 0.6f;
        }

        // the top of the sights in rifle space: the highest point between the grip and just ahead of the centre (the
        // rear sight sits on the receiver there); the eye is brought onto it, so the cheek comes down on the comb
        // once per mesh (every man of a type holds the same rifle the same way): a mass spawn walked every vertex per man
        static readonly System.Collections.Generic.Dictionary<Mesh, float> sightTops = new System.Collections.Generic.Dictionary<Mesh, float>();

        float SightTop(MeshFilter mesh)
        {
            if (sightTops.TryGetValue(mesh.sharedMesh, out float known)) return known;
            float top = SightTopOf(mesh);
            sightTops[mesh.sharedMesh] = top;
            return top;
        }

        // the top of the comb where the cheek lies (13 cm behind the rifle's origin, on the middle line), rifle space - check value
        // ahead: 주머니를 앞으로 낸 양(총 좌표). 그만큼 얼굴은 총 뒤쪽 빗에 닿는다
        float CombTop(MeshFilter mesh, float ahead = 0f)
        {
            if (!mesh.sharedMesh.isReadable) return float.NaN;
            var toRifle = rifle.worldToLocalMatrix * mesh.transform.localToWorldMatrix; float top = float.MinValue;
            foreach (var v in mesh.sharedMesh.vertices) { var p = toRifle.MultiplyPoint3x4(v); if (p.z > -0.15f - ahead && p.z < -0.11f - ahead && Mathf.Abs(p.x - rifleCentreLocal.x) < 0.02f) top = Mathf.Max(top, p.y); }
            return top > float.MinValue ? top : float.NaN;
        }

        float SightTopOf(MeshFilter mesh)
        {
            if (!mesh.sharedMesh.isReadable) return rifleCentreLocal.y + 0.03f;
            var toRifle = rifle.worldToLocalMatrix * mesh.transform.localToWorldMatrix;
            float from = rifleCentreLocal.z - GripBehindCentre, to = rifleCentreLocal.z + 0.1f, top = float.MinValue;
            foreach (var v in mesh.sharedMesh.vertices) { var p = toRifle.MultiplyPoint3x4(v); if (p.z > from && p.z < to && Mathf.Abs(p.x - rifleCentreLocal.x) < 0.02f) top = Mathf.Max(top, p.y); }
            return top > float.MinValue ? top : rifleCentreLocal.y + 0.03f;
        }

        // shouldered: the right eye onto the sight line, so the cheek comes down on the comb. The head tucks first, the
        // neck takes what the head cannot, a roll puts the eye over the comb (2026-12-06, API lead review 3)
        void SightOnStock(float w)
        {
            weldW = w;
            if (bladeHead == null) return;
            float aimY = EyeAimNow;
            Vector3 Eye() => rightEye != null ? rightEye.position : bladeHead.TransformPoint(eyeInHead);
            float headPitch = 0f, neckPitch = 0f, headRoll = 0f, neckRoll = 0f;
            // turned about the rifle's own axes: the miss is measured in its space (in cover the body and the rifle point
            // different ways)
            var across = rifle.right; var along = rifle.forward;
            // degrees the face looks below the barrel
            float FaceDown() { var f = bladeHead.TransformDirection(faceInHead); return Mathf.Atan2(-Vector3.Dot(f, rifle.up), Vector3.Dot(f, along)) * Mathf.Rad2Deg; }
            // turned off the barrel: back toward it about the body's up (before the eye is brought onto the sights)
            {
                var f = bladeHead.TransformDirection(faceInHead);
                float side = Mathf.Atan2(Vector3.Dot(f, rifle.right), Vector3.Dot(f, along)) * Mathf.Rad2Deg;
                float turn = (Mathf.Abs(side) > FaceSideMost ? side - Mathf.Sign(side) * FaceSideMost : 0f) * w;
                if (turn != 0f)
                {
                    float n = bladeNeck != null ? turn * 0.4f : 0f;
                    if (n != 0f) bladeNeck.rotation = Quaternion.AngleAxis(-n, transform.up) * bladeNeck.rotation;
                    bladeHead.rotation = Quaternion.AngleAxis(-(turn - n), transform.up) * bladeHead.rotation;
                }
            }
            // bowed further than that already (the clip): lifted, the head then the neck
            float lift = (FaceDown() - FaceDownMost) * w;
            if (lift > 0f)
            {
                float h = Mathf.Min(lift, HeadPitchMost); bladeHead.rotation = Quaternion.AngleAxis(-h, across) * bladeHead.rotation; headPitch -= h;
                float n = bladeNeck != null ? Mathf.Min(lift - h, NeckPitchMost) : 0f;
                if (n > 0f) { bladeNeck.rotation = Quaternion.AngleAxis(-n, across) * bladeNeck.rotation; neckPitch -= n; }
            }
            for (int k = 0; k < 12; k++)
            {
                var e = rifle.InverseTransformPoint(Eye());
                float dy = (e.y - aimY) * rifle.lossyScale.y * w, dx = (e.x - rifleCentreLocal.x) * rifle.lossyScale.x * w;
                if (Mathf.Abs(dy) < 0.002f && Mathf.Abs(dx) < 0.002f) break;
                // the head first, either way; the neck takes what the head's cap leaves (lifting too: kneeling, the clip's
                // bowed head put the face 2 cm into the wood and only the neck can bring it up far enough)
                float rHead = Mathf.Max(0.05f, Vector3.Distance(bladeHead.position, Eye()));
                bool headRoom = dy > 0f ? headPitch < HeadPitchMost - 0.05f : headPitch > -HeadPitchMost + 0.05f;
                var pivot = headRoom || bladeNeck == null ? bladeHead : bladeNeck;
                float r = pivot == bladeHead ? rHead : Mathf.Max(0.05f, Vector3.Distance(pivot.position, Eye()));
                float pitch = Mathf.Clamp(dy / r * Mathf.Rad2Deg, -8f, 8f);
                if (pitch > 0f) pitch = Mathf.Min(pitch, Mathf.Max(0f, FaceDownMost - FaceDown()));
                if (pivot == bladeHead) { pitch = Mathf.Clamp(pitch, -HeadPitchMost - headPitch, HeadPitchMost - headPitch); headPitch += pitch; }
                else { pitch = Mathf.Clamp(pitch, -NeckPitchMost - neckPitch, NeckPitchMost - neckPitch); neckPitch += pitch; }
                pivot.rotation = Quaternion.AngleAxis(pitch, across) * pivot.rotation;   // + = eye down
                // the tilt toward the comb the same way: the head, then the neck
                bool rollRoom = dx > 0f ? headRoll < HeadRollMost - 0.05f : headRoll > -HeadRollMost + 0.05f;
                var tilt = rollRoom || bladeNeck == null ? bladeHead : bladeNeck;
                float rt = Mathf.Max(0.05f, Vector3.Distance(tilt.position, Eye()));
                float roll = Mathf.Clamp(dx / rt * Mathf.Rad2Deg, -6f, 6f);
                if (tilt == bladeHead) { roll = Mathf.Clamp(roll, -HeadRollMost - headRoll, HeadRollMost - headRoll); headRoll += roll; }
                else { roll = Mathf.Clamp(roll, -NeckRollMost - neckRoll, NeckRollMost - neckRoll); neckRoll += roll; }
                tilt.rotation = Quaternion.AngleAxis(roll, along) * tilt.rotation;   // + = eye left
                if (Mathf.Abs(pitch) < 0.05f && Mathf.Abs(roll) < 0.05f) break;   // every cap reached
            }
            // the eye still above the sights: the rifle comes up to the cheek (the butt rides up in the shoulder). Below them
            // (kneeling, head and neck both at their lift caps the eye stayed 2 cm low, the cheek in the wood): it goes down
            float above = (rifle.InverseTransformPoint(Eye()).y - aimY) * rifle.lossyScale.y;
            float move = above > 0f ? Mathf.Min(above, RifleRaiseMost) : above < -0.005f ? Mathf.Max(above, -RifleLowerMost) : 0f;
            rifle.position += transform.up * move * w;
            weldHead = headPitch; weldNeck = neckPitch; weldRifle = move * w; weldW = w;
        }

        // the body turned half right for the aim (spine and chest share it), the head turned back to the front and
        // laid down onto the stock
        void Blade(float w)
        {
            if (w <= 0f || bladeSpine == null || bladeChest == null) return;
            var up = transform.up;
            bladeSpine.rotation = Quaternion.AngleAxis(BladeYaw * 0.4f * w, up) * bladeSpine.rotation;
            bladeChest.rotation = Quaternion.AngleAxis(BladeYaw * 0.6f * w, up) * bladeChest.rotation;
            if (bladeNeck != null) bladeNeck.rotation = Quaternion.AngleAxis(-BladeYaw * 0.5f * w, up) * bladeNeck.rotation;
            if (bladeHead != null)
            {
                bladeHead.rotation = Quaternion.AngleAxis(-BladeYaw * 0.5f * w, up) * bladeHead.rotation;
                bladeHead.rotation = Quaternion.AngleAxis(HeadDown * w, transform.right) * Quaternion.AngleAxis(-HeadToStock * w, transform.forward) * bladeHead.rotation;
            }
        }

        public Transform Cover { get; private set; }
        public bool Alive => state != State.Dead;
        public bool Retreating => state == State.Retreat;
        public bool Advancing => state == State.Advance;
        public bool IsScout { get; set; }
        public bool Standing { get; private set; }

        public event Action<EnemyAgent> Gone;

        void Awake()
        {
            agent = GetComponent<NavMeshAgent>();
            body = GetComponent<Collider>();
            ragdoll = GetComponent<EnemyRagdoll>();
            rifle = transform.Find("Socket_Rifle/Rifle");
            if (animator != null && animator.isHuman)
            {
                rightHand = animator.GetBoneTransform(HumanBodyBones.RightHand);
                leftHand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
                stridePhase = Random.value;
                pace = EnemyPoseVariety.Pace(Random.value, PaceSpread);
                runFootSpeed = RunClipSpeed * animator.humanScale * animator.transform.lossyScale.y;
                crouchFootSpeed = CrouchRunClipSpeed * animator.humanScale * animator.transform.lossyScale.y;
                leftFoot = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
                rightFoot = animator.GetBoneTransform(HumanBodyBones.RightFoot);
                leftToes = animator.GetBoneTransform(HumanBodyBones.LeftToes);
                rightToes = animator.GetBoneTransform(HumanBodyBones.RightToes);
                leftKnee = animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
                rightKnee = animator.GetBoneTransform(HumanBodyBones.RightLowerLeg);
                // in the prefab's own pose the soles stand on the model's origin: how high the joints sit above them
                if (leftFoot != null && model != null)
                {
                    footSole = Mathf.Clamp(leftFoot.position.y - model.position.y, 0.03f, 0.2f);
                    toeSole = leftToes != null ? Mathf.Clamp(leftToes.position.y - model.position.y, 0.01f, 0.12f) : footSole;
                }
            }
            if (model != null) modelRest = model.localPosition;
            var mesh = rifle != null ? rifle.GetComponentInChildren<MeshFilter>() : null;
            if (mesh != null && mesh.sharedMesh != null)
            {
                rifleCentreLocal = rifle.InverseTransformPoint(mesh.transform.TransformPoint(mesh.sharedMesh.bounds.center));
                buttLocal = ButtPlate(mesh);
                sightY = SightTop(mesh); combY = CombTop(mesh); eyeAim = sightY;
                if (LogSights) Debug.Log($"[sight] {name} Mosin mesh={mesh.sharedMesh.name} readable={mesh.sharedMesh.isReadable} sightY={sightY * 100f:F2}cm combY={combY * 100f:F2}cm butt={buttLocal * 100f}");
            }
            if (animator != null && animator.isHuman)
            {
                rightShoulder = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
                bladeSpine = animator.GetBoneTransform(HumanBodyBones.Spine);
                bladeChest = animator.GetBoneTransform(HumanBodyBones.Chest);
                bladeNeck = animator.GetBoneTransform(HumanBodyBones.Neck);
                bladeHead = animator.GetBoneTransform(HumanBodyBones.Head);
                // the right eye: its bone if the avatar has one, else a fixed point in the head bound here in the prefab's
                // own pose (bound in play it took whatever the clip did with the head that frame, per man)
                rightEye = animator.GetBoneTransform(HumanBodyBones.RightEye);
                if (bladeHead != null)
                {
                    eyeInHead = bladeHead.InverseTransformPoint(bladeHead.position + transform.TransformDirection(EyeFromHead));
                    faceInHead = bladeHead.InverseTransformDirection(transform.forward);
                }
            }
            if (rifle != null && rightHand != null)
            {
                handIK = animator.GetComponent<EnemyHandIK>();
                if (handIK == null) handIK = animator.gameObject.AddComponent<EnemyHandIK>();
                handIK.Bind(animator, rifle, rifleCentreLocal, GripBehindCentre, MuzzleAhead);
            }
        }

        void LateUpdate()
        {
            if (deathTurning && ragdoll != null && ragdoll.HasPhysics) deathTurning = false; // the body is the physics' now
            if (deathTurning)
            {
                if (state != State.Dead || Time.time - deathTime > DeathTurnFor) deathTurning = false;
                else transform.rotation = Quaternion.RotateTowards(transform.rotation, deathFacing, DeathTurnRate * Time.deltaTime);
            }
            if (handIK != null) handIK.FeetOnSlope = state != State.Dead && GroundFeet;
            // Spawned after this frame's animation pass, his first frame was the model's rest pose with the rifle and
            // the hands fitted onto it (both wrists bent 100+ degrees). Pose him once before the first fitting (2026-12-06).
            if (!firstPosed && animator != null && animator.isActiveAndEnabled && animator.runtimeAnimatorController != null) { firstPosed = true; if (!phaseSeeded) SeedPhase(); animator.Update(0f); }
            if (state != State.Dead) { FollowCrouchRun(); KeepFeetOnGround(); }
            if (rifle == null || rifleDropped || rightHand == null || leftHand == null) return;
            // The clips hold the hands close together, so the bare hand-to-hand line lies across the chest.
            // Aim the barrel through a point ahead of the support hand instead: the rifle points forward and the
            // left hand stays on the stock.
            // aim from the animated (pre-IK) support hand: the IK pulls that hand onto the rifle, so using the IK'd
            // hand here would feed back and droop the muzzle a little more every frame
            // Advancing, the rifle is carried at port arms (set here, not by the clip: through the humanoid retarget
            // the clip's own hand line arrives almost level). The carry is on for the whole advance, the upright
            // walk of the first steps included; the stoop waits for the crouched run.
            float run = Mathf.SmoothStep(0f, 1f, crouchTurn);
            // 2026-12-01 (AA 검수: 후퇴 때 소총을 어깨 · 얼굴 높이 수평으로 들어 겨누며 뛰는 것처럼 보였다): 후퇴도 돌격처럼 몸 앞에 비스듬히 낮춰 든다
            // 2026-12-06: moving off from a halt or a cover, the carry waits for the run clip to take over from the aiming
            // clip. Carried while the arms still held the aim, the support wrist bent 60-75 degrees for ~0.3 s. Halting,
            // it gives way only as the aiming clip comes in (dropped at once, the wrist bent 27-29 degrees).
            float aimClip = Mathf.Max(Mathf.Max(StateWeight(IdleAimStateId), StateWeight(FireStandStateId)), Mathf.Max(StateWeight(CrouchAimStateId), StateWeight(FireCrouchStateId)));
            advanceCarry = Mathf.MoveTowards(advanceCarry, CrouchCarryOverride && (state == State.Advance || state == State.Retreat) && CrouchAdvance ? 1f - aimClip : 0f, Time.deltaTime * 4f);
            float crouchCarry = CrouchCarryOverride ? Mathf.Max(run, Mathf.SmoothStep(0f, 1f, advanceCarry)) : 0f;
            float stride = animator != null ? animator.GetCurrentAnimatorStateInfo(0).normalizedTime * Mathf.PI * 2f : 0f;
            if (handIK != null && crouchCarry > 0f)
            {
                Stoop(run);
                LeanBackDownhill(crouchCarry);
                // the rifle's weight lags the body: the hand sinks a little after each footfall
                handIK.ReachTrigger(CrouchTriggerHand + Vector3.up * (CrouchHandBob * Mathf.Sin(stride * 2f - 0.6f)), crouchCarry * CrouchTriggerWeight);
            }
            // in cover: turned half right, the rifle in the shoulder (eased in and out; never while a carry is on)
            bool shoulderUp = state == State.Cover ? Time.time - coverAt > CoverSettle : Halted && Time.time - advanceHaltAt > 0.1f;   // 자리 잡은 뒤에 (12-02)
            // moving off again: the rifle stays in the shoulder until the run clip has taken the arms (2026-12-06)
            if (!shoulderUp && (state == State.Advance || state == State.Retreat) && shoulderTurn > 0f && aimClip > 0f) shoulderUp = true;
            shoulderTurn = Mathf.MoveTowards(shoulderTurn, ShoulderAim && shoulderUp ? 1f : 0f, Time.deltaTime * ShoulderRate);
            float shoulderW = Mathf.SmoothStep(0f, 1f, shoulderTurn) * (1f - Mathf.Max(RunCarryWeight(), crouchCarry));
            Blade(shoulderW);
            float bladeW = shoulderW;   // how far the body has turned in (the carry hand-over below lifts only the rifle)
            // waiting at the cover: hunched behind it, muzzle down (2026-11-27); up again to fire
            hunch = EnemyPoseVariety.Ease(hunch, EnemyPoseVariety.KeepsLow(CoverHunch, state == State.Cover, Standing, shotPending), HunchRate, Time.deltaTime);
            float hunchW = Mathf.SmoothStep(0f, 1f, hunch) * (1f - Mathf.Max(RunCarryWeight(), crouchCarry));
            Hunch(hunchW);
            var support = handIK != null && handIK.HasAnimatedHand ? handIK.AnimatedLeftHand : leftHand.position;
            var along = support + transform.forward * AimAhead - rightHand.position;
            if (along.sqrMagnitude < 0.0025f) return;
            var rotation = Quaternion.LookRotation(along, transform.up);
            // Running, the rifle is not pointed: it is carried low and ready, muzzle down and to the left, which is
            // where the run clip's own hands lead (held out level in front it looked like a bar pushed ahead of
            // him; a high port puts it across his face because the clip keeps the trigger hand at chest height).
            // The carry eases in and out with the run clip.
            float carry = RunCarryWeight();
            if (carry > 0f) rotation = Quaternion.Slerp(rotation, transform.rotation * Quaternion.Euler(RunCarryEuler), carry);
            // Moving off again after a halt, the rifle goes from the shoulder straight into the carry, never through the
            // clip's hand line: the shoulder eased out while the carry was still easing in, and for ~0.4 s the barrel
            // swung back across the chest with the wrists bent 60-75 degrees (2026-12-06). The shoulder now holds what
            // the carry has not taken yet. (Carried from the start, the aiming arms' clip bent them even more.) Halting,
            // the same the other way: the shoulder takes what the carry gives up (the 0.1 s settle left it in the hand line).
            bool offTheShoulder = CrouchCarryOverride && CrouchAdvance && ShoulderAim && ((state == State.Advance && (Halted || shoulderTurn > 0f)) || (state == State.Retreat && shoulderTurn > 0f));
            if (offTheShoulder) shoulderW = Mathf.Max(shoulderW, 1f - crouchCarry);
            float carryTurn = offTheShoulder ? 1f : crouchCarry;
            // advancing: port arms, and it rocks with the stride. The muzzle dips at each footfall and swings toward the leading leg
            if (carryTurn > 0f)
            {
                // the rock goes with the run: half in the shoulder it followed the aiming clip's time, the muzzle swaying while he stood
                float rock = offTheShoulder ? crouchCarry : 1f;
                var euler = CrouchCarryEuler + rock * new Vector3(CrouchRock.x * Mathf.Sin(stride * 2f), CrouchRock.y * Mathf.Sin(stride), CrouchRock.z * Mathf.Sin(stride));
                rotation = Quaternion.Slerp(rotation, transform.rotation * Quaternion.Euler(euler), carryTurn);
            }
            // Running, the wood passes above and to the left of the trigger wrist: the palm, not the wrist bone, lies
            // on it (with the wrist on the axis the hand sat on top of the receiver). Aiming keeps the clip's grip.
            var grip = rightHand.position + rotation * new Vector3(-TriggerWrist.x * carry, -TriggerWrist.y * carry, GripForward);
            // the rifle's grip point (behind its centre on the local z axis) goes to the grip
            var gripLocal = rifleCentreLocal + Vector3.back * GripBehindCentre;
            rifle.SetPositionAndRotation(grip - rotation * Vector3.Scale(gripLocal, rifle.lossyScale), rotation);
            // shouldered: the butt-plate in the hollow of the right shoulder, the barrel toward what he aims at
            if (shoulderW <= 0f) weldSmooth = 0f;   // off the shoulder: the next weld starts from nothing
            if (shoulderW > 0f && rightShoulder != null)
            {
                var bladed = Quaternion.AngleAxis(BladeYaw * shoulderW, transform.up) * transform.rotation;   // chest axes after Blade
                var pocket = rightShoulder.position + bladed * ((Smg ? ShoulderPocket + SmgPocketShift : ShoulderPocket + RiflePocketShift) + PocketProbe);
                var to = (owner != null ? owner.AimPointFor(this) : pocket + transform.forward * 10f) - pocket;
                var aimRotation = to.sqrMagnitude > 0.01f ? Quaternion.LookRotation(to, transform.up) : transform.rotation;
                if (hunchW > 0f) aimRotation = Quaternion.AngleAxis(HunchMuzzle * hunchW, transform.right) * aimRotation; // low ready while he waits
                var shouldered = pocket - aimRotation * Vector3.Scale(buttLocal, rifle.lossyScale);
                rotation = Quaternion.Slerp(rifle.rotation, aimRotation, shoulderW);
                rifle.SetPositionAndRotation(Vector3.Lerp(rifle.position, shouldered, shoulderW), rotation);
                // the cheek on the stock: the eye is brought onto the sights (down, or up where the clip's bowed head was
                // already too low and the face went into the wood)
                if (bladeNeck != null && bladeHead != null)
                {
                    // waiting hunched behind cover, muzzle down: no weld (API review 3b). The weight moves at most 0-1 in a
                    // quarter second: hunchW and the shouldering can jump in a frame and the eye jumped up to 10 cm with them
                    weldSmooth = Mathf.MoveTowards(weldSmooth, shoulderW * (1f - hunchW), Time.deltaTime * WeldRate);
                    SightOnStock(Mathf.Min(weldSmooth, shoulderW));
                }
            }
            // muzzle flash and shot origin follow the barrel end
            if (muzzle != null) muzzle.SetPositionAndRotation(rifle.TransformPoint(rifleCentreLocal + Vector3.forward * (Smg ? smgMuzzleAhead : MuzzleAhead)), rotation);
            // support hand under the fore-end, palms onto the wood, fingers closed round it. First only while running;
            // seen close in the flare sequence the aiming clips also left the support hand open and floating under
            // the rifle (2026-11-13), so the hands now always hold it while he is alive.
            // the halted shot waits for the whole shouldering: the rifle in the pocket and the body turned in (2026-12-06,
            // API lead review 1: the hand-over put the rifle up at once while the body still turned for ~0.4 s)
            shoulderNow = Mathf.Min(shoulderW, bladeW);
            if (handIK != null) { handIK.Shoulder = shoulderW; handIK.Shape(1f, 1f - Mathf.Max(carry, crouchCarry), crouchCarry); }
        }

        // hunched behind the cover: the back rounds forward (spine and chest), the head goes down behind it
        void Hunch(float w)
        {
            if (w <= 0f || bladeSpine == null) return;
            var right = transform.right;
            bladeSpine.rotation = Quaternion.AngleAxis(HunchSpine * 0.6f * w, right) * bladeSpine.rotation;
            if (bladeChest != null) bladeChest.rotation = Quaternion.AngleAxis(HunchSpine * 0.4f * w, right) * bladeChest.rotation;
            if (bladeHead != null) bladeHead.rotation = Quaternion.AngleAxis(HunchHead * w, right) * bladeHead.rotation;
        }

        // Period footage and accounts (2026-11-15): a 1950 rifleman going forward under fire stoops low and carries
        // the rifle in both hands across the body (port arms); a butt held in the shoulder on the run is a modern habit.
        // The clip stands him fairly upright, so the chest is bent forward here and the head lifted back to look
        // where he runs.
        public static float CrouchStoop = 12f, CrouchHandBob = 0.012f;
        Transform stoopSpine, stoopNeck;
        bool StoopBones()
        {
            if (animator == null || !animator.isHuman) return false;
            if (stoopSpine == null) { stoopSpine = animator.GetBoneTransform(HumanBodyBones.Spine); stoopNeck = animator.GetBoneTransform(HumanBodyBones.Neck) ?? animator.GetBoneTransform(HumanBodyBones.Head); }
            return stoopSpine != null;
        }
        void Stoop(float weight)
        {
            if (weight <= 0f || CrouchStoop == 0f || !StoopBones()) return;
            stoopSpine.rotation = Quaternion.AngleAxis(CrouchStoop * weight, transform.right) * stoopSpine.rotation;
            if (stoopNeck != null) stoopNeck.rotation = Quaternion.AngleAxis(-CrouchStoop * 0.7f * weight, transform.right) * stoopNeck.rotation;
        }

        // 2026-12-02 (사진: 내리막에서 평지 질주처럼 상체를 20~30° 숙였다): 달리는 쪽 DownhillLook(m) 앞과 발밑의 땅 높이 차로 내리막을 재서
        // DownhillFull 기울기에서 상체를 DownhillLean 만큼 뒤로 세운다(고개는 앞을 보게 일부 되돌림).
        public static float DownhillLook = 1.2f, DownhillFull = 0.35f, DownhillLean = 20f, DownhillRate = 3f;
        float downhill;
        void LeanBackDownhill(float weight)
        {
            if (weight <= 0f || DownhillLean == 0f || !StoopBones()) return;
            if (ground == null) ground = Terrain.activeTerrain;
            var heading = Vector3.ProjectOnPlane(agent.enabled && agent.velocity.sqrMagnitude > 0.25f ? agent.velocity : transform.forward, Vector3.up);
            float grade = ground != null && heading.sqrMagnitude > 1e-4f   // 내리막이면 +
                ? (ground.SampleHeight(transform.position) - ground.SampleHeight(transform.position + heading.normalized * DownhillLook)) / DownhillLook : 0f;
            downhill = Mathf.MoveTowards(downhill, Mathf.Clamp01(grade / DownhillFull), Time.deltaTime * DownhillRate);
            float lean = DownhillLean * downhill * weight;
            if (lean <= 0.01f) return;
            stoopSpine.rotation = Quaternion.AngleAxis(-lean, transform.right) * stoopSpine.rotation;
            if (stoopNeck != null) stoopNeck.rotation = Quaternion.AngleAxis(lean * 0.4f, transform.right) * stoopNeck.rotation;
        }

        // how far into the crouched run he is, eased (drives the stoop and the port-arms carry)
        void FollowCrouchRun()
        {
            if (animator == null) return;
            crouchTurn = Mathf.MoveTowards(crouchTurn, StateWeight(CrouchRunStateId), Time.deltaTime * 4f);
        }

        // How much of the given state is on screen (follows the controller's cross-fades).
        float StateWeight(int stateId)
        {
            if (animator == null || state == State.Dead) return 0f;
            bool now = animator.GetCurrentAnimatorStateInfo(0).shortNameHash == stateId;
            if (!animator.IsInTransition(0)) return now ? 1f : 0f;
            bool next = animator.GetNextAnimatorStateInfo(0).shortNameHash == stateId;
            float t = Mathf.SmoothStep(0f, 1f, animator.GetAnimatorTransitionInfo(0).normalizedTime);
            return now ? (next ? 1f : 1f - t) : next ? t : 0f;
        }

        void KeepFeetOnGround()
        {
            if (!GroundFeet || model == null || leftFoot == null || rightFoot == null) return;
            if (ground == null) ground = Terrain.activeTerrain;
            if (ground == null) return;
            // the bones already include last frame's offset, so this is the gap as it stands now
            float lowest = Mathf.Min(SoleGap(leftFoot, leftToes), SoleGap(rightFoot, rightToes));
            // Kneeling (aim or fire from a crouch), the down knee is on the ground too. With the feet alone, on a
            // slope the front toes touched first and the knee and the rear foot hung 20-25 cm in the air (2026-11-16).
            float kneel = Mathf.Max(StateWeight(CrouchAimStateId), StateWeight(FireCrouchStateId));
            // The clip holds that knee 8-14 cm above the plane of the front sole, so the body is set down on the
            // down knee and the toes of that leg instead, and the front foot is kept on top of the ground by the
            // foot IK (EnemyHandIK.Kneel), bending that knee a little more.
            if (kneel > 0f && leftKnee != null && rightKnee != null)
            {
                float left = KneeGap(leftKnee), right = KneeGap(rightKnee);
                var downToes = left < right ? leftToes : rightToes;
                float rest = Mathf.Min(left, right) - KneeClear;
                if (downToes != null) rest = Mathf.Min(rest, downToes.position.y - toeSole - (ground.SampleHeight(downToes.position) + ground.transform.position.y));
                lowest = Mathf.Lerp(lowest, rest, kneel);
            }
            if (handIK != null) { handIK.Kneel = kneel; handIK.SoleHeight = footSole; }
            lastKneel = kneel;
            float target = Mathf.Clamp(groundOffset - lowest, GroundLowest, GroundHighest);
            groundOffset = Mathf.Lerp(groundOffset, target, 1f - Mathf.Exp(-GroundRate * Time.deltaTime));
            // 2026-12-02 (사진: 돌격 동작의 긴 체공에 두 발이 15~20 cm 떠 있었다 — 위 따라가기가 0.07초 늦어서): 낮은 쪽 발이 FlightAllow 넘게
            // 뜨면 넘은 만큼 바로 내리고, 그래서 착지한 발이 SinkAllow 넘게 묻히면 바로 올린다
            if (state != State.Dead)
            {
                if (lowest > FlightAllow) groundOffset = Mathf.Min(groundOffset, Mathf.Clamp(groundOffset - (lowest - FlightAllow) * (1f - kneel), GroundLowest, GroundHighest));
                else if (lowest < -SinkAllow && kneel <= 0f) groundOffset = Mathf.Min(GroundHighest, groundOffset - lowest - SinkAllow);
            }
            model.localPosition = modelRest + model.parent.InverseTransformVector(Vector3.up * groundOffset);
        }

        float KneeGap(Transform knee) => knee.position.y - (ground.SampleHeight(knee.position) + ground.transform.position.y);

        float SoleGap(Transform foot, Transform toes)
        {
            float sole = foot.position.y - footSole;
            if (toes != null) sole = Mathf.Min(sole, toes.position.y - toeSole);
            var p = foot.position;
            return sole - (ground.SampleHeight(p) + ground.transform.position.y);
        }

        // How much of the Run state is on screen (follows the controller's cross-fades).
        float RunCarryWeight()
        {
            if (animator == null || state == State.Dead) return 0f;
            bool now = animator.GetCurrentAnimatorStateInfo(0).shortNameHash == RunStateId;
            if (!animator.IsInTransition(0)) return now ? 1f : 0f;
            bool next = animator.GetNextAnimatorStateInfo(0).shortNameHash == RunStateId;
            float t = Mathf.SmoothStep(0f, 1f, animator.GetAnimatorTransitionInfo(0).normalizedTime);
            return now ? (next ? 1f : 1f - t) : next ? t : 0f;
        }

        // Let go of the rifle: it falls and settles on the ground with the body, then is cleared with it.
        void DropRifle()
        {
            if (rifle == null || rifleDropped) return;
            rifleDropped = true;
            if (handIK != null) handIK.Holding = false;
            // under the director, so ClearAll removes it with the bodies on retry / checkpoint
            rifle.SetParent(owner != null ? owner.transform : null, true);
            rifle.gameObject.layer = 2; // Ignore Raycast: never blocks sight lines or shots
            var box = rifle.gameObject.AddComponent<BoxCollider>();
            // 2026-11-27: fitted to the rifle's mesh (unfitted, with the mesh on a child it was a 1 m cube: the rifle stood on end)
            DroppedRifle.FitBox(box, rifle, rifle.GetComponentInChildren<MeshFilter>());
            var rb = rifle.gameObject.AddComponent<Rigidbody>();
            rb.mass = 4f;
            rb.linearDamping = 0.2f;
            rb.angularDamping = 0.6f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            // thrown clear to one side: dropped straight down (as it was until 2026-11-15) the body came down on top of
            // it and it lay run through his chest in the flare's last shot. Only a little upward: tossed up at 1.3 m/s
            // it hung at head height for a third of a second after the man was already down (2026-11-17 evening).
            rb.linearVelocity = transform.right * (Random.value < 0.5f ? -1f : 1f) * Random.Range(1.7f, 2.3f) + transform.forward * Random.Range(0.2f, 0.7f) + Vector3.up * 0.35f;
            rb.angularVelocity = Random.insideUnitSphere * 2.5f;
            if (body != null) Physics.IgnoreCollision(box, body);
            // 2026-11-27: it comes to rest on its own (DroppedRifle: frozen once still or asleep, laid flat if it stands
            // up more than 25 degrees), no longer frozen mid-lean when the body settles
            DroppedRifle.Attach(rifle.gameObject, rb, box, ragdoll);
            // 2026-11-18: the rifle stays where it fell for the rest of the run (EnemyDirector clears it with the body).
            if (owner == null) Destroy(rifle.gameObject, 8f);
        }

        // ---- the fallen stay (2026-11-18): the fight leaves its dead on the field until the run ends ----
        public float FellAt => deathTime;
        public bool Settled { get; private set; }
        public static event Action<EnemyAgent> BodySettled;
        public bool Fallen { get; private set; }

        // Once he has come to rest the pose is frozen: no animator, no foot or hand solving. The rifle he dropped
        // freezes itself when it has come to rest (DroppedRifle, 2026-11-27): cut off here it froze leaning on end.
        public void Settle()
        {
            if (Settled) return;
            Settled = true;
            if (ragdoll != null) ragdoll.Freeze();
            BodySettled?.Invoke(this); // where he lies now: the ground under him takes a stain (BattleDecals, 2026-11-26)
            if (animator != null)
            {
                var rest = animator.GetComponent<LyingBodyRest>();
                if (rest != null) rest.enabled = false;
                if (handIK != null) handIK.enabled = false;
                animator.enabled = false;
                foreach (var skin in animator.GetComponentsInChildren<SkinnedMeshRenderer>()) skin.updateWhenOffscreen = false;
            }
            // a rifle without its own rest keeper (should not happen): frozen here as before
            if (rifle != null && rifleDropped && rifle.GetComponent<DroppedRifle>() == null)
            {
                var rb = rifle.GetComponent<Rigidbody>();
                if (rb != null) Destroy(rb);
                var box = rifle.GetComponent<BoxCollider>();
                if (box != null) Destroy(box);
            }
            enabled = false;
        }

        // Removes the body and the rifle he dropped.
        public void Remove()
        {
            if (rifle != null && rifleDropped) Destroy(rifle.gameObject);
            Destroy(gameObject);
        }

        // 2026-12-01 기관단총수: 모신나강 메시는 손 · 개머리판 계산에만 남기고(화면에서 숨김) 같은 자리에 PPSh-41 을 겹친다.
        // 두 총은 방아쇠(z 0.04)와 개머리판 끝(z -0.30)이 거의 같은 자리라 오른손 · 견착 · 조준 자세가 그대로 맞고, 왼손은 총열 덮개를 쥔다.
        // 쓰러져 소총이 떨어질 때도 PPSh 는 그 자식이라 함께 떨어진다.
        public bool Smg { get; private set; }
        // 2026-12-01 밤 이동 감시병: 엄폐한 채 지켜보기만 한다 (스스로 쏘거나 전진하지 않음). 들켰을 때 SentryFire 로 일어나 쏘는 모습만.
        public bool Sentry { get; set; }
        public Vector3 MuzzlePosition => muzzle != null ? muzzle.position : transform.position + Vector3.up * 1.2f;
        public void SentryFire()
        {
            if (!Alive) return;
            FacePlayer();
            Standing = true;
            standUntil = Time.time + 1.2f;
            if (animator != null) animator.SetTrigger(FireId);
        }

        // 2026-12-02 기관단총 점사: 연사 소리 속 각 발(onsets, 초)에 맞춰 섬광을 잇는다. 끝날 때까지 서 있고, 전진 중이면 멈춰 있다.
        float[] burst; int burstNext; float burstStart;
        public void BeginBurst(float[] onsets)
        {
            if (onsets == null || onsets.Length < 2) return;
            burst = onsets; burstNext = 1; burstStart = Time.time;
            float end = Time.time + onsets[onsets.Length - 1] + 0.25f;
            standUntil = Mathf.Max(standUntil, end);
            if (advanceHaltUntil > 0f) advanceHaltUntil = Mathf.Max(advanceHaltUntil, end);
        }

        void TickBurst()
        {
            if (burst == null) return;
            for (float t = Time.time - burstStart; burstNext < burst.Length && t >= burst[burstNext]; burstNext++) owner.SmgRound(this);
            if (burstNext >= burst.Length) burst = null;
        }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public string DebugState => state.ToString();   // 점검용: 전진 · 엄폐 · 후퇴
#endif
        public void ArmWithSmg(GameObject model)
        {
            if (Smg || rifle == null || model == null) return;
            var mosinMeshes = rifle.GetComponentsInChildren<MeshFilter>(true);   // PPSh 를 붙이기 전: 오른손 보정 비교용
            foreach (var r in rifle.GetComponentsInChildren<Renderer>(true)) r.forceRenderingOff = true;
            var smg = Instantiate(model, rifle);
            smg.name = "SMG_PPSh41";
            smg.transform.localPosition = Vector3.zero; smg.transform.localRotation = Quaternion.identity; smg.transform.localScale = Vector3.one;
            foreach (var c in smg.GetComponentsInChildren<Collider>(true)) Destroy(c);
            // 2026-12-02: 섬광은 PPSh 총열 끝에서 (모신나강 총구 자리는 PPSh 보다 한 뼘 넘게 앞 허공이었다) — 모델 앞 끝까지의 거리
            float front = float.MinValue;
            foreach (var mf in smg.GetComponentsInChildren<MeshFilter>())
            {
                var b = mf.sharedMesh != null ? mf.sharedMesh.bounds : default;
                for (int i = 0; i < 8; i++)
                {
                    var corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1));
                    front = Mathf.Max(front, rifle.InverseTransformPoint(mf.transform.TransformPoint(corner)).z);
                }
            }
            if (front > float.MinValue) smgMuzzleAhead = front - rifleCentreLocal.z;
            // the cheek and the butt go onto the PPSh's own sights and butt-plate, not the hidden Mosin's (API review 3, 4: the
            // eye was being brought onto the Mosin's rear sight)
            foreach (var mf in smg.GetComponentsInChildren<MeshFilter>())
            {
                if (mf.sharedMesh == null) continue;
                float sy = Mathf.Max(1e-4f, rifle.lossyScale.y);
                buttLocal = ButtPlate(mf); sightY = SightTop(mf);
                combY = CombTop(mf, (ShoulderPocket.z + SmgPocketShift.z - PocketZSolved) / sy);
                // (API 5차 a) 가늠자 + 상수가 아니라 뺨 자리 빗 기준: 같은 눈-빗 거리에서 PPSh 얼굴이 더 들어갔다
                eyeAim = float.IsNaN(combY) ? sightY + SmgEyeAbove / sy : Mathf.Max(sightY, combY + (EyeOverComb + SmgCombMargin) / sy);
                if (LogSights) Debug.Log($"[sight] {name} PPSh mesh={mf.sharedMesh.name} readable={mf.sharedMesh.isReadable} sightY={sightY * 100f:F2}cm combY={combY * 100f:F2}cm eyeAim={eyeAim * 100f:F2}cm butt={buttLocal * 100f}");
                break;
            }
            Smg = true;
            if (handIK != null) { handIK.SupportShift = SmgSupportShift; handIK.TriggerShift = TriggerShiftFor(mosinMeshes, smg.GetComponentsInChildren<MeshFilter>()); }
        }
        // the Mosin's fore-end grip put the PPSh support palm 6-7 mm into the drum's front rim (API review 6, measured; 3.5 cm left 3 mm)
        public static Vector3 SmgSupportShift = new Vector3(0f, 0f, 0.045f);
        // (API 5차 c) RightAim 은 모신 손목에서 풀었다. PPSh 손목이 손이 쥐는 자리에서 더 두꺼워 손이 16 mm 나무 속.
        // 게임 쪽 보정: 손목 단면 가운데→손목 방향으로, PPSh 표면이 모신보다 더 나온 만큼 손을 민다. 정식 재풀이는 다음 작업.
        public static Vector3 SmgTriggerShift = Vector3.zero;   // 0 이 아니면 이 값을 그대로 쓴다(총 좌표, m)
        public static float SmgTriggerShiftLeast = 0.008f, SmgTriggerShiftMost = 0.03f;
        // (API 6차 c) 메시 비교 (0.97,-0.62) cm 로 16.1 -> 11.4 mm (0.41 mm/mm, 방향 틀림). 같은 정점·평면으로 푼 바깥 법선 (0.84, 0.55),
        // 최대 11.7 -> 1 mm 에 10.7 mm 더 -> 합계 (1.87, -0.03) cm
        public static Vector3 SmgTriggerShiftSolved = new Vector3(0.0187f, 0f, 0f);
        Vector3 TriggerShiftFor(MeshFilter[] mosin, MeshFilter[] ppsh)
        {
            if (SmgTriggerShift != Vector3.zero) return SmgTriggerShift;
            var w = EnemyGrips.RightAim.Wrist;
            float z0 = w.z - 0.02f, z1 = w.z + 0.06f;   // 손목 관절 뒤 2 cm ~ 손바닥 앞 6 cm
            Vector2 lo = new Vector2(float.MaxValue, float.MaxValue), hi = -lo;
            foreach (var p in Slab(mosin, z0, z1)) { lo = Vector2.Min(lo, p); hi = Vector2.Max(hi, p); }
            if (lo.x > hi.x) { if (LogSights) Debug.Log($"[grip] {name} no Mosin section"); return Vector3.zero; }
            var mid = (lo + hi) * 0.5f;
            var dir = new Vector2(w.x, w.y) - mid;
            dir = dir.sqrMagnitude > 2.5e-5f ? dir.normalized : new Vector2(0.7071f, -0.7071f);
            float Reach(MeshFilter[] mfs)
            {
                float r = float.MinValue;
                foreach (var p in Slab(mfs, z0, z1)) if ((p - mid).sqrMagnitude < 0.0025f) r = Mathf.Max(r, Vector2.Dot(p - mid, dir));   // 손목 5 cm 안(드럼·방아쇠울 제외)
                return r;
            }
            float a = Reach(mosin), b = Reach(ppsh);
            var shift = a > float.MinValue && b > float.MinValue && b > a ? new Vector3(dir.x, dir.y, 0f) * (b - a) : Vector3.zero;
            bool used = shift.magnitude >= SmgTriggerShiftLeast && shift.magnitude <= SmgTriggerShiftMost;
            if (LogSights) Debug.Log($"[grip] {name} wrist={w * 100f} mid={mid * 100f} dir={dir} mosin={a * 100f:F2}cm ppsh={b * 100f:F2}cm shift={shift * 100f} used={used}");
            if (LogSights) Debug.Log($"[grip] {name} solved={SmgTriggerShiftSolved * 100f} (mesh value logged only)");
            return SmgTriggerShiftSolved;
        }
        System.Collections.Generic.IEnumerable<Vector2> Slab(MeshFilter[] mfs, float z0, float z1)
        {
            foreach (var mf in mfs)
            {
                if (mf == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable) continue;
                var m = rifle.worldToLocalMatrix * mf.transform.localToWorldMatrix;
                foreach (var v in mf.sharedMesh.vertices) { var p = m.MultiplyPoint3x4(v); if (p.z >= z0 && p.z <= z1) yield return new Vector2(p.x, p.y); }
            }
        }
        float smgMuzzleAhead = MuzzleAhead;

        public void Init(EnemyDirector director, WaveConfig waveConfig, Transform cover)
        {
            owner = director;
            config = waveConfig;
            health = config.health;
            agent.speed = baseSpeed = config.moveSpeed * (owner != null ? owner.SpeedScale() : 1f);
            MoveToCover(cover);
        }

        public void MoveToCover(Transform cover)
        {
            if (!Alive || Retreating) return;
            if (owner != null) owner.ReleaseAim(this);
            Cover = cover;
            state = State.Advance;
            shotPending = false;   // 2026-12-05: 일어서던 사격이 다음 엄폐에 닿는 프레임으로 넘어가 앉은 채 바로 쏘지 않게
            // 2026-12-02 (사진: 엄폐에서 나오자마자 멈춰 쐈다 — 엄폐 동안 사격 시간이 지나 있었다): 다시 달릴 때 새로 정한다
            if (config != null) nextAdvanceShot = Time.time + Random.Range(config.advanceFireMin, config.advanceFireMax) * 0.5f;
            advanceHaltUntil = 0f; advanceShotAt = -1f;
            Standing = true;
            agent.isStopped = false;
            agent.SetDestination(cover.position);
        }

        public void Retreat(Transform point)
        {
            if (!Alive || Retreating) return;
            if (owner != null) owner.ReleaseAim(this);
            state = State.Retreat;
            Standing = true;
            agent.speed = config.retreatSpeed;
            agent.isStopped = false;
            agent.SetDestination(point.position);
        }

        void Update()
        {
            if (state == State.Dead)
            {
                CarryOn();
                // 그레이박스 쓰러짐: 0.6초 동안 뒤로 눕는다 (A_KPA_Death_01 대신)
                if (animator == null)
                    model.localRotation = Quaternion.Euler(Mathf.Lerp(0f, -88f, Mathf.Clamp01((Time.time - deathTime) / 0.6f)), 0f, 0f);
                return;
            }

            TickBurst();
            switch (state)
            {
                case State.Advance:
                    if (!agent.pathPending && agent.remainingDistance <= 0.6f) { advanceHaltUntil = 0f; EnterCover(); break; }
                    UpdateAdvanceFire();
                    // 2026-12-02 (사진: 엄폐 0.6 m 앞에서 3.4 m/s 로 달리다 0.1초 안에 무릎 쏴로 뚝 바뀌었다): BrakeFrom(m) 앞부터 감속해 마지막 걸음은 BrakeSpeed
                    if (!agent.pathPending)
                    {
                        float full = baseSpeed;   // 2026-12-05: 매 프레임 새 난수를 뽑아 속도가 떨리고 사람마다 준 차이가 사라졌다 — 생성 때 정한 값
                        agent.speed = Mathf.Lerp(Mathf.Min(BrakeSpeed, full), full, Mathf.SmoothStep(0f, 1f, (agent.remainingDistance - 0.6f) / (BrakeFrom - 0.6f)));
                    }
                    break;
                case State.Cover:
                    UpdateCover();
                    break;
                case State.Retreat:
                    if (!agent.pathPending && agent.remainingDistance <= 1.5f) Leave();
                    break;
            }

            ApplyPose();
        }

        void EnterCover()
        {
            state = State.Cover;
            advanceShotAt = -1f;
            agent.isStopped = true;
            coverAt = Time.time;
            Standing = false;
            coverUntil = Time.time + Random.Range(config.coverHoldMin, config.coverHoldMax);
            nextShot = Time.time + Random.Range(config.fireIntervalMin, config.fireIntervalMax) * 0.5f;
        }

        void UpdateCover()
        {
            FacePlayer();
            if (Sentry)
            {
                // 감시병: 어둠 속에선 낮춰 숨고, 조명탄이 밝으면 고개를 들어 이쪽을 살핀다(빛 속에 윤곽이 드러남).
                // 쏘는 모습(SentryFire) 뒤에도 잠깐 일어서 있다.
                Standing = owner.Illumination > 0.3f || Time.time < standUntil;
                return;
            }
            // under the barrage and in the breather after it nobody fires: he keeps down
            if (owner.HoldFire) { shotPending = false; nextShot = Mathf.Max(nextShot, Time.time + Random.Range(0.6f, 1.6f)); }
            // 2026-12-01: 일어서 몸을 드러낸 플레이어에게는 오래 기다리지 않고 곧 일어나 쏜다 (드러내면 맞는다)
            else if (!shotPending && owner.PlayerExposed && nextShot - Time.time > owner.ExposedMaxWait)
                nextShot = Time.time + Random.Range(Mathf.Min(0.6f, owner.ExposedMaxWait), owner.ExposedMaxWait);
            if (!shotPending && Time.time >= nextShot)
            {
                Standing = true; // 일어나서 쏜다 (엄폐물 위로 몸이 보인다)
                shotPending = true;
                standUntil = Time.time + standUpBeforeShot;
            }
            if (shotPending && Time.time >= standUntil)
            {
                shotPending = false;
                Shoot();
                standUntil = Mathf.Max(standUntil, Time.time + stayUpAfterShot);   // 점사면 끝날 때까지
                nextShot = Time.time + Random.Range(config.fireIntervalMin, config.fireIntervalMax);
            }
            if (!shotPending && Standing && Time.time >= standUntil) Standing = false;
            if (Time.time >= coverUntil && !shotPending)
            {
                coverUntil = Time.time + Random.Range(config.coverHoldMin, config.coverHoldMax);
                owner.RequestAdvance(this);
            }
        }

        // He faces whoever he is firing at: the player, or (when enough rifles are on the player already) the
        // nearest man in the trench.
        void FacePlayer()
        {
            var to = owner.AimPointFor(this) - transform.position;
            to.y = 0f;
            if (to.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(to), 240f * Time.deltaTime);
        }

        // 2026-12-01 전진하며 쏨: 실제 공격은 달리기만 하지 않고 멈춰 엄호 사격을 했다. 3~6초마다(플레이어가 서 있으면 더 자주),
        // 90 m 안이면 잠깐 멈춰 한 발 쏘고 다시 달린다. 포격 중 사격 금지는 그대로 지킨다.
        float nextAdvanceShot = -1f, advanceHaltUntil, advanceShotAt = -1f, advanceHaltAt = -99f;
        // 2026-12-02 (사진: 달리는 다리 그대로 허리춤에서 쏘고, 멈춘 동안 다리가 제자리에서 뛰고, 플레이어 쪽으로 한 프레임만 돌았다):
        // 멈추면 서서 겨누는 동작으로 넘어가(ApplyPose) 매 프레임 플레이어 쪽으로 돌며 총을 어깨에 올리고 AdvanceRaise 초에 쏜다.
        public static float AdvanceRaise = 0.45f, AdvanceAimBlend = 0.25f, ShotWaitMost = 0.6f;
        float shoulderNow;   // how far the rifle was in the shoulder last frame (what the hand IK got)
        bool Halted => state == State.Advance && advanceHaltUntil > Time.time;
        void UpdateAdvanceFire()
        {
            if (advanceHaltUntil > 0f)
            {
                FacePlayer();
                // 2026-12-06 (API 리드 검수: 견착이 끝나기 전에 쏘기 시작했다): 개머리판이 어깨에 닿을 때까지 사격을 미루고, 미룬 만큼 멈춤도 늘린다
                if (advanceShotAt > 0f && Time.time >= advanceShotAt && ShoulderAim && shoulderNow < 0.98f && Time.time - advanceShotAt < ShotWaitMost)
                    advanceHaltUntil += Time.deltaTime;
                else if (advanceShotAt > 0f && Time.time >= advanceShotAt) { advanceShotAt = -1f; if (!owner.HoldFire) Shoot(); }
                if (Time.time < advanceHaltUntil) return;
                advanceHaltUntil = 0f;
                if (agent != null && agent.isOnNavMesh) agent.isStopped = false;
                return;
            }
            if (nextAdvanceShot < 0f) nextAdvanceShot = Time.time + Random.Range(config.advanceFireMin, config.advanceFireMax) * 0.5f;
            if (owner == null || owner.HoldFire || Time.time < nextAdvanceShot) return;
            nextAdvanceShot = Time.time + Random.Range(config.advanceFireMin, config.advanceFireMax) * (owner.PlayerExposed ? 0.6f : 1f);
            if (Vector3.Distance(transform.position, owner.PlayerEye) > config.advanceFireRange) return;
            // 몸을 바로 세운다: isStopped 만으로는 감속하며 0.5 m 더 미끄러져 나갔다(사진, 12-02)
            if (agent != null && agent.isOnNavMesh) { agent.isStopped = true; agent.velocity = Vector3.zero; }
            FacePlayer();
            advanceHaltAt = Time.time;
            advanceShotAt = Time.time + AdvanceRaise;
            advanceHaltUntil = Time.time + AdvanceRaise + config.advanceHaltSeconds;
        }

        void Shoot()
        {
            owner.EnemyShot(this, muzzle.position);
            if (animator != null) animator.SetTrigger(FireId);
        }

        void SeedPhase()
        {
            phaseSeeded = true;
            var first = animator.GetCurrentAnimatorStateInfo(0);
            // Sent in on the advance, he starts in the controller's standing aim with the rifle in the shoulder, so his
            // first steps take it from the shoulder into the carry: in the aim with neither, the hands sat on the
            // clip's hand line and the wrists bent 50-100 degrees for ~0.3 s. (Started in the crouched run at a
            // standstill, the controller dropped him to the kneeling aim and up again.) 2026-12-06
            if (CrouchAdvance && CrouchCarryOverride && ShoulderAim && state == State.Advance) shoulderTurn = 1f;
            if (first.fullPathHash != 0 && !animator.IsInTransition(0)) animator.Play(first.fullPathHash, 0, stridePhase);
        }

        void ApplyPose()
        {
            if (animator != null)
            {
                float speed = agent.velocity.magnitude;
                animator.SetFloat(SpeedId, speed);
                // his own place in the state he spawned in (all of a wave used to start their idle on the same frame)
                if (!phaseSeeded && animator.isInitialized) SeedPhase();
                int current = animator.GetCurrentAnimatorStateInfo(0).shortNameHash;
                // 전진은 숙인 달리기, 철수는 선 달리기 (2026-11-13).
                // 2026-11-23 (사용자 지시 "달리기 모션이 어색한 부분도 고치고"), 1초에 30장 기록으로 본 세 가지:
                //  - 서 있다 떠날 때 컨트롤러가 Idle_Aim → Walk를 먼저 거쳐, 걷는 동작으로 3.7 m/s를 미끄러져 갔다
                //    (전환 중에는 숙인 달리기로 넘기지 않았다). 이제 움직이기 시작하면 전환 중이어도 바로 넘긴다.
                //  - 엄폐에 닿아 속도가 0.1 m/s로 떨어질 때까지 제자리에서 달렸다. 서기 시작하면 바로 조준 자세로 넘긴다.
                //  - 여럿이 같은 박자 · 같은 자세로 달렸다(복제한 것처럼 보인다). 사람마다 걸음의 시작 위치를 달리한다.
                bool turning = animator.IsInTransition(0);
                int next = turning ? animator.GetNextAnimatorStateInfo(0).shortNameHash : 0;
                bool inRun = current == CrouchRunStateId || current == RunStateId || current == WalkStateId;
                if (CrouchAdvance)
                {
                    if (Halted && !turning && inRun)
                        animator.CrossFadeInFixedTime(IdleAimStateId, AdvanceAimBlend, 0, stridePhase * CoverAimPhaseSeconds);   // 2026-12-02 멈춰 쏘기: 서서 겨눔
                    else if (state == State.Advance && !Halted && speed > MoveFrom && current != CrouchRunStateId && next != CrouchRunStateId)
                        animator.CrossFadeInFixedTime(CrouchRunStateId, MoveBlend, 0, stridePhase * 0.75f);
                    else if (state == State.Retreat && speed > MoveFrom && current != RunStateId && next != RunStateId)
                        animator.CrossFadeInFixedTime(RunStateId, MoveBlend, 0, stridePhase * 0.7f);
                    else if (state == State.Cover && speed < StopBelow && !turning && inRun)
                        animator.CrossFadeInFixedTime(Standing ? IdleAimStateId : CrouchAimStateId, CoverSettleBlend, 0, stridePhase * CoverAimPhaseSeconds);
                }
                // 달리기 상태에서만 지면 속도에 재생 속도를 맞춘다 (사격 · 피격 등 다른 동작은 사람마다 ±8 % 다른 박자, 2026-11-27)
                animator.speed = current == RunStateId ? Mathf.Clamp(speed / runFootSpeed, MinRunAnimSpeed, MaxRunAnimSpeed)
                    : current == CrouchRunStateId ? Mathf.Clamp(speed / crouchFootSpeed, MinCrouchAnimSpeed, MaxCrouchAnimSpeed) : pace;
                // 2026-12-02 (사진): 컨트롤러의 숙임 · 조준 전환(0.05초)이 먼저 걸려 무릎 쏴로 뚝 바뀌었다 → 달리는 동작에서 조준으로 섞기 전에는 그 값을
                // 켜지 않는다. 빠르기는 섞기에도 걸려 0.25배면 섞기가 1초로 늘어 든 발이 떠 있었다 → 엄폐 도착 0.6배까지, 멈춰 쏘기는 그대로
                bool aiming = state == State.Cover || Halted;
                bool holdBools = aiming && inRun && next != CrouchAimStateId && next != IdleAimStateId;
                if (aiming && inRun) animator.speed = Halted ? pace : Mathf.Clamp(speed / (current == RunStateId ? runFootSpeed : crouchFootSpeed), 0.6f, MaxCrouchAnimSpeed);
                animator.SetBool(CrouchId, state == State.Cover && !Standing && !holdBools);
                animator.SetBool(AimId, aiming && !holdBools);
                animator.SetBool(RetreatId, state == State.Retreat);
                return;
            }
            // 그레이박스: 엄폐 중 앉으면 몸을 낮춘다
            float target = state == State.Cover && !Standing ? 0.6f : 1f;
            var s = model.localScale;
            s.y = Mathf.MoveTowards(s.y, target, Time.deltaTime * 3f);
            model.localScale = s;
        }

        // ---- where the killing round came from (부족한 점 3 · 6번, 2026-11-26): the fall and the ragdoll follow it ----
        EnemyRagdoll ragdoll;
        Vector3 hitFrom, hitPoint;
        bool hitKnown, hitPointKnown, hitBlast;

        // The rifle knows where its round struck: called just before TakeDamage
        public void NoteHitPoint(Vector3 point) { hitPoint = point; hitPointKnown = true; }

        // A rocket's blast: he is thrown (ragdoll from the start, with the blast's push)
        public void TakeBlast(float amount, Vector3 point)
        {
            if (!Alive) return;
            hitBlast = true;
            hitPoint = point; hitPointKnown = true;
            TakeDamage(amount, point);
            if (Alive) hitBlast = false;
        }

        public void TakeDamage(float amount, Vector3 from)
        {
            if (!Alive) return;
            hitFrom = from; hitKnown = true;
            health -= amount;
            if (health <= 0f) Die();
            // HitReact is a standing clip: played on a man kneeling behind cover it stood him up in three frames and
            // held him there 0.7 s (filmed 2026-11-17 night with a 1-point hit). Every weapon kills with one hit now, so
            // this only matters if that changes: kneeling, he keeps his kneel.
            else if (animator != null && lastKneel < 0.5f) animator.SetTrigger(HitId);
        }

        // A staged death (FlareRevealDirector): falls with the given death clip (AC_KPA DieIndex: 0 Death_01 2.7 s,
        // 1 Death_02 1.6 s, 2 Death_03 3.2 s) so a short shot sees him reach the ground.
        public const int QuickDeath = 1;
        int forcedDeath = -1;
        // shot by the squad from the friendly line: the round comes from there
        public void Kill(int deathIndex, Vector3 from)
        {
            if (!Alive) return;
            hitFrom = from; hitKnown = true;
            Kill(deathIndex);
        }

        public void Kill(int deathIndex)
        {
            if (!Alive) return;
            forcedDeath = deathIndex;
            health = 0f;
            Die();
        }

        // The death clips all begin with the man standing upright and still (Death_01 for 0.30 s, Death_02 for 0.25 s;
        // Death_03 reacts from 0.05 s). Joined at their start over 0.05 s, a man shot on the run sprang to attention
        // and stood for a third of a second before he went down (seen frame by frame, 2026-11-17). Each clip is now
        // joined where its body starts to give way, cross-faded from the pose he was in.
        static readonly int[] DeathStateIds = { Animator.StringToHash("Death_01"), Animator.StringToHash("Death_02"), Animator.StringToHash("Death_03") };
        static readonly float[] DeathJoin = { 0.27f, 0.22f, 0.04f };
        // Death_03 then staggers on the spot for half a second (hips level until 0.6 s) before the legs go: fine for a
        // man shot standing, but one shot on the run stopped and swayed. Running, it is joined just before the drop.
        // Filmed again frame by frame (2026-11-17 evening): joined at 0.27 / 0.22 / 0.42 s a man hit in the crouched
        // run still straightened up 5-9 cm and stood 0.30-0.57 s before he went down. Joined where each clip's hips
        // start to fall (0.70 / 0.42 / 0.60 s) he folds out of the run within 0.10-0.17 s and never rises.
        static readonly float[] DeathJoinRunning = { 0.70f, 0.42f, 0.60f };
        const float DeathBlendRunning = 0.16f, DeathBlendStill = 0.12f;
        // A running man does not stop dead where he is hit: he is carried on a little way as he falls.
        const float RunningAbove = 1.5f, CarryShare = 0.55f, CarryFade = 0.18f, CarryFor = 0.6f, CarryReach = 0.35f;
        Vector3 carry;
        bool hitRunning;

        void CarryOn()
        {
            if (carry.sqrMagnitude < 0.0004f || Time.time - deathTime > CarryFor) return;
            if (ragdoll != null && ragdoll.HasPhysics) { carry = Vector3.zero; return; } // the bodies took the motion over
            var from = transform.position;
            var to = from + carry * Time.deltaTime;
            // keep his height over the ground as it was (he stood on the NavMesh, a little above the slope)
            if (ground != null) to.y += ground.SampleHeight(to) - ground.SampleHeight(from);
            transform.position = to;
            carry *= Mathf.Exp(-Time.deltaTime / CarryFade);
        }

        void Die()
        {
            var moving = agent.enabled ? agent.velocity : Vector3.zero; moving.y = 0f;
            hitRunning = moving.magnitude > RunningAbove;
            carry = hitRunning ? moving * CarryShare : Vector3.zero;
            if (ground == null) ground = Terrain.activeTerrain;
            // 2026-12-01: 총에 맞아 쓰러지면 맞은 자리에서 피가 총알 방향으로 튄다 (폭발로 죽은 때는 폭발 효과가 대신)
            if (!hitBlast)
            {
                var wound = hitPointKnown ? hitPoint : BloodHits.Chest(animator, transform);
                BloodHits.Wound(wound, hitKnown ? wound - hitFrom : -transform.forward);
            }
            state = State.Dead;
            deathTime = Time.time;
            agent.isStopped = true;
            agent.enabled = false;
            if (body != null) body.enabled = false;
            if (animator == null) model.localScale = Vector3.one;
            if (animator != null)
            {
                animator.speed = 1f; // 달리다 쓰러져도 사망 동작은 원래 속도로
                int clip = forcedDeath >= 0 ? forcedDeath : PickDeath();
                animator.SetInteger(DieIndexId, clip);
                if (clip >= 0 && clip < DeathStateIds.Length && animator.HasState(0, DeathStateIds[clip]))
                    animator.CrossFadeInFixedTime(DeathStateIds[clip], hitRunning ? DeathBlendRunning : DeathBlendStill, 0, hitRunning ? DeathJoinRunning[clip] : DeathJoin[clip]);
                else animator.SetTrigger(DieId); // a controller without these states: its own Any State transition
                var rest = LyingBodyRest.Attach(animator); // the body comes to rest on the ground, not on the NavMesh above it
                if (rest != null && lastKneel > 0.5f) rest.HoldKneel(); // hit kneeling: he falls from there, not from standing
                // 2026-11-26: the struck part flinches away from the round, and once he is down the body is physics
                // staged deaths (a chosen death clip, a body without a director, anything during a cutscene) keep their
                // clip exactly as made: no flinch, no ragdoll (감독 조건 2026-11-26)
                bool staged = forcedDeath >= 0 || owner == null || FiveRivers.Narrative.CutsceneRig.Running > 0;
                if (ragdoll != null && !staged)
                {
                    var from = hitKnown ? hitFrom : transform.position + transform.forward * 10f + Vector3.up * 1.2f;
                    var point = hitPointKnown ? hitPoint : (hitBlast ? hitFrom : Vector3.zero);
                    if (!hitPointKnown && !hitBlast && animator.isHuman)
                    {
                        var chestBone = animator.GetBoneTransform(HumanBodyBones.Chest);
                        point = chestBone != null ? chestBone.position : transform.position + Vector3.up * 1.2f;
                    }
                    ragdoll.Arm(from, point, hitBlast);
                }
            }
            DropRifle();
            Fallen = true;
            Gone?.Invoke(this);
            // 2026-11-18: he lies where he fell until the run ends (or a retry of this section); EnemyDirector keeps
            // the count within bounds. Without a director (a staged body) he is cleared after a while as before.
            if (owner != null) owner.KeepBody(this);
            else Destroy(gameObject, 8f);
        }

        // Where each death clip lays the body, in the man's frame at the moment he is hit (measured 2026-11-16):
        // Death_01 falls back (head 1.23 m behind), Death_02 and Death_03 fall forward (head 1.05 / 1.37 m, hands
        // 1.56 m ahead). A man kneeling behind his rock or sandbags faces it, so falling forward he went through it.
        static readonly Vector3[] DeathReach = { new Vector3(0.2f, 0f, -1.35f), new Vector3(0.45f, 0f, 1.15f), new Vector3(0f, 0f, 1.6f) };
        static readonly Collider[] fallHits = new Collider[8];
        static readonly int[] deathOrder = { 0, 1, 2 };
        static readonly float[] DeathTurns = { 45f, -45f, 90f, -90f, 135f, -135f, 180f };
        const float DeathTurnRate = 300f, DeathTurnFor = 0.6f;
        Quaternion deathFacing;
        bool deathTurning;

        // A clip whose fall stays clear of cover. If every clip is blocked, he twists as he goes down (over the
        // first 0.4 s, which reads as the hit turning him) toward the nearest way that is clear.
        int PickDeath()
        {
            for (int i = deathOrder.Length - 1; i > 0; i--) { int j = Random.Range(0, i + 1); (deathOrder[i], deathOrder[j]) = (deathOrder[j], deathOrder[i]); }
            // shot on the run he pitches forward the way he was going: the fall onto his back (Death_01) comes last
            if (hitRunning)
            {
                int back = System.Array.IndexOf(deathOrder, 0);
                for (int i = back; i < deathOrder.Length - 1; i++) deathOrder[i] = deathOrder[i + 1];
                deathOrder[deathOrder.Length - 1] = 0;
            }
            // standing or kneeling, he more often goes down the way the round pushes him (front: onto his back)
            else if (hitKnown && ragdoll != null && ragdoll.Config != null)
                HitReaction.PreferBySide(deathOrder, 0, HitReaction.Side(transform.forward, hitFrom - transform.position), Random.value, ragdoll.Config.directionBias);
            foreach (int clip in deathOrder)
                if (FallsClear(clip, transform.rotation)) return clip;
            foreach (float turn in DeathTurns)
                foreach (int clip in deathOrder)
                {
                    var facing = transform.rotation * Quaternion.Euler(0f, turn, 0f);
                    if (!FallsClear(clip, facing)) continue;
                    deathFacing = facing;
                    deathTurning = true;
                    return clip;
                }
            return deathOrder[0];
        }

        bool FallsClear(int clip, Quaternion facing)
        {
            var start = transform.position + Vector3.up * 0.45f;
            var end = transform.position + facing * DeathReach[clip] + Vector3.up * 0.35f;
            if (hitRunning) end += carry.normalized * CarryReach; // he is carried on this far as he falls
            int n = Physics.OverlapCapsuleNonAlloc(start, end, 0.22f, fallHits, FiveRivers.Core.WorldQuery.Solid, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var c = fallHits[i];
                if (c is TerrainCollider || c.attachedRigidbody != null || c.transform.IsChildOf(transform)) continue;
                if (c.GetComponentInParent<EnemyAgent>() != null || c.GetComponentInParent<CharacterController>() != null
                    || c.GetComponentInParent<AllyCombatant>() != null) continue;
                return false;
            }
            // and the art rocks and sandbags that have no collider of their own (CoverVisuals); the one he knelt
            // right behind does not count against falling the other way
            for (int k = 2; k <= 6; k++)
                if (CoverVisuals.Blocks(Vector3.Lerp(start, end, k / 6f), 0.2f, start)) return false;
            return true;
        }

        void Leave()
        {
            if (rifle != null && rifleDropped) Destroy(rifle.gameObject);
            state = State.Dead;
            Gone?.Invoke(this);
            Destroy(gameObject);
        }
    }
}
