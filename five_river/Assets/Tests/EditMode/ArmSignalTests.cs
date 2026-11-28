using FiveRivers.Narrative;
using NUnit.Framework;
using UnityEngine;

namespace FiveRivers.Tests
{
    // 2026-11-29 (사용자 지시 "손짓 애니메이션도 만들어서 넣어"): 아군 수신호(ArmSignal)의 키프레임 보간과 관절 제한.
    // 교범(FM 7-10, 1949, 부록 III)의 모양이 나오는지와 사람 팔의 범위를 넘지 않는지를 본다.
    public sealed class ArmSignalTests
    {
        static readonly ArmSignalKind[] Kinds =
        {
            ArmSignalKind.JoinMe, ArmSignalKind.Direction, ArmSignalKind.Down, ArmSignalKind.Welcome, ArmSignalKind.Hail
        };

        static ArmAxes At(ArmSignalKind kind, int key, float yaw = 0f)
        {
            ArmSignalMath.Solve(ArmSignalMath.Clip(kind)[key].pose, yaw, out var axes);
            return axes;
        }

        [Test]
        public void TheElbowForearmAndWristStayWithinAHumanArm()
        {
            var pose = new ArmPose(new Vector3(-1f, 0f, 0f), Vector3.forward, 200f, 170f, 120f);
            ArmSignalMath.Solve(pose, 0f, out var bent);
            Assert.AreEqual(ArmSignalMath.ElbowMost, Vector3.Angle(bent.upper, bent.fore), 0.05f);
            Assert.AreEqual(ArmSignalMath.WristFlexMost, Vector3.Angle(bent.fore, bent.finger), 0.05f);
            // T 자세에서 돌림 0은 손바닥 아래, 뒤침은 85도까지(손바닥이 앞을 향한다)
            pose.elbow = -30f; pose.wrist = 0f;
            ArmSignalMath.Solve(pose, 0f, out var straight);
            Assert.AreEqual(0f, Vector3.Angle(straight.upper, straight.fore), 0.1f);
            Assert.AreEqual(ArmSignalMath.SupinationMost, Vector3.Angle(Vector3.down, straight.palm), 0.05f);
            Assert.Greater(straight.palm.z, 0.9f);
            pose.supination = -170f;
            ArmSignalMath.Solve(pose, 0f, out var pronated);
            Assert.AreEqual(ArmSignalMath.PronationMost, Vector3.Angle(Vector3.down, pronated.palm), 0.05f);
            Assert.Less(pronated.palm.z, -0.9f);
            // 기준 자세 그대로: 위팔 왼쪽, 경첩 위, 손바닥 아래
            ArmSignalMath.Solve(new ArmPose(new Vector3(-1f, 0f, 0f), Vector3.forward, 0f, 0f, 0f), 0f, out var rest);
            Assert.Less(Vector3.Distance(rest.hinge, Vector3.up), 1e-4f);
            Assert.Less(Vector3.Distance(rest.palm, Vector3.down), 1e-4f);
            Assert.Less(Vector3.Distance(rest.foreUp, Vector3.down), 1e-4f);
        }

        [Test]
        public void EverySignalStaysAnArmAtEveryMomentAndDirection()
        {
            foreach (var kind in Kinds)
            {
                var keys = ArmSignalMath.Clip(kind);
                float length = keys[keys.Length - 1].time;
                for (float yaw = -ArmSignalMath.YawOut; yaw <= ArmSignalMath.YawAcross; yaw += 15f)
                    for (float t = 0f; t <= length; t += 0.05f)
                    {
                        ArmSignalMath.Sample(keys, t, out var pose);
                        ArmSignalMath.Solve(pose, yaw, out var x);
                        string where = $"{kind} t={t:0.00} yaw={yaw:0}";
                        Assert.AreEqual(1f, x.upper.magnitude, 1e-3f, where);
                        Assert.AreEqual(1f, x.fore.magnitude, 1e-3f, where);
                        Assert.AreEqual(1f, x.finger.magnitude, 1e-3f, where);
                        Assert.AreEqual(1f, x.palm.magnitude, 1e-3f, where);
                        Assert.AreEqual(0f, Vector3.Dot(x.upper, x.hinge), 1e-3f, where);
                        Assert.AreEqual(0f, Vector3.Dot(x.fore, x.foreUp), 1e-3f, where);
                        Assert.AreEqual(0f, Vector3.Dot(x.finger, x.palm), 1e-3f, where);
                        Assert.LessOrEqual(Vector3.Angle(x.upper, x.fore), ArmSignalMath.ElbowMost + 0.05f, where);
                        // 높이 든 위팔은 머리 쪽으로 넘어오지 않는다 (어깨가 귀를 뚫지 않게)
                        if (x.upper.y > 0.7f) Assert.LessOrEqual(x.upper.x, -0.1f, where);
                    }
            }
        }

