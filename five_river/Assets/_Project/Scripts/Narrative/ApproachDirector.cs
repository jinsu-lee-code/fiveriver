using System.Collections.Generic;
using FiveRivers.Combat;
using FiveRivers.Core;
using FiveRivers.Data;
using FiveRivers.UI;
using UnityEngine;

namespace FiveRivers.Narrative
{
    // 2026-11-30 전체판 30분 확장 (사용자: "추천 순서대로" — 구상 문서 우선순위 3 "고지로 올라가기"):
    // 일반판 회차 시작에 신병 오석구가 정규군 분대원들(2026-11-30 사용자 지시 "처음에는 정규군이랑 같이 가는 식으로", 학도병은 결말의 윤태석만)과 함께 참호 뒤 길(reinforcementsStart → reinforcementsEnd)로
    // 올라와, 참호 끝에서 박용팔 · 최만수를 만나고 분대장 곁 제자리(playerSpawn)로 간다. 그동안 조작 안내와 분대장의
    // 첫 대사는 기다린다(TutorialDirector · TrenchIntroDirector가 Active · EndedAt을 본다). 걷는 동안 시점 · 이동 연습은
    // 저절로 채워진다. 전시판에는 없다. 새 동작은 쓰지 않는다(정규군 지친 걸음 그대로).
    public sealed class ApproachDirector : MonoBehaviour
    {
        public static bool Enabled = true;
        public static bool Active { get; private set; }
        public static float EndedAt { get; private set; } = -1f;   // 이번 회차에 오프닝이 끝난 시각 (없었으면 -1)
        public static Vector3? PlayerStart { get; private set; }     // 이번 회차 오프닝에서 플레이어를 세운 출발점 (점검 모드가 읽는다, 없으면 null)

        public static int Recruits = 3;
        // 2026-11-30 빌드 플레이: 플레이어(3.2 m/s)가 행렬(1.1 m/s)을 금방 앞질러 "함께 올라간다"가 안 보였다 → 행렬과 걷는 동안
        // 플레이어 걸음을 PlayerSpeed 로 묶고, 행렬도 조금 빨리(지친 걸음 1.3배) 걷는다.
        // 2026-11-30 (사용자 지시 "걸어가는게 무릎이 하나도 안구부려지고 … 해부학적 · 물리적으로 어긋나니 고쳐"): 정규군 걷기 클립을
        // A_ROK_Walk_Tired(무릎 굽힘 4~28°, 사람은 흔드는 다리 약 60°) → A_ROK_Walk_Tired_v2(6~56°)로 바꿨다(AC_ROK 의 Walk_Tired 상태).
        // 이 클립은 1배속에 약 1.0 m/s(걸음 폭 실측) — 예전 1.3 으로 잡아 몸이 발보다 빨라 발이 미끄러졌다.
        public static float RegularWalkClipSpeed = 1.0f;
        public static float BackFromStart = 3f, WalkSpeed = 1.3f, PlayerSpeed = 1.45f, LeadMax = 5f, Spacing = 1.8f;
        public static float EntryReach = 4f, ReportReach = 2.5f, ParkToMansu = 4.2f, OutOfViewFar = 16f;
        // 최만수는 그가 보일 만큼 가까이 왔을 때 말한다(빌드 플레이: 참호 입구에서 20 m 밖 안 보이는 그가 말해 화면의 다른 병사가 말하는 듯했다)
        public static float MansuTalkWithin = 6f;
        // 참호 입구 → 제자리: 2026-11-30 (사용자 지시 "오프닝 길 다듬기") — 참호 안 아군(x 16 · 11)을 피해 참호 뒤 둔덕(7, -3.6)
        // 위로 돌려 보냈더니, 방금 "고개 숙여라"를 들은 신병이 참호 밖을 서서 걸었다(1배속 확인: 둔덕 위 y 0.0~0.3 로 x 23 → 9).
        // 이제 참호 동쪽 끝 비탈로 내려가 바닥의 뒤쪽 반(아군은 앞 벽 쪽 z -0.4 에 선다)을 따라 서쪽으로 걷는다. 바닥 너비 1.8 m:
        // 아군 몸(반지름 0.3) 뒤로 1 m 가 남아 플레이어(반지름 0.35)가 지나간다. x 가 작은 쪽(서쪽)으로 지나치면 다음 점으로.
        public static Vector3[] TrenchWaypoints = { new Vector3(20.2f, 0f, -0.95f), new Vector3(14f, 0f, -1.3f), new Vector3(7.5f, 0f, -1.25f) };
        public static float WaypointReach = 1.6f;
        static readonly int SpeedId = Animator.StringToHash("Speed");

