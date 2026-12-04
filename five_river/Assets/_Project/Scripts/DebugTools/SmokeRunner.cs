using System.Collections;
using System.IO;
using System.Linq;
using System.Text;
using FiveRivers.Combat;
using FiveRivers.Core;
using UnityEngine;

namespace FiveRivers.DebugTools
{
    // 실행 빌드 점검 모드 (개발 빌드 전용): 실행 인자 -fiverivers-smoke 로 띄우면
    // 시작 → S1~S5 → 결말 → 시작 화면을 3회 자동으로 돌리고, 회차마다 초기화 상태를 검사한 뒤 종료한다.
    // 결과: 실행 파일 옆 smoke_report.txt (TASKS 1-7 관문 "실행 빌드 3회 연속"의 자동 확인)
    public sealed class SmokeRunner : MonoBehaviour
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        const string Arg = "-fiverivers-smoke";
        [SerializeField] FlowDirector director;
        [SerializeField] float speed = 8f;
        [SerializeField] int runs = 3;

        readonly StringBuilder report = new StringBuilder();
        const float SectionTimeout = 120f; // 실제 시간 기준, 실패해도 보고서를 남긴다.
        int failures;
        Color nightFog;

        void Start()
        {
            var args = System.Environment.GetCommandLineArgs();
            if (!args.Contains(Arg)) return;
            // -fiverivers-smoke-runs 10 : 회차 수 (2-6 합격 기준 10회)
            int i = System.Array.IndexOf(args, "-fiverivers-smoke-runs");
            if (i >= 0 && i + 1 < args.Length && int.TryParse(args[i + 1], out int n)) runs = n;
            Application.runInBackground = true; // an unfocused window would otherwise stall the check
            StartCoroutine(Run());
        }

