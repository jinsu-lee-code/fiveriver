using System;
using System.Collections.Generic;
using System.Linq;
using FiveRivers.Core;
using FiveRivers.Data;
using NUnit.Framework;
using UnityEditor;

namespace FiveRivers.Tests
{
    // BALANCE.md 1-2 검산 케이스(T1~T7)와 FLOW.md 3-3 불변 조건. 값은 실제 FlowConfig.asset을 쓴다.
    public class DemoFlowTests
    {
        const string FlowConfigPath = "Assets/_Project/Data/FlowConfig.asset";
        const string ResultConfigPath = "Assets/_Project/Data/ResultConfig.asset";
        const string TankConfigPath = "Assets/_Project/Data/TankConfig.asset";
        const string AssistConfigPath = "Assets/_Project/Data/AssistConfig.asset";
        const double Step = 0.1;
        const double Eps = 1e-6;

        FlowConfig config;
        TankConfig tank;
        DemoFlow flow;
        List<FlowTransition> log;
        List<FlowCheckpoint> retries;
        int retreats;
        int pauseReleases;
        int assistActivations;

        [SetUp]
        public void SetUp()
        {
            // 2026-11-29: 5분 시연판 스위치(에디터 세션 · 실행 인자)가 켜져 있어도 전체판 규칙을 검사한다
            demoWas = DemoCut.Active;
            DemoCut.Active = false;
            config = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<FlowConfig>(FlowConfigPath));
            config.legacyExhibitMode = true;
            tank = AssetDatabase.LoadAssetAtPath<TankConfig>(TankConfigPath);
            var assist = AssetDatabase.LoadAssetAtPath<AssistConfig>(AssistConfigPath);
            Assert.IsNotNull(config, FlowConfigPath);
            Assert.IsNotNull(tank, TankConfigPath);
            Assert.IsNotNull(assist, AssistConfigPath);
            flow = new DemoFlow(config, tank, assist);
            log = new List<FlowTransition>();
            retries = new List<FlowCheckpoint>();
            retreats = 0;
            pauseReleases = 0;
            assistActivations = 0;
            flow.SectionChanged += t => log.Add(t);
            flow.EnemiesRetreatRequested += () => retreats++;
            flow.PauseReleased += () => pauseReleases++;
            flow.RetryRequested += cp => retries.Add(cp);
            flow.Checkpoints.AssistActivated += () => assistActivations++;
        }

        [TearDown]
        public void TearDown()
        {
            UnityEngine.Object.DestroyImmediate(config);
            DemoCut.Active = demoWas;
        }

        bool demoWas;

        [Test]
        public void ExpandedMission_WaitsForObjectivesAndMaintainsIndependentCheckpoints()
        {
            config.legacyExhibitMode = false;
            flow.StartRun();
            flow.ReportGoalMet(FlowSection.Tutorial);
            flow.ReportGoalMet(FlowSection.Scout);
            flow.ReportGoalMet(FlowSection.Assault);
            Assert.AreEqual(FlowSection.Regroup, flow.Section);

            flow.SetPaused(true);
            flow.Tick(600);
            Assert.AreEqual(0d, flow.RunTime);
            flow.SetPaused(false);
            flow.Tick(config.regroupCap - 1);
            Assert.AreEqual(FlowSection.Regroup, flow.Section);
            flow.SetPaused(true);
            flow.ReportGoalMet(FlowSection.Regroup);
            Assert.AreEqual(FlowSection.Regroup, flow.Section);
            flow.SetPaused(false);
            Assert.AreEqual(FlowSection.WestAssault, flow.Section);
            flow.Tick(config.westAssaultCap - 1);
            flow.ReportPlayerDied();
            Assert.AreEqual(FlowCheckpoint.WestAssault, retries.Last());
            Assert.AreEqual(0d, flow.SectionTime);

            flow.ReportGoalMet(FlowSection.WestAssault);
            Assert.AreEqual(FlowSection.Silence, flow.Section);
            flow.ReportGoalMet(FlowSection.Silence);
            flow.Tick(config.s4Min);
            Assert.AreEqual(FlowSection.Tank, flow.Section);
            // 전차 → 능선 탈환 → 정상의 새벽(보충병 합류) → 결말 (결정 2026-11-09)
            flow.ReportGoalMet(FlowSection.Tank);
            Assert.AreEqual(FlowSection.HillAssault, flow.Section);
            Assert.IsFalse(flow.CombatLocked);
            flow.ReportPlayerDied();
            Assert.AreEqual(FlowCheckpoint.HillAssault, retries.Last());
            flow.ReportGoalMet(FlowSection.HillAssault);
            flow.Tick(config.dawnCap - 1);
            Assert.AreEqual(FlowSection.Dawn, flow.Section);
            Assert.IsTrue(flow.CombatLocked);
            flow.ReportGoalMet(FlowSection.Dawn);
            flow.Tick(config.resultCap - 1);
            Assert.AreEqual(FlowSection.Result, flow.Section);
            Assert.IsFalse(flow.ForcedTankTriggered || flow.ForcedEndingTriggered);
            flow.ReportGoalMet(FlowSection.Result);
            Assert.AreEqual(FlowSection.Title, flow.Section);
            Assert.IsTrue(flow.StartRun());
            Assert.AreEqual(0, flow.Checkpoints.Failures(FlowCheckpoint.WestAssault));
            Assert.AreEqual(0, flow.Checkpoints.Failures(FlowCheckpoint.HillAssault));
        }

