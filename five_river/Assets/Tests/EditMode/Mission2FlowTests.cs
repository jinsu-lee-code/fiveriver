using System;
using System.Linq;
using FiveRivers.Core;
using FiveRivers.Data;
using NUnit.Framework;
using UnityEngine;

namespace FiveRivers.Tests
{
    // 2026-12-02 임무 2 「북으로」 (Docs/M2_북진_평양_틀_20261202.md): 구간 차례 · 체크포인트 · 조작 · 저장 · 이름 · 문구 배열
    public sealed class Mission2FlowTests
    {
        [Test]
        public void Mission2Sections_OrderStartsAtIncheonAndEndsWithTheEnding()
        {
            var order = FlowSections.Mission2Order;
            Assert.AreEqual(FlowSection.M2Incheon, order.First());
            Assert.AreEqual(FlowSection.M2Result, order.Last());
            Assert.AreEqual(FlowSections.Mission2Entry, order.First());
            Assert.AreEqual(order.Length, order.Distinct().Count());
            int max = Enum.GetValues(typeof(FlowSection)).Cast<int>().Max();
            Assert.AreEqual((int)FlowSection.M2Incheon, max, "값은 끝에만 추가 — 인천(20)이 마지막 값");
            for (int i = 0; i < order.Length; i++)
            {
                Assert.IsTrue(order[i].IsMission2());
                Assert.AreEqual(i + 1 < order.Length ? order[i + 1] : FlowSection.Title, order[i].Mission2Next());
            }
            // 문구 · 자리 배열 칸은 enum 값 순서 (가산 0 … 결말 7, 인천 8)
            Assert.AreEqual(0, FlowSection.M2Gasan.Mission2Index());
            Assert.AreEqual(7, FlowSection.M2Result.Mission2Index());
            Assert.AreEqual(8, FlowSection.M2Incheon.Mission2Index());
            Assert.IsFalse(FlowSection.Result.IsMission2());
            Assert.AreEqual(-1, FlowSection.HillAssault.Mission2Index());
        }

        [TestCase(FlowSection.M2Incheon, FlowCheckpoint.Mission2)]
        [TestCase(FlowSection.M2Gasan, FlowCheckpoint.Mission2)]
        [TestCase(FlowSection.M2Road, FlowCheckpoint.None)]
        [TestCase(FlowSection.M2Imjin, FlowCheckpoint.Mission2)]
        [TestCase(FlowSection.M2Armor, FlowCheckpoint.Mission2)]
        [TestCase(FlowSection.M2Mines, FlowCheckpoint.Mission2)]
        [TestCase(FlowSection.M2Airfield, FlowCheckpoint.Mission2)]
        [TestCase(FlowSection.M2City, FlowCheckpoint.None)]
        [TestCase(FlowSection.M2Result, FlowCheckpoint.None)]
        public void Mission2_CombatSectionsHaveACheckpoint(FlowSection section, FlowCheckpoint expected)
        {
            Assert.AreEqual(expected, CheckpointState.For(section));
        }

        [Test]
        public void Mission2_ControlsAndSave()
        {
            foreach (var s in FlowSections.Mission2Order)
            {
                bool ending = s == FlowSection.M2Result;
                Assert.AreEqual(ending ? ControlMode.None : ControlMode.Full, InputGate.ModeFor(s, true), s.ToString());
                Assert.AreEqual(!ending, SaveSlot.CanSave(s), s.ToString());
            }
        }

        [Test]
        public void Mission2_TextsCoverEverySection()
        {
            var text = ScriptableObject.CreateInstance<GameText>();
            try
            {
                int n = FlowSections.Mission2Order.Length;
                Assert.AreEqual(n, text.m2Dates.Length);
                Assert.AreEqual(n, text.m2Places.Length);
                Assert.AreEqual(n, text.m2Contexts.Length);
                foreach (var s in FlowSections.Mission2Order)
                {
                    if (s == FlowSection.M2Result) continue;
                    Assert.IsNotEmpty(text.m2Dates[s.Mission2Index()], s.ToString());
                    Assert.IsNotEmpty(text.SectionName(s), s.ToString());
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(text); }
        }

        [Test]
        public void Mission2_FlowGoesFromDabudongResultToTitle()
        {
            var config = UnityEngine.Object.Instantiate(UnityEditor.AssetDatabase.LoadAssetAtPath<FlowConfig>("Assets/_Project/Data/FlowConfig.asset"));
            var tank = UnityEngine.Object.Instantiate(UnityEditor.AssetDatabase.LoadAssetAtPath<TankConfig>("Assets/_Project/Data/TankConfig.asset"));
            var assist = UnityEditor.AssetDatabase.LoadAssetAtPath<AssistConfig>("Assets/_Project/Data/AssistConfig.asset");
            try
            {
                config.legacyExhibitMode = false;
                Assert.Greater(config.mission2SectionCap, 0f);
                var flow = new DemoFlow(config, tank, assist);
                flow.StartRun();
                flow.DebugJumpTo(FlowSection.Result);
                flow.ReportGoalMet(FlowSection.Result);
                Assert.AreEqual(FlowSection.M2Incheon, flow.Section);
                Assert.IsFalse(flow.CombatLocked);
                flow.ReportPlayerDied();   // 인천에서 쓰러지면 그 구간 시작(임무 2 체크포인트)
                Assert.AreEqual(FlowSection.M2Incheon, flow.Section);
                Assert.AreEqual(1, flow.Checkpoints.Failures(FlowCheckpoint.Mission2));
                foreach (var s in FlowSections.Mission2Order)
                {
                    Assert.AreEqual(s, flow.Section);
                    flow.ReportGoalMet(s);
                }
                Assert.AreEqual(FlowSection.Title, flow.Section);
            }
            finally { UnityEngine.Object.DestroyImmediate(config); UnityEngine.Object.DestroyImmediate(tank); }
        }
    }
}
