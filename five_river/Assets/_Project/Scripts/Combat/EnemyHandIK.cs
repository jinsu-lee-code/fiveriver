using UnityEngine;

namespace FiveRivers.Combat
{
    // Puts the KPA rifleman's hands on the rifle he is carrying. The clips hold the hands for a shorter weapon,
    // so after EnemyAgent lines the Mosin up with the hands the left palm could hover up to 10 cm off it.
    // Lives on the Animator object (OnAnimatorIK is only sent there); EnemyAgent adds it and supplies the rifle.
    //
    // 2026-11-22: the hands hold it as solved offline (EnemyGrips; source/characters/kpa_hybrid/grip). Until then
    // every frame searched for a grip from scratch - palm pushed out of the wood, each finger bent until something
    // touched - which cost up to 2 ms a man and fell apart whenever the hand's shape changed (thumb in the air,
    // fingers hanging open). Now each frame only blends between the holds of the poses he is between, the arms reach
    // for the wrists and the finger joints are set.
    public sealed class EnemyHandIK : MonoBehaviour
    {
        public static float Weight = 0.85f, Below = 0.03f;
        Animator animator;
        Transform rifle;
        Vector3 axisLocalStart, axisLocalEnd;
        Transform leftHand, rightHand, leftUpper, leftFore, rightUpper, rightFore;
        Transform[] leftJoints, rightJoints;   // thumb, index, middle, ring, little: three each
        public bool Holding { get; set; } = true;
        // where the clip put the left hand this frame, before IK (EnemyAgent aims the rifle from this)
        public Vector3 AnimatedLeftHand { get; private set; }
        public bool HasAnimatedHand { get; private set; }

        public void Bind(Animator owner, Transform weapon, Vector3 centreLocal, float behind, float ahead)
        {
            animator = owner;
            rifle = weapon;
            axisLocalStart = centreLocal + Vector3.back * behind;
            axisLocalEnd = centreLocal + Vector3.forward * ahead;
            if (!animator.isHuman) return;
            leftHand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
            rightHand = animator.GetBoneTransform(HumanBodyBones.RightHand);
            leftUpper = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            leftFore = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
            rightUpper = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            rightFore = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
            leftJoints = Joints(HumanBodyBones.LeftThumbProximal);
            rightJoints = Joints(HumanBodyBones.RightThumbProximal);
        }

        // the enum runs thumb, index, middle, ring, little, proximal to distal
        Transform[] Joints(HumanBodyBones first)
        {
            var found = new Transform[15];
            for (int i = 0; i < found.Length; i++) found[i] = animator.GetBoneTransform(first + i);
            return found;
        }

        // Feet on a slope (2026-11-13, "다리 질질끌면서 내려오는 부분"): the clips lift the feet over flat ground, so
        // running down the hillside the rear foot (uphill, where the ground stands higher) went through the slope
        // and seemed to drag. Each foot is moved up or down by how much the ground under it differs from the ground
        // under the body, and turned a little to lie with the slope. EnemyAgent turns it off when he dies.
        public bool FeetOnSlope { get; set; }
        public static float FootTilt = 0.6f, MaxFootShift = 0.45f;
        public static bool SlopeFeet = true; // off = feet as the clip puts them (debug / comparison)
        // Set by EnemyAgent: how much of a kneeling state is on, and the ankle height over the sole. Kneeling, the
        // body is lowered onto the knee, so the planted foot is kept from going down into the ground.
        public float Kneel { get; set; }
        public float SoleHeight { get; set; } = 0.08f;
        Terrain ground;

