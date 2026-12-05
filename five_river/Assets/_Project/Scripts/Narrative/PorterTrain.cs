using System.Collections.Generic;
using FiveRivers.Combat;
using FiveRivers.Core;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace FiveRivers.Narrative
{
    // 2026-11-29 (사용자 지시 "둘 다 만들어 봐 … 내가 다시 하라는 소리 안 하게 너가 골라서 만들어 놔"):
    // 재정비 때 지게부대(민간인 노무자)가 탄약 상자를 지고 참호 뒤로 올라와 내려놓고 돌아간다 — 글 없이 "탄약 보급 시간"을 보인다.
    // 고증: 1사단은 대대마다 노무자 50~60명(40대 농민)을 두었고, 이들이 지게로 60~70 kg씩 탄약 · 주먹밥을 최전방까지 나르고
    // 내려갈 때 부상자를 지고 갔다(매일신문 2000-06-02 「유학산 격전」, 국방일보 2010-06-08 「다부동 전투」, Appleman 12 · 21장).
    // 인물 · 지게는 VARCO 생성(source/characters/porter_20261129), 걸음은 같은 모델의 VARCO 동작(허리 굽힌 걸음 · 빈 걸음 · 무릎 꿇기).
    public sealed class PorterTrain : MonoBehaviour
    {
        [SerializeField] FlowDirector director;
        [SerializeField] GameObject porterPrefab;
        [SerializeField] GameObject jigePrefab;
        [SerializeField] AnimationClip loadedWalk, emptyWalk, kneel;
        // 지게 모델(VARCO, SM_Jige_AmmoLoad): 2026-12-01 여섯 방향에서 찍어 확인 — 메시는 기둥이 모델 Z 축으로 길고(+Z 가 위쪽 가는 끝, -Z 끝에
        // 다리 받침), 멜빵(새끼줄 고리)이 +Y 면, 탄약 상자가 -Y 면이다. FBX 뿌리의 회전(-90°)은 코드가 회전을 새로 주면서 사라진다.
        // 그래서 지게의 Z 를 척추 위쪽, Y 를 가슴 앞쪽에 맞춘다(JigeRotation). 예전에는 +Y 가 위라고 보고 맞춰 기둥이 척추에서 55° 뒤로 누웠고
        // 멜빵이 어깨 위 허공을 지났다.
        [Tooltip("지게 실제 높이 (m) — 1950년 지게는 약 1.2~1.3 m")]
        [SerializeField] float jigeHeight = 1.25f;
        [Tooltip("VARCO 몸 메시가 약 1.1 m 로 나와 1950년 성인 남자 평균 약 1.63 m 에 맞춘다")]
        [SerializeField] float porterScale = 1.5f;

        public static bool Enabled = true;
        public static int Count = 2;
        // m/s — 60~70 kg 를 진 걸음은 느리다. 2026-11-30 (AA 점검): 빈 걸음 1.3 · 서두름 1.9 는 동작 발 속도(크기 1.5 에서 약 0.6)의
        // 2~3배라 몸만 미끄러졌다 → 1.0 · 1.2 로 낮추고 재생 빠르기를 맞춘다(WalkFootSpeed, 2배 남짓까지)
        public static float LoadedSpeed = 0.55f, EmptySpeed = 0.6f, HurrySpeed = 0.7f; // 2026-12-01 AA 검수: 재생 1.5배 안(빨리 돌린 종종걸음 아니게)
        // 동작에서 디딘 발이 뒤로 가는 속도(크기 1, 2026-11-30 측정): A_Porter_Walk_Loaded · A_Porter_Walk_Empty
        public static readonly float[] WalkFootSpeed = { 0.367f, 0.469f }; // 2026-12-01: 걸음 주기가 고른 새 클립(보폭 한 주기 0.465 · 0.546 m, 분당 95 · 102걸음, 디딘 발 편차 95% ±0.015)으로 바꾸고 FBX 커브로 잰 값. 이전 기록: 240칸 측정 0.32 · 0.35 → 게임과 같은 조건에서 디딘 발이 앞으로 0.16 m/s 밀림(1.25배), 0.24 로는 뒤로 0.21(1.53배) → 0.27 로는 뒤로 0.17(1.36배) — 동작 안 걸음 속도가 고르지 않아(5초 한 판) 한 배율로 0 이 안 된다, 가운데 1.29배(0.285 · 0.305). 동작을 다시 만드는 게 근본
        public static float StartBehind = 11f, KneelSeconds = 4f, StartGap = 2.2f;   // StartGap: 두 번째 지게꾼이 늦게 닿는 초 (뒤에서 출발해 맞춘다)
        // 2026-11-29 (컷신 화면 확인): VARCO 몸 · 동작은 얼굴이 뿌리의 -X 쪽을 본다. 뿌리를 걷는 방향으로 돌리면 게처럼 옆으로 걷고,
        // 등 뒤에 붙인 지게가 옆구리에서 수평으로 뻗어 보였다(정면 3 m 카메라로 확인). 모델을 이만큼(Y축) 돌린 자식으로 둔다.
        public static float ModelYaw = 90f;
        // 등에 진 지게 (2026-12-01, 옆 · 뒤 · 앞 사진으로 맞춤): 가슴뼈에서 지게 중심까지 등 뒤로 CarryBehind · 척추 아래로 CarryDown (m),
        // 기둥은 척추와 나란히(CarryLean 도, +면 위쪽이 뒤로). 이러면 기둥이 등에 붙고 멜빵 묶음이 어깨 뒤 위에서 시작해 가슴 앞으로 내려온다.
        // 씬에 저장되던 jigeBehind(0.42) · jigeDown(0.1)은 이 값들로 옮겼다(씬 값은 더 쓰지 않는다).
        public static float CarryBehind = 0.23f, CarryDown = 0.10f, CarryLean = 0f;
        // up: 지게 위쪽(기둥)이 갈 방향, fwd: 멜빵 면이 볼 방향(up 과 직각), lean: 위쪽을 뒤로 젖히는 각도(도)
        public static Quaternion JigeRotation(Vector3 up, Vector3 fwd, float lean) => Quaternion.LookRotation(up, fwd) * Quaternion.Euler(lean, 0f, 0f);
        // 2026-12-01 (화면 확인): 무릎 꿇기 클립(A_Porter_Kneel)은 걷기 클립과 달리 골반이 모델의 +Z 에서 +16~18° 쪽을 본다(걷기는 -X).
        // ModelYaw 하나로 두면 내려놓을 때 몸이 진행 방향의 오른쪽 106° 로 돌아앉고 지게가 옆구리에 붙었다 → 무릎 클립이 화면에 있는
        // 비중만큼 모델을 이 각도로 돌린다(섞는 동안 클립의 몸 방향도 같은 비율로 섞이므로 몸은 계속 앞을 본다).
        public static float KneelYaw = -17f;
        // 내려놓은 지게를 비켜 돌아나갈 때 먼저 옆으로 서는 거리 (m)
        public static float AroundSide = 0.95f;
        // 내려놓은 지게: 꿇은 등에서 그대로 땅에 내려앉는다 — 위쪽이 뒤로 DropLean 도 기울어 다리 받침에 기대 서고, 등에서 DropBack m 물러나며,
        // DropSeconds 초에 걸쳐 옮겨 간다(한 프레임에 자세가 튀지 않게)
        public static float DropLean = 15f, DropBack = 0.15f, DropSeconds = 0.5f;


        public static float ModelYawFor(float kneelWeight) => Mathf.LerpAngle(ModelYaw, KneelYaw, Mathf.Clamp01(kneelWeight));


        enum State { WalkIn, Kneel, WalkOut, Gone }

        sealed class Porter
        {
            public GameObject go, jige;
            public Renderer jigeRenderer;
            public Animator anim;
            public PlayableGraph graph;
            public AnimationMixerPlayable mixer;
            public State state;
            public Vector3 start, drop, leave;
            public float stateAt, speed, delay;
            public int clip = -1;
            public AnimationClipPlayable[] walks = new AnimationClipPlayable[2];
            public Transform hips, chest, neck, model;
            public Vector3 around;      // 내려놓은 지게를 비켜 가는 첫 자리
            public bool hasAround;
            public float releasedAt;    // 지게를 내려놓은 시각 (멜빵 벗기)
            public float advance = 1f;   // 걷기: 도는 각도만큼 덜 나아간다 (0~1)
            public bool plantWanted, planted;   // 일어서는 동안 발을 쪼그린 자리에 붙인다
            public Vector3 plantL, plantR;
            public Quaternion plantRotL, plantRotR;
        }

        readonly List<Porter> porters = new List<Porter>();
        readonly List<GameObject> droppedLoads = new List<GameObject>();

        // 2026-11-29 (사용자 지시 "노무자들이 탄짊어지고 오는 것도 컷신으로 하나 만들고"): 도착 컷신(PorterArrivalDirector)이 본다
        public Transform Lead => porters.Count > 0 && porters[0].go != null ? porters[0].go.transform : null;
        public Transform Second => porters.Count > 1 && porters[1].go != null ? porters[1].go.transform : null;
        public Vector3 LeadDrop => porters.Count > 0 ? porters[0].drop : transform.position;

        void Start()
        {
            if (director == null) director = FindFirstObjectByType<FlowDirector>();
            if (director != null) director.Flow.SectionChanged += OnSection;
            if (director != null && GetComponent<PorterArrivalDirector>() == null)
                gameObject.AddComponent<PorterArrivalDirector>().Configure(director, this);
        }

        void OnDestroy()
        {
            if (director != null && director.Flow != null) director.Flow.SectionChanged -= OnSection;
            ClearAll(true);
        }

        void OnSection(FlowTransition t)
        {
            switch (t.To)
            {
                case FlowSection.Regroup:
                    if (Enabled && t.From != FlowSection.Regroup) Spawn();
                    break;
                case FlowSection.Title:
                case FlowSection.Tutorial:
                case FlowSection.Scout:
                    ClearAll(true);
                    break;
                case FlowSection.WestAssault:
                    // 적이 다시 온다: 눈앞에서 사라지지 않게, 가까우면 지게를 내려놓고 서둘러 뒤로 돌아간다
                    foreach (var p in porters)
                    {
                        if (p.state == State.Gone) continue;
                        if (p.jige != null && (p.go.transform.position - p.drop).sqrMagnitude < 16f) DropLoad(p);
                        if (p.state != State.WalkOut) p.stateAt = Time.time;   // 2026-12-05: 이미 돌아가던 사람은 다시 일어서지 않는다 (1초 멈춤 · 다리 당겨짐)
                        p.state = State.WalkOut; p.speed = HurrySpeed; Play(p, 1);
                    }
                    break;
                case FlowSection.Tank:
                case FlowSection.HillAssault:
                case FlowSection.Dawn:
                    ClearAll(false);   // 그 사이 시야 밖으로 나갔다. 내려놓은 지게는 남는다
                    break;
            }
        }

        // ---- 순수 계산 (테스트) ----
        // 상자 뒤(참호 뒤 둔덕) 내려놓는 자리와 출발 자리: 적 쪽(+z)의 반대로 behind m, 옆으로 side m
        public static Vector3 BehindPoint(Vector3 crate, float behind, float side) => crate + new Vector3(side, 0f, -behind);

        void Spawn()
        {
            if (porterPrefab == null || loadedWalk == null) return;
            ClearAll(false);
            var crates = NearestTrenchCrates(Count);
            for (int i = 0; i < crates.Count; i++)
            {
                float side = i == 0 ? -0.9f : 0.9f;
                var p = new Porter
                {
                    // 2026-12-02 (지게꾼 발 측정): 두 번째 지게꾼이 2.2초 서서 기다리는 동안에도 걷기 동작이 최소 빠르기(0.25배)로 돌아
                    // 제자리에서 발이 0.58 m/s 로 미끄러졌다(출발 대기 제자리걸음) → 기다리지 않고, 기다릴 거리(2.2초 × 짐 진 걸음)만큼
                    // 더 뒤에서 바로 걷기 시작한다. 도착 간격은 그대로.
                    start = Ground(BehindPoint(crates[i], StartBehind + i * 3f + i * StartGap * LoadedSpeed, side * 3f)),
                    drop = Ground(BehindPoint(crates[i], 1.9f, side)),
                    delay = 0f,
                };
                p.leave = Ground(BehindPoint(crates[i], StartBehind + 6f, side * 4f));
                p.go = new GameObject("Porter_" + (i + 1));
                p.go.transform.SetParent(transform, false);
                p.go.transform.SetPositionAndRotation(p.start, Quaternion.LookRotation(Flat(p.drop - p.start)));
                var model = Instantiate(porterPrefab, p.go.transform);
                model.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.Euler(0f, ModelYaw, 0f));
                p.model = model.transform;
                p.go.transform.localScale = Vector3.one * porterScale * (i == 0 ? 1f : 0.97f);
                foreach (var c in p.go.GetComponentsInChildren<Collider>(true)) Destroy(c);
                p.anim = p.go.GetComponentInChildren<Animator>();
                if (p.anim == null) p.anim = p.go.AddComponent<Animator>();
                p.anim.applyRootMotion = false;
                p.anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                BuildGraph(p);
                AttachJige(p);
                p.state = State.WalkIn;
                p.stateAt = Time.time + p.delay;
                p.speed = LoadedSpeed;
                Play(p, 0);
                porters.Add(p);
            }
        }

        List<Vector3> NearestTrenchCrates(int n)
        {
            // 참호 안의 상자(높이가 참호 바닥 근처)만, 플레이어 시작 자리에서 가까운 순
            var list = new List<Vector3>();
            var crates = FindObjectsByType<AmmoCrate>(FindObjectsSortMode.None);
            var points = FindFirstObjectByType<LevelPoints>();
            var origin = points != null && points.playerSpawn != null ? points.playerSpawn.position : Vector3.zero;
            System.Array.Sort(crates, (a, b) => (a.transform.position - origin).sqrMagnitude.CompareTo((b.transform.position - origin).sqrMagnitude));
            foreach (var c in crates)
            {
                if (Mathf.Abs(c.transform.position.y - origin.y) > 1.2f) continue;   // 고지의 상자는 뺀다
                list.Add(c.transform.position);
                if (list.Count >= n) break;
            }
            return list;
        }

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v.sqrMagnitude > 1e-4f ? v.normalized : Vector3.forward; }

        static Vector3 Ground(Vector3 p)
        {
            if (Physics.Raycast(p + Vector3.up * 30f, Vector3.down, out var hit, 60f, WorldQuery.Solid, QueryTriggerInteraction.Ignore))
                p.y = hit.point.y;
            return p;
        }

        void BuildGraph(Porter p)
        {
            p.graph = PlayableGraph.Create("Porter");
            p.graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
            var output = AnimationPlayableOutput.Create(p.graph, "Body", p.anim);
            p.mixer = AnimationMixerPlayable.Create(p.graph, 3);
            var clips = new[] { loadedWalk, emptyWalk != null ? emptyWalk : loadedWalk, kneel != null ? kneel : loadedWalk };
            for (int i = 0; i < 3; i++)
            {
                var c = AnimationClipPlayable.Create(p.graph, clips[i]);
                c.SetTime(Random.value * clips[i].length);
                p.graph.Connect(c, 0, p.mixer, i);
                if (i < 2) p.walks[i] = c;
            }
            output.SetSourcePlayable(p.mixer);
            p.graph.Play();
        }

        void Play(Porter p, int clip) => p.clip = clip;

        void AttachJige(Porter p)
        {
            if (jigePrefab == null || !p.anim.isHuman) return;
            p.hips = p.anim.GetBoneTransform(HumanBodyBones.Hips);
            p.chest = p.anim.GetBoneTransform(HumanBodyBones.UpperChest) ?? p.anim.GetBoneTransform(HumanBodyBones.Chest);
            p.neck = p.anim.GetBoneTransform(HumanBodyBones.Neck);
            if (p.hips == null || p.chest == null || p.neck == null) return;
            p.jige = Instantiate(jigePrefab, p.go.transform);
            p.jige.transform.localScale = Vector3.one * (jigeHeight / JigeModelHeight) / Mathf.Max(0.01f, p.go.transform.localScale.x);
            foreach (var c in p.jige.GetComponentsInChildren<Collider>(true)) Destroy(c);
            p.jigeRenderer = p.jige.GetComponentInChildren<Renderer>();
            PlaceJige(p);
        }

        const float JigeModelHeight = 1.0f;

        // 2026-12-01 (AA 검수: 걷는 내내 두 팔이 A 자로 벌어져 손이 상자 밖으로 나왔다): 짐을 진 지게꾼은 가슴 앞에서 멜빵을 쥔다 —
        // 동작 뒤에 두 손을 어깨 앞 아래(StrapHold, 몸 기준 옆 · 위 · 앞)로 두 뼈 IK 로 옮긴다. 팔꿈치는 아래 · 바깥 · 조금 뒤로.
        // 몸통 기준(척추 위 · 가슴 앞 · 안쪽, m · 모델 크기 1): 허리를 숙인 지게꾼에게 몸 세로 기준으로 잡으면 손이 몸 앞 멀리 나갔다
        public static Vector3 StrapHold = new Vector3(0.005f, -0.06f, 0.078f); // 2026-12-01: 이 모델은 위팔 0.117 · 팔뚝 0.164 m 라 (0.02, -0.10, 0.04) 면 팔꿈치가 어깨 높이 뒤로 솟았다 → 새 걷기 클립의 손 자리와 같게. 이전 기록: 어깨 관절 기준. 앞 0.10 이면 손이 가슴에서 26 cm 떠 있었다(재검수) — 겨드랑이 앞 멜빵 위로
        void HoldStraps(Porter p)
        {
            if (p.jige == null || p.anim == null || !p.anim.isHuman || p.hips == null || p.neck == null) return;
            var body = p.go.transform;
            float s = body.lossyScale.y;
            var up = (p.neck.position - p.hips.position).normalized;                       // 척추 방향
            var fwd = Vector3.ProjectOnPlane(body.forward, up).normalized;                  // 가슴이 향한 쪽
            var right = Vector3.Cross(up, fwd);
            foreach (var (upper, fore, hand, side) in new[] { (HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, -1f), (HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, 1f) })
            {
                Transform u = p.anim.GetBoneTransform(upper), f = p.anim.GetBoneTransform(fore), h = p.anim.GetBoneTransform(hand);
                if (u == null || f == null || h == null) continue;
                var target = u.position + (right * (StrapHold.x * side) + up * StrapHold.y + fwd * StrapHold.z) * s;
                Reach(u, f, h, target, right * side * 0.35f - up - fwd * 0.6f); // 팔꿈치는 몸 옆으로 붙여 아래 · 뒤로
                // 손바닥이 위로 펴져 "접시를 받친" 모양이었다 — 손가락이 멜빵을 따라 어깨 쪽(척추 위 · 조금 몸 쪽)을 가리키게 손목을 돌린다
                var middle = p.anim.GetBoneTransform(side < 0f ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal);
                if (middle != null)
                {
                    var along = middle.position - h.position;
                    if (along.sqrMagnitude > 1e-6f) h.rotation = Quaternion.FromToRotation(along, (up - fwd * 0.35f).normalized) * h.rotation;
                }
                CurlFingers(p.anim, side < 0f, (up - fwd * 0.35f).normalized, -fwd);
            }
        }
        // 멜빵을 감아쥔다: 네 손가락 마디를 손바닥 쪽(가슴 쪽)으로 굽힌다 — 손목만 돌리면 손가락이 펴진 채였다(재검수)
        static readonly float[] CurlAngles = { 55f, 60f, 40f };
        static void CurlFingers(Animator a, bool left, Vector3 fingerDir, Vector3 palmToward)
        {
            var axis = Vector3.Cross(fingerDir, palmToward).normalized;
            var first = left ? HumanBodyBones.LeftIndexProximal : HumanBodyBones.RightIndexProximal;
            for (int finger = 0; finger < 4; finger++)
                for (int joint = 0; joint < 3; joint++)
                {
                    var b = a.GetBoneTransform((HumanBodyBones)((int)first + finger * 3 + joint));
                    if (b != null) b.rotation = Quaternion.AngleAxis(CurlAngles[joint], axis) * b.rotation;
                }
        }

        static void Reach(Transform upper, Transform fore, Transform hand, Vector3 target, Vector3 elbowHint)
        {
            float a = Vector3.Distance(upper.position, fore.position), b = Vector3.Distance(fore.position, hand.position);
            var delta = target - upper.position;
            float d = Mathf.Clamp(delta.magnitude, Mathf.Abs(a - b) + 0.001f, a + b - 0.001f);
            var axis = delta.normalized;
            var bend = Vector3.ProjectOnPlane(elbowHint, axis).normalized;
            float along = (a * a - b * b + d * d) / (2f * d), height = Mathf.Sqrt(Mathf.Max(0f, a * a - along * along));
            var elbow = upper.position + axis * along + bend * height;
            upper.rotation = Quaternion.FromToRotation(fore.position - upper.position, elbow - upper.position) * upper.rotation;
            fore.rotation = Quaternion.FromToRotation(hand.position - fore.position, upper.position + axis * d - fore.position) * fore.rotation;
        }

        // 애니메이터 뒤: 척추(골반 → 목) 방향을 따라 지게를 등에 붙인다 — 허리를 굽히면 지게도 같이 기운다