        double ExpandedCap(FlowSection section)
        {
            switch (section)
            {
                case FlowSection.Regroup: return config.regroupCap;
                case FlowSection.WestAssault: return config.westAssaultCap;
                case FlowSection.Dawn: return config.dawnCap;
                case FlowSection.HillAssault: return config.hillAssaultCap;
                case FlowSection.Result: return config.resultCap;
                default: throw new ArgumentOutOfRangeException(nameof(section));
            }
        }

        // 장면 사건(스폰 · 엄폐 도착 · 합류)이 끝내 오지 않아도 구간 안전 상한에서 다음 구간으로 넘어간다 (FLOW.md 1번).
        [TestCase(FlowSection.Regroup, FlowSection.WestAssault, 0)]
        [TestCase(FlowSection.WestAssault, FlowSection.Silence, 1)]
        [TestCase(FlowSection.HillAssault, FlowSection.Dawn, 1)]
        [TestCase(FlowSection.Dawn, FlowSection.Result, 0)]
        [TestCase(FlowSection.Result, FlowSection.Title, 0)]
        public void ExpandedSection_SafetyCapAdvancesWithoutGoal(FlowSection section, FlowSection next, int expectedRetreats)
        {
            config.legacyExhibitMode = false;
            flow.DebugJumpTo(section);
            double start = flow.RunTime;
            double cap = ExpandedCap(section);
            Assert.Greater(cap, 0);

            flow.SetPaused(true);
            flow.Tick(cap * 2);
            Assert.AreEqual(section, flow.Section, "일시정지 중에는 상한 시간이 흐르지 않는다.");
            flow.SetPaused(false);
            flow.Tick(cap - Step);
            Assert.AreEqual(section, flow.Section);
            flow.Tick(Step * 2);
            Assert.AreEqual(next, flow.Section);
            AssertTransition(log.Last(), TransitionReason.SectionCap, start + cap);
            Assert.AreEqual(expectedRetreats, retreats);
        }

        [TestCase(FlowSection.Regroup, FlowSection.WestAssault)]
        [TestCase(FlowSection.WestAssault, FlowSection.Silence)]
        [TestCase(FlowSection.HillAssault, FlowSection.Dawn)]
        [TestCase(FlowSection.Dawn, FlowSection.Result)]
        [TestCase(FlowSection.Result, FlowSection.Title)]
        public void ExpandedSection_GoalBeforeSafetyCapAdvancesAsGoalMet(FlowSection section, FlowSection next)
        {
            config.legacyExhibitMode = false;
            flow.DebugJumpTo(section);
            double start = flow.RunTime;
            flow.Tick(ExpandedCap(section) / 2);
            flow.ReportGoalMet(section);
            Assert.AreEqual(next, flow.Section);
            AssertTransition(log.Last(), TransitionReason.GoalMet, start + ExpandedCap(section) / 2);
            Assert.AreEqual(0, retreats);
            Assert.IsFalse(log.Any(t => t.Reason == TransitionReason.SectionCap));
        }

        // 완료 보고가 하나도 오지 않는 확장 회차도 결말을 한 번 보고 Title로 돌아온다.
        [Test]
        public void ExpandedRun_NoGoalsReported_ReachesTitleThroughCaps()
        {
            config.legacyExhibitMode = false;
            flow.StartRun();
            int guard = 0;
            while (flow.IsRunning && guard++ < 100000) flow.Tick(1);
            Assert.AreEqual(FlowSection.Title, flow.Section, string.Join(", ", log));
            Assert.AreEqual(1, Count(FlowSection.Regroup));
            Assert.AreEqual(1, Count(FlowSection.HillAssault));
            Assert.AreEqual(1, Count(FlowSection.Result));
            // 전차 실패 → 아군 지원에서도 능선 탈환 → 새벽 합류 → 결말 순서를 지킨다
            var order = log.Select(t => t.To).ToList();
            Assert.Less(order.IndexOf(FlowSection.AllySupport), order.IndexOf(FlowSection.HillAssault));
            Assert.Less(order.IndexOf(FlowSection.HillAssault), order.IndexOf(FlowSection.Dawn));
            Assert.Less(order.IndexOf(FlowSection.Dawn), order.IndexOf(FlowSection.Result));
            Assert.IsFalse(flow.ForcedTankTriggered || flow.ForcedEndingTriggered);
            Assert.IsFalse(log.Any(t => t.Reason == TransitionReason.HardCap));
        }

