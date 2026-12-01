using FiveRivers.Combat;
using FiveRivers.Narrative;
using NUnit.Framework;
using UnityEngine;

namespace FiveRivers.Tests
{
    // 2026-12-01: AA 검수 반려 4항목(사망 · 트럭 하차 · 지게 내리기 · 탄약수 장전)을 고친 순수 계산
    public sealed class AaMotionRejectTests
    {
        [Test]
        public void AFallingBodyIsNeverFasterThanGravity()
        {
            // 정지에서 한 프레임(1/60초): 0.5 g t² — 1.4 mm. 2 m/s 로 떨어지던 중 0.1초: 0.2 + 0.049 m
            Assert.AreEqual(0.5f * 9.81f / 3600f, LyingBodyRest.MaxDrop(0f, 1f / 60f), 1e-6f);
            Assert.AreEqual(0.2f + 0.5f * 9.81f * 0.01f, LyingBodyRest.MaxDrop(2f, 0.1f), 1e-5f);
            Assert.AreEqual(0.5f * 9.81f * 0.01f, LyingBodyRest.MaxDrop(-3f, 0.1f), 1e-5f);   // 올라가던 속도는 0 으로
            // 최만수 측정: 0.18초에 골반 0.43 m 는 정지에서 중력으로 갈 수 있는 0.16 m 를 넘는다
            Assert.Greater(0.43f, LyingBodyRest.MaxDrop(0f, 0.18f));
        }

        [Test]
        public void TheStudentSitsOnTheTailgateBeforeHeComesDown()
        {
            var start = DawnTruckSequence.SitCurves(0f);
            Assert.AreEqual(0f, start.x, 1e-5f); Assert.AreEqual(0f, start.y, 1e-5f);
            var seated = DawnTruckSequence.SitCurves(DawnTruckSequence.SitTo);
            Assert.AreEqual(1f, seated.x, 1e-5f); Assert.AreEqual(1f, seated.y, 1e-5f);
            // 앉아 있는 동안은 그대로
            Assert.AreEqual(1f, DawnTruckSequence.SitCurves((DawnTruckSequence.SitTo + DawnTruckSequence.SitPushAt) * 0.5f).x, 1e-5f);
            // 손은 엉덩이보다 늦게 짚기 시작한다
            Assert.Less(DawnTruckSequence.SitCurves(DawnTruckSequence.SitHandsFrom).y, 0.01f);
            Assert.Greater(DawnTruckSequence.SitCurves(DawnTruckSequence.SitHandsFrom).x, 0f);
            // 2026-12-01 재검수 반영: 손으로 짚은 채 PushSlide 동안 엉덩이를 밀어낸다(앉음 · 손 그대로) → 0.1초 뒤 손을 떼고,
            // 다리는 떨어지는 동안 LegsOpenSeconds 에 걸쳐 펴진다
            float slid = DawnTruckSequence.SitPushAt + DawnTruckSequence.PushSlide;
            Assert.AreEqual(1f, DawnTruckSequence.SitCurves(slid - 0.01f).x, 1e-5f);
            Assert.AreEqual(1f, DawnTruckSequence.SitCurves(slid - 0.01f).y, 1e-5f);
            Assert.AreEqual(0f, DawnTruckSequence.SitCurves(slid + 0.1f).y, 1e-5f);
            Assert.Greater(DawnTruckSequence.SitCurves(slid + 0.1f).x, 0f, "legs still opening when the hands leave");
            Assert.AreEqual(0f, DawnTruckSequence.SitCurves(slid + DawnTruckSequence.LegsOpenSeconds).x, 1e-5f);
        }

        [Test]
        public void ALandingIsTakenOnTheKnees()
        {
            // 1.4 m 를 수직 속도 0 에서 떨어지는 시간
            Assert.AreEqual(Mathf.Sqrt(2f * 1.4f / 9.81f), DawnTruckSequence.FlightTime(1.4f), 1e-5f);
            Assert.AreEqual(0f, DawnTruckSequence.FlightTime(-1f), 1e-6f);
            // 닿고 0.12초에 가장 깊이 굽히고, LandRecover 에 다 일어선다
            float land = 1f;
            Assert.AreEqual(0.62f, DawnTruckSequence.DismountCurves(land + 0.12f, 0.5f, land).x, 1e-3f);
            Assert.AreEqual(0f, DawnTruckSequence.DismountCurves(land + DawnTruckSequence.LandRecover, 0.5f, land).x, 1e-3f);
            Assert.Less(DawnTruckSequence.DismountCurves(land - 0.01f, 0.5f, land).x, 0.1f);   // 공중에서는 다리를 편다(앉은 자세 아님)
        }

        [Test]
        public void TheJigeOnlyTipsAfterHeHasLeftItAndTipsFasterAndFaster()
        {
            Assert.AreEqual(0f, PorterTrain.TipShare(-1f), 1e-6f);
            Assert.AreEqual(0f, PorterTrain.TipShare(0f), 1e-6f);
            Assert.AreEqual(0.25f, PorterTrain.TipShare(PorterTrain.TipSeconds * 0.5f), 1e-4f);
            Assert.AreEqual(1f, PorterTrain.TipShare(PorterTrain.TipSeconds * 3f), 1e-6f);
            // 멜빵을 다 벗고 일어서기 시작한 뒤에야 기운다
            Assert.Greater(PorterTrain.TipAfter, PorterTrain.KneelSeconds * 0.4f);
        }

        [Test]
        public void TheLoadersHandsFindTheRealTubeOnlyWhileLoading()
        {
            Assert.AreEqual(0f, LoaderTeamDirector.ReachShare(-1f), 1e-6f);
            Assert.AreEqual(0f, LoaderTeamDirector.ReachShare(0.1f), 1e-6f);
            Assert.AreEqual(1f, LoaderTeamDirector.ReachShare(1.2f), 1e-6f);
            Assert.AreEqual(0f, LoaderTeamDirector.ReachShare(2.3f), 1e-6f);
            // 손바닥이 로켓 축의 어디에 오나: 꼬리에서 축을 따라 잰 거리, 몸통 안쪽(15~85%)으로 묶음
            Assert.AreEqual(0.3f, LoaderTeamDirector.AlongAxis(Vector3.zero, Vector3.forward, new Vector3(0.05f, 0f, 0.3f), 0.6f), 1e-5f);
            Assert.AreEqual(0.09f, LoaderTeamDirector.AlongAxis(Vector3.zero, Vector3.forward, new Vector3(0f, 0f, -1f), 0.6f), 1e-5f);
            Assert.AreEqual(0.51f, LoaderTeamDirector.AlongAxis(Vector3.zero, Vector3.forward, new Vector3(0f, 0f, 5f), 0.6f), 1e-5f);
        }
    }
}
