using System.Collections.Generic;
using FiveRivers.Combat;
using FiveRivers.Core;
using FiveRivers.Data;
using FiveRivers.UI;
using UnityEngine;

namespace FiveRivers.Narrative
{
    // 2026-11-30 전체판 30분 확장 (사용자: "추천 순서대로" — 구상 문서 우선순위 3 "고지로 올라가기"):
    // 일반판 회차 시작에 신병 오석구가 학도병 보충 행렬과 함께 참호 뒤 길(reinforcementsStart → reinforcementsEnd)로
    // 올라와, 참호 끝에서 박용팔 · 최만수를 만나고 분대장 곁 제자리(playerSpawn)로 간다. 그동안 조작 안내와 분대장의
    // 첫 대사는 기다린다(TutorialDirector · TrenchIntroDirector가 Active · EndedAt을 본다). 걷는 동안 시점 · 이동 연습은
    // 저절로 채워진다. 시연판(IsShortCut)과 전시판에는 없다. 새 동작은 쓰지 않는다(보충병의 지친 걸음 그대로).
    public sealed class ApproachDirector : MonoBehaviour
    {
        public static bool Enabled = true;
        public static bool Active { get; private set; }
        public static float EndedAt { get; private set; } = -1f;   // 이번 회차에 오프닝이 끝난 시각 (없었으면 -1)

        public static int Recruits = 3;
        public static float BackFromStart = 3f, WalkSpeed = 1.1f, LeadMax = 5f, Spacing = 1.8f;
        public static float EntryReach = 4f, ReportReach = 2.5f, ParkToMansu = 4.2f, OutOfViewFar = 16f;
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
        float pathLength, begunAt, mansuAt;
        bool saidAsk, saidHead;
        readonly List<Transform> walkers = new List<Transform>();
        readonly List<Animator> animators = new List<Animator>();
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
        }

        void OnSectionChanged(FlowTransition t)
        {
            if (t.Reason == TransitionReason.RunStart || t.To == FlowSection.Title) { Finish(false); EndedAt = -1f; }
            if (t.To == FlowSection.Tutorial && t.Reason == TransitionReason.RunStart)
            {
                var flow = director.Flow;
                if (Enabled && flow.IsExpanded && !flow.IsShortCut && points != null && points.reinforcementsStart != null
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
            if (body != null) body.enabled = true;
            player.LookToward(entry + Vector3.up * 1.2f, 360f);

            SpawnRecruits();
            leg = Leg.Up;
            begunAt = Time.time;
            mansuAt = -1f;
            saidAsk = saidHead = false;
            Active = true;
            subtitles.Say(text.approachEscortQuiet);
            objective.Show(text.approachUp);
        }

        void SpawnRecruits()
        {
            ClearRecruits();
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
                w.name = "보충병_" + (i + 1);
                walkers.Add(w.transform);
                var animator = w.GetComponentInChildren<Animator>();
                if (animator != null)
                {
                    animator.applyRootMotion = false;
                    animator.speed = WalkSpeed; // the students' walk covers 1.0 m/s at rate 1 (DawnDirector)
                    animator.Play("Walk_Tired", 0, i * .23f);
                }
                animators.Add(animator);
            }
        }

        bool beginNextFrame;

        void Update()
        {
            if (beginNextFrame) { beginNextFrame = false; Begin(); return; }
            if (!Active || director == null) return;
            var flow = director.Flow;
            if (flow.Paused || flow.Section != FlowSection.Tutorial) return;

            float playerAlong = Vector3.Dot(Flat(player.transform.position - start), along);
            MoveRecruits(playerAlong);

            if (leg == Leg.Up)
            {
                float progress = playerAlong / (pathLength + BackFromStart);
                if (!saidAsk && (progress > .35f || Time.time - begunAt > 14f)) { saidAsk = true; subtitles.Say(text.approachRecruitAsk); }
                if (!saidHead && (progress > .65f || Time.time - begunAt > 24f)) { saidHead = true; subtitles.Say(text.approachEscortHead); }
                ObjectiveMarker.Set(entry);
                if (FlatDistance(player.transform.position, entry) <= EntryReach)
                {
                    leg = Leg.Report;
                    subtitles.Say(text.approachParkMeets);
                    mansuAt = Time.time + ParkToMansu;
                    objective.Show(text.approachReport);
                }
                return;
            }

            if (mansuAt > 0f && Time.time >= mansuAt) { mansuAt = -1f; subtitles.Say(text.approachMansuMeets); }
            ObjectiveMarker.Set(report);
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
                    var next = Vector3.MoveTowards(w.position, destination, WalkSpeed * Time.deltaTime);
                    var heading = Flat(next - w.position);
                    Ground(ref next);
                    w.position = next;
                    if (heading.sqrMagnitude > 1e-6f)
                        w.rotation = Quaternion.RotateTowards(w.rotation, Quaternion.LookRotation(heading), 240f * Time.deltaTime);
                }
                var a = animators[i];
                if (a != null) { a.SetFloat(SpeedId, moving ? WalkSpeed : 0f); a.speed = moving ? WalkSpeed : 0f; } // 멈출 때 제자리걸음 대신 그 자세로 선다
            }
        }

        void Finish(bool reached)
        {
            beginNextFrame = false;
            if (Active)
            {
                ObjectiveMarker.Clear();
                if (objective != null && reached) objective.Hide();
            }
            Active = false;
            if (reached) EndedAt = Time.time;
            else ClearRecruits();
        }

        void ClearRecruits()
        {
            foreach (var w in walkers) if (w != null) Destroy(w.gameObject);
            walkers.Clear();
            animators.Clear();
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