        // 2026-11-28 (사용자 지시 "좀 더 급박한 설계로 바꿈과 동시에 얼마나 버텨야 하는지를 보여주고"): 화면의 남은 시간
        // (HoldTimerDisplay)은 TimeToNextBoundary 만 쓴다. 그 값이 0이 되는 순간에 실제로 전환이 일어나야 한다 (거짓 타이머 금지).
        [Test]
        public void TimeToNextBoundary_IsTheRealLimit_ScoutRegroupTank()
        {
            config.legacyExhibitMode = false;
            Assert.IsTrue(double.IsPositiveInfinity(flow.TimeToNextBoundary), "회차 전에는 걸릴 규칙이 없다");
            flow.StartRun();
            flow.ReportGoalMet(FlowSection.Tutorial);
            Assert.AreEqual(FlowSection.Scout, flow.Section);
            flow.Tick(10);
            Assert.AreEqual(flow.ScoutCap - 10, flow.TimeToNextBoundary, Eps); // 2026-11-29: 일반판 정찰 상한

            flow.ReportGoalMet(FlowSection.Scout);
            flow.ReportGoalMet(FlowSection.Assault);
            Assert.AreEqual(FlowSection.Regroup, flow.Section);
            flow.Tick(5);
            double left = flow.TimeToNextBoundary;
            Assert.AreEqual(config.regroupCap - 5, left, Eps);
            flow.Tick(left - 0.01);
            Assert.AreEqual(FlowSection.Regroup, flow.Section, "표시가 0이 되기 전에 넘어가지 않는다");
            flow.Tick(0.02);
            Assert.AreEqual(FlowSection.WestAssault, flow.Section, "표시가 0이 되면 서쪽 공세");
            Assert.AreEqual(config.westAssaultCap, flow.TimeToNextBoundary, 0.05);

            flow.ReportGoalMet(FlowSection.WestAssault);
            flow.ReportGoalMet(FlowSection.Silence);
            flow.Tick(config.s4Min);
            Assert.AreEqual(FlowSection.Tank, flow.Section);
            Assert.AreEqual(Math.Min(flow.TankAttemptLimit, config.s5Cap), flow.TimeToNextBoundary, Eps, "전차는 이번 시도의 제한");
            Assert.Greater(flow.TankHitsToStop, 0);
            flow.Tick(flow.TimeToNextBoundary + 0.01);
            Assert.AreEqual(1, flow.TankFailures, "표시가 0이 되면 시도 실패");
        }

        // 2026-11-28 같은 지시: 재정비 상한 90 → 60초. 보충(걸음 · F) + 최만수에게 걸어가기 + 대화(8초)가 들어가는 길이는 남긴다.
        [Test]
        public void ExpandedRegroupCap_IsTight_ButLeavesTheLetter()
        {
            var asset = AssetDatabase.LoadAssetAtPath<FlowConfig>(FlowConfigPath);
            Assert.LessOrEqual(asset.regroupCap, 60f, "재정비가 다시 늘어지면 안 된다 (2026-11-28)");
            Assert.GreaterOrEqual(asset.regroupCap, 45f, "최만수의 부탁(편지) 대화를 들을 시간");
        }

