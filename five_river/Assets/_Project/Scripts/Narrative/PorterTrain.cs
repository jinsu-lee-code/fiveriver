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
        public static float LoadedSpeed = 0.85f, EmptySpeed = 1.3f, HurrySpeed = 1.9f;   // m/s — 60~70 kg 를 진 걸음은 느리다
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
            for (int i = 0; i < porters.Count; i++) PlaceJige(porters[i]);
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
