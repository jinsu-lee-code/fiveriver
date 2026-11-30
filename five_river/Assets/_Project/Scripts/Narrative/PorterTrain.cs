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
        // 지게 모델(VARCO): 높이 1.0 m, +Y 위, 멜빵(새끼줄)이 -Z 면, 탄약 상자가 +Z 면 → 멜빵 면이 등에 닿고 상자가 뒤를 본다
        [Tooltip("지게 실제 높이 (m) — 1950년 지게는 약 1.2~1.3 m")]
        [SerializeField] float jigeHeight = 1.25f;
        [Tooltip("가슴뼈에서 지게 중심까지 등 뒤로 (m)")]
        [SerializeField] float jigeBehind = 0.42f;
        [Tooltip("가슴뼈에서 지게 중심까지 척추 아래로 (m)")]
        [SerializeField] float jigeDown = 0.1f;
        [Tooltip("VARCO 몸 메시가 약 1.1 m 로 나와 1950년 성인 남자 평균 약 1.63 m 에 맞춘다")]
        [SerializeField] float porterScale = 1.5f;

        public static bool Enabled = true;
        public static int Count = 2;
        // m/s — 60~70 kg 를 진 걸음은 느리다. 2026-11-30 (AA 점검): 빈 걸음 1.3 · 서두름 1.9 는 동작 발 속도(크기 1.5 에서 약 0.6)의
        // 2~3배라 몸만 미끄러졌다 → 1.0 · 1.2 로 낮추고 재생 빠르기를 맞춘다(WalkFootSpeed, 2배 남짓까지)
        public static float LoadedSpeed = 0.55f, EmptySpeed = 0.6f, HurrySpeed = 0.7f; // 2026-12-01 AA 검수: 재생 1.5배 안(빨리 돌린 종종걸음 아니게)
        // 동작에서 디딘 발이 뒤로 가는 속도(크기 1, 2026-11-30 측정): A_Porter_Walk_Loaded · A_Porter_Walk_Empty
        public static readonly float[] WalkFootSpeed = { 0.285f, 0.305f }; // 240칸 측정 0.32 · 0.35 → 게임과 같은 조건에서 디딘 발이 앞으로 0.16 m/s 밀림(1.25배), 0.24 로는 뒤로 0.21(1.53배) → 0.27 로는 뒤로 0.17(1.36배) — 동작 안 걸음 속도가 고르지 않아(5초 한 판) 한 배율로 0 이 안 된다, 가운데 1.29배(0.285 · 0.305). 동작을 다시 만드는 게 근본
        public static float StartBehind = 11f, KneelSeconds = 4f;
        // 2026-11-29 (컷신 화면 확인): VARCO 몸 · 동작은 얼굴이 뿌리의 -X 쪽을 본다. 뿌리를 걷는 방향으로 돌리면 게처럼 옆으로 걷고,
        // 등 뒤에 붙인 지게가 옆구리에서 수평으로 뻗어 보였다(정면 3 m 카메라로 확인). 모델을 이만큼(Y축) 돌린 자식으로 둔다.
        public static float ModelYaw = 90f;
        // 지게 모델(VARCO)은 작대기에 기대 세운 모양으로 만들어져 다리 쪽이 앞으로 나와 있다: 등에 지우면 위가 뒤로 젖혀져 보였다.
        // 등에 질 때 이만큼(도) 앞으로 숙여 다리 · 위가 척추를 따라 서게 한다. (2026-11-29 컷신 화면 확인)
        public static float JigeLean = -35f;

        enum State { WalkIn, Kneel, WalkOut, Gone }

        sealed class Porter
        {
            public GameObject go, jige;
            public Animator anim;
            public PlayableGraph graph;
            public AnimationMixerPlayable mixer;
            public State state;
            public Vector3 start, drop, leave;
            public float stateAt, speed, delay;
            public int clip = -1;
            public AnimationClipPlayable[] walks = new AnimationClipPlayable[2];
            public Transform hips, chest, neck;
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
                        p.state = State.WalkOut; p.speed = HurrySpeed; p.stateAt = Time.time; Play(p, 1);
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
                    start = Ground(BehindPoint(crates[i], StartBehind + i * 3f, side * 3f)),
                    drop = Ground(BehindPoint(crates[i], 1.9f, side)),
                    delay = i * 2.2f,
                };
                p.leave = Ground(BehindPoint(crates[i], StartBehind + 6f, side * 4f));
                p.go = new GameObject("Porter_" + (i + 1));
                p.go.transform.SetParent(transform, false);
                p.go.transform.SetPositionAndRotation(p.start, Quaternion.LookRotation(Flat(p.drop - p.start)));
                var model = Instantiate(porterPrefab, p.go.transform);
                model.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.Euler(0f, ModelYaw, 0f));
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
            PlaceJige(p);
        }

        const float JigeModelHeight = 1.0f;

        // 2026-12-01 (AA 검수: 걷는 내내 두 팔이 A 자로 벌어져 손이 상자 밖으로 나왔다): 짐을 진 지게꾼은 가슴 앞에서 멜빵을 쥔다 —
        // 동작 뒤에 두 손을 어깨 앞 아래(StrapHold, 몸 기준 옆 · 위 · 앞)로 두 뼈 IK 로 옮긴다. 팔꿈치는 아래 · 바깥 · 조금 뒤로.
        // 몸통 기준(척추 위 · 가슴 앞 · 안쪽, m · 모델 크기 1): 허리를 숙인 지게꾼에게 몸 세로 기준으로 잡으면 손이 몸 앞 멀리 나갔다
        public static Vector3 StrapHold = new Vector3(0.02f, -0.10f, 0.04f); // 어깨 관절 기준. 앞 0.10 이면 손이 가슴에서 26 cm 떠 있었다(재검수) — 겨드랑이 앞 멜빵 위로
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
            p.jige.transform.SetPositionAndRotation(p.chest.position - fwd * jigeBehind - up * jigeDown, Quaternion.LookRotation(-fwd, up) * Quaternion.Euler(JigeLean, 0f, 0f));
        }

        void LateUpdate()
        {
            for (int i = 0; i < porters.Count; i++) { PlaceJige(porters[i]); HoldStraps(porters[i]); }
        }

        void Update()
        {
            float now = Time.time;
            for (int i = porters.Count - 1; i >= 0; i--)
            {
                var p = porters[i];
                if (p.go == null) { porters.RemoveAt(i); continue; }
                // 섞기 (0.3초)
                for (int k = 0; k < 3; k++)
                {
                    float w = p.mixer.GetInputWeight(k);
                    p.mixer.SetInputWeight(k, Mathf.MoveTowards(w, k == p.clip ? 1f : 0f, Time.deltaTime / 0.3f));
                }
                // 걷기 재생 빠르기 = 움직이는 속도 ÷ (동작의 디딘 발 속도 × 크기) — 1배로 두면 발보다 몸이 빨라 미끄러졌다
                float scale = p.go.transform.lossyScale.y;
                for (int k = 0; k < 2; k++)
                    if (p.walks[k].IsValid()) p.walks[k].SetSpeed(Mathf.Clamp(p.speed / (WalkFootSpeed[k] * scale), 0.5f, 1.8f));
                if (now < p.stateAt) continue;
                switch (p.state)
                {
                    case State.WalkIn:
                        if (Walk(p, p.drop)) { p.state = State.Kneel; p.stateAt = now; Play(p, 2); }
                        break;
                    case State.Kneel:
                        if (now - p.stateAt > KneelSeconds * 0.6f && p.jige != null) DropLoad(p);
                        if (now - p.stateAt > KneelSeconds) { p.state = State.WalkOut; p.speed = EmptySpeed; Play(p, 1); }
                        break;
                    case State.WalkOut:
                        if (Walk(p, p.leave)) { p.state = State.Gone; Remove(p); porters.RemoveAt(i); }
                        break;
                }
            }
        }

        bool Walk(Porter p, Vector3 target)
        {
            var t = p.go.transform;
            var to = target - t.position; to.y = 0f;
            if (to.magnitude < 0.15f) return true;
            var dir = to.normalized;
            t.rotation = Quaternion.RotateTowards(t.rotation, Quaternion.LookRotation(dir), 140f * Time.deltaTime);
            var next = t.position + dir * Mathf.Min(p.speed * Time.deltaTime, to.magnitude);
            t.position = Ground(next);
            return false;
        }

        // 지게를 참호 쪽 둔덕에 기대어 내려놓는다 (탄약 상자째로 남는다)
        void DropLoad(Porter p)
        {
            var j = p.jige; p.jige = null;
            var pos = j.transform.position; var fwd = Flat(p.go.transform.forward);
            j.transform.SetParent(transform, true);
            // 등에 있던 자리 아래 땅에, 지게 다리로 서서 작대기에 기댄 듯 상자 쪽으로 10° 기운다 (중심이 지게 한가운데라 높이 절반만큼 올린다)
            var tilt = Quaternion.LookRotation(-fwd, Vector3.up) * Quaternion.Euler(10f, 0f, 0f);
            var ground = Ground(pos);
            j.transform.SetPositionAndRotation(ground + tilt * Vector3.up * (jigeHeight * 0.5f), tilt);
            // 2026-11-30 빌드 플레이 확인: 모델 중심이 지게 한가운데가 아니라 내려놓은 지게가 땅 위 40 cm 쯤 떠 있었다 →
            // 실제 메시 바닥을 재어 다리가 땅에 닿게(2 cm 묻히게) 내린다.
            var renderers = j.GetComponentsInChildren<Renderer>();
            if (renderers.Length > 0)
            {
                float bottom = float.PositiveInfinity;
                foreach (var r in renderers) bottom = Mathf.Min(bottom, r.bounds.min.y);
                j.transform.position += Vector3.up * (ground.y - 0.02f - bottom);
            }
            droppedLoads.Add(j);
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
