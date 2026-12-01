using FiveRivers.Combat;
using NUnit.Framework;
using UnityEngine;

namespace FiveRivers.Tests
{
    // 2026-12-01: 12-01 인물 동작 검수에서 "미뤄도 됨"으로 남은 셋 — 서 있기로 멈출 때 미끄러짐(StopGlide), 참호를 넘을 때 두 발 뜸
    // (StrideGrounding.CatchFloat), 정규군 서 있을 때 빈 주먹(RelaxedHands.Relax)
    public sealed class StopGlideTests
    {
        [Test]
        public void TheBodyKeepsTheFadingGaitsFootSpeed()
        {
            // 숙여 달리기 디딘 발 2.3 m/s(몸 크기 반영) · 재생 0.57: 멈춘 순간엔 걷던 1.3 m/s 그대로, 반쯤 섞이면 절반, 다 섞이면 0
            Assert.AreEqual(2.3f * 0.57f, StopGlide.BodySpeed(1f, 2.3f, 0.57f), 1e-5f);
            Assert.AreEqual(2.3f * 0.57f * 0.5f, StopGlide.BodySpeed(0.5f, 2.3f, 0.57f), 1e-5f);
            Assert.AreEqual(0f, StopGlide.BodySpeed(0f, 2.3f, 0.57f), 1e-6f);
            Assert.AreEqual(2.3f, StopGlide.BodySpeed(3f, 2.3f, 1f), 1e-5f);   // 비중은 1 을 넘지 않는다
            Assert.AreEqual(0f, StopGlide.BodySpeed(1f, -1f, 1f), 1e-6f);
        }

        [Test]
        public void GaitWeightFollowsTheCrossFade()
        {
            Assert.AreEqual(1f, StopGlide.GaitWeight(true, false, false, 0f));      // 걷는 중
            Assert.AreEqual(0f, StopGlide.GaitWeight(false, false, false, 0f));     // 서 있음
            Assert.AreEqual(0.75f, StopGlide.GaitWeight(true, true, false, 0.25f), 1e-6f); // 걸음 → 서 있기 1/4
            Assert.AreEqual(0.25f, StopGlide.GaitWeight(false, true, true, 0.25f), 1e-6f); // 서 있기 → 걸음 1/4
            Assert.AreEqual(1f, StopGlide.GaitWeight(true, true, true, 0.6f));      // 걸음 → 다른 걸음
            Assert.AreEqual(0f, StopGlide.GaitWeight(true, true, false, 1.4f));     // 진행은 0~1 로 자른다
        }

        [Test]
        public void TheGlideIsShort()
        {
            // 오프닝 분대원: 1.3 m/s, 섞기 0.25초(애니메이터 시간), 재생 1.3 → 실제 0.19초 동안 약 0.125 m
            Assert.AreEqual(0.125f, StopGlide.Distance(1.3f, 0.25f, 1.3f), 1e-4f);
            // 고지 아군: 1.3 m/s, 섞기 0.3초, 재생 0.54 → 약 0.36 m 이하
            Assert.Less(StopGlide.Distance(1.3f, 0.3f, 0.54f), 0.37f);
            Assert.Greater(StopGlide.MostSeconds, 0.3f / 0.5f);   // 가장 느린 재생(0.5)의 섞기 시간보다 길다: 섞기 도중에 끊지 않는다
        }
    }

    public sealed class StrideGroundingTests
    {
        const float Rest = 0.05f;

        [Test]
        public void BothFeetHighAreSetDownAtOnce()
        {
            // 참호 출구에서 낮은 발끝이 쉴 때보다 0.40 m 위(11-30 점검 최대 47 cm): 그 자리에서 FloatAllow 만 남기고 내린다
            float o = StrideGrounding.CatchFloat(0f, Rest + 0.40f, Rest);
            Assert.AreEqual(-(0.40f - StrideGrounding.FloatAllow), o, 1e-5f);
            // 아무리 높아도 CatchMost 까지만
            Assert.AreEqual(-StrideGrounding.CatchMost, StrideGrounding.CatchFloat(0f, Rest + 2f, Rest), 1e-5f);
        }

        [Test]
        public void ARunsOwnFlightIsLeftAlone()
        {
            // 디딘 발 높이 그대로 · 두 발 뜬 순간 몇 cm: 손대지 않는다 (창이 따라간 offset 그대로)
            Assert.AreEqual(-0.08f, StrideGrounding.CatchFloat(-0.08f, Rest + 0.08f, Rest), 1e-6f);
            Assert.AreEqual(-0.08f, StrideGrounding.CatchFloat(-0.08f, Rest + 0.08f + 0.06f, Rest), 1e-6f);
            Assert.AreEqual(0.05f, StrideGrounding.CatchFloat(0.05f, Rest - 0.05f, Rest), 1e-6f);   // 오르막에서 들어 올린 몸은 창의 몫
        }

