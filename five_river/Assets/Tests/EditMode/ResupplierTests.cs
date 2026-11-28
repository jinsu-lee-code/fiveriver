using FiveRivers.Combat;
using NUnit.Framework;
using UnityEngine;

namespace FiveRivers.Tests
{
    // 2026-11-29 (사용자 지시 "아무 곳에서 탄약상자에서 탄약 장전 가능하게 하고"): 어느 상자든 같은 거리 규칙.
    public class ResupplierTests
    {
        [Test]
        public void AnyCrateInRange_IsFound()
        {
            var crates = new[] { new Vector3(5f, 0, -1.6f), new Vector3(-17.5f, 0, -1.6f), new Vector3(100f, 0, 40f) };
            Assert.AreEqual(0, Resupplier.NearestWithin(crates, new Vector3(5f, 0, 0f), 2.2f));
            Assert.AreEqual(1, Resupplier.NearestWithin(crates, new Vector3(-17.5f, 0, 0f), 2.2f));
            Assert.AreEqual(2, Resupplier.NearestWithin(crates, new Vector3(100f, 0, 41f), 2.2f));
        }

        [Test]
        public void OutOfRange_IsNone()
        {
            var crates = new[] { new Vector3(5f, 0, 0f) };
            Assert.AreEqual(-1, Resupplier.NearestWithin(crates, new Vector3(9f, 0, 0f), 2.2f));
        }

        [Test]
        public void ClosestWins_WhenTwoInRange()
        {
            var crates = new[] { new Vector3(0f, 0, 2f), new Vector3(0f, 0, 1f) };
            Assert.AreEqual(1, Resupplier.NearestWithin(crates, Vector3.zero, 2.2f));
        }
    }
}