        IEnumerator Run()
        {
            director.BaseTimeScale = speed;
            director.ClockScale = speed;
            Time.timeScale = speed;
            var flow = director.Flow;
            var health = FindFirstObjectByType<PlayerHealth>();
            var enemies = FindFirstObjectByType<EnemyDirector>();
            var tank = FindFirstObjectByType<TankController>();
            var weapons = FindFirstObjectByType<WeaponHolder>();
            var player = FindFirstObjectByType<PlayerController>();
            var points = FindFirstObjectByType<LevelPoints>();
            Log($"smoke start {System.DateTime.Now:yyyy-MM-dd HH:mm:ss} version {Application.version} speed x{speed} runs {runs}");
            nightFog = RenderSettings.fogColor;
            long memoryStart = System.GC.GetTotalMemory(true);
            yield return new WaitForSecondsRealtime(2f);

            for (int run = 1; run <= runs; run++)
            {
                flow.StartRun();
                health.Invulnerable = true;
                yield return null;
                Check(run, "start section", flow.Section == FlowSection.Tutorial);
                // 2026-12-01: 일반판 회차는 참호 뒤 길을 올라오는 오프닝(ApproachDirector)으로 시작해 플레이어가 그 출발점에 선다
                // (회차 시작 다음 프레임에 옮김). 오프닝이 있으면 그 출발점, 없으면(전시판 · 오프닝 꺼짐) 예전 시작 위치로 잰다.
                for (int f = 0; f < 5 && FiveRivers.Narrative.ApproachDirector.Active && !FiveRivers.Narrative.ApproachDirector.PlayerStart.HasValue; f++) yield return null;
                var opening = FiveRivers.Narrative.ApproachDirector.PlayerStart;
                if (opening.HasValue) Check(run, "player at opening start", Vector3.Distance(player.transform.position, opening.Value) < 0.5f);
                else Check(run, "player at spawn", Vector3.Distance(player.transform.position, points.playerSpawn.position) < 0.5f);
                Check(run, "ammo full", weapons.M1.Magazine.InClip == weapons.M1.Magazine.ClipSize && !weapons.BazookaUnlocked);
                Check(run, "no enemies", enemies.AliveCount == 0);
                Check(run, "tank hidden", !tank.Visible);
                Check(run, "assist off", !flow.Checkpoints.AssistApplied);
                Check(run, "effects cleared", FindFirstObjectByType<Effects>().Container.childCount == 0);
                Check(run, "night lighting", RenderSettings.fogColor == nightFog);
                Check(run, "time scale", Time.timeScale == speed);

                flow.ReportGoalMet(FlowSection.Tutorial);
                float deadline = Time.realtimeSinceStartup + SectionTimeout;
                while ((flow.Section == FlowSection.Scout || flow.Section == FlowSection.Assault)
                    && Time.realtimeSinceStartup < deadline)
                {
                    foreach (var e in FindObjectsByType<EnemyAgent>(FindObjectsSortMode.None))
                        if (e.Alive) e.TakeDamage(9999f, e.transform.position);
                    yield return new WaitForSecondsRealtime(0.3f);
                }
                if (flow.IsExpanded)
                {
                    Check(run, "reached regroup", flow.Section == FlowSection.Regroup);
                    flow.ReportGoalMet(FlowSection.Regroup);
                    Check(run, "reached western assault", flow.Section == FlowSection.WestAssault);
                    yield return null;
                    flow.ReportGoalMet(FlowSection.WestAssault);
                    Log("Simulated regroup and western objective completion.");
                }
                {
                    Check(run, "reached silence", flow.Section == FlowSection.Silence);
                    flow.ReportGoalMet(FlowSection.Silence);
                    yield return WaitWhileSection(flow, FlowSection.Silence);
                }
                Check(run, "tank section", flow.Section == FlowSection.Tank && weapons.BazookaUnlocked && tank.Visible);
                if (flow.Section != FlowSection.Tank)
                {
                    flow.AbortToTitle();
                    break;
                }
                // 빌드에서도 바퀴 · 궤도가 구르는지 (메시 Read/Write · Burst에 달려 있다, 2026-11-13)
                var gear = tank.GetComponentInChildren<TankRunningGear>();
                float rolledBefore = gear != null ? gear.Distance(0) + gear.Distance(1) : 0f;
                yield return new WaitForSecondsRealtime(1f);
                Check(run, "tank tracks rolling", gear != null && gear.TrackCount == 2 && gear.Distance(0) + gear.Distance(1) - rolledBefore > 0.5f);
                var body = tank.transform.GetChild(0);
                tank.OnRocketHit(body.position, body.position - body.right * 40f);
                tank.OnRocketHit(body.position, body.position - body.right * 40f);
                Check(run, flow.IsExpanded ? "tank stopped -> hill assault" : "tank stopped -> dawn",
                    flow.Section == (flow.IsExpanded ? FlowSection.HillAssault : FlowSection.Dawn));
                double endingStart = flow.RunTime;
                if (flow.IsExpanded)
                {
                    yield return null;
                    flow.ReportGoalMet(FlowSection.HillAssault);
                    Check(run, "hill captured -> dawn", flow.Section == FlowSection.Dawn);
                    yield return null;
                    flow.ReportGoalMet(FlowSection.Dawn);
                    Check(run, "reached result", flow.Section == FlowSection.Result);
                    yield return null;
                    flow.ReportGoalMet(FlowSection.Result);
                    // 2026-12-02 임무 2: 결과 화면 다음은 가산 산성 … 결말 → 시작 화면
                    foreach (var s in FlowSections.Mission2Order)
                    {
                        yield return null;
                        Check(run, $"mission 2 {s}", flow.Section == s);
                        flow.ReportGoalMet(s);
                    }
                    Log("Simulated hill capture, Tae-seok's arrival at dawn, letter acknowledgement, and mission 2.");
                }
                else
                {
                    yield return WaitWhileSection(flow, FlowSection.Dawn);
                    yield return WaitWhileSection(flow, FlowSection.Result);
                    Check(run, "ending 40s", System.Math.Abs(flow.RunTime - endingStart - 40.0) < 1.0);
                }
                Check(run, "returned to title", flow.Section == FlowSection.Title);
                if (flow.IsRunning) flow.AbortToTitle();
                Log($"run {run} done: run time {flow.RunTime:0.0}s");
            }

            long memoryEnd = System.GC.GetTotalMemory(true);
            Log($"managed memory {memoryStart / 1048576f:0.0}MB -> {memoryEnd / 1048576f:0.0}MB, objects {FindObjectsByType<GameObject>(FindObjectsSortMode.None).Length}");
            Log(failures == 0 ? "RESULT PASS" : $"RESULT FAIL ({failures})");
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", "smoke_report.txt"), report.ToString());
            Application.Quit();
        }

        static IEnumerator WaitWhileSection(DemoFlow flow, FlowSection section)
        {
            float deadline = Time.realtimeSinceStartup + SectionTimeout;
            while (flow.Section == section && Time.realtimeSinceStartup < deadline)
                yield return null;
        }

        void Check(int run, string what, bool ok)
        {
            if (!ok) failures++;
            Log($"run {run} {(ok ? "ok  " : "FAIL")} {what}");
        }

        void Log(string line)
        {
            report.AppendLine(line);
            Debug.Log("[Smoke] " + line);
        }
#endif
    }
}