        FlowDirector director;
        PlayerController player;
        LevelPoints points;
        SubtitleDisplay subtitles;
        ObjectiveDisplay objective;
        GameText text;
        GameObject prefab;
        Terrain ground;
        Camera view;

        enum Leg { Up, Report }
        Leg leg;
        Vector3 start, entry, report, along;
        float pathLength, begunAt, mansuAt = -1f, reportAt;
        int waypoint;
        Transform mansu;
        bool saidAsk, saidHead;
        readonly List<Transform> walkers = new List<Transform>();
        readonly List<Animator> animators = new List<Animator>();
        // 멈추며 서 있기로 섞이는 분대원: 민 방향과 시작 시각 (2026-12-01, StopGlide)
        readonly Dictionary<Transform, (Vector3 dir, float since)> glides = new Dictionary<Transform, (Vector3 dir, float since)>();
        // 2026-12-01 (화면 확인 03_opening_regular_stop, 0.04초 간격): 0.25(재생 1.3배라 실제 0.19초)면 뒤에 디딘 발이 0.12~0.16초 만에
        // 0.3 m 앞으로 붙어 "착" 하고 순간 이동처럼 보였다 → 0.5(실제 약 0.38초): 뒷발을 끌어다 붙이는 한 동작으로 읽힌다
        public static float StopFade = 0.5f;
        // 맨 뒤 분대원: 플레이어 뒤 RearStop m 까지 오면 서고, RearStart m 넘게 벌어지면 다시 걷는다(그 사이에서는 하던 대로 — 서다 걷다 떨지 않게)
        public static float RearStop = 1.5f, RearStart = 2.3f;
        bool rearHolding = true;
        // gap: 내 자리 − 플레이어 자리(길 방향, m; 뒤에 있으면 음수). 순수 계산 (ApproachRearTests)
        public static bool RearHolds(float gap, bool wasHolding) => gap > -(wasHolding ? RearStart : RearStop);
        readonly Plane[] planes = new Plane[6];

        public void Configure(FlowDirector flow, LevelPoints levelPoints, GameObject recruitPrefab, Camera camera)
        {
            director = flow;
            points = levelPoints;
            prefab = recruitPrefab;
            view = camera;
        }

        void Start()
        {
            player = FindFirstObjectByType<PlayerController>();
            subtitles = FindFirstObjectByType<SubtitleDisplay>();
            objective = FindFirstObjectByType<ObjectiveDisplay>();
            var narrative = FindFirstObjectByType<NarrativeDirector>();
            text = narrative != null ? narrative.Text : null;
            ground = Terrain.activeTerrain;
            if (director != null) director.Flow.SectionChanged += OnSectionChanged;
        }

        void OnDestroy()
        {
            if (director != null) director.Flow.SectionChanged -= OnSectionChanged;
            Active = false;
            PlayerController.SpeedCap = 0f;
        }

