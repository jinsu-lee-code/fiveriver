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
    // 2026-11-30 (사용자 지시 "긴장감을 끝까지 유지할수있게", 기획 검토 문제 1): 만수 전사 뒤 정적이 침투 · 박격포 · 부상병으로
    // 가득 차 애도할 틈이 없었다 → 이 장면을 주 공세 직후 재정비 첫머리로 옮겼다(다쳐도 산다는 작은 안도 → 그 뒤 만수의 죽음).
    // 탄막 · 지혈 동안은 재정비 시계를 멈춘다(컷신과 같은 방식). 정적 뒤에는 침투만 남는다.
    public sealed class MortarDirector : MonoBehaviour
    {
        public static bool Enabled = true;
        public static float SideOffset = 3.6f, BarrageTimeout = 28f, WalkSpeed = 0.75f, LeaveFar = 18f;
        // 재정비 시계가 멈춘 동안 지혈을 끝내 하지 않으면 진행이 막힌다 → HoldTimeout 초 뒤 박용팔이 대신 묶고 넘어간다
        public static float HoldTimeout = 40f;
        public static string PainClip = "Wounded/A_Wounded_PainIdle", WalkClip = "Wounded/A_Wounded_Walk";
        public static string StudentWalkClip = "A_ROK_Walk_Tired_v2"; // 걸어 나갈 때 다리 · 몸(PlayWalk)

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
            FreezeClock(false);
            Remove();
        }

        void OnSectionChanged(FlowTransition t)
        {
            if (t.To != FlowSection.Regroup && t.To != FlowSection.WestAssault) Remove();
            if (t.To != FlowSection.Regroup) FreezeClock(false);
        }

        public bool Wanted
        {
            get
            {
                var flow = director != null ? director.Flow : null;
                return Enabled && flow != null && flow.IsExpanded && flow.Section == FlowSection.Regroup
                    && text != null && player != null && prefab != null && Resources.Load<AnimationClip>(PainClip) != null;
            }
        }

        // NarrativeDirector runs this at the start of the regroup, before the resupply.
        public IEnumerator Run()
        {
            var section = director.Flow.Section;
            FreezeClock(true);
            try { yield return RunInner(section); }
            finally { FreezeClock(false); ObjectiveMarker.Clear(); }
        }

        void FreezeClock(bool on)
        {
            if (director != null) director.HoldClock(this, on);
        }

        IEnumerator RunInner(FlowSection section)
        {
            subtitles.Say(text.mortarIncoming);
            bool landed = false;
            if (shelling != null && shelling.TryNightBarrage(() => landed = true))
            {
                float until = Time.time + BarrageTimeout;
                while (!landed && Time.time < until) yield return null;
            }
            else yield return new WaitForSeconds(3f);
            if (director.Flow.Section != section) yield break;

            SpawnWounded();
            if (wounded == null) yield break;
            subtitles.Say(text.mortarHurt);
            subtitles.Say(text.mortarPark);
            hold.Reset();
            float holdUntil = Time.time + HoldTimeout;
            while (director.Flow.Section == section && Time.time < holdUntil)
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
            go.name = "분대원_2"; // FaceConfig: 화자 "김칠성" 의 입
            wounded = go.transform;
            Play(PainClip);
        }

        IEnumerator WalkAway()
        {
            if (wounded == null) yield break;
            PlayWalk();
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
                    // 2026-12-01 (재검수: 참호 안 내비메시가 바닥보다 떠 있어 두 발이 떴다): 실제 바닥(충돌면)에 맞춘다 — 자기 몸은 뺀다
                    float floor = float.NegativeInfinity;
                    foreach (var hit in Physics.RaycastAll(next + Vector3.up * 1f, Vector3.down, 2.5f, WorldQuery.Solid, QueryTriggerInteraction.Ignore))
                        if (!hit.transform.IsChildOf(wounded)) floor = Mathf.Max(floor, hit.point.y);
                    if (!float.IsNegativeInfinity(floor) && Mathf.Abs(floor - next.y) < 0.5f) next.y = floor;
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

        // 2026-12-01 (AA 검수 반려: 다친 걸음 클립은 발끝으로 깡충 · 다리 엇갈림 · 몸이 뒤를 봄 · 골반이 높아 뜸): 그는 팔을 다쳤다 —
        // 다리 · 몸은 학도병 지친 걷기(보폭 짧고 발 끄는, 땅에 붙은 클립), 두 팔만 통증 대기(다친 팔을 다른 손으로 감싼 자세)를 얹는다.
        // 재생 빠르기 = 걷는 속도 ÷ 그 걷기의 디딘 발 속도.
        void PlayWalk()
        {
            var animator = wounded.GetComponentInChildren<Animator>();
            var pain = Resources.Load<AnimationClip>(PainClip);
            var walk = StudentWalk();
            if (animator == null || walk == null || pain == null) { Play(WalkClip); return; }
            if (graph.IsValid()) graph.Destroy();
            graph = WalkWithArms(animator, walk, pain, WalkSpeed / DawnDirector.StudentWalkClipSpeed);
            // (참호 안 높이는 KeepWalkingThenLeave 에서 실제 바닥 충돌면에 맞춘다 — 골반 내리기를 더하면 발목이 기준보다 6 cm 묻혔다)
        }

        public static PlayableGraph WalkWithArms(Animator animator, AnimationClip walk, AnimationClip arms, float speed)
        {
            animator.applyRootMotion = false;
            var g = PlayableGraph.Create("WoundedWalk");
            g.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
            var layers = AnimationLayerMixerPlayable.Create(g, 2);
            var legs = AnimationClipPlayable.Create(g, walk);
            legs.SetSpeed(speed);
            g.Connect(legs, 0, layers, 0); layers.SetInputWeight(0, 1f);
            g.Connect(AnimationClipPlayable.Create(g, arms), 0, layers, 1); layers.SetInputWeight(1, 1f);
            var mask = new AvatarMask();
            for (var part = (AvatarMaskBodyPart)0; part < AvatarMaskBodyPart.LastBodyPart; part++)
                mask.SetHumanoidBodyPartActive(part, part == AvatarMaskBodyPart.LeftArm || part == AvatarMaskBodyPart.RightArm
                    || part == AvatarMaskBodyPart.LeftFingers || part == AvatarMaskBodyPart.RightFingers);
            layers.SetLayerMaskFromAvatarMask(1, mask);
            AnimationPlayableOutput.Create(g, "Body", animator).SetSourcePlayable(layers);
            g.Play();
            return g;
        }

        // 학도병 덮어쓰기 컨트롤러(AOC_ROK_Student)가 쓰는 지친 걷기
        AnimationClip StudentWalk()
        {
            var dawn = FindFirstObjectByType<DawnDirector>();
            var a = dawn != null && dawn.ReinforcementPrefab != null ? dawn.ReinforcementPrefab.GetComponentInChildren<Animator>() : null;
            if (a == null || a.runtimeAnimatorController == null) return null;
            foreach (var c in a.runtimeAnimatorController.animationClips) if (c != null && c.name == StudentWalkClip) return c;
            return null;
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
