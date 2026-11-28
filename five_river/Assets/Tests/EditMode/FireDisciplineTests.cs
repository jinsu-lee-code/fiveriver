using FiveRivers.Combat;
using NUnit.Framework;
using UnityEngine;

namespace FiveRivers.Tests
{
    public sealed class FireDisciplineTests
    {
        // 2026-11-29 (최종 검수): 열린 씬의 지형 · 참호 · 아군과 겹치지 않는 빈 공간에서 잰다
        static readonly Vector3 Far = new Vector3(0f, 1000f, 0f);

        [Test]
        public void RiflemanInTheLineOfFireHoldsTheTrigger()
        {
            var eye = new GameObject("eye").transform; eye.position = Far;
            var man = new GameObject("rifleman").transform;
            man.position = Far + new Vector3(0.1f, -0.75f, 8f);
            AllyRiflemen.LivingBodies.Add(man);
            try
            {
                Assert.IsTrue(FireDiscipline.HoldFire(eye, 100f, ~0, eye), "소총수가 사선에 있다");
                man.position = Far + new Vector3(4f, -0.75f, 8f);
                Assert.IsFalse(FireDiscipline.HoldFire(eye, 100f, ~0, eye), "옆으로 비켜 있다");
            }
            finally { AllyRiflemen.LivingBodies.Remove(man); Object.DestroyImmediate(man.gameObject); Object.DestroyImmediate(eye.gameObject); }
        }

        [Test]
        public void AWallNearerThanTheAllyDoesNotHoldTheTrigger()
        {
            var eye = new GameObject("eye").transform; eye.position = Far;
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.transform.position = Far + new Vector3(0f, 0f, 4f);
            var ally = new GameObject("ally");
            ally.AddComponent<AllyCombatant>();
            ally.transform.position = Far + new Vector3(0.1f, -1f, 10f);
            Physics.SyncTransforms();
            try { Assert.IsFalse(FireDiscipline.HoldFire(eye, 100f, ~0, eye), "벽 너머 아군은 겨눈 게 아니다"); }
            finally { Object.DestroyImmediate(ally); Object.DestroyImmediate(wall); Object.DestroyImmediate(eye.gameObject); }
        }
        [Test]
        public void RunningBlocksTheTriggerUntilTheRifleIsRaised()
        {
            Assert.IsTrue(FireDiscipline.SprintBlocks(10f, 10f, true));
            Assert.IsTrue(FireDiscipline.SprintBlocks(10.1f, 10f, false));
            Assert.IsFalse(FireDiscipline.SprintBlocks(10f + FireDiscipline.SprintRaiseDelay + 0.01f, 10f, false));
            Assert.IsFalse(FireDiscipline.SprintBlocks(1f, float.NegativeInfinity, false));
        }

        [Test]
        public void AllyInTheLineOfFireHoldsTheTrigger()
        {
            var eye = new GameObject("eye").transform; eye.position = Far;
            var ally = new GameObject("ally");
            ally.AddComponent<AllyCombatant>();
            ally.transform.position = Far + new Vector3(0.1f, -1f, 10f);
            try { Assert.IsTrue(FireDiscipline.HoldFire(eye, 100f, ~0, eye)); }
            finally { Object.DestroyImmediate(ally); Object.DestroyImmediate(eye.gameObject); }
        }

        [Test]
        public void AllyOffToTheSideDoesNotHoldTheTrigger()
        {
            var eye = new GameObject("eye").transform; eye.position = Far;
            var ally = new GameObject("ally");
            ally.AddComponent<AllyCombatant>();
            ally.transform.position = Far + new Vector3(5f, -1f, 10f);
            try { Assert.IsFalse(FireDiscipline.HoldFire(eye, 100f, ~0, eye)); }
            finally { Object.DestroyImmediate(ally); Object.DestroyImmediate(eye.gameObject); }
        }
    }
}