        void OnSectionChanged(FlowTransition t)
        {
            if (t.Reason == TransitionReason.RunStart || t.To == FlowSection.Title) { Finish(false); EndedAt = -1f; }
            if (t.To == FlowSection.Tutorial && t.Reason == TransitionReason.RunStart)
            {
                PlayerStart = null;
                var flow = director.Flow;
                if (Enabled && flow.IsExpanded && points != null && points.reinforcementsStart != null
                    && points.reinforcementsEnd != null && player != null && text != null)
                {
                    // 같은 순간 다른 감독이 플레이어를 출발 자리로 옮기고 목표 줄을 지운다 — 그다음 프레임에 시작한다.
                    // 안내 · 첫 대사는 그 사이에도 기다리도록 Active 를 먼저 켠다.
                    Active = true;
                    beginNextFrame = true;
                }
                return;
            }
            if (t.To != FlowSection.Tutorial && Active) Finish(false);
        }

        void Begin()
        {
            entry = points.reinforcementsEnd.position;
            report = points.playerSpawn.position;
            along = entry - points.reinforcementsStart.position; along.y = 0f;
            if (along.sqrMagnitude < 1f) { Active = false; return; }
            pathLength = along.magnitude;
            along /= pathLength;
            start = points.reinforcementsStart.position - along * BackFromStart;
            Ground(ref start);

            var body = player.GetComponent<CharacterController>();
            if (body != null) body.enabled = false;
            player.transform.SetPositionAndRotation(start, Quaternion.LookRotation(along));
            PlayerStart = start;
            if (body != null) body.enabled = true;
            player.LookToward(entry + Vector3.up * 1.2f, 360f);

            SpawnRecruits();
            leg = Leg.Up;
            begunAt = Time.time;
            mansuAt = -1f;
            saidAsk = saidHead = false;
            Active = true;
            PlayerController.SpeedCap = PlayerSpeed;
            subtitles.Say(text.approachEscortQuiet);
            objective.Show(text.approachUp);
        }

        void SpawnRecruits()
        {
            ClearRecruits();
            rearHolding = true;   // 맨 뒤 사람은 플레이어가 출발할 때까지 제자리(뒤 2.2 m)에서 기다린다
            if (prefab == null) return;
            var rotation = Quaternion.LookRotation(along);
            for (int i = 0; i < Recruits; i++)
            {
                // two ahead of the player, one behind: the player walks inside the file, not after it
                float ahead = i < Recruits - 1 ? 2.6f + i * Spacing : -2.2f;
                float side = (i % 2 == 0 ? -1f : 1f) * 0.9f;
                var pos = start + rotation * new Vector3(side, 0f, ahead);
                Ground(ref pos);
                var w = Instantiate(prefab, pos, rotation, transform);
                w.name = "분대원_" + (i + 1);
                foreach (var c in w.GetComponentsInChildren<Collider>()) c.enabled = false; // 곁에서 걷는 사람이 플레이어를 밀지 않게
                walkers.Add(w.transform);
                SlingRifle(w.transform);
                var animator = w.GetComponentInChildren<Animator>();
                if (animator != null)
                {
                    animator.applyRootMotion = false;
                    animator.speed = WalkSpeed / RegularWalkClipSpeed;
                    animator.Play("Walk_Tired", 0, i * .23f);
                    // 오르막에서 디딘 발이 땅에 묻히지 않게(2026-11-30) — 고지 합류 병사와 같은 발 맞춤
                    var feet = animator.GetComponent<AlliedTerrainFootPlacement>();
                    if (feet == null) feet = animator.gameObject.AddComponent<AlliedTerrainFootPlacement>();
                    feet.ConfigureWalker(w.transform);
                    // 2026-12-01 (12-01 동작 검수: 서 있을 때 먼 쪽 손이 빈 주먹): 소총을 등에 멘 빈손은 서 있는 동안 반쯤 편 손으로
                    // + 두 팔도 몸 옆으로 내린다(서 있기 클립은 소총을 든 자세라 두 손이 배 앞에 떠 있었다 — 화면 확인)
                    RelaxedHands.On(animator, true);
                }
                animators.Add(animator);
            }
        }