        void PlaceFeet()
        {
            if (ground == null) ground = Terrain.activeTerrain;
            if (ground == null) return;
            var root = animator.transform.position;
            float under = Ground(root);
            foreach (var goal in new[] { AvatarIKGoal.LeftFoot, AvatarIKGoal.RightFoot })
            {
                var p = animator.GetIKPosition(goal);
                float shift = Mathf.Clamp(Ground(p) - under, -MaxFootShift, MaxFootShift);
                var placed = p + Vector3.up * shift;
                if (Kneel > 0f) placed.y = Mathf.Lerp(placed.y, Mathf.Max(placed.y, Ground(p) + SoleHeight), Kneel);
                animator.SetIKPosition(goal, placed);
                animator.SetIKPositionWeight(goal, 1f);
                var normal = ground.terrainData.GetInterpolatedNormal(
                    (p.x - ground.transform.position.x) / ground.terrainData.size.x, (p.z - ground.transform.position.z) / ground.terrainData.size.z);
                animator.SetIKRotation(goal, Quaternion.FromToRotation(Vector3.up, normal) * animator.GetIKRotation(goal));
                animator.SetIKRotationWeight(goal, FootTilt);
            }
        }

        float Ground(Vector3 p) => ground.SampleHeight(p) + ground.transform.position.y;

        void OnAnimatorIK(int layer)
        {
            if (animator != null)
            {
                if (FeetOnSlope && SlopeFeet) PlaceFeet();
                else
                {
                    animator.SetIKPositionWeight(AvatarIKGoal.LeftFoot, 0f); animator.SetIKPositionWeight(AvatarIKGoal.RightFoot, 0f);
                    animator.SetIKRotationWeight(AvatarIKGoal.LeftFoot, 0f); animator.SetIKRotationWeight(AvatarIKGoal.RightFoot, 0f);
                }
            }
            if (animator == null || rifle == null || !Holding)
            {
                if (animator != null) animator.SetIKPositionWeight(AvatarIKGoal.LeftHand, 0f);
                return;
            }
            var hand = animator.GetIKPosition(AvatarIKGoal.LeftHand);
            AnimatedLeftHand = hand;
            HasAnimatedHand = true;
            var a = rifle.TransformPoint(axisLocalStart);
            var b = rifle.TransformPoint(axisLocalEnd);
            var ab = b - a;
            float t = Mathf.Clamp01(Vector3.Dot(hand - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-4f));
            var onStock = a + ab * t - rifle.up * Below; // palm under the stock
            animator.SetIKPositionWeight(AvatarIKGoal.LeftHand, Weight);
            animator.SetIKPosition(AvatarIKGoal.LeftHand, onStock);
        }

        // Off = the hands are left as the clip and the IK pass put them (how it was before 2026-11-10).
        public static bool ShapeHands = true;

        bool Shaped => ShapeHands && leftHand != null && rightHand != null && leftUpper != null && leftFore != null
            && rightUpper != null && rightFore != null && leftJoints != null && rightJoints != null;

        // Set by EnemyAgent before Shape: how far the rifle is into the shoulder.
        public float Shoulder { get; set; }
        // How much of the shouldering is over before the forefinger leaves the side of the stock for the trigger.
        public static float FingerToTriggerFrom = 0.6f;
        // Kneeling, his left shoulder moves a few centimetres from man to man and frame to frame: where the arm falls
        // short, the hand takes the fore-end that much nearer (its section is the same all along there).
        public static float SlideMost = 0.1f;
        // Off = the trigger elbow follows only the hold's fixed hint, carried too (before 2026-12-06; comparison)
        public static bool FollowForearm = true;
        // Half way between carried and shouldered the trigger hand stands this far out and back (rifle space), so the ball
        // of the thumb passes the small of the stock.
        public static Vector3 TriggerClear = new Vector3(0.012f, 0f, -0.012f);
        public float SupportWristBend { get; private set; }   // degrees between forearm and hand (check values)
        public float TriggerWristBend { get; private set; }
        public float SupportShort { get; private set; }       // how far each wrist stayed from its hold, metres (check values)
        public float SupportBendOver { get; private set; }    // degrees the support hand was turned back by SupportBendMost (check values)
        public float TriggerShort { get; private set; }

