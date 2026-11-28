using FiveRivers.Combat;
using FiveRivers.Core;
using NUnit.Framework;

namespace FiveRivers.Tests
{
    // 2026-11-29 (사용자 지시 "AI끼리 서로 쏘고 죽이는 거 집어넣어"): 이름 없는 국군 소총수. 구간별 배치와 쓰러짐 조건.
    public class AllyRiflemenTests
    {
        [Test]
        public void DefenceSections_PutRiflemenInTheTrench_OtherSectionsDoNot()
        {
            Assert.AreEqual(AllyRiflemen.Step.Fresh, AllyRiflemen.PlanFor(FlowSection.Scout, true).step);
            Assert.AreEqual(AllyRiflemen.Step.TopUp, AllyRiflemen.PlanFor(FlowSection.Assault, true).step);
            Assert.AreEqual(AllyRiflemen.Step.TopUp, AllyRiflemen.PlanFor(FlowSection.WestAssault, true).step, "서쪽 공세: 산 사람은 남고 빈 자리만 채운다");
            foreach (var s in new[] { FlowSection.Scout, FlowSection.Assault, FlowSection.WestAssault })
            {
                int n = AllyRiflemen.PlanFor(s, true).count;
                Assert.GreaterOrEqual(n, 3, s + ": 몇 명(3~4)");
                Assert.LessOrEqual(n, 4, s.ToString());
            }
            Assert.AreEqual(AllyRiflemen.Step.Keep, AllyRiflemen.PlanFor(FlowSection.HillAssault, true).step, "고지 돌격: 플레이어가 보고 있으니 눈앞에서 사라지지 않는다");
            Assert.AreEqual(AllyRiflemen.Step.ClearLiving, AllyRiflemen.PlanFor(FlowSection.Dawn, true).step, "새벽(정상)에 가서 산 사람만 치운다");
            Assert.AreEqual(AllyRiflemen.Step.Fresh, AllyRiflemen.PlanFor(FlowSection.Title, true).step, "시작 화면 뒤 참호에도 소총수");
            Assert.AreEqual(AllyRiflemen.Step.ClearAll, AllyRiflemen.PlanFor(FlowSection.Tutorial, true).step);
        }

        [Test]
        public void ExhibitFlow_HasNoRiflemen()
        {
            foreach (var s in new[] { FlowSection.Scout, FlowSection.Assault, FlowSection.WestAssault })
                Assert.AreEqual(AllyRiflemen.Step.ClearAll, AllyRiflemen.PlanFor(s, false).step, "전시용 짧은 흐름은 종전 그대로: " + s);
        }

        [Test]
        public void ARiflemanFalls_OnlyAfterTheGrace_WithinTheCap_AndNeverTheLastOne()
        {
            float grace = AllyRiflemen.GraceSeconds, gap = AllyRiflemen.LossGapSeconds;
            Assert.IsTrue(AllyRiflemen.MayFall(0, 3, grace + 1f, 999f, false));
            Assert.IsFalse(AllyRiflemen.MayFall(0, 3, grace - 1f, 999f, false), "구간 시작 직후에는 쓰러지지 않는다");
            Assert.IsFalse(AllyRiflemen.MayFall(1, 3, grace + 30f, gap - 1f, false), "쓰러짐 사이 간격");
            Assert.IsFalse(AllyRiflemen.MayFall(AllyRiflemen.MaxLosses, 3, grace + 99f, 999f, false), "구간당 상한");
            Assert.IsFalse(AllyRiflemen.MayFall(0, 1, grace + 99f, 999f, false), "마지막 한 명은 남는다");
            Assert.IsFalse(AllyRiflemen.MayFall(0, 3, grace + 99f, 999f, true), "연출 · 일시정지 중에는 쓰러지지 않는다");
        }

        [Test]
        public void TheLossCap_LeavesMostOfTheSquadAlive()
        {
            int smallest = System.Math.Min(AllyRiflemen.ScoutMen, System.Math.Min(AllyRiflemen.AssaultMen, AllyRiflemen.WestMen));
            Assert.Less(AllyRiflemen.MaxLosses, smallest, "한 구간에 전멸하지 않는다");
            Assert.LessOrEqual(AllyRiflemen.KillChance, 0.2f, "소총수 한 명이 이름 있는 아군보다 잘 맞히면 안 된다");
            Assert.LessOrEqual(AllyRiflemen.EnemyHitChance, 0.1f);
        }
    }
}