        // 2026-11-30 (AA 점검): 정규군 프리팹에는 소총이 없어 분대원들이 맨손으로 전선에 올라갔다 — 새벽 학도병 프리팹이 등에 메는
        // 소총(DawnM1)을 같은 이름의 뼈에 같은 자리로 붙인다.
        static Transform slungSource;
        public static float SlingTowardBack = 0.055f;
        void SlingRifle(Transform walker)
        {
            if (slungSource == null)
            {
                var dawn = FindFirstObjectByType<DawnDirector>();
                slungSource = dawn != null && dawn.ReinforcementPrefab != null ? FindDeep(dawn.ReinforcementPrefab.transform, "DawnM1") : null;
            }
            var bone = slungSource != null ? FindDeep(walker, slungSource.parent.name) : null;
            if (bone == null) return;
            // 두 모델은 같은 이름의 뼈라도 축 방향이 달라(뼈 기준으로 옮기면 소총이 머리 위에 가로로 떴다) — 두 프리팹의 쉬는 자세에서
            // 인물 기준(앞 · 옆 · 위)으로 어깨에서 떨어진 만큼 맞춰 놓고, 그 세계 자리 그대로 어깨 뼈에 붙인다
            var srcRoot = slungSource.root;
            var offset = srcRoot.InverseTransformDirection(slungSource.position - slungSource.parent.position);
            var turn = Quaternion.Inverse(srcRoot.rotation) * slungSource.rotation;
            var rifle = Instantiate(slungSource.gameObject).transform;
            rifle.localScale = slungSource.lossyScale;
            // 정규군 등은 학도병보다 얇아 그대로 두면 소총이 등에서 약 10 cm 떴다(AA 검수) — 척추 쪽으로 SlingTowardBack 당긴다
            rifle.SetPositionAndRotation(bone.position + walker.rotation * offset + walker.forward * SlingTowardBack, walker.rotation * turn);
            rifle.SetParent(bone, true);
        }

        static Transform FindDeep(Transform root, string name)
        {
            if (root.name == name) return root;
            foreach (Transform c in root) { var f = FindDeep(c, name); if (f != null) return f; }
            return null;
        }

        public static float FlareAt = 8f;
        FiveRivers.Combat.FlareDirector flares;
        bool beginNextFrame;

        void Update()
        {
            if (beginNextFrame) { beginNextFrame = false; Begin(); return; }
            TickMansu();
            if (!Active || director == null) return;
            var flow = director.Flow;
            if (flow.Paused || flow.Section != FlowSection.Tutorial) return;

            float playerAlong = Vector3.Dot(Flat(player.transform.position - start), along);
            MoveRecruits(playerAlong);

            if (leg == Leg.Up)
            {
                float progress = playerAlong / (pathLength + BackFromStart);
                // 2026-11-30 (기획 검토 문제 2): 걷기 FlareAt 초에 먼 골짜기 위로 조명탄 → 곧바로 "숙여라". 걷기에 사건 하나.
                if (!saidHead && (progress > .65f || Time.time - begunAt > FlareAt))
                {
                    saidHead = true;
                    if (flares == null) flares = FindFirstObjectByType<FiveRivers.Combat.FlareDirector>();
                    if (flares != null) flares.LaunchApproach();
                    subtitles.Say(text.approachEscortHead);
                }
                if (!saidAsk && saidHead && (progress > .5f || Time.time - begunAt > FlareAt + 7f)) { saidAsk = true; subtitles.Say(text.approachRecruitAsk); }
                ObjectiveMarker.Set(entry);
                if (FlatDistance(player.transform.position, entry) <= EntryReach)
                {
                    leg = Leg.Report;
                    PlayerController.SpeedCap = 0f;
                    subtitles.Say(text.approachEscortArrive);
                    mansuAt = Time.time + ParkToMansu;
                    reportAt = Time.time;
                    waypoint = 0;
                    if (mansu == null) { var m = GameObject.Find("Ally_1"); if (m != null) mansu = m.transform; }
                    objective.Show(text.approachReport);
                }
                return;
            }

            while (waypoint < TrenchWaypoints.Length
                   && (FlatDistance(player.transform.position, TrenchWaypoints[waypoint]) <= WaypointReach || player.transform.position.x < TrenchWaypoints[waypoint].x - 1f))
                waypoint++;
            var next = report;
            if (waypoint < TrenchWaypoints.Length)
            {
                next = TrenchWaypoints[waypoint];
                if (ground != null) next.y = ground.SampleHeight(next) + ground.transform.position.y;
            }
            ObjectiveMarker.Set(next);
            if (FlatDistance(player.transform.position, report) <= ReportReach) Finish(true);
        }

