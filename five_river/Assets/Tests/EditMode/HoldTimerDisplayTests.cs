using FiveRivers.Data;
using FiveRivers.UI;
using NUnit.Framework;
using UnityEngine;

namespace FiveRivers.Tests
{
    // 2026-11-28 (사용자 지시 "좀 더 급박한 설계로 바꿈과 동시에 얼마나 버텨야 하는지를 보여주고"): 목표 아래 남은 시간 · 남은 공세 줄.
    // 값의 출처(DemoFlow.TimeToNextBoundary · WavePlan.Left)는 DemoFlowTests · WavePlanTests 가 검사한다. 여기는 글자 모양.
    public class HoldTimerDisplayTests
    {
        [Test]
        public void Clock_IsMinutesAndTwoDigitSeconds()
        {
            Assert.AreEqual("1:32", HoldTimerDisplay.Clock(92));
            Assert.AreEqual("0:05", HoldTimerDisplay.Clock(5));
            Assert.AreEqual("0:00", HoldTimerDisplay.Clock(0));
            Assert.AreEqual("2:00", HoldTimerDisplay.Clock(120));
        }

        // 2026-11-29 (사용자 지시 "조명탄 터지는 시간도 알려주고"): 표시는 FlareDirector 가 실제로 쏠 시각을 그대로 읽는다.
        [Test]
        public void FlareClock_ReadsTheRealSchedule()
        {
            Assert.IsTrue(FlareClock.Available, "FlareDirector.nextLaunch (float) 가 없어졌다: 조명탄 표시가 꺼진다");
            var go = new GameObject("flare clock test");
            try
            {
                var flares = go.AddComponent<FiveRivers.Combat.FlareDirector>();
                var field = typeof(FiveRivers.Combat.FlareDirector).GetField("nextLaunch",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                field.SetValue(flares, 30f);
                Assert.AreEqual(6f, FlareClock.SecondsToNext(flares, 24f), 1e-4f);
                Assert.AreEqual(0f, FlareClock.SecondsToNext(flares, 31f), "지난 시각은 0");
                field.SetValue(flares, float.PositiveInfinity);
                Assert.IsTrue(float.IsPositiveInfinity(FlareClock.SecondsToNext(flares, 24f)), "예정이 없으면 표시하지 않는다");
                Assert.IsTrue(float.IsPositiveInfinity(FlareClock.SecondsToNext(null, 0f)));
            }
            finally { Object.DestroyImmediate(go); }
        }

        // 2026-11-29 (사용자 지시 "얼마나 버텨야 하는지 설명해주기"): 숫자 아래 왜 버티는지 한 줄
        [Test]
        public void WhyLines_AndFlare_AreFilled_AndCountNoKills()
        {
            var text = ScriptableObject.CreateInstance<GameText>();
            try
            {
                Assert.AreEqual("조명탄 0:06", string.Format(text.holdFlare, "0:06"));
                foreach (var s in new[] { text.holdWhyScout, text.holdWhyAssault, text.holdWhyRegroup, text.holdWhyWest, text.holdWhyTank })
                {
                    Assert.IsFalse(string.IsNullOrEmpty(s));
                    Assert.LessOrEqual(s.Length, 34, "한 줄로 짧게: " + s);
                    StringAssert.DoesNotContain("처치", s);
                    StringAssert.DoesNotContain("점수", s);
                }
                StringAssert.Contains("보충병", text.holdWhyAssault, "누가 오는지");
            }
            finally { Object.DestroyImmediate(text); }
        }

        [Test]
        public void Wordings_FillTheirSlots_AndCountNoKills()
        {
            var text = ScriptableObject.CreateInstance<GameText>();
            try
            {
                Assert.AreEqual("늦어도 0:48 뒤 적 주 공세", string.Format(text.holdScout, "0:48"));
                Assert.AreEqual("적 공세 2/3 · 격퇴하거나 1:32 버텨라", string.Format(text.holdFight, string.Format(text.holdMainWaves, 2, 3), "1:32"));
                Assert.AreEqual("적 공세 1/3 · 다음 물결 0:08", string.Format(text.holdNextWave, string.Format(text.holdMainWaves, 1, 3), "0:08"));
                Assert.AreEqual("늦어도 0:52 뒤 적 재공세", string.Format(text.holdRegroup, "0:52"));
                Assert.AreEqual("전차 옆면 명중 1/2 · 남은 시간 0:53", string.Format(text.holdTank, 1, 2, "0:53"));
                // 핵심 설계 규칙 6: 처치 수 · 점수를 보여 주지 않는다 (적의 남은 몫은 막대로만)
                foreach (var s in new[] { text.holdScout, text.holdMainWaves, text.holdMainName, text.holdWestName, text.holdFight, text.holdNextWave, text.holdRegroup, text.holdTank })
                {
                    Assert.IsFalse(string.IsNullOrEmpty(s));
                    StringAssert.DoesNotContain("처치", s);
                    StringAssert.DoesNotContain("점수", s);
                    StringAssert.DoesNotContain("명 남", s);
                }
            }
            finally { Object.DestroyImmediate(text); }
        }
    }
}