        // 2026-11-29 (사용자 지시 "방어구간 줄이고 … 스토리 몰입 위해 방어전 길이 줄이기"): 일반판 정찰 · 주 공세는 전용 상한으로
        // 끝나고(남은 적은 물러간다), 전시판은 종전 s2Cap · s3Cap 그대로다 (BALANCE 1-2 검산 T1~T7).
        [Test]
        // 2026-11-29 (사용자 지시 "5분판으로 따로 하나 만들고"): 시연판은 구간을 짧게 자르고 서쪽 공세 뒤 정적을 건너뛰어 전차로 간다.
        public void Demo5_CutsTheSections_AndGoesFromWestStraightToTheTank()
        {
            config.legacyExhibitMode = false;
            bool was = DemoCut.Active;
            DemoCut.Active = true;
            try
            {
                Assert.IsTrue(flow.IsShortCut);
                Assert.AreEqual(DemoCut.ScoutCap, flow.ScoutCap);
                Assert.AreEqual(DemoCut.AssaultCap, flow.AssaultCap);
                Assert.AreEqual(DemoCut.RegroupCap, flow.RegroupCap);
                Assert.AreEqual(DemoCut.WestAssaultCap, flow.WestAssaultCap);
                Assert.GreaterOrEqual(DemoCut.AssaultCap, 45f, "마지막 물결(40초)이 나올 시간");
                Assert.GreaterOrEqual(DemoCut.WestAssaultCap, 40f, "최만수 전사(30초) 장면이 끝날 시간");
                // 사람 속도로 전차가 3분 반 안에 오도록 (조작 학습 · 정찰 · 주 공세 · 재정비 · 서쪽 공세 상한의 합)
                Assert.LessOrEqual(DemoCut.TutorialCap + DemoCut.ScoutCap + DemoCut.AssaultCap + DemoCut.RegroupCap + DemoCut.WestAssaultCap, 210f);

                flow.StartRun();
                flow.Tick(DemoCut.TutorialCap + Step);
                Assert.AreEqual(FlowSection.Scout, flow.Section, "조작 학습 상한에서 정찰");
                flow.Tick(DemoCut.ScoutCap + Step);
                Assert.AreEqual(FlowSection.Assault, flow.Section);
                flow.Tick(DemoCut.AssaultCap + Step);
                Assert.AreEqual(FlowSection.Regroup, flow.Section);
                flow.Tick(DemoCut.RegroupCap + Step);
                Assert.AreEqual(FlowSection.WestAssault, flow.Section);
                flow.Tick(DemoCut.WestAssaultCap + Step);
                Assert.AreEqual(FlowSection.Tank, flow.Section, "정적 구간 없이 전차");

                flow.AbortToTitle();
                flow.StartRun();
                flow.ReportGoalMet(FlowSection.Tutorial);
                flow.ReportGoalMet(FlowSection.Scout);
                flow.ReportGoalMet(FlowSection.Assault);
                flow.ReportGoalMet(FlowSection.Regroup);
                flow.ReportGoalMet(FlowSection.WestAssault);
                Assert.AreEqual(FlowSection.Tank, flow.Section, "목표를 이뤄도 정적 없이 전차");
            }
            finally { DemoCut.Active = was; }
        }

        [Test]
        public void FullRun_StillGoesThroughTheSilence_WhenTheDemoIsOff()
        {
            config.legacyExhibitMode = false;
            bool was = DemoCut.Active;
            DemoCut.Active = false;
            try
            {
                Assert.IsFalse(flow.IsShortCut);
                Assert.AreEqual(config.regroupCap, flow.RegroupCap);
                Assert.AreEqual(config.westAssaultCap, flow.WestAssaultCap);
                flow.StartRun();
                flow.ReportGoalMet(FlowSection.Tutorial);
                flow.ReportGoalMet(FlowSection.Scout);
                flow.ReportGoalMet(FlowSection.Assault);
                flow.ReportGoalMet(FlowSection.Regroup);
                flow.ReportGoalMet(FlowSection.WestAssault);
                Assert.AreEqual(FlowSection.Silence, flow.Section);
            }
            finally { DemoCut.Active = was; }
        }

        [Test]
        public void ExpandedScoutAndAssault_EndAtTheirOwnShorterCaps_ExhibitKeepsItsCaps()
        {
            var asset = AssetDatabase.LoadAssetAtPath<FlowConfig>(FlowConfigPath);
            Assert.Less(asset.expandedAssaultCap, asset.s3Cap, "일반판 주 공세 상한이 더 짧다");
            Assert.LessOrEqual(asset.expandedAssaultCap, 90f, "주 공세가 다시 늘어지면 안 된다 (2026-11-29)");
            Assert.GreaterOrEqual(asset.expandedAssaultCap, 75f, "마지막 물결(40초)이 들판을 건너와 싸울 시간");
            Assert.LessOrEqual(asset.expandedScoutCap, asset.s2Cap);
            Assert.LessOrEqual(asset.westAssaultCap, 60f, "서쪽 공세 상한 120 → 60초 (2026-11-29)");
            Assert.GreaterOrEqual(asset.westAssaultCap, 45f, "최만수 전사(30초) 뒤 남은 적을 정리할 시간");

            Assert.AreEqual(config.s2Cap, flow.ScoutCap, "전시판");
            Assert.AreEqual(config.s3Cap, flow.AssaultCap, "전시판");
            config.legacyExhibitMode = false;
            Assert.AreEqual(config.expandedScoutCap, flow.ScoutCap);
            Assert.AreEqual(config.expandedAssaultCap, flow.AssaultCap);

            flow.StartRun();
            flow.ReportGoalMet(FlowSection.Tutorial);
            flow.Tick(config.expandedScoutCap - Step);
            Assert.AreEqual(FlowSection.Scout, flow.Section);
            flow.Tick(Step * 2);
            Assert.AreEqual(FlowSection.Assault, flow.Section, "정찰 상한에서 주 공세");
            double start = log.Last().Time; // the scout cap: the assault began there, a moment before RunTime
            Assert.AreEqual(start + config.expandedAssaultCap - flow.RunTime, flow.TimeToNextBoundary, Eps, "화면의 남은 시간 = 실제 상한");
            flow.Tick(start + config.expandedAssaultCap - Step - flow.RunTime);
            Assert.AreEqual(FlowSection.Assault, flow.Section);
            flow.Tick(Step * 2);
            Assert.AreEqual(FlowSection.Regroup, flow.Section);
            AssertTransition(log.Last(), TransitionReason.SectionCap, start + config.expandedAssaultCap);
            Assert.AreEqual(1, retreats, "상한에서 남은 적은 물러간다");
        }