        static readonly Unity.Profiling.ProfilerMarker ShapeMarker = new Unity.Profiling.ProfilerMarker("EnemyHandIK.Shape");

        // Call in LateUpdate, after the rifle has been placed.
        // aim: 1 when the rifle is in the aim (cover, firing), 0 while it is carried running
        // low: 1 while the rifle is carried low across the body (crouched run)
        public void Shape(float weight, float aim = 0f, float low = 0f)
        {
            using (ShapeMarker.Auto()) ShapeCore(weight, aim, low);
        }

        void ShapeCore(float weight, float aim, float low)
        {
            if (weight <= 0f || !Holding || rifle == null || !Shaped) return;
            weight = Mathf.Clamp01(weight); aim = Mathf.Clamp01(aim); low = Mathf.Clamp01(low);
            float kneel = Mathf.Clamp01(Kneel);
            float shouldered = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(Shoulder));
            float onTrigger = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(FingerToTriggerFrom, 1f, shouldered));
            var body = animator.transform;

            // trigger hand: carried, or in the shoulder
            EnemyGrips.Hold carried = EnemyGrips.RightCarry, aimed = EnemyGrips.RightAim;
            // (2026-11-23) straight from one hold to the other the ball of the thumb went up to 9 mm through the small
            // of the stock on the way: half way it stands this far out and back (rifle space), 2 mm
            var rightWay = TriggerClear * Mathf.Sqrt(Mathf.Clamp01(4f * shouldered * (1f - shouldered)));
            var rightAt = rifle.TransformPoint(Vector3.Lerp(carried.Wrist, aimed.Wrist + TriggerShift, shouldered) + rightWay);
            var rightTurn = rifle.rotation * Quaternion.Slerp(carried.Turn, aimed.Turn, shouldered);
            var rightElbow = body.TransformDirection(Vector3.Slerp(carried.Elbow, aimed.Elbow, shouldered));
            // (2026-12-06, "달릴 때 손 고쳐"): carried, the rifle rocks with the stride and his shoulder moves up to 5 cm in its
            // space, so the fixed elbow hint left the trigger wrist bent -27 / -23 degrees on average (solved -20 / -16, up to
            // 49 on a stride). The elbow is swung each frame to where the forearm comes in along the solved line from the hand
            // (the only freedom left: wrist place and hand turn stay); shouldered, the hold's own hint as before.
            // (2026-12-06 pm) shouldered as well: with the butt moved into the pocket the shoulder is not where the hold was
            // solved, and the fixed hint left the wrist bent 17 degrees sideways (limit 15). The lowering is the carry's only.
            // (API 9차) 전환 A/B 종료: 끄면 소총 73/88 %, SMG 95/95 % 로 켰을 때보다 매번 나빠 항상 켠다.
            // 남은 전환 오른옆은 견착 오목이 손 자세를 풀었던 자리에서 벗어난 양을 따른다
            // (소총 앞 2 cm: 16 -> 36 %, SMG 옆 0.75 -> 1.5 cm: 58 -> 76 %) -> 다음 작업에서 견착 손 자세를 다시 푼다
            if (FollowForearm)
            {
                var foreLocal = Vector3.Slerp(Quaternion.Inverse(carried.Turn) * carried.Fore, Quaternion.Inverse(aimed.Turn) * aimed.Fore, shouldered);
                var elbowAt = rightAt - rightTurn * foreLocal.normalized * Vector3.Distance(rightFore.position, rightHand.position);
                var follow = elbowAt - rightUpper.position;
                if (follow.sqrMagnitude > 1e-6f)
                {
                    // swung down toward the body as far as the wrist allows (2026-12-06, see LowerTriggerElbow)
                    var lowered = shouldered < 1f ? LowerTriggerElbow(rightAt, rightTurn * foreLocal.normalized, elbowAt, body) : follow;
                    // (API 5차 d) 끄면 선 운반(low 0)은 내림 없이 아래팔 선 그대로, 웅크려 달리기 가중치만큼만 내린다
                    if (!LowerElbowStanding) lowered = Vector3.Slerp(follow.normalized, lowered.normalized, low);
                    rightElbow = Vector3.Slerp(lowered.normalized, follow.normalized, shouldered);
                }
            }
            TriggerShort = Place(rightUpper, rightFore, rightHand, rightAt, rightTurn, rightElbow, weight);
            for (int i = 0; i < rightJoints.Length; i++)
            {
                var joint = rightJoints[i];
                if (joint == null) continue;
                bool index = i >= 3 && i < 6;
                var turn = Quaternion.Slerp(carried.Fingers[i], aimed.Fingers[i], index ? onTrigger : shouldered);
                joint.localRotation = weight < 1f ? Quaternion.Slerp(joint.localRotation, turn, weight) : turn;
            }

