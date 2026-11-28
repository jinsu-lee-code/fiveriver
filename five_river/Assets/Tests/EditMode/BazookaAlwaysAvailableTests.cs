using System.Reflection;
using FiveRivers.Combat;
using FiveRivers.Data;
using NUnit.Framework;
using UnityEngine;

namespace FiveRivers.Tests
{
    // 2026-11-29 (사용자 지시 "평소에도 2번 눌렀을 때 바주카로 전환은 할 수 있게 하되 그걸로 영웅적인 다 때려 부수고 다닌다는 아니게 해주고")
    public sealed class BazookaAlwaysAvailableTests
    {
        static readonly BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic;
        GameObject root;
        WeaponConfig config;
        Bazooka bazooka;

        [SetUp]
        public void SetUp()
        {
            root = new GameObject("Bazooka limit test");
            root.SetActive(false);
            config = ScriptableObject.CreateInstance<WeaponConfig>();
            config.bazookaRockets = 5;
            config.bazookaPreTankRockets = 2;
            bazooka = root.AddComponent<Bazooka>();
            bazooka.GetType().GetField("config", Fields).SetValue(bazooka, config);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(root);
            Object.DestroyImmediate(config);
        }

        [Test]
        public void BeforeTankSupplyOnlyTwoRocketsExistAndRefillCannotAddMore()
        {
            bazooka.RocketLimit = config.bazookaPreTankRockets;
            bazooka.ResetAmmo();
            Assert.AreEqual(1, bazooka.Loaded);
            Assert.AreEqual(1, bazooka.Reserve);
            bazooka.Refill();
            Assert.AreEqual(1, bazooka.Reserve, "refill never goes past the pre-tank total");
        }

        [Test]
        public void TankSupplyRestoresTheFullLoad()
        {
            bazooka.RocketLimit = 0;
            bazooka.ResetAmmo();
            Assert.AreEqual(1, bazooka.Loaded);
            Assert.AreEqual(4, bazooka.Reserve);
        }

        [Test]
        public void ZeroPreTankSettingMeansNoLimit()
        {
            config.bazookaPreTankRockets = 0;
            bazooka.RocketLimit = config.bazookaPreTankRockets;
            bazooka.ResetAmmo();
            Assert.AreEqual(4, bazooka.Reserve);
        }

        [Test]
        public void SlotTwoIsAvailableFromTheStart()
        {
            var holder = root.AddComponent<WeaponHolder>();
            Assert.IsFalse(holder.BazookaUnlocked, "the tank supply is still separate");
            Assert.IsTrue(holder.BazookaAvailable);
        }

        [Test]
        public void OneRocketDropsAtMostTheNearestInfantryInsideTheNarrowRadius()
        {
            var distances = new[] { 2.0f, 0.4f, 1.2f, 1.4f };
            var one = InfantryBlast.Victims(distances, 1.5f, 1);
            Assert.AreEqual(new[] { 1 }, one.ToArray());
            var none = InfantryBlast.Victims(new[] { 2.5f }, 1.5f, 1);
            Assert.AreEqual(0, none.Count, "a man outside the lethal radius is spared");
            Assert.AreEqual(3, InfantryBlast.Victims(distances, 1.5f, 0).Count, "0 means no limit");
        }

        [Test]
        public void InfantryRadiusNeverExceedsTheBlastRadiusAndFallsBackWhenUnset()
        {
            config.rocketBlastRadius = 3f;
            config.rocketInfantryRadius = 1.5f;
            Assert.AreEqual(1.5f, InfantryBlast.Radius(config));
            config.rocketInfantryRadius = 9f;
            Assert.AreEqual(3f, InfantryBlast.Radius(config));
            config.rocketInfantryRadius = 0f;
            Assert.AreEqual(3f, InfantryBlast.Radius(config));
        }
    }
}