        // 기존 시연 모드는 새 상한 값과 무관하게 같은 전환을 낸다.
        [Test]
        public void LegacyMode_IgnoresExpandedSafetyCaps()
        {
            flow.StartRun();
            RunToEnd();
            var baseline = log.Select(t => t.ToString()).ToList();
            log.Clear();
            config.regroupCap = config.westAssaultCap = config.dawnCap = config.hillAssaultCap = config.resultCap = 0.5f;
            config.expandedScoutCap = config.expandedAssaultCap = 0.5f; // 2026-11-29: 일반판 전용 상한도 전시판에 영향 없음
            flow.StartRun();
            RunToEnd();
            CollectionAssert.AreEqual(baseline, log.Select(t => t.ToString()).ToList());

            flow.DebugJumpTo(FlowSection.Regroup);
            flow.Tick(10);
            Assert.AreEqual(FlowSection.Regroup, flow.Section);
            flow.AbortToTitle();
            flow.DebugJumpTo(FlowSection.Dawn);
            flow.Tick(config.dawnDuration - 1);
            Assert.AreEqual(FlowSection.Dawn, flow.Section);
        }

        void AdvanceTo(double time)
        {
            if (time > flow.RunTime) flow.Tick(time - flow.RunTime);
        }

        void RunUntil(double until)
        {
            while (flow.IsRunning && flow.RunTime < until - Eps)
                flow.Tick(Math.Min(Step, until - flow.RunTime));
        }

        void RunToEnd() => RunUntil(config.hardCap + 60);

        // S1 75 · S2 45 · S3 120초에 완료 보고 → 240초에 S4 진입
        void ReachSilenceAt240()
        {
            flow.StartRun();
            AdvanceTo(75);
            flow.ReportGoalMet(FlowSection.Tutorial);
            AdvanceTo(120);
            flow.ReportGoalMet(FlowSection.Scout);
            AdvanceTo(240);
            flow.ReportGoalMet(FlowSection.Assault);
        }

        // S4 완료를 245초에 보고 → 최소 20초를 채운 260초에 S5 진입
        void ReachTankAt260()
        {
            ReachSilenceAt240();
            AdvanceTo(245);
            flow.ReportGoalMet(FlowSection.Silence);
            AdvanceTo(260);
        }

        FlowTransition Entry(FlowSection to) => log.Single(t => t.To == to);
        int Count(FlowSection to) => log.Count(t => t.To == to);

        static void AssertTransition(FlowTransition t, TransitionReason reason, double time)
        {
            Assert.AreEqual(reason, t.Reason, t.ToString());
            Assert.AreEqual(time, t.Time, Eps, t.ToString());
        }

        [Test]
        public void T1_AllCapsReached_TankAttemptsEndBeforeEightFifteen()
        {
            flow.StartRun();
            RunToEnd();

            AssertTransition(Entry(FlowSection.Scout), TransitionReason.SectionCap, 105);
            AssertTransition(Entry(FlowSection.Assault), TransitionReason.SectionCap, 165);
            AssertTransition(Entry(FlowSection.Silence), TransitionReason.SectionCap, 315);
            AssertTransition(Entry(FlowSection.Tank), TransitionReason.SectionCap, 355);
            // 전차 1차 75초 + 2차 45초 = 120초 < S5 상한 140초 → 2회 실패로 아군 지원
            AssertTransition(Entry(FlowSection.AllySupport), TransitionReason.TankFailed, 475);
            AssertTransition(Entry(FlowSection.Dawn), TransitionReason.Timer, 480);
            AssertTransition(Entry(FlowSection.Result), TransitionReason.Timer, 500);
            AssertTransition(log.Last(), TransitionReason.Timer, 520);
            Assert.AreEqual(FlowSection.Title, flow.Section);
            Assert.IsTrue(flow.TutorialTimedOut);
            Assert.IsFalse(flow.ForcedTankTriggered);
            Assert.IsFalse(flow.ForcedEndingTriggered);
            Assert.AreEqual(1, retreats);
            CollectionAssert.AreEqual(new[] { FlowCheckpoint.Tank }, retries);
        }