            // support hand: on the fore-end in the aim (standing and kneeling) and on the move
            // (2026-12-06: standing it cupped the magazine from below like a pistol's support hand, so on the way there it
            // also dropped MagazineClear to pass the magazine - both gone, it only slides along the fore-end now)
            EnemyGrips.Hold run = EnemyGrips.LeftRun, stand = EnemyGrips.LeftStand, knee = EnemyGrips.LeftKneel, across = EnemyGrips.LeftLow;
            var leftAt = rifle.TransformPoint(Vector3.Lerp(Vector3.Lerp(run.Wrist, Vector3.Lerp(stand.Wrist, knee.Wrist, kneel), aim), across.Wrist, low) + SupportShift);
            var leftTurn = rifle.rotation * Mix(run.Turn, stand.Turn, knee.Turn, across.Turn, aim, kneel, low);
            var leftElbow = body.TransformDirection(Vector3.Lerp(Vector3.Lerp(run.Elbow, Vector3.Lerp(stand.Elbow, knee.Elbow, kneel), aim), across.Elbow, low));
            leftAt = SlideIntoReach(leftAt);
            // (2026-12-06) the same for the support elbow: halting, half way from the carry to the aim the fixed hints left
            // the wrist bent back 26-30 degrees for a frame or two. It swings to where the forearm comes in along the
            // solved line (blended like the hand), so the hand's turn on the wood is what decides the wrist.
            if (FollowForearm)
            {
                var foreLocal = Vector3.Lerp(Vector3.Lerp(ForeInHand(run), Vector3.Lerp(ForeInHand(stand), ForeInHand(knee), kneel), aim), ForeInHand(across), low);
                var elbowAt = leftAt - leftTurn * foreLocal.normalized * Vector3.Distance(leftFore.position, leftHand.position);
                var follow = elbowAt - leftUpper.position;
                if (follow.sqrMagnitude > 1e-6f) leftElbow = follow.normalized;
            }
            SupportShort = Place(leftUpper, leftFore, leftHand, leftAt, leftTurn, leftElbow, weight);
            for (int i = 0; i < leftJoints.Length; i++)
            {
                var joint = leftJoints[i];
                if (joint == null) continue;
                var turn = Mix(run.Fingers[i], stand.Fingers[i], knee.Fingers[i], across.Fingers[i], aim, kneel, low);
                joint.localRotation = weight < 1f ? Quaternion.Slerp(joint.localRotation, turn, weight) : turn;
            }

            // (2026-12-06) last resort for the support wrist: halting, for a frame or two half way from the carry to the aim
            // the arm could not bring the forearm onto the solved line and the wrist bent back 26-30 degrees. Past the
            // limit the hand turns back about the wrist by what is over (a few degrees; the palm stays on the wood).
            if (leftJoints[6] != null && SupportBendMost < 180f)
            {
                var foreDir = leftHand.position - leftFore.position;
                var handDir = leftJoints[6].position - leftHand.position;
                float bend = Vector3.Angle(foreDir, handDir);
                SupportBendOver = Mathf.Max(0f, bend - SupportBendMost);
                if (bend > SupportBendMost)
                {
                    var to = Vector3.Slerp(handDir.normalized, foreDir.normalized, (bend - SupportBendMost) / bend);
                    leftHand.rotation = Quaternion.FromToRotation(handDir, to) * leftHand.rotation;
                }
            }

