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
            Assert.AreEqual((int)FlowSection.M4Hill, max, "값은 끝에만 추가 — 12-05 인천 새 구간(21~26) 뒤가 끝");
            Assert.AreEqual(20, (int)FlowSection.M2Incheon, "만든 인천 값은 그대로");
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

        // 2026-12-05 기획안 2.1판: 캠페인 차례. 새 구간을 만들기 전에는 지금 플레이 흐름(결과 → 인천 → … → 결말 → 시작 화면)과 똑같아야 한다
        [Test]
        public void Campaign_WithOnlyBuiltSections_MatchesTheCurrentMission2Path()
        {
            Assert.AreEqual(FlowSections.Mission2Entry, FlowSection.Result.CampaignNext());
            foreach (var s in FlowSections.Mission2Order)
                Assert.AreEqual(s.Mission2Next(), s.CampaignNext(), s.ToString());
            Assert.AreEqual(FlowSection.Title, FlowSection.Title.CampaignNext());
            Assert.AreEqual(FlowSection.Title, FlowSection.Dawn.CampaignNext(), "차례 밖 구간은 시작 화면");
        }

        [Test]
        public void Campaign_OrderKeepsBuiltSectionsInPlaceAndWrapsIncheon()
        {
            var order = FlowSections.CampaignOrder;
            Assert.AreEqual(order.Length, order.Distinct().Count());
            Assert.AreEqual(FlowSection.Result, order.First());
            Assert.AreEqual(FlowSection.M2Result, order.Last());
            // 만든 구간의 상대 순서는 Mission2Order 와 같다
            var built = order.Where(s => s.IsBuilt() && s != FlowSection.Result).ToArray();
            CollectionAssert.AreEqual(FlowSections.Mission2Order, built);
            // 인천 새 구간: 앞 2개(21 · 22) → 만든 20 → 뒤 4개(23~26) → 가산
            int incheon = Array.IndexOf(order, FlowSection.M2Incheon);
            CollectionAssert.AreEqual(new[] { FlowSection.M4Deck, FlowSection.M4Transfer }, order.Skip(incheon - 2).Take(2));
            CollectionAssert.AreEqual(new[] { FlowSection.M4Beachhead, FlowSection.M4Rest, FlowSection.M4Streets, FlowSection.M4Hill, FlowSection.M2Gasan },
                order.Skip(incheon + 1).Take(5));
            foreach (var s in new[] { FlowSection.M4Deck, FlowSection.M4Transfer, FlowSection.M4Beachhead, FlowSection.M4Rest, FlowSection.M4Streets, FlowSection.M4Hill })
            {
                Assert.IsFalse(s.IsBuilt(), s + " 은 아직 씬이 없다");
                Assert.IsFalse(s.IsMission2(), s + " 은 임무 2 문구 배열 칸에 들어가지 않는다");
            }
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