        [Test]
        public void T1b_SectionCapAndEightFifteenTie_EightFifteenFirst()
        {
            // 전차 시도 제한이 없다고 보면 S5 140초 상한과 8:15가 495초에 겹친다 → 8:15가 먼저, 아군 지원 한 번
            var noAttemptLimit = UnityEngine.Object.Instantiate(tank);
            noAttemptLimit.attempt1 = noAttemptLimit.attempt2 = 1000;
            flow = new DemoFlow(config, noAttemptLimit, AssetDatabase.LoadAssetAtPath<AssistConfig>(AssistConfigPath));
            log.Clear();
            flow.SectionChanged += t => log.Add(t);
            flow.StartRun();
            RunToEnd();
            AssertTransition(Entry(FlowSection.AllySupport), TransitionReason.ForcedEnding, 495);
            AssertTransition(log.Last(), TransitionReason.Timer, 540);
            UnityEngine.Object.DestroyImmediate(noAttemptLimit);
        }

        [Test]
        public void DeathInScout_RetriesCheckpointAndKeepsRunTime()
        {
            flow.StartRun();
            AdvanceTo(75);
            flow.ReportGoalMet(FlowSection.Tutorial);
            AdvanceTo(100);
            flow.ReportPlayerDied();
            Assert.AreEqual(FlowSection.Scout, flow.Section);
            Assert.AreEqual(100, flow.RunTime, Eps);
            Assert.AreEqual(0, flow.SectionTime, Eps);
            CollectionAssert.AreEqual(new[] { FlowCheckpoint.FirstContact }, retries);
            Assert.AreEqual(1, flow.Checkpoints.Failures(FlowCheckpoint.FirstContact));
            Assert.IsFalse(flow.Checkpoints.AssistApplied);
        }

        [Test]
        public void TwoDeathsAtSameCheckpoint_ActivatesAssistOnce()
        {
            ReachSilenceAt240();
            flow.DebugJumpTo(FlowSection.Assault);
            flow.ReportPlayerDied();
            flow.ReportPlayerDied();
            flow.ReportPlayerDied();
            Assert.IsTrue(flow.Checkpoints.AssistApplied);
            Assert.AreEqual(1, assistActivations);
            Assert.AreEqual(3, flow.Checkpoints.Failures(FlowCheckpoint.MainAssault));
        }

        [Test]
        public void DeathsAtDifferentCheckpoints_NoAssist()
        {
            flow.DebugJumpTo(FlowSection.Scout);
            flow.ReportPlayerDied();
            flow.DebugJumpTo(FlowSection.Assault);
            flow.ReportPlayerDied();
            Assert.IsFalse(flow.Checkpoints.AssistApplied);
        }

        [Test]
        public void DeathWhileCombatLocked_IsIgnored()
        {
            ReachTankAt260();
            flow.DebugSetRunTime(494);
            RunUntil(496);
            Assert.IsTrue(flow.CombatLocked);
            flow.ReportPlayerDied();
            Assert.IsEmpty(retries);
            Assert.AreEqual(0, flow.Checkpoints.Failures(FlowCheckpoint.Tank));
        }

        [Test]
        public void TankAttemptsTimeOutTwice_AllySupport()
        {
            ReachTankAt260();
            RunUntil(400);
            CollectionAssert.AreEqual(new[] { FlowCheckpoint.Tank }, retries);
            AssertTransition(Entry(FlowSection.AllySupport), TransitionReason.TankFailed, 380); // 260 + 75 + 45
            Assert.AreEqual(2, flow.TankFailures);
            Assert.IsTrue(flow.Checkpoints.AssistApplied);
        }

        [Test]
        public void TankDeathThenTimeout_SecondAttemptIsShort()
        {
            ReachTankAt260();
            AdvanceTo(300);
            flow.ReportPlayerDied();
            Assert.AreEqual(FlowSection.Tank, flow.Section);
            Assert.AreEqual(tank.attempt2, flow.TankAttemptLimit, Eps);
            RunUntil(360);
            AssertTransition(Entry(FlowSection.AllySupport), TransitionReason.TankFailed, 345);
        }

        [Test]
        public void T2_BaselineFlow_ReturnsAtSevenMinutesWithoutForcedTransition()
        {
            ReachSilenceAt240();
            AdvanceTo(280);
            AdvanceTo(380);
            flow.ReportGoalMet(FlowSection.Tank);
            RunToEnd();

            // S4 기준 길이 40초 = 상한 40초라서 기준 흐름의 S4는 상한으로 끝난다
            AssertTransition(Entry(FlowSection.Tank), TransitionReason.SectionCap, 280);
            AssertTransition(Entry(FlowSection.Dawn), TransitionReason.GoalMet, 380);
            AssertTransition(log.Last(), TransitionReason.Timer, 420);
            Assert.AreEqual(0, Count(FlowSection.AllySupport));
            Assert.IsFalse(flow.ForcedTankTriggered);
            Assert.IsFalse(flow.ForcedEndingTriggered);
            Assert.IsFalse(flow.TutorialTimedOut);
        }