        [Test]
        public void ARaisedUpperArmIsKeptOffTheHead()
        {
            ArmSignalMath.Solve(new ArmPose(new Vector3(0.3f, 1f, 0f), Vector3.forward, 10f, 0f, 0f), 0f, out var x);
            Assert.LessOrEqual(x.upper.x, -0.1f);
            Assert.Greater(x.upper.y, 0.9f);
            // 낮게 가슴 앞을 가로지르는 팔은 그대로 둔다
            var low = new Vector3(0.4f, -0.2f, 0.89f).normalized;
            Assert.Less(Vector3.Distance(low, ArmSignalMath.KeepOffHead(low)), 1e-5f);
        }

        [Test]
        public void JoinMe_ArmOutPalmUp_ThenTheForearmComesBackToHim()
        {
            var keys = ArmSignalMath.Clip(ArmSignalKind.JoinMe);
            var reach = At(ArmSignalKind.JoinMe, 0);
            Assert.Greater(reach.fore.z, 0.9f);     // 상대 쪽으로 뻗은 팔
            Assert.Less(Mathf.Abs(reach.fore.y), 0.25f);   // 수평
            Assert.Greater(reach.palm.y, 0.9f);     // 손바닥 위
            var pull = At(ArmSignalKind.JoinMe, 2);
            Assert.Greater(pull.fore.y, 0.9f);      // 팔뚝이 서고
            Assert.Less(pull.palm.z, -0.7f);        // 손바닥이 자기 쪽
            Assert.Less(pull.finger.z, 0f);
            Assert.AreEqual(3, ArmSignalMath.Repeats(ArmSignalKind.JoinMe));
            Assert.That(ArmSignalMath.Beat(ArmSignalKind.JoinMe), Is.InRange(0.5f, 0.8f));
            // 끝은 다시 뻗은 팔
            Assert.Greater(At(ArmSignalKind.JoinMe, keys.Length - 1).fore.z, 0.9f);
        }

        [Test]
        public void Direction_HandOverheadPalmThatWay_ThenDownToLevelThatWay()
        {
            var keys = ArmSignalMath.Clip(ArmSignalKind.Direction);
            var top = At(ArmSignalKind.Direction, 0);
            Assert.Greater(top.fore.y, 0.9f);
            Assert.Greater(top.palm.z, 0.8f);
            var level = At(ArmSignalKind.Direction, keys.Length - 1);
            Assert.Greater(level.fore.z, 0.95f);
            Assert.Less(Mathf.Abs(level.fore.y), 0.2f);
            // 왼쪽(서쪽)을 가리킬 때는 왼쪽으로
            var left = At(ArmSignalKind.Direction, keys.Length - 1, -90f);
            Assert.Less(left.fore.x, -0.95f);
            Assert.That(ArmSignalMath.Repeats(ArmSignalKind.Direction), Is.InRange(2, 4));
        }

        [Test]
        public void Down_ArmFortyFiveDegreesUpInTheBodyPlane_ThenToTheSide()
        {
            var keys = ArmSignalMath.Clip(ArmSignalKind.Down);
            var high = At(ArmSignalKind.Down, 0);
            Assert.Less(Mathf.Abs(high.upper.z), 0.05f);                    // 몸 평면
            Assert.AreEqual(45f, Vector3.Angle(high.upper, Vector3.up), 2f); // 수직에서 45도
            Assert.Less(high.upper.x, 0f);                                  // 왼쪽 바깥으로
            Assert.Less(high.palm.y, -0.6f);                                // 손바닥 아래
            var low = At(ArmSignalKind.Down, keys.Length - 1);
            Assert.Less(low.upper.y, -0.9f);
            Assert.AreEqual(3, ArmSignalMath.Repeats(ArmSignalKind.Down));
            Assert.That(ArmSignalMath.Beat(ArmSignalKind.Down), Is.InRange(0.5f, 0.8f));
        }