void PlaceJige(Porter p)
        {
            if (p.jige == null || p.chest == null) return;
            var up = (p.neck.position - p.hips.position);
            if (up.sqrMagnitude < 1e-4f) return;
            up.Normalize();
            var fwd = Vector3.ProjectOnPlane(p.go.transform.forward, up);
            if (fwd.sqrMagnitude < 1e-4f) return;
            fwd.Normalize();
            var offset = CarryOffset(p.go.transform.lossyScale.y);
            p.jige.transform.SetPositionAndRotation(p.chest.position - fwd * offset.x - up * offset.y, JigeRotation(up, fwd, CarryLean));
            // 2026-12-01: 꿇으면 지게 다리 끝이 땅에 7 cm 쯤 묻혔다 → 다리가 땅에 닿으면 그만큼 받쳐 올린다(걷는 동안은 땅에서 30 cm 위라 그대로)
            var renderer = p.jigeRenderer;
            if (renderer != null)
            {
                var box = renderer.bounds;
                float lift = LiftOntoGround(box.min.y, Ground(new Vector3(box.center.x, box.center.y, box.center.z)).y);
                if (lift > 0f) p.jige.transform.position += Vector3.up * lift;
            }
        }

        // 등에 진 지게 자리(x: 등 뒤로, y: 척추 아래로, m): 몸 크기에 비례 — 값은 크기 CarryFitScale(앞사람 1.5)에서 맞춘 것
        public const float CarryFitScale = 1.5f;
        public static Vector2 CarryOffset(float bodyScale) => new Vector2(CarryBehind, CarryDown) * (Mathf.Max(0.01f, bodyScale) / CarryFitScale);
        // 지게 바닥이 땅 아래면 그만큼 올린다 (땅 위면 0)
        public static float LiftOntoGround(float bottomY, float groundY) => Mathf.Max(0f, groundY - bottomY);

        void LateUpdate()
        {
            for (int i = 0; i < porters.Count; i++)
            {
                var p = porters[i];
                PlaceJige(p); HoldStraps(p);
                PlantFeet(p);
                if (p.jige == null && p.releasedAt > 0f && Time.time - p.releasedAt < StrapSlipSeconds) SlipStraps(p, (Time.time - p.releasedAt) / StrapSlipSeconds);
            }
        }

        void Update()
        {
            float now = Time.time;
            SettleLoads();
            for (int i = porters.Count - 1; i >= 0; i--)
            {
                var p = porters[i];
                if (p.go == null) { porters.RemoveAt(i); continue; }
                // 섞기 (0.3초). 쪼그려 앉았다 일어설 때는 StandUpSeconds 에 걸쳐 (0.3초면 0.5초 만에 골반이 35 cm 솟았다, 2026-12-01)
                bool standingUp = p.state == State.WalkOut && now - p.stateAt < StandUpSeconds;
                // 2026-12-02 (지게꾼 발 측정): 꿇을 때도 0.3초에 섞어 두 발이 걷는 자리에서 꿇는 자리로 1.6~1.8 m/s 로 튀었다 → KneelDownSeconds
                bool kneelingDown = p.state == State.Kneel && now - p.stateAt < KneelDownSeconds;
                float blend = standingUp ? StandUpSeconds : kneelingDown ? KneelDownSeconds : 0.3f;
                for (int k = 0; k < 3; k++)
                {
                    float w = p.mixer.GetInputWeight(k);
                    p.mixer.SetInputWeight(k, Mathf.MoveTowards(w, k == p.clip ? 1f : 0f, Time.deltaTime / blend));
                }
                if (p.model != null) p.model.localRotation = Quaternion.Euler(0f, ModelYawFor(p.mixer.GetInputWeight(2)), 0f);
                
// 걷기 재생 빠르기 = 움직이는 속도 ÷ (동작의 디딘 발 속도 × 크기) — 1배로 두면 발보다 몸이 빨라 미끄러졌다
                float scale = p.go.transform.lossyScale.y;
                for (int k = 0; k < 2; k++)
                    if (p.walks[k].IsValid()) p.walks[k].SetSpeed(standingUp ? 0f : Mathf.Clamp(p.speed * p.advance / (WalkFootSpeed[k] * scale), 0.25f, 1.8f));
                if (now < p.stateAt) continue;
                switch (p.state)
                {
                    case State.WalkIn:
                        if (Walk(p, p.drop)) { p.state = State.Kneel; p.stateAt = now; Play(p, 2); }
                        break;
                    case State.Kneel:
                        if (now - p.stateAt > KneelSeconds * 0.6f && p.jige != null) DropLoad(p);
                        // 2026-12-02 (사진으로 확인): stateAt 을 새로 정하지 않아 "일어선 지 StandUpSeconds 안"이 늘 꿇기 시작(4초 전) 기준이었다 →
                        // 1초에 걸쳐 일어서기 · 일어서는 동안 발 붙이기(PlantFeet)가 한 번도 작동하지 않고 0.3초 만에 벌떡 일어섰다
                        if (now - p.stateAt > KneelSeconds) { p.state = State.WalkOut; p.stateAt = now; p.speed = EmptySpeed; Play(p, 1); p.plantWanted = true; p.planted = false; }
                        break;
                    case State.WalkOut:
                        if (standingUp) break;   // 다 일어선 뒤에 걷는다
                        // 2026-12-01 (화면 확인): 지게는 등 뒤 = 돌아나가는 길 위에 놓여, 곧장 돌아서면 지게를 뚫고 걸었다 → 먼저 옆으로 비켜 선다
                        if (p.hasAround) { if (Walk(p, p.around)) p.hasAround = false; }
                        else if (Walk(p, p.leave)) { p.state = State.Gone; Remove(p); porters.RemoveAt(i); }
                        break;
                }
            }
        }

        // 2026-12-01 재검수 "일어서기가 갑작스러움 · 일어서며 발이 1~2.7 m/s 로 움직임": 쪼그린 동작에서 걷기로 섞이는 동안 두 발이
        // 걷기 자세 쪽으로 끌려갔다. 일어서는 StandUpSeconds 동안 두 발을 쪼그린 자리에 붙이고(다리 두 뼈 IK, 무릎은 앞), 걷기 시작 뒤
        // PlantRelease 초에 걸쳐 동작에 돌려준다.
        void PlantFeet(Porter p)
        {
            if (p.anim == null || !p.anim.isHuman || p.go == null) return;
            float since = Time.time - p.stateAt;
            if (p.state != State.WalkOut || since > StandUpSeconds + PlantRelease) { p.plantWanted = false; return; }
            Transform lu = p.anim.GetBoneTransform(HumanBodyBones.LeftUpperLeg), ll = p.anim.GetBoneTransform(HumanBodyBones.LeftLowerLeg), lf = p.anim.GetBoneTransform(HumanBodyBones.LeftFoot);
            Transform ru = p.anim.GetBoneTransform(HumanBodyBones.RightUpperLeg), rl = p.anim.GetBoneTransform(HumanBodyBones.RightLowerLeg), rf = p.anim.GetBoneTransform(HumanBodyBones.RightFoot);
            if (lu == null || ll == null || lf == null || ru == null || rl == null || rf == null) return;
            if (p.plantWanted && !p.planted)
            {
                p.planted = true;
                p.plantL = lf.position; p.plantR = rf.position; p.plantRotL = lf.rotation; p.plantRotR = rf.rotation;
            }
            if (!p.planted) return;
            float w = since <= StandUpSeconds ? 1f : 1f - Mathf.SmoothStep(0f, 1f, (since - StandUpSeconds) / PlantRelease);
            var knee = p.go.transform.forward;
            Vector3 lGoal = Vector3.Lerp(lf.position, p.plantL, w), rGoal = Vector3.Lerp(rf.position, p.plantR, w);
            Quaternion lRot = Quaternion.Slerp(lf.rotation, p.plantRotL, w), rRot = Quaternion.Slerp(rf.rotation, p.plantRotR, w);
            Reach(lu, ll, lf, lGoal, knee); lf.rotation = lRot;
            Reach(ru, rl, rf, rGoal, knee); rf.rotation = rRot;
        }

        bool Walk(Porter p, Vector3 target)
        {
            var t = p.go.transform;
            var to = target - t.position; to.y = 0f;
            if (to.magnitude < 0.15f) return true;
            var dir = to.normalized;
            t.rotation = Quaternion.RotateTowards(t.rotation, Quaternion.LookRotation(dir), Mathf.Lerp(TurnInPlace, TurnWalking, p.advance) * Time.deltaTime);
            // 2026-12-01 재검수 "방향을 바꿀 때 두 발이 미끄러짐": 목표 쪽으로 곧장 옆걸음치던 것을, 몸이 향한 쪽으로만, 덜 돈 만큼만 나아간다
            var facing = t.forward; facing.y = 0f; facing.Normalize();
            p.advance = Mathf.Clamp01(Mathf.InverseLerp(70f, 10f, Vector3.Angle(facing, dir)));
            var next = t.position + facing * Mathf.Min(p.speed * p.advance * Time.deltaTime, to.magnitude);
            t.position = Ground(next);
            return false;
        }

        // 지게를 참호 쪽 둔덕에 기대어 내려놓는다 (탄약 상자째로 남는다)
        // 2026-12-01 (AA 검수 반려 "지게 내리기: 지게가 혼자 등에서 떨어져 섬"): 예전에는 꿇어앉은 사람은 가만히 있는데 지게만
        // 0.5초에 걸쳐 등에서 0.15 m 뒤로 미끄러지며 15° 젖혀졌다. 이제: 쪼그려 앉으면 지게 다리가 땅에 닿아 있고(PlaceJige 가 받쳐 올림),
        // 내려놓는 순간 지게는 그 자리 그대로 남는다. 사람은 멜빵을 쥔 손을 어깨 위로 올려 벗고 팔을 빼(SlipStraps, StrapSlipSeconds),
        // 일어나 등을 뗀 뒤(TipAfter) 지게가 다리 밑을 축으로 작대기 쪽(DropLean)으로 기울어 선다 — 쓰러지듯 점점 빨리(TipSeconds).
        public static float StrapSlipSeconds = 1.0f, TipSeconds = .45f, StandUpSeconds = 1.0f, PlantRelease = .3f, KneelDownSeconds = 0.8f;
        // 2026-12-02 (지게꾼 발 측정 "짐을 내리고 돌아설 때 2 m/s"): 몸은 거의 서 있는데 초당 140°로 제자리에서 돌아 디딘 발이 땅을 쓸었다 →
        // 덜 나아갈수록(advance 0) TurnInPlace 로 천천히, 방향이 맞아 걸어 나갈수록 TurnWalking 으로
        public static float TurnInPlace = 60f, TurnWalking = 140f;
        public static float TipAfter => KneelSeconds * 0.4f + StandUpSeconds * 0.5f;