        // Walk the file up the path at the tired walk; the ones ahead wait when the player falls behind.
        // After the trench entry they go on east along the trench and leave once nobody is looking.
        void MoveRecruits(float playerAlong)
        {
            GeometryUtility.CalculateFrustumPlanes(view != null ? view : Camera.main, planes);
            var rotation = Quaternion.LookRotation(along);
            var east = Vector3.right;
            for (int i = walkers.Count - 1; i >= 0; i--)
            {
                var w = walkers[i];
                if (w == null) { walkers.RemoveAt(i); animators.RemoveAt(i); continue; }
                float side = (i % 2 == 0 ? -1f : 1f) * 0.9f;
                Vector3 destination;
                bool hold = false;
                if (leg == Leg.Up)
                {
                    destination = entry + rotation * new Vector3(side, 0f, -i * Spacing);
                    float myAlong = Vector3.Dot(Flat(w.position - start), along);
                    hold = myAlong - playerAlong > LeadMax + i * Spacing;
                    // 2026-12-01 (화면 확인): 플레이어가 서 있으면 뒤따르던 분대원이 그를 지나쳐 서 있는 앞 분대원을 뚫고 걸었다 →
                    // 맨 뒤 사람은 플레이어 뒤에서 기다린다(플레이어가 다시 걸으면 따라온다)
                    if (i == Recruits - 1 && Recruits > 1) hold = rearHolding = RearHolds(myAlong - playerAlong, rearHolding);
                }
                else
                {
                    destination = entry + east * (12f + i * Spacing);
                    bool far = FlatDistance(w.position, player.transform.position) > OutOfViewFar;
                    var bounds = new Bounds(w.position + Vector3.up, new Vector3(1f, 2f, 1f));
                    if (far || !GeometryUtility.TestPlanesAABB(planes, bounds) && FlatDistance(w.position, destination) < 1f)
                    {
                        Destroy(w.gameObject);
                        walkers.RemoveAt(i); animators.RemoveAt(i);
                        continue;
                    }
                }
                destination.y = w.position.y;
                bool moving = !hold && (destination - w.position).sqrMagnitude > .02f;
                if (moving)
                {
                    glides.Remove(w);
                    var next = Vector3.MoveTowards(w.position, destination, WalkSpeed * Time.deltaTime);
                    var heading = Flat(next - w.position);
                    Ground(ref next);
                    w.position = next;
                    if (heading.sqrMagnitude > 1e-6f)
                        w.rotation = Quaternion.RotateTowards(w.rotation, Quaternion.LookRotation(heading), 240f * Time.deltaTime);
                }
                var a = animators[i];
                if (a != null)
                {
                    // 2026-12-01 (AA 검수: 멈추면 걸음 중간 자세로 굳어 "일시정지된 마네킹"): 재생은 멈추지 않고, 멈추면 서 있기로 StopFade 초,
                    // 다시 걸으면 걷기로 0.2초 섞어 넘긴다
                    a.SetFloat(SpeedId, moving ? WalkSpeed : 0f);
                    var current = a.GetCurrentAnimatorStateInfo(0);
                    bool inTransition = a.IsInTransition(0);
                    bool currentWalk = current.IsName("Walk_Tired"), nextWalk = inTransition && a.GetNextAnimatorStateInfo(0).IsName("Walk_Tired");
                    bool walking = currentWalk || nextWalk;
                    if (!moving && walking && !inTransition)
                    {
                        a.CrossFadeInFixedTime("Idle_Stand", StopFade);
                        // 2026-12-01 (12-01 동작 검수 "서 있기로 멈출 때 잠깐 미끄러짐"): 몸은 1.3 m/s 에서 한 프레임에 서고 재생 빠르기는 1 로
                        // 돌아가, 섞이는 동안 남은 걸음의 디딘 발이 뒤로 끌렸다 → 섞는 동안 남은 걸음만큼 몸을 민다(StopGlide, 약 0.1 m)
                        var dir = Flat(w.forward);
                        if (dir.sqrMagnitude > 1e-6f) glides[w] = (dir.normalized, Time.time);
                    }
                    else if (moving && !walking && !inTransition) a.CrossFadeInFixedTime("Walk_Tired", 0.2f);
                    bool gliding = false;
                    if (!moving && glides.TryGetValue(w, out var glide))
                    {
                        gliding = true;
                        // 방금 섞기를 걸었다면 애니메이터는 아직 걷기 그대로(비중 1): 그 프레임은 걷던 속도로 민다
                        float weight = StopGlide.GaitWeight(currentWalk, inTransition, nextWalk, inTransition ? a.GetAnimatorTransitionInfo(0).normalizedTime : 0f);
                        if (weight <= 0f || Time.time - glide.since > StopGlide.MostSeconds) { glides.Remove(w); gliding = false; }
                        else
                        {
                            var next = w.position + glide.dir * (StopGlide.BodySpeed(weight, RegularWalkClipSpeed, a.speed) * Time.deltaTime);
                            Ground(ref next);
                            w.position = next;
                        }
                    }
                    // 재생 빠르기는 서 있기로 다 섞일 때까지 걷던 그대로 (남은 걸음이 갑자기 빨라지지 않게)
                    a.speed = moving || gliding ? WalkSpeed / RegularWalkClipSpeed : 1f;
                }
            }
        }