        [Test]
        public void T3_ForcedTankDuringAssault_EntersTankAt720()
        {
            flow.StartRun();
            AdvanceTo(75);
            flow.ReportGoalMet(FlowSection.Tutorial);
            AdvanceTo(120);
            flow.ReportGoalMet(FlowSection.Scout);
            flow.DebugSetRunTime(410);
            RunUntil(450);

            AssertTransition(Entry(FlowSection.Silence), TransitionReason.ForcedTank, 420);
            AssertTransition(Entry(FlowSection.Tank), TransitionReason.Timer, 440);
            Assert.LessOrEqual(Entry(FlowSection.Tank).Time, config.tankEntryDeadline);
            Assert.AreEqual(1, retreats);
        }

        [Test]
        public void T3b_ForcedTankDuringSilence_KeepsSilenceAndEntersTankBy725()
        {
            ReachSilenceAt240();
            flow.DebugSetRunTime(410); // 정적 시작이 410초로 옮겨짐 → 40초 상한이면 450초
            RunUntil(460);

            Assert.IsTrue(flow.ForcedTankTriggered);
            Assert.AreEqual(1, Count(FlowSection.Silence));
            AssertTransition(Entry(FlowSection.Tank), TransitionReason.TankDeadline, 445);
            Assert.AreEqual(0, retreats);
        }

        [Test]
        public void T4_ForcedEndingDuringTank_AllySupportThenReturnAtNineMinutes()
        {
            ReachTankAt260();
            flow.DebugSetRunTime(490);
            RunUntil(496);
            Assert.IsTrue(flow.CombatLocked);
            RunToEnd();

            AssertTransition(Entry(FlowSection.AllySupport), TransitionReason.ForcedEnding, 495);
            AssertTransition(Entry(FlowSection.Dawn), TransitionReason.Timer, 500);
            AssertTransition(Entry(FlowSection.Result), TransitionReason.Timer, 520);
            AssertTransition(log.Last(), TransitionReason.Timer, 540);
        }

        [Test]
        public void T5_ForcedEndingWhileDawn_ChangesNothing()
        {
            ReachTankAt260();
            AdvanceTo(270);
            flow.ReportGoalMet(FlowSection.Tank);
            flow.DebugSetRunTime(485); // 새벽 485 ~ 505
            RunToEnd();

            Assert.IsFalse(flow.ForcedEndingTriggered);
            Assert.AreEqual(0, Count(FlowSection.AllySupport));
            Assert.AreEqual(1, Count(FlowSection.Dawn));
            Assert.AreEqual(1, Count(FlowSection.Result));
            AssertTransition(log.Last(), TransitionReason.Timer, 525);
        }

        [Test]
        public void T6_PausedAt650_ClockKeepsRunningAndForcedTransitionsReleasePause()
        {
            flow.StartRun();
            AdvanceTo(75);
            flow.ReportGoalMet(FlowSection.Tutorial);
            AdvanceTo(120);
            flow.ReportGoalMet(FlowSection.Scout);
            flow.DebugSetRunTime(410);
            flow.SetPaused(true);
            RunUntil(430);
            Assert.IsFalse(flow.Paused);
            Assert.AreEqual(1, pauseReleases);

            flow.SetPaused(true);
            RunToEnd();
            Assert.AreEqual(2, pauseReleases);
            AssertTransition(Entry(FlowSection.AllySupport), TransitionReason.ForcedEnding, 495);
            AssertTransition(log.Last(), TransitionReason.Timer, 540);
        }

        [Test]
        public void T7_ResultSplitMatchesResultDuration()
        {
            var result = AssetDatabase.LoadAssetAtPath<ResultConfig>(ResultConfigPath);
            Assert.IsNotNull(result, ResultConfigPath);
            Assert.AreEqual(config.resultDuration, result.Total, 1e-4);
        }

        [Test]
        public void SilenceGoalBeforeMinimum_WaitsUntilMinimum()
        {
            ReachSilenceAt240();
            AdvanceTo(245);
            flow.ReportGoalMet(FlowSection.Silence);
            AdvanceTo(259.9);
            Assert.AreEqual(FlowSection.Silence, flow.Section);
            AdvanceTo(260.1);
            AssertTransition(Entry(FlowSection.Tank), TransitionReason.GoalMet, 260);
        }

        [Test]
        public void StaleGoalReport_IsIgnored()
        {
            flow.StartRun();
            flow.ReportGoalMet(FlowSection.Scout);
            Assert.AreEqual(FlowSection.Tutorial, flow.Section);
        }

        [Test]
        public void TankStoppedTwice_EndingStartsOnce()
        {
            ReachTankAt260();
            flow.ReportGoalMet(FlowSection.Tank);
            flow.ReportGoalMet(FlowSection.Tank);
            RunToEnd();
            Assert.AreEqual(1, Count(FlowSection.Dawn));
            Assert.AreEqual(1, Count(FlowSection.Result));
        }