void DropLoad(Porter p)
        {
            var j = p.jige; p.jige = null;
            p.releasedAt = Time.time;
            var fwd = Flat(p.go.transform.forward);
            j.transform.SetParent(transform, true);
            Vector3 fromPosition = j.transform.position; Quaternion fromRotation = j.transform.rotation;
            // 축: 메시 바닥(다리 끝)의 가운데. 바닥이 땅 위에 떠 있으면(걷다가 구간이 바뀌어 바로 내려놓은 때) 기우는 동안 그만큼 내려앉는다
            var pivot = fromPosition; float drop = 0f;
            var renderers = j.GetComponentsInChildren<Renderer>();
            if (renderers.Length > 0)
            {
                var box = renderers[0].bounds; foreach (var r in renderers) box.Encapsulate(r.bounds);
                pivot = new Vector3(box.center.x, box.min.y, box.center.z);
                drop = Mathf.Max(0f, box.min.y - (Ground(pivot).y - 0.02f));
            }
            var rotation = JigeRotation(Vector3.up, fwd, DropLean);
            settling.Add(new Settle { load = j.transform, fromPosition = fromPosition, fromRotation = fromRotation, pivot = pivot, turn = rotation * Quaternion.Inverse(fromRotation), drop = drop, at = Time.time + (p.state == State.Kneel ? TipAfter : 0f) });
            droppedLoads.Add(j);
            // 돌아나갈 때 지게 옆으로: 나가는 자리(leave)가 있는 쪽으로 AroundSide m, 조금 뒤
            var right = Vector3.Cross(Vector3.up, fwd);
            float sideSign = Vector3.Dot(p.leave - p.go.transform.position, right) >= 0f ? 1f : -1f;
            p.around = Ground(p.go.transform.position + right * (sideSign * AroundSide) - fwd * 0.2f);
            p.hasAround = true;
        }

        sealed class Settle
        {
            public Transform load;
            public Vector3 fromPosition, pivot;
            public Quaternion fromRotation, turn;
            public float at, drop;
        }
        readonly List<Settle> settling = new List<Settle>();

        // 기우는 정도 (0~1): 쓰러지는 물건처럼 점점 빨리 (순수 계산, 테스트)
        public static float TipShare(float sinceStart) => sinceStart <= 0f ? 0f : Mathf.Pow(Mathf.Clamp01(sinceStart / Mathf.Max(.01f, TipSeconds)), 2f);

        void SettleLoads()
        {
            for (int i = settling.Count - 1; i >= 0; i--)
            {
                var s = settling[i];
                if (s.load == null) { settling.RemoveAt(i); continue; }
                float e = TipShare(Time.time - s.at);
                if (e <= 0f) continue;   // 사람이 아직 등을 대고 있다: 지게는 그대로
                var turn = Quaternion.Slerp(Quaternion.identity, s.turn, e);
                // 다리 밑(축)은 제자리 — 미끄러지지 않고 돈다
                s.load.SetPositionAndRotation(s.pivot + turn * (s.fromPosition - s.pivot) - Vector3.up * (s.drop * e), turn * s.fromRotation);
                if (e >= 1f) settling.RemoveAt(i);
            }
        }

        // 멜빵 벗기: 쥔 손을 어깨 위로 올렸다가(0~0.4) 팔을 옆으로 빼고(0.4~0.75) 동작에 돌려준다(0.75~1)
        void SlipStraps(Porter p, float u)
        {
            if (p.anim == null || !p.anim.isHuman || p.hips == null || p.neck == null) return;
            var body = p.go.transform;
            float s = body.lossyScale.y;
            var up = (p.neck.position - p.hips.position).normalized;
            var fwd = Vector3.ProjectOnPlane(body.forward, up).normalized;
            var right = Vector3.Cross(up, fwd);
            float weight = u < .75f ? 1f : 1f - Mathf.SmoothStep(0f, 1f, (u - .75f) / .25f);
            foreach (var (upper, fore, hand, side) in new[] { (HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, -1f), (HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, 1f) })
            {
                Transform a = p.anim.GetBoneTransform(upper), f = p.anim.GetBoneTransform(fore), h = p.anim.GetBoneTransform(hand);
                if (a == null || f == null || h == null) continue;
                Vector3 Off(Vector3 v) => a.position + (right * (v.x * side) + up * v.y + fwd * v.z) * s;
                var strap = Off(StrapHold); var top = Off(new Vector3(.03f, .07f, .01f)); var outSide = Off(new Vector3(.15f, -.12f, .03f));
                var goal = u < .4f ? Vector3.Lerp(strap, top, Mathf.SmoothStep(0f, 1f, u / .4f)) : Vector3.Lerp(top, outSide, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((u - .4f) / .35f)));
                goal = Vector3.Lerp(h.position, goal, weight);
                Reach(a, f, h, goal, right * side - up * .5f - fwd * .3f);
            }
        }

        void Remove(Porter p)
        {
            if (p.graph.IsValid()) p.graph.Destroy();
            if (p.go != null) Destroy(p.go);
        }

        void ClearAll(bool loadsToo)
        {
            foreach (var p in porters) Remove(p);
            porters.Clear();
            if (!loadsToo) return;
            foreach (var j in droppedLoads) if (j != null) Destroy(j);
            droppedLoads.Clear();
        }
    }
}
