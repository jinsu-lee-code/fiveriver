using FiveRivers.Combat;
using NUnit.Framework;
using UnityEngine;

namespace FiveRivers.Tests
{
    // 2026-12-01 피 효과 (BloodHits · BattleDecals 웅덩이)
    public class BloodEffectsTests
    {
        [Test]
        public void BloodSprayIsAppendedAtTheEnd()
        {
            // 값은 끝에만 추가한다 (에셋이 정수로 저장함)
            Assert.AreEqual(11, (int)EffectKind.BloodSpray);
            Assert.AreEqual(10, (int)EffectKind.TankMuzzle);
        }

        [Test]
        public void PoolStartsSmallAndSpreadsToFullWithoutGoingBack()
        {
            Assert.AreEqual(0.3f, BattleDecals.PoolShare(0f, 7f, 0.3f), 1e-5f);
            Assert.AreEqual(1f, BattleDecals.PoolShare(7f, 7f, 0.3f), 1e-5f);
            Assert.AreEqual(1f, BattleDecals.PoolShare(30f, 7f, 0.3f), 1e-5f);
            float last = 0f;
            for (float t = 0f; t <= 7f; t += 0.25f)
            {
                float s = BattleDecals.PoolShare(t, 7f, 0.3f);
                Assert.GreaterOrEqual(s, last);
                last = s;
            }
            // 처음엔 빨리, 끝으로 갈수록 천천히 (흙에 스며 번지는 모양)
            float early = BattleDecals.PoolShare(1f, 7f, 0.3f) - BattleDecals.PoolShare(0f, 7f, 0.3f);
            float late = BattleDecals.PoolShare(7f, 7f, 0.3f) - BattleDecals.PoolShare(6f, 7f, 0.3f);
            Assert.Greater(early, late);
        }

        [Test]
        public void WoundReportsTheShotDirectionNormalised()
        {
            Vector3 got = default, at = default;
            void Hear(Vector3 p, Vector3 d) { at = p; got = d; }
            BloodHits.Wounded += Hear;
            try
            {
                BloodHits.Wound(new Vector3(1f, 2f, 3f), new Vector3(0f, 0f, 5f));
                Assert.AreEqual(new Vector3(1f, 2f, 3f), at);
                Assert.AreEqual(1f, got.magnitude, 1e-5f);
                Assert.Greater(got.z, 0.99f);
                BloodHits.Wound(Vector3.zero, Vector3.zero);   // 방향을 모르면 앞으로
                Assert.AreEqual(Vector3.forward, got);
            }
            finally { BloodHits.Wounded -= Hear; }
        }
    }
}
