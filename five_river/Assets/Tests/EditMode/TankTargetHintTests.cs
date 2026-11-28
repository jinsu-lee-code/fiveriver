using FiveRivers.Combat;
using FiveRivers.Data;
using FiveRivers.UI;
using NUnit.Framework;
using UnityEngine;

namespace FiveRivers.Tests
{
    // 2026-11-29 (사용자 지시 "탱크 맞출 때 헷갈리지 않게 하기"): 옆면 안내가 실제 판정(TankHitJudge)과 같은 결과를 내는지
    public class TankTargetHintTests
    {
        static readonly Vector3 TankHold = new Vector3(14f, 2.6f, 48f);
        static readonly Vector3 TankForward = Vector3.back;

        [TestCase(0f, 0f)]
        [TestCase(-18f, 0f)]
        [TestCase(30f, 10f)]
        [TestCase(-30f, 42f)]
        [TestCase(14f, 80f)]
        public void Zone_MatchesJudge(float x, float z)
        {
            var shooter = new Vector3(x, 1.6f, z);
            bool side = TankHitJudge.Judge(TankHold, TankForward, shooter, 50f) == TankHitResult.Side;
            Assert.AreEqual(side, TankTargetHint.InSideZone(TankHold, TankForward, shooter, 50f));
        }

        [Test]
        public void Texts_UseSameCountAsTimerLine()
        {
            var text = ScriptableObject.CreateInstance<GameText>();
            try
            {
                Assert.AreEqual("옆면 명중 1/2", TankTargetHint.HitText(text.tankHintHit, 1, 2));
                Assert.AreEqual("옆면 명중 2/2", TankTargetHint.HitText(text.tankHintHit, 2, 2));
                Assert.AreEqual("정면은 피해라 — 옆으로", text.tankHintFront);
                Assert.AreEqual("옆면 — 여기를 쏴라", text.tankHintSide);
                Assert.AreEqual("정면 — 튕김", text.tankHintRicochet);
            }
            finally { Object.DestroyImmediate(text); }
        }

        [Test]
        public void BrokenPattern_DoesNotThrow()
        {
            Assert.AreEqual("{0", TankTargetHint.HitText("{0", 1, 2));
            Assert.AreEqual("", TankTargetHint.HitText(null, 1, 2));
        }

        // 2026-11-29 (사용자 지시 "괄호가 지형 · 나무 너머로도 보임"): 보이는 쪽 면 · 시야 가림 · 깜박임 방지 규칙
        [Test]
        public void VisibleSide_FollowsTheCameraSide()
        {
            Assert.AreEqual(1f, TankTargetHint.VisibleSideSign(Vector3.zero, Vector3.right, new Vector3(10f, 1f, 0f)));
            Assert.AreEqual(-1f, TankTargetHint.VisibleSideSign(Vector3.zero, Vector3.right, new Vector3(-10f, 1f, 3f)));
            // 차체가 돌아 있으면 오른쪽 축도 같이 돈다
            Assert.AreEqual(-1f, TankTargetHint.VisibleSideSign(new Vector3(5f, 0f, 5f), Vector3.back, new Vector3(5f, 1f, 15f)));
        }

        [Test]
        public void Sight_BlockedByTerrain_ButNotByTheTankItself()
        {
            Assert.IsTrue(TankTargetHint.LineIsClear(false, false), "아무것도 안 맞음");
            Assert.IsTrue(TankTargetHint.LineIsClear(true, true), "전차 자기 몸은 가림이 아니다");
            Assert.IsFalse(TankTargetHint.LineIsClear(true, false), "지형 · 나무에 막힘");
        }

        [Test]
        public void EitherPointVisible_CountsAsVisible()
        {
            Assert.IsTrue(TankTargetHint.AnyClear(true, false));
            Assert.IsTrue(TankTargetHint.AnyClear(false, true));
            Assert.IsFalse(TankTargetHint.AnyClear(false, false));
        }

        [Test]
        public void HoldState_KeepsTheNewStateForThreeTenths()
        {
            float changedAt = -999f;
            bool shown = false;
            shown = TankTargetHint.HoldState(shown, true, 10f, ref changedAt, 0.3f);
            Assert.IsTrue(shown, "처음에는 바로 바뀐다");
            shown = TankTargetHint.HoldState(shown, false, 10.2f, ref changedAt, 0.3f);
            Assert.IsTrue(shown, "0.3초 안에는 유지");
            shown = TankTargetHint.HoldState(shown, false, 10.31f, ref changedAt, 0.3f);
            Assert.IsFalse(shown, "0.3초가 지나면 바뀐다");
            shown = TankTargetHint.HoldState(shown, true, 10.4f, ref changedAt, 0.3f);
            Assert.IsFalse(shown, "다시 0.3초 유지");
        }
    }
}
