using System.Collections;
using FiveRivers.Combat;
using FiveRivers.Core;
using FiveRivers.Data;
using FiveRivers.UI;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace FiveRivers.Narrative
{
    // 2026-11-30 전체판 30분 확장 (구상 문서 우선순위 5 "박격포 · 부상자"): 참호 안 침투를 막은 뒤 박격포 탄막이 한 번 더
    // 떨어지고, 오프닝에 함께 올라온 분대원이 팔을 다친 채 참호 옆에 서 있다(Varco injured_pain_idle). 다가가 F 를 길게
    // 눌러 지혈하면(HoldTask) 박용팔이 그를 뒤로 보내고, 그는 다친 걸음(injured_walk)으로 참호 뒤로 걸어 나간다.
    // 끌기 · 들것 · 1인칭 손 동작은 쓰지 않는다. 시연판 · 전시판에는 없다. 새 사건 · 대사: 기획(D) · 고증 확인 필요.
    public sealed class MortarDirector : MonoBehaviour
    {
        public static bool Enabled = true;
        public static float SideOffset = 3.6f, BarrageTimeout = 28f, WalkSpeed = 0.75f, LeaveFar = 18f;
        public static string PainClip = "Wounded/A_Wounded_PainIdle", WalkClip = "Wounded/A_Wounded_Walk";

        FlowDirector director;
        PlayerController player;
        SubtitleDisplay subtitles;
        ObjectiveDisplay objective;
        GameText text;
        ShellingDirector shelling;
        LevelPoints points;
        GameObject prefab;
        Terrain ground;
        readonly HoldTask hold = new HoldTask { Seconds = 3.0f, Reach = 1.9f };
        Transform wounded;
        PlayableGraph graph;

        public void Configure(FlowDirector flow, PlayerController controller, SubtitleDisplay subtitleDisplay, ObjectiveDisplay objectiveDisplay, GameText copy)
        {
            director = flow; player = controller; subtitles = subtitleDisplay; objective = objectiveDisplay; text = copy;
        }

        void Start()
        {
            shelling = FindFirstObjectByType<ShellingDirector>();
            points = FindFirstObjectByType<LevelPoints>();
            var dawn = FindFirstObjectByType<DawnDirector>();
            if (dawn != null) prefab = dawn.RegularPrefab;
            ground = Terrain.activeTerrain;
            if (director != null) director.Flow.SectionChanged += OnSectionChanged;
        }

        void OnDestroy()
        {
            if (director != null) director.Flow.SectionChanged -= OnSectionChanged;
            Remove();
        }

        void OnSectionChanged(FlowTransition t)
        {
            if (t.To != FlowSection.Silence) Remove();
        }

        public bool Wanted
        {
            get
            {
                var flow = director != null ? director.Flow : null;
                return Enabled && flow != null && flow.IsExpanded && !flow.IsShortCut && flow.Section == FlowSection.Silence
                    && text != null && player != null && prefab != null && Resources.Load<AnimationClip>(PainClip) != null;
            }
        }

        // InfiltrationDirector runs this after the fight in the trench, before the silence is reported.
        public IEnumerator Run()
        {
            subtitles.Say(text.mortarIncoming);
            bool landed = false;
            if (shelling != null && shelling.TryNightBarrage(() => landed = true))
            {
                float until = Time.time + BarrageTimeout;
                while (!landed && Time.time < until) yield return null;
            }
            else yield return new WaitForSeconds(3f);
            if (director.Flow.Section != FlowSection.Silence) yield break;

            SpawnWounded();
            if (wounded == null) yield break;
            subtitles.Say(text.mortarHurt);
            subtitles.Say(text.mortarPark);
            hold.Reset();
            while (director.Flow.Section == FlowSection.Silence)
            {
                if (director.Flow.Paused) { yield return null; continue; }
                bool near = Flat(player.transform.position - wounded.position).magnitude <= hold.Reach;
                bool pressing = player.Gate.CanAct && player.Controls.Resupply.IsPressed();
                ObjectiveMarker.Set(wounded.position + Vector3.up * 1.1f);
                objective.Show(text.mortarObjective + (near ? "  " + hold.Bar() : ""));
                if (hold.Tick(near, pressing, Time.deltaTime)) break;
                yield return null;
            }
            ObjectiveMarker.Clear();
            objective.Hide();
            subtitles.Say(text.mortarBound);
            subtitles.Say(text.mortarRecruitGoes);
            while (subtitles.Speaking || director.Flow.Paused) yield return null;
            yield return WalkAway();
        }

        void SpawnWounded()
        {
            Remove();
            // in the trench a few metres east of the player, facing him
            var at = player.transform.position + Vector3.right * SideOffset;
            if (UnityEngine.AI.NavMesh.SamplePosition(at, out var hit, 2.5f, UnityEngine.AI.NavMesh.AllAreas)) at = hit.position;
            var face = player.transform.position - at; face.y = 0f;
            var go = Instantiate(prefab, at, face.sqrMagnitude > .01f ? Quaternion.LookRotation(face) : Quaternion.identity, transform);
            go.name = "분대원_2"; // FaceConfig: 화자 "분대원" 의 입
            wounded = go.transform;
            Play(PainClip);
        }

        IEnumerator WalkAway()
        {
            if (wounded == null) yield break;
            Play(WalkClip);
            // back out of the trench to the rear, then down the path the replacements came up; he leaves when far enough
            var rear = points != null && points.reinforcementsStart != null ? points.reinforcementsStart.position : wounded.position - Vector3.forward * 30f;
            StartCoroutine(KeepWalkingThenLeave(rear));
            yield return new WaitForSeconds(4f); // the scene goes on once he is on his way
        }

        // 2026-11-30 화면 확인: 곧장 뒤로 가면 참호 벽 판자 · 뒤쪽 모래주머니를 뚫고 올라섰다 → 걸을 수 있는 길(내비메시)의
        // 모퉁이를 따라 참호 바닥으로 걸어 참호 끝 출구로 나간다. 높이도 내비메시에 붙인다.
        IEnumerator KeepWalkingThenLeave(Vector3 rear)
        {
            var path = new UnityEngine.AI.NavMeshPath();
            Vector3[] corners = null;
            int corner = 1;
            if (UnityEngine.AI.NavMesh.SamplePosition(wounded.position, out var from, 2f, UnityEngine.AI.NavMesh.AllAreas)
                && UnityEngine.AI.NavMesh.SamplePosition(rear, out var to, 4f, UnityEngine.AI.NavMesh.AllAreas)
                && UnityEngine.AI.NavMesh.CalculatePath(from.position, to.position, UnityEngine.AI.NavMesh.AllAreas, path)
                && path.corners.Length > 1)
                corners = path.corners;
            while (wounded != null)
            {
                if (!director.Flow.Paused)
                {
                    if (Flat(wounded.position - player.transform.position).magnitude > LeaveFar) break;
                    var target = corners != null ? corners[Mathf.Min(corner, corners.Length - 1)] : rear;
                    var delta = target - wounded.position; delta.y = 0f;
                    if (delta.sqrMagnitude < .04f)
                    {
                        if (corners == null || ++corner >= corners.Length) break;
                        continue;
                    }
                    var next = wounded.position + delta.normalized * Mathf.Min(WalkSpeed * Time.deltaTime, delta.magnitude);
                    if (UnityEngine.AI.NavMesh.SamplePosition(next, out var onMesh, 1.5f, UnityEngine.AI.NavMesh.AllAreas)) next.y = onMesh.position.y;
                    else Ground(ref next);
                    wounded.position = next;
                    wounded.rotation = Quaternion.RotateTowards(wounded.rotation, Quaternion.LookRotation(delta), 120f * Time.deltaTime);
                }
                yield return null;
            }
            Remove();
        }

        void Play(string clipPath)
        {
            if (wounded == null) return;
            var clip = Resources.Load<AnimationClip>(clipPath);
            var animator = wounded.GetComponentInChildren<Animator>();
            if (clip == null || animator == null) return;
            animator.applyRootMotion = false;
            if (graph.IsValid()) graph.Destroy();
            AnimationPlayableUtilities.PlayClip(animator, clip, out graph);
        }

        void Remove()
        {
            if (graph.IsValid()) graph.Destroy();
            if (wounded != null) Destroy(wounded.gameObject);
            wounded = null;
        }

        void Ground(ref Vector3 position)
        {
            if (ground == null || ground.terrainData == null) return;
            var local = position - ground.transform.position; var size = ground.terrainData.size;
            if (local.x < 0f || local.z < 0f || local.x > size.x || local.z > size.z) return;
            position.y = ground.SampleHeight(position) + ground.transform.position.y + .008f;
        }

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }
    }
}