        [Test]
        public void NewRun_StartsFromCleanState()
        {
            flow.StartRun();
            flow.SetPaused(true);
            RunToEnd();
            Assert.IsTrue(flow.Checkpoints.AssistApplied); // 전차 2회 실패

            Assert.IsTrue(flow.StartRun());
            Assert.IsFalse(flow.Checkpoints.AssistApplied);
            Assert.AreEqual(0, flow.TankFailures);
            Assert.AreEqual(FlowSection.Tutorial, flow.Section);
            Assert.AreEqual(0, flow.RunTime, Eps);
            Assert.IsFalse(flow.Paused);
            Assert.IsFalse(flow.TutorialTimedOut);
            Assert.IsFalse(flow.ForcedTankTriggered);
            Assert.IsFalse(flow.ForcedEndingTriggered);
            Assert.IsFalse(flow.EndingStarted);
            Assert.IsFalse(flow.CombatLocked);
        }

        [Test]
        public void AbortToTitle_EndsRunImmediately()
        {
            flow.StartRun();
            AdvanceTo(30);
            flow.AbortToTitle();
            Assert.AreEqual(FlowSection.Title, flow.Section);
            AssertTransition(log.Last(), TransitionReason.Abort, 30);
        }

        [Test]
        public void DebugJumpToTank_MovesClockToBaselineStart()
        {
            flow.DebugJumpTo(FlowSection.Tank);
            Assert.AreEqual(FlowSection.Tank, flow.Section);
            Assert.AreEqual(280, flow.RunTime, Eps);
            AssertTransition(log.Last(), TransitionReason.DebugJump, 280);
            flow.ReportGoalMet(FlowSection.Tank); // 280초에 바로 정지 → 새벽 20 + 결과 20
            RunToEnd();
            AssertTransition(log.Last(), TransitionReason.Timer, 320);
        }

        [Test]
        public void DebugJumpBackwards_ClearsEndingState()
        {
            flow.StartRun();
            flow.DebugJumpTo(FlowSection.Dawn);
            Assert.IsTrue(flow.EndingStarted);
            Assert.AreEqual(380, flow.RunTime, Eps);
            flow.DebugJumpTo(FlowSection.Scout);
            Assert.IsFalse(flow.EndingStarted);
            Assert.IsFalse(flow.CombatLocked);
            Assert.AreEqual(75, flow.RunTime, Eps);
            RunToEnd();
            Assert.AreEqual(2, Count(FlowSection.Dawn)); // 바로가기 1 + 실제 진행 1
        }

        // 무작위 플레이(보고 시각 · 미보고 · 일시정지 · 프레임 길이) 300회에서 불변 조건이 지켜지는지
        [Test]
        public void RandomRuns_KeepInvariants()
        {
            var rng = new Random(20261027);
            var goalAt = new Dictionary<FlowSection, double>();
            bool pausedAfterForced = false;
            flow.SectionChanged += t =>
            {
                if (t.To != FlowSection.Title)
                    goalAt[t.To] = rng.NextDouble() < 0.2 ? double.PositiveInfinity : rng.NextDouble() * 170;
                if (t.Reason == TransitionReason.ForcedTank || t.Reason == TransitionReason.ForcedEnding)
                    pausedAfterForced |= flow.Paused;
            };

            for (int run = 0; run < 300; run++)
            {
                log.Clear();
                flow.StartRun();
                int guard = 0;
                while (flow.IsRunning && guard++ < 100000)
                {
                    flow.Tick(0.016 + rng.NextDouble() * 0.5);
                    if (rng.NextDouble() < 0.01) flow.SetPaused(!flow.Paused);
                    if (rng.NextDouble() < 0.003) flow.ReportPlayerDied();
                    if (flow.IsRunning && flow.SectionTime >= goalAt[flow.Section]) flow.ReportGoalMet(flow.Section);
                }

                string where = "run " + run + ": " + string.Join(", ", log);
                Assert.AreEqual(FlowSection.Title, flow.Section, where);
                Assert.LessOrEqual(log.Last().Time, config.hardCap + Eps, where);
                Assert.AreNotEqual(TransitionReason.HardCap, log.Last().Reason, where);
                Assert.AreEqual(1, Count(FlowSection.Dawn), where);
                Assert.AreEqual(1, Count(FlowSection.Result), where);
                if (flow.ForcedTankTriggered && log.Any(t => t.To == FlowSection.Tank))
                    Assert.LessOrEqual(Entry(FlowSection.Tank).Time, config.tankEntryDeadline + Eps, where);
                Assert.IsFalse(pausedAfterForced, where);
            }
        }
    }
}