        [Test]
        public void ABodyLoweredTooFarComesBackUpButNotAboveZero()
        {
            // 0.30 m 내려 둔 사이 땅이 다시 올라와 낮은 발끝이 쉴 때보다 0.20 m 아래: 묻힘 SinkAllow 까지 바로 올린다
            float o = StrideGrounding.CatchFloat(-0.30f, Rest + 0.10f, Rest);
            Assert.AreEqual(Rest - StrideGrounding.SinkAllow, Rest + 0.10f + o, 1e-5f);
            // 내리지 않은 몸(0)은 올리지 않는다
            Assert.AreEqual(0f, StrideGrounding.CatchFloat(0f, Rest - 0.2f, Rest), 1e-6f);
            Assert.AreEqual(0f, StrideGrounding.CatchFloat(-0.05f, Rest - 0.3f, Rest), 1e-6f);
        }
    }

    public sealed class RelaxedHandsTests
    {
        [Test]
        public void TheFistOpensToTheShareAndOnlyWhileStanding()
        {
            var rest = Quaternion.identity;
            var fist = Quaternion.AngleAxis(80f, Vector3.right);
            // 서 있기 비중 0: 클립 그대로
            Assert.Less(Quaternion.Angle(fist, RelaxedHands.Relax(rest, fist, 0.4f, 0f)), 0.01f);
            // 다 서 있음: 주먹 굽힘의 40%(32°), 같은 쪽으로
            var relaxed = RelaxedHands.Relax(rest, fist, 0.4f, 1f);
            Assert.AreEqual(32f, Quaternion.Angle(rest, relaxed), 0.05f);
            Assert.AreEqual(48f, Quaternion.Angle(fist, relaxed), 0.05f);
            // 반쯤 섞이는 중: 그 사이
            float half = Quaternion.Angle(rest, RelaxedHands.Relax(rest, fist, 0.4f, 0.5f));
            Assert.That(half, Is.InRange(55f, 57f));
        }

        [Test]
        public void TheArmsComeDownWithTheStandingWeight()
        {
            // 걷는 동안(서 있기 비중 0)은 클립 그대로, 다 서면 내린 팔, 그 사이는 가운데 — 섞는 동안 튀지 않는다
            var clip = Quaternion.AngleAxis(70f, Vector3.right);
            var hung = Quaternion.identity;
            Assert.Less(Quaternion.Angle(clip, RelaxedHands.Hang(clip, hung, 0f)), 0.01f);
            Assert.Less(Quaternion.Angle(hung, RelaxedHands.Hang(clip, hung, 1f)), 0.01f);
            Assert.AreEqual(35f, Quaternion.Angle(hung, RelaxedHands.Hang(clip, hung, 0.5f)), 0.05f);
            float last = 70f;
            for (int i = 1; i <= 10; i++)
            {
                float now = Quaternion.Angle(hung, RelaxedHands.Hang(clip, hung, i / 10f));
                Assert.LessOrEqual(now, last + 1e-3f);   // 비중이 오르면 팔은 내려가기만 한다
                Assert.Less(last - now, 12f);             // 한 단계(비중 0.1)에 12° 넘게 움직이지 않는다
                last = now;
            }
            Assert.Less(Quaternion.Angle(hung, RelaxedHands.Hang(clip, hung, 3f)), 0.01f);   // 비중은 0~1 로 자른다
        }
    }

    public sealed class PorterTrainPoseTests
    {
        [Test]
        public void TheModelTurnsWithTheKneelClipsWeight()
        {
            // 걷기 클립만: ModelYaw, 무릎 클립만: KneelYaw, 절반씩 섞이면 그 가운데 각도(가까운 쪽으로 돈다)
            Assert.AreEqual(FiveRivers.Narrative.PorterTrain.ModelYaw, FiveRivers.Narrative.PorterTrain.ModelYawFor(0f), 1e-4f);
            Assert.AreEqual(FiveRivers.Narrative.PorterTrain.KneelYaw, FiveRivers.Narrative.PorterTrain.ModelYawFor(1f), 1e-4f);
            float mid = (FiveRivers.Narrative.PorterTrain.ModelYaw + FiveRivers.Narrative.PorterTrain.KneelYaw) * 0.5f;
            Assert.AreEqual(mid, FiveRivers.Narrative.PorterTrain.ModelYawFor(0.5f), 1e-3f);
            Assert.AreEqual(FiveRivers.Narrative.PorterTrain.KneelYaw, FiveRivers.Narrative.PorterTrain.ModelYawFor(2f), 1e-4f);
            Assert.AreEqual(FiveRivers.Narrative.PorterTrain.ModelYaw, FiveRivers.Narrative.PorterTrain.ModelYawFor(-1f), 1e-4f);
        }