            TriggerWristBend = Bend(rightFore, rightHand, rightJoints[6]);
            {
                var idealFore = rightTurn * Vector3.Slerp(Quaternion.Inverse(carried.Turn) * carried.Fore, Quaternion.Inverse(aimed.Turn) * aimed.Fore, shouldered).normalized;
                WristSplit(idealFore, (rightHand.position - rightFore.position).normalized, out float flexNow, out float sideNow);
                TriggerWristFlex = flexNow; TriggerWristSide = sideNow;
            }
            SupportWristBend = Bend(leftFore, leftHand, leftJoints[6]);
        }

        // (2026-12-06, API review 4-7) RightCarry was solved again on the crouched run's samples only; standing (the Run
        // clip of the retreat, Walk) its arm swings differently. The crouched carry goes by the crouch weight, the standing
        // one keeps the hold from before (a9620bd) until it is solved on its own samples.
        // (API 5차) 운반 손 게이트 삭제: 켬/끔 Run 손목 초과 44% / 41%, 효과 없음
        public Vector3 TriggerShift;                      // 총 좌표, 견착 hold 에만 (PPSh: EnemyAgent.TriggerShiftFor)
        public static bool LowerElbowStanding = true;     // 측정: 끔 = 선 운반에서 팔꿈치 내림 없음
        // the trigger hand's carry before the crouched-run solve (a9620bd): wrist bent +2, sideways +0 degrees
        static readonly EnemyGrips.Hold RightCarryStanding = new EnemyGrips.Hold(
            new Vector3(0.05779f, 0.02286f, -0.00385f), new Quaternion(-0.578084f, 0.412576f, 0.694018f, -0.118062f),
            new Vector3(0.864f, 0.2781f, -0.4197f), new Vector3(-0.24709f, -0.92135f, 0.30011f), new[]
            {
                new Quaternion(0.375726f, -0.372956f, 0.530253f, 0.662243f),
                new Quaternion(0.309913f, -0.279541f, -0.434521f, 0.798124f),
                new Quaternion(0.176411f, 0.059726f, -0.33071f, 0.925172f),
                new Quaternion(0.359647f, -0.112669f, -0.250811f, 0.891658f),
                new Quaternion(0.84656f, 0.108963f, 0.121069f, 0.506759f),
                new Quaternion(0.209384f, 0.036242f, 0.036955f, 0.976463f),
                new Quaternion(0.289272f, -0.050491f, -0.098616f, 0.950814f),
                new Quaternion(0.736202f, 0.098637f, 0.156016f, 0.651104f),
                new Quaternion(0.548033f, -0.023395f, 0.032981f, 0.835479f),
                new Quaternion(0.171824f, -0.039597f, 0.036621f, 0.98365f),
                new Quaternion(0.854138f, 0.060837f, 0.181549f, 0.483516f),
                new Quaternion(0.818567f, 0.024579f, 0.092448f, 0.56639f),
                new Quaternion(0.211251f, -0.1451f, 0.029981f, 0.966137f),
                new Quaternion(0.856695f, -0.185222f, 0.189436f, 0.442583f),
                new Quaternion(0.641356f, -0.014769f, 0.13546f, 0.755047f),
            });

        // rifle space: the support hand moved from where it holds the Mosin's fore-end (the PPSh: ahead, off the drum's rim)
        public Vector3 SupportShift;

        // How far the support wrist may bend (degrees, forearm to hand) before the hand is turned back; 180 = off
        public static float SupportBendMost = 24f;

        static Vector3 ForeInHand(EnemyGrips.Hold hold) => Quaternion.Inverse(hold.Turn) * hold.Fore;

        // (2026-12-06, API lead review 2: carried, the trigger elbow stood high and out beside him, 12 cm under the
        // shoulder and 19 cm out) The elbow is swung round the shoulder-wrist line toward CarryElbowPull in steps, while
        // the wrist stays inside the budget, until it is CarryElbowLow under the shoulder.
        public static float TriggerFlexMost = 20f, TriggerSideMost = 11f;   // under the 25 / 15 limits (IK residual + rock)
        public static float CarryElbowLow = -0.14f;                         // elbow below the shoulder, metres: low enough (RightCarry is solved to ~-0.155, grip_carry_robust.py --low=-0.16 --fl=16; the rule only catches a stride that lifts it)
        public static Vector3 CarryElbowPull = new Vector3(-0.5f, -1f, 0f); // body space: down and in
        public static int CarryElbowSteps = 8;
        public static float CarryElbowSwingMost = 60f;
        public float TriggerWristFlex { get; private set; }   // degrees off the hold's forearm line (check values)
        public float TriggerWristSide { get; private set; }
        public float TriggerElbowSwing { get; private set; }  // degrees the elbow was swung down (check values)

        // palm normal taken as the rifle's right axis (front/back = about the knuckle line, side = about the palm normal)
        void WristSplit(Vector3 ideal, Vector3 fore, out float flex, out float side)
        {
            var n = rifle.right;
            side = Mathf.Abs(Vector3.SignedAngle(Vector3.ProjectOnPlane(ideal, n), Vector3.ProjectOnPlane(fore, n), n));
            var k = Vector3.Cross(n, ideal).normalized;
            flex = Mathf.Abs(Vector3.SignedAngle(Vector3.ProjectOnPlane(ideal, k), Vector3.ProjectOnPlane(fore, k), k));
        }

        // returns the shoulder-to-elbow hint; unchanged (elbowAt) when no step fits the wrist
        Vector3 LowerTriggerElbow(Vector3 wrist, Vector3 ideal, Vector3 elbowAt, Transform body)
        {
            var s = rightUpper.position;
            float a = Vector3.Distance(s, rightFore.position), b = Vector3.Distance(rightFore.position, rightHand.position);
            var sw = wrist - s;
            float d = Mathf.Clamp(sw.magnitude, Mathf.Abs(a - b) + 1e-3f, a + b - 1e-3f);
            var u = sw.normalized;
            float x = (a * a - b * b + d * d) / (2f * d), r = Mathf.Sqrt(Mathf.Max(0f, a * a - x * x));
            var c = s + u * x;
            var e0 = Vector3.ProjectOnPlane(elbowAt - c, u);
            var pull = Vector3.ProjectOnPlane(body.TransformDirection(CarryElbowPull), u);
            TriggerElbowSwing = 0f;
            var best = elbowAt - s;
            if (r < 1e-3f || e0.sqrMagnitude < 1e-8f || pull.sqrMagnitude < 1e-8f) return best;
            // already low enough: left where the hold puts it (swung on top of the re-solved carry, the wrist bent back 37 degrees)
            if (Vector3.Dot(elbowAt - s, body.up) <= CarryElbowLow) return best;
            float total = Mathf.Clamp(Vector3.SignedAngle(e0, pull, u), -CarryElbowSwingMost, CarryElbowSwingMost);
            for (int i = 1; i <= CarryElbowSteps; i++)
            {
                float t = total * i / CarryElbowSteps;
                var e = c + Quaternion.AngleAxis(t, u) * e0.normalized * r;
                WristSplit(ideal, (wrist - e).normalized, out float flex, out float side);
                if (flex > TriggerFlexMost || side > TriggerSideMost) break;
                best = e - s; TriggerElbowSwing = t;
                if (Vector3.Dot(e - s, body.up) <= CarryElbowLow) break;
            }
            return best;
        }

        static Quaternion Mix(Quaternion run, Quaternion stand, Quaternion knee, Quaternion across, float aim, float kneel, float low)
        {
            return Quaternion.Slerp(Quaternion.Slerp(run, Quaternion.Slerp(stand, knee, kneel), aim), across, low);
        }

        static float Place(Transform upper, Transform fore, Transform hand, Vector3 at, Quaternion turn, Vector3 elbow, float weight)
        {
            turn = Quaternion.Slerp(hand.rotation, turn, weight);
            at = Vector3.Lerp(hand.position, at, weight);
            Reach(upper, fore, hand, at, elbow);
            hand.rotation = turn;
            return Vector3.Distance(hand.position, at);
        }

        Vector3 SlideIntoReach(Vector3 at)
        {
            float arm = Vector3.Distance(leftUpper.position, leftFore.position) + Vector3.Distance(leftFore.position, leftHand.position) - 0.002f;
            var from = at - leftUpper.position;
            float over = from.sqrMagnitude - arm * arm;
            if (over <= 0f) return at;
            var along = rifle.forward;
            float b = Vector3.Dot(from, along), root = b * b - over;
            float back = root >= 0f ? b - Mathf.Sqrt(root) : b;   // (never in reach: as near as the fore-end comes)
            return at - along * Mathf.Clamp(back, 0f, SlideMost);
        }

        static float Bend(Transform fore, Transform hand, Transform middle)
        {
            return middle == null ? 0f : Vector3.Angle(hand.position - fore.position, middle.position - hand.position);
        }

        // Crouched run (2026-11-15): the clip keeps the trigger hand close in against the chest, so a rifle carried at
        // the low ready from that hand had its butt behind the shoulder, outside the arm. The trigger wrist is put
        // where it must be for the butt to pass under the forearm by the hip: 'offset' is in the agent's own axes, from
        // the shoulder joint. Call in LateUpdate before the rifle is placed from the hand.
        public static Vector3 CarryElbow = new Vector3(0.25f, -0.5f, -0.8f);
        public void ReachTrigger(Vector3 offset, float weight)
        {
            if (weight <= 0f || !Holding || rightUpper == null || rightFore == null || rightHand == null) return;
            var root = animator.transform;
            var target = rightUpper.position + root.TransformDirection(offset);
            Reach(rightUpper, rightFore, rightHand, Vector3.Lerp(rightHand.position, target, Mathf.Clamp01(weight)), root.TransformDirection(CarryElbow));
        }

        // Two-bone reach: the wrist goes to the target, the elbow bends towards the hint.
        static void Reach(Transform upper, Transform fore, Transform hand, Vector3 target, Vector3 elbowHint)
        {
            float a = Vector3.Distance(upper.position, fore.position);
            float b = Vector3.Distance(fore.position, hand.position);
            var delta = target - upper.position;
            float distance = Mathf.Clamp(delta.magnitude, Mathf.Abs(a - b) + 0.001f, a + b - 0.001f);
            var axis = delta.normalized;
            var bend = Vector3.ProjectOnPlane(elbowHint, axis).normalized;
            if (bend.sqrMagnitude < 0.01f) bend = Vector3.ProjectOnPlane(Vector3.down, axis).normalized;
            float alongAxis = (a * a - b * b + distance * distance) / (2f * distance);
            float height = Mathf.Sqrt(Mathf.Max(0f, a * a - alongAxis * alongAxis));
            var elbow = upper.position + axis * alongAxis + bend * height;
            upper.rotation = Quaternion.FromToRotation(fore.position - upper.position, elbow - upper.position) * upper.rotation;
            fore.rotation = Quaternion.FromToRotation(hand.position - fore.position, target - fore.position) * fore.rotation;
        }
    }
}
