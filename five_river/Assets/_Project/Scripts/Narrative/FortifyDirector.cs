using System.Collections;
using System.Collections.Generic;
using FiveRivers.Combat;
using FiveRivers.Core;
using FiveRivers.Data;
using FiveRivers.UI;
using UnityEngine;

namespace FiveRivers.Narrative
{
    // 2026-11-30 전체판 30분 확장 (구상 문서 우선순위 3의 "진지 보강"): 일반판 재정비에서 탄약을 보충한 뒤, 최만수와 이야기하기
    // 전에 앞 흉벽 두 군데를 한 단 더 쌓는다. 표시된 자리에 서서 F 를 길게 누르면(HoldTask) 모래주머니 한 줄이 그 위에 놓인다.
    // 1인칭 손 동작은 쓰지 않는다(진행 칸 · 결과물 · 소리). 전시판에는 없다. 새 문구: 기획(D) 확인 필요.
    public sealed class FortifyDirector : MonoBehaviour
    {
        public static bool Enabled = true;
        // 앞 흉벽 모래주머니 줄(z 0.7)이 끊긴 두 자리(x -4.1~-1.3, 1.7~) — 플레이어 제자리(x 0) 양옆. 포 맞아 무너진 자리를 메운다
        // 2026-11-30 (사용자 지시 "긴장감을 끝까지 유지할수있게", 기획 검토 문제 6): 두 자리 → 한 자리(플레이어 제자리 오른쪽).
        // 그리고 쌓는 동안 재정비 시계를 멈추지 않는다 — "늦어도 0:52 뒤 적 재공세"가 일할 때만 멈추면 시계를 믿지 않게 된다.
        // 대신 재정비 상한을 60 → 70초로 늘렸다(FlowConfig.regroupCap, BALANCE 1-5).
        public static Vector3[] Spots = { new Vector3(2.6f, 0f, 0.75f) };
        public static bool FreezeWhileFortifying = false;
        public static float SinkBelowGround = 0.05f, StandBack = 1.5f;
        public static string SourceRow = "SM_TD_SandbagRow1m5_A";

        FlowDirector director;
        PlayerController player;
        SubtitleDisplay subtitles;
        ObjectiveDisplay objective;
        GameText text;
        readonly HoldTask hold = new HoldTask { Seconds = 2.4f, Reach = 2.0f };
        readonly List<GameObject> placed = new List<GameObject>();
        GameObject source;

        public void Configure(FlowDirector flow, PlayerController controller, SubtitleDisplay subtitleDisplay, ObjectiveDisplay objectiveDisplay, GameText copy)
        {
            director = flow; player = controller; subtitles = subtitleDisplay; objective = objectiveDisplay; text = copy;
        }

        void Start()
        {
            if (director != null) director.Flow.SectionChanged += OnSectionChanged;
        }

        void OnDestroy()
        {
            if (director != null) director.Flow.SectionChanged -= OnSectionChanged;
            FreezeClock(false);
        }

        void OnSectionChanged(FlowTransition t)
        {
            if (t.To != FlowSection.Regroup) FreezeClock(false);
            // a new night starts with the parapet as authored
            if (t.Reason == TransitionReason.RunStart || t.To == FlowSection.Title) Clear();
        }

        public bool Wanted
        {
            get
            {
                var flow = director != null ? director.Flow : null;
                return Enabled && flow != null && flow.IsExpanded && text != null && player != null && Source() != null;
            }
        }

        // NarrativeDirector runs this inside the regroup, between the resupply and Man-su's favour.
        // giveUp: true when the regroup is running out (the talk with Man-su must not be lost).
        public IEnumerator Run(System.Func<bool> giveUp)
        {
            Clear();
            // 흉벽을 쌓는 동안은 재정비 시계를 멈춘다(컷신과 같은 방식) — 재정비 상한 60초(2026-11-28 지시)를 깎지 않는다
            if (FreezeWhileFortifying) FreezeClock(true);
            subtitles.Say(text.fortifyPark);
            for (int i = 0; i < Spots.Length; i++)
            {
                var spot = Spots[i];
                hold.Reset();
                while (!giveUp())
                {
                    if (director.Flow.Paused) { yield return null; continue; }
                    // stand in the trench just behind the spot
                    var stand = new Vector3(spot.x, player.transform.position.y, spot.z - StandBack);
                    bool near = Flat(player.transform.position - stand).magnitude <= hold.Reach;
                    bool pressing = player.Gate.CanAct && player.Controls.Resupply.IsPressed();
                    ObjectiveMarker.Set(spot + Vector3.up * 0.6f);
                    objective.Show(string.Format(text.fortifyObjective, i, Spots.Length) + (near ? "  " + hold.Bar() : ""));
                    if (hold.Tick(near, pressing, Time.deltaTime)) { Place(spot); break; }
                    yield return null;
                }
                if (giveUp()) break;
            }
            FreezeClock(false);
            ObjectiveMarker.Clear();
            objective.Hide();
            if (placed.Count == Spots.Length) subtitles.Say(text.fortifyDone);
        }

        void FreezeClock(bool on)
        {
            if (director != null) director.HoldClock(this, on);
        }

        void Place(Vector3 spot)
        {
            var src = Source();
            if (src == null) return;
            var go = Instantiate(src, transform);
            go.name = "보강_모래주머니";
            go.transform.rotation = src.transform.rotation;
            SetOnGround(go, spot);
            go.SetActive(true);
            placed.Add(go);
        }

        // In the gap, standing on the ground (vegetation ignored): the row's bottom just below the earth.
        void SetOnGround(GameObject go, Vector3 spot)
        {
            var terrain = Terrain.activeTerrain;
            float ground = terrain != null ? terrain.SampleHeight(spot) + terrain.transform.position.y : spot.y;
            go.transform.position = new Vector3(spot.x, ground, spot.z);
            var renderers = go.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return;
            float bottom = float.PositiveInfinity;
            foreach (var r in renderers) bottom = Mathf.Min(bottom, r.bounds.min.y);
            go.transform.position += Vector3.up * (ground - SinkBelowGround - bottom);
        }

        GameObject Source()
        {
            if (source != null) return source;
            foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (!r.name.StartsWith(SourceRow)) continue;
                var root = r.transform.parent != null && r.transform.parent.name.StartsWith(SourceRow) ? r.transform.parent.gameObject : r.gameObject;
                source = root;
                break;
            }
            return source;
        }

        void Clear()
        {
            foreach (var g in placed) if (g != null) Destroy(g);
            placed.Clear();
        }

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }
    }
}