        [Test]
        public void TheJigeSitsByBodySizeAndRestsOnTheGround()
        {
            // 맞춘 크기(1.5)에서는 값 그대로, 작은 몸(뒷사람 0.97배)에서는 그만큼 가까이
            var fit = FiveRivers.Narrative.PorterTrain.CarryOffset(FiveRivers.Narrative.PorterTrain.CarryFitScale);
            Assert.AreEqual(FiveRivers.Narrative.PorterTrain.CarryBehind, fit.x, 1e-5f);
            Assert.AreEqual(FiveRivers.Narrative.PorterTrain.CarryDown, fit.y, 1e-5f);
            var small = FiveRivers.Narrative.PorterTrain.CarryOffset(FiveRivers.Narrative.PorterTrain.CarryFitScale * 0.97f);
            Assert.AreEqual(fit.x * 0.97f, small.x, 1e-5f);
            Assert.AreEqual(fit.y * 0.97f, small.y, 1e-5f);
            // 다리 끝이 땅 아래 7 cm: 7 cm 올린다. 땅 위(걷는 동안)는 그대로
            Assert.AreEqual(0.07f, FiveRivers.Narrative.PorterTrain.LiftOntoGround(-0.07f, 0f), 1e-6f);
            Assert.AreEqual(0f, FiveRivers.Narrative.PorterTrain.LiftOntoGround(0.29f, 0f), 1e-6f);
        }


        [Test]
        public void TheJigeStandsAlongTheSpineStrapsToTheChest()
        {
            // 지게 메시: 기둥이 모델 +Z(위쪽 끝), 멜빵이 +Y 면, 상자가 -Y 면
            var up = new Vector3(0f, 0.9f, 0.43f).normalized;                 // 앞으로 숙인 척추
            var fwd = Vector3.ProjectOnPlane(Vector3.forward, up).normalized;  // 가슴이 향한 쪽
            var carried = FiveRivers.Narrative.PorterTrain.JigeRotation(up, fwd, 0f);
            Assert.Less(Vector3.Angle(carried * Vector3.forward, up), 0.05f);   // 기둥은 척추를 따라
            Assert.Less(Vector3.Angle(carried * Vector3.up, fwd), 0.05f);       // 멜빵 면은 등 쪽(가슴 방향)
            Assert.Less(Vector3.Angle(carried * Vector3.down, -fwd), 0.05f);    // 상자는 뒤
            // 내려놓은 지게: 위쪽이 뒤로 DropLean 도 기울고 여전히 거의 선다
            var dropped = FiveRivers.Narrative.PorterTrain.JigeRotation(Vector3.up, Vector3.forward, FiveRivers.Narrative.PorterTrain.DropLean);
            var post = dropped * Vector3.forward;
            Assert.AreEqual(FiveRivers.Narrative.PorterTrain.DropLean, Vector3.Angle(post, Vector3.up), 0.05f);
            Assert.Less(post.z, 0f);                                            // 사람 반대쪽(뒤)으로 기운다
            Assert.Greater(post.y, 0.9f);
        }
    }

    public sealed class ApproachRearTests
    {
        [Test]
        public void TheRearManWaitsBehindThePlayerAndDoesNotDither()
        {
            float stop = FiveRivers.Narrative.ApproachDirector.RearStop, start = FiveRivers.Narrative.ApproachDirector.RearStart;
            Assert.Less(stop, start);
            // 출발 자리(플레이어 뒤 2.2 m)에서는 플레이어가 걷기 전까지 기다린다
            Assert.IsTrue(FiveRivers.Narrative.ApproachDirector.RearHolds(-2.2f, true));
            // 플레이어가 앞서 벌어지면 따라 걷는다
            Assert.IsFalse(FiveRivers.Narrative.ApproachDirector.RearHolds(-(start + 0.1f), true));
            // 걷는 중에는 뒤 RearStop 까지 다가가야 선다: 그 사이(예: 뒤 2 m)에서는 걷던 사람은 걷고 서 있던 사람은 서 있다
            Assert.IsFalse(FiveRivers.Narrative.ApproachDirector.RearHolds(-2f, false));
            Assert.IsTrue(FiveRivers.Narrative.ApproachDirector.RearHolds(-2f, true));
            Assert.IsTrue(FiveRivers.Narrative.ApproachDirector.RearHolds(-(stop - 0.1f), false));
            // 플레이어를 지나쳐 앞사람 자리로 가지 않는다
            Assert.IsTrue(FiveRivers.Narrative.ApproachDirector.RearHolds(0.5f, false));
        }


    }
}