        [Test]
        public void Welcome_TheHandIsHeldHighAndCallsHimIn()
        {
            var up = At(ArmSignalKind.Welcome, 0);
            Assert.Greater(up.fore.y, 0.6f);
            Assert.Greater(up.fore.z, 0.3f);
            var call = At(ArmSignalKind.Welcome, 2);
            Assert.Less(call.finger.z, up.finger.z - 0.5f);   // 손이 자기 쪽으로 넘어온다
            Assert.That(ArmSignalMath.Beat(ArmSignalKind.Welcome), Is.InRange(0.5f, 0.8f));
            Assert.Greater(At(ArmSignalKind.Hail, 0).fore.y, 0.6f);
        }

        [Test]
        public void KeysAreJoinedSmoothly_AndHeldBeforeAndAfter()
        {
            var keys = ArmSignalMath.Clip(ArmSignalKind.JoinMe);
            for (int i = 1; i < keys.Length; i++) Assert.Greater(keys[i].time, keys[i - 1].time);
            ArmSignalMath.Sample(keys, -1f, out var before);
            Assert.AreEqual(keys[0].pose.elbow, before.elbow, 1e-4f);
            ArmSignalMath.Sample(keys, 99f, out var after);
            Assert.AreEqual(keys[keys.Length - 1].pose.elbow, after.elbow, 1e-4f);
            // 뻗은 팔(키 1)에서 당긴 팔(키 2)로: 가운데는 두 굽힘의 가운데, 출발 직후는 천천히
            float a = keys[1].pose.elbow, b = keys[2].pose.elbow;
            ArmSignalMath.Sample(keys, (keys[1].time + keys[2].time) * 0.5f, out var mid);
            Assert.AreEqual((a + b) * 0.5f, mid.elbow, 0.5f);
            ArmSignalMath.Sample(keys, Mathf.Lerp(keys[1].time, keys[2].time, 0.1f), out var early);
            Assert.Less(early.elbow - a, (b - a) * 0.1f);
            ArmSignalMath.Sample(keys, keys[2].time, out var at);
            Assert.AreEqual(b, at.elbow, 1e-3f);
        }

        [Test]
        public void TheSignalIsBlendedInAndOutOverAShortTime()
        {
            foreach (var kind in Kinds)
            {
                float d = ArmSignalMath.Duration(kind);
                Assert.AreEqual(0f, ArmSignalMath.Weight(0f, d));
                Assert.AreEqual(0f, ArmSignalMath.Weight(d, d));
                Assert.AreEqual(1f, ArmSignalMath.Weight(ArmSignalMath.BlendIn, d), 1e-4f);
                Assert.AreEqual(1f, ArmSignalMath.Weight(d - ArmSignalMath.BlendOut, d), 1e-4f);
                Assert.AreEqual(0.5f, ArmSignalMath.Weight(ArmSignalMath.BlendIn * 0.5f, d), 1e-4f);
                Assert.That(d, Is.InRange(2f, 5f), kind.ToString());
            }
            Assert.That(ArmSignalMath.BlendIn, Is.InRange(0.2f, 0.3f));
            Assert.That(ArmSignalMath.BlendOut, Is.InRange(0.2f, 0.3f));
        }

        [Test]
        public void TheLeftArmPointsOnlyWhereItCanReach()
        {
            Assert.AreEqual(-45f, ArmSignalMath.ClampYaw(-45f));
            Assert.AreEqual(ArmSignalMath.YawAcross, ArmSignalMath.ClampYaw(80f));       // 가슴을 가로질러서는 조금만
            Assert.AreEqual(-ArmSignalMath.YawOut, ArmSignalMath.ClampYaw(-170f));       // 왼쪽 뒤
            Assert.AreEqual(-ArmSignalMath.YawOut, ArmSignalMath.ClampYaw(150f));        // 오른쪽 뒤는 왼쪽 뒤로
        }
    }
}
