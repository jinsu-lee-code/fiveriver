using FiveRivers.Narrative;
using NUnit.Framework;
using UnityEngine;

namespace FiveRivers.Tests
{
    // 2026-11-29 (사용자 지시 "최만수가 죽었을때 지금 별감정이 안느껴지니까 슬픈감정이 느껴지게 설계해놔"):
    // 전사 연출의 느린 시간과 떨어지는 편지(MansuLetter)의 순수 계산.
    public sealed class MansuMourningTests
    {
        [Test]
        public void TimeSlowsAtTheHitAndComesBack()
        {
            Assert.AreEqual(1f, MansuFallDirector.SlowAt(-0.1f), 1e-4f);
            Assert.AreEqual(MansuFallDirector.SlowScale, MansuFallDirector.SlowAt(0.5f), 1e-4f);
            Assert.AreEqual(1f, MansuFallDirector.SlowAt(MansuFallDirector.SlowSeconds), 1e-4f);
            Assert.AreEqual(1f, MansuFallDirector.SlowAt(10f), 1e-4f);
            // 들어가고 나오는 길은 부드럽다(한 번에 뛰지 않는다)
            float before = MansuFallDirector.SlowAt(0.05f);
            Assert.Less(before, 1f);
            Assert.Greater(before, MansuFallDirector.SlowScale);
            float leaving = MansuFallDirector.SlowAt(MansuFallDirector.SlowSeconds - 0.2f);
            Assert.Greater(leaving, MansuFallDirector.SlowScale);
            Assert.Less(leaving, 1f);
        }

        [Test]
        public void TheLetterStartsInThePocketAndLandsOnTheSpot()
        {
            var from = new Vector3(1f, 1.2f, 0f);
            var to = new Vector3(1.5f, 0f, -0.6f);
            Assert.That(Vector3.Distance(MansuLetter.FallPosition(from, to, 0f, from), from), Is.LessThan(1e-4f));
            Assert.That(Vector3.Distance(MansuLetter.FallPosition(from, to, 1f, from), to), Is.LessThan(1e-4f));
            // 떨어지는 동안 바닥 아래로 내려가지 않고, 위로 솟지도 않는다
            for (float u = 0f; u <= 1f; u += 0.05f)
            {
                var p = MansuLetter.FallPosition(from, to, u, from);
                Assert.That(p.y, Is.InRange(to.y - 1e-4f, from.y + 1e-4f));
            }
        }

        [Test]
        public void TheLetterFlutterSettlesFlat()
        {
            var a = Quaternion.Euler(-80f, 0f, 0f);
            var b = Quaternion.Euler(0f, 40f, 0f);
            Assert.That(Quaternion.Angle(MansuLetter.FallRotation(a, b, 1f), b), Is.LessThan(0.01f));
            Assert.That(Quaternion.Angle(MansuLetter.FallRotation(a, b, 0f), a), Is.LessThan(0.01f));
        }

        [Test]
        public void TheLetterLandsBetweenHimAndTheCamera()
        {
            var body = new Vector3(-14f, 0.2f, 3f);
            var camera = new Vector3(-16f, 0.6f, 2f);
            var spot = MansuLetter.LandingPoint(body, camera, 0.75f);
            Assert.AreEqual(0.75f, Vector2.Distance(new Vector2(spot.x, spot.z), new Vector2(body.x, body.z)), 1e-3f);
            Assert.Less(Vector3.Distance(spot, camera), Vector3.Distance(body, camera));
        }
    }
}