        // 최만수는 그가 보일 만큼(MansuTalkWithin) 가까이 왔을 때 한 번 말을 건다 — 오프닝이 끝난 뒤 조작 학습 · 정찰 동안에도.
        // 끝내 가까이 오지 않으면 말하지 않는다(재정비에서 그가 편지 이야기를 다시 꺼낸다).
        void TickMansu()
        {
            if (mansuAt <= 0f || director == null || player == null || subtitles == null || text == null) return;
            var section = director.Flow.Section;
            if (section != FlowSection.Tutorial && section != FlowSection.Scout) { mansuAt = -1f; return; }
            if (director.Flow.Paused || Time.time < mansuAt || subtitles.Speaking) return;
            if (mansu == null) { var m = GameObject.Find("Ally_1"); if (m != null) mansu = m.transform; else return; }
            if (FlatDistance(player.transform.position, mansu.position) > MansuTalkWithin) return;
            mansuAt = -1f;
            subtitles.Say(text.approachMansuMeets);
        }

        void Finish(bool reached)
        {
            PlayerController.SpeedCap = 0f;
            beginNextFrame = false;
            if (Active)
            {
                ObjectiveMarker.Clear();
                if (objective != null && reached) objective.Hide();
            }
            Active = false;
            if (reached) { EndedAt = Time.time; if (subtitles != null && text != null) subtitles.Say(text.approachParkMeets); }
            else ClearRecruits();
        }

        void ClearRecruits()
        {
            foreach (var w in walkers) if (w != null) Destroy(w.gameObject);
            walkers.Clear();
            animators.Clear();
            glides.Clear();
        }

        void Ground(ref Vector3 position)
        {
            if (ground == null || ground.terrainData == null) return;
            var local = position - ground.transform.position; var size = ground.terrainData.size;
            if (local.x < 0f || local.z < 0f || local.x > size.x || local.z > size.z) return;
            position.y = ground.SampleHeight(position) + ground.transform.position.y + .008f;
        }

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }
        static float FlatDistance(Vector3 a, Vector3 b) => Flat(a - b).magnitude;
    }
}
