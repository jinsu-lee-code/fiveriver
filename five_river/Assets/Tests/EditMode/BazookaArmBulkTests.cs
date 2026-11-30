using FiveRivers.Combat;
using NUnit.Framework;
using UnityEngine;

namespace FiveRivers.Tests
{
    // ArmBulk (BazookaArmBulk 의 순수 계산) — 바주카 1인칭 아래팔 소매 굵히기, 2026-11-18
    public class BazookaArmBulkTests
    {
        static readonly string[] Names = { "mixamorig:LeftArm", "mixamorig:LeftForeArm", "mixamorig:LeftHand", "mixamorig:LeftHandIndex1" };

        // Bind poses with the joints on the +z axis: upper (0,0,-.27), elbow (0,0,0), wrist (0,0,.2), index knuckle (0,0,.29).
        static Matrix4x4[] Binds() => new[]
        {
            Matrix4x4.Translate(new Vector3(0f, 0f, -.27f)).inverse,
            Matrix4x4.Translate(Vector3.zero).inverse,
            Matrix4x4.Translate(new Vector3(0f, 0f, .2f)).inverse,
            Matrix4x4.Translate(new Vector3(0f, 0f, .29f)).inverse,
        };

        static BoneWeight On(int bone) => new BoneWeight { boneIndex0 = bone, weight0 = 1f };

        static float Radius(Vector3 v) => new Vector2(v.x, v.y).magnitude;

        [Test]
        public void FindsForearmAndHand_NotFingers()
        {
            Assert.IsTrue(ArmBulk.FindForearm(Names, out int fore, out int hand));
            Assert.AreEqual(1, fore);
            Assert.AreEqual(2, hand);
            Assert.IsFalse(ArmBulk.FindForearm(new[] { "Spine", "LeftArm" }, out _, out _));
        }

        // 2026-11-18: each arm skin lists the whole skeleton; the right sleeve must take the right forearm
        [Test]
        public void FindsTheForearmTheMeshIsSkinnedTo()
        {
            var names = new[] { "mixamorig:LeftForeArm", "mixamorig:LeftHand", "mixamorig:RightForeArm", "mixamorig:RightHand" };
            var weights = new[] { On(2), On(2), On(3), new BoneWeight { boneIndex0 = 0, weight0 = .1f, boneIndex1 = 2, weight1 = .9f } };
            Assert.IsTrue(ArmBulk.FindForearm(names, weights, out int fore, out int hand));
            Assert.AreEqual(2, fore);
            Assert.AreEqual(3, hand);
        }

        [Test]
        public void JointPosition_ReadsBindPose()
        {
            var p = ArmBulk.JointPosition(Binds()[2]);
            Assert.AreEqual(.2f, p.z, 1e-5f);
        }

        [Test]
        public void MidForearm_GrowsBySquareRootOfPad()
        {
            var curve = BazookaArmBulk.DefaultPad();
            var v = new Vector3(.03f, 0f, .1f);   // t = .5, radius 3 cm
            var moved = ArmBulk.Pad(v, Vector3.zero, new Vector3(0f, 0f, .2f), 0f, curve, 1f, .4f, .6f);
            float expected = Mathf.Sqrt(.03f * .03f + curve.Evaluate(.5f) * curve.Evaluate(.5f));
            Assert.AreEqual(expected, Radius(moved), 1e-5f);
            Assert.AreEqual(v.z, moved.z, 1e-6f, "moves only across the bone, never along it");
        }

        [Test]
        public void ThinSide_GrowsMoreThanWideSide()
        {
            var curve = BazookaArmBulk.DefaultPad();
            var wide = ArmBulk.Pad(new Vector3(.036f, 0f, .1f), Vector3.zero, new Vector3(0f, 0f, .2f), 0f, curve, 1f, .4f, .6f);
            var thin = ArmBulk.Pad(new Vector3(0f, .025f, .1f), Vector3.zero, new Vector3(0f, 0f, .2f), 0f, curve, 1f, .4f, .6f);
            Assert.Greater(Radius(thin) / .025f, Radius(wide) / .036f, "the flat forearm becomes rounder, like a cloth sleeve");
        }

        [Test]
        public void HandSkin_ElbowRoll_AndUpperArm_AreUntouched()
        {
            var curve = BazookaArmBulk.DefaultPad();
            var elbow = Vector3.zero; var wrist = new Vector3(0f, 0f, .2f);
            var palm = new Vector3(.04f, 0f, .23f);
            Assert.AreEqual(palm, ArmBulk.Pad(palm, elbow, wrist, 1f, curve, 1f, .4f, .6f), "hand weight 1");
            var cuff = new Vector3(.03f, 0f, .19f);
            Assert.AreEqual(cuff, ArmBulk.Pad(cuff, elbow, wrist, .6f, curve, 1f, .4f, .6f), "hand weight at skinTo");
            var roll = new Vector3(.065f, 0f, .015f);   // t .075: the rolled sleeve bunch at the elbow
            Assert.AreEqual(roll, ArmBulk.Pad(roll, elbow, wrist, 0f, curve, 1f, .4f, .6f));
            var upper = new Vector3(.05f, 0f, -.1f);
            Assert.AreEqual(upper, ArmBulk.Pad(upper, elbow, wrist, 0f, curve, 1.2f, .4f, .6f), "outside the curve's keys even with gain");
        }

        [Test]
        public void ZeroPadAndUnitGain_IsIdentity()
        {
            var flat = new AnimationCurve(new Keyframe(0f, 0f), new Keyframe(1.15f, 0f));
            var v = new Vector3(.02f, -.017f, .13f);
            Assert.AreEqual(v, ArmBulk.Pad(v, Vector3.zero, new Vector3(0f, 0f, .2f), 0f, flat, 1f, .4f, .6f));
        }

        [Test]
        public void Apply_MovesOnlyForearmCloth_AndReportsMaxMove()
        {
            var vertices = new[]
            {
                new Vector3(.03f, 0f, .1f),    // forearm
                new Vector3(0f, .025f, .16f),  // forearm, wrist side
                new Vector3(.04f, 0f, .25f),   // palm
                new Vector3(.06f, 0f, -.1f),   // upper arm
            };
            var weights = new[] { On(1), On(1), On(2), On(0) };
            var moved = ArmBulk.Apply(vertices, weights, Names, Binds(), BazookaArmBulk.DefaultPad(), 1f, .4f, .6f, out float max);
            Assert.IsNotNull(moved);
            Assert.Greater(Radius(moved[0]), .03f);
            Assert.Greater(Radius(moved[1]), .025f);
            Assert.AreEqual(vertices[2], moved[2]);
            Assert.AreEqual(vertices[3], moved[3]);
            Assert.Greater(max, 0f);
            Assert.LessOrEqual(max, .031f + 1e-4f, "never more than the largest pad");
        }

        [Test]
        public void Apply_RefusesWrongUnits()
        {
            var binds = Binds();
            binds[2] = Matrix4x4.Translate(new Vector3(0f, 0f, 20f)).inverse;   // a centimetre-unit mesh: forearm 20 "m"
            var moved = ArmBulk.Apply(new[] { Vector3.zero }, new[] { On(1) }, Names, binds, BazookaArmBulk.DefaultPad(), 1f, .4f, .6f, out _);
            Assert.IsNull(moved);
        }

        // 2026-11-29 (사용자 지시 "바주카 손도 너무 굵고"): 걷은 소매의 맨살 아래팔에는 긴 소매용 두께를 더하지 않는다
        [Test]
        public void RolledSleeve_BareForearmIsNotPaddedLikeCloth_AndTheWristIsLeftAlone()
        {
            var cloth = BazookaArmBulk.DefaultPad();
            var bare = BazookaArmBulk.DefaultRolledPad();
            Vector3 elbow = Vector3.zero, wrist = new Vector3(0f, 0f, .2f);
            var mid = new Vector3(.0357f, 0f, .1f);        // t .5, 둘레 22.4 cm
            float clothMid = Radius(ArmBulk.Pad(mid, elbow, wrist, 0f, cloth, 1f, .4f, .6f));
            float bareMid = Radius(ArmBulk.Pad(mid, elbow, wrist, 0f, bare, 1f, .4f, .6f));
            Assert.Less(bareMid * 2f * Mathf.PI, .245f, "가운데 둘레는 사람 아래팔(약 25 cm, 메시 단위)보다 굵지 않다");
            Assert.Greater(clothMid * 2f * Mathf.PI, .29f, "긴 소매용은 29 cm 를 넘었다");
            foreach (float t in new[] { .86f, .95f, 1f, 1.1f })
            {
                var v = new Vector3(.024f, 0f, .2f * t);
                Assert.AreEqual(v, ArmBulk.Pad(v, elbow, wrist, 0f, bare, 1f, .4f, .6f), "손목 쪽(t " + t + ")은 원본 그대로");
            }
            var band = new Vector3(.05f, 0f, .2f * .1f);   // 접힌 띠 (f 0.14 까지)
            Assert.AreEqual(band, ArmBulk.Pad(band, elbow, wrist, 0f, bare, 1f, .4f, .6f));
        }

        // 2026-11-29 (사용자 지시 "손도 너무크고 사람손이라고 느껴지는 요소가 적은거 같으니까 고치고"): 손목 앞 턱 펴기
        [Test]
        public void WristStep_IsEasedTowardTheWristRadius_AndThinSkinHandAndElbowAreLeftAlone()
        {
            var verts = new[]
            {
                new Vector3(.036f, 0f, .08f),    // t .40: 시작 전 — 그대로
                new Vector3(.033f, 0f, .15f),    // t .75: 턱 — 손목 굵기를 넘는 0.8 cm 의 0.3배만 남음
                new Vector3(.020f, 0f, .15f),    // t .75 인데 손목보다 가늘다 — 그대로
                new Vector3(.033f, 0f, .19f),    // t .95: 손목 — 그대로
                new Vector3(.040f, 0f, .15f),    // 손 피부 — 그대로
            };
            var weights = new[] { On(1), On(1), On(1), On(1), On(2) };
            var before = (Vector3[])verts.Clone();
            var moved = ArmBulk.EaseWristStep(verts, weights, Names, Binds(), .45f, .74f, .80f, .025f, .3f, .4f, .6f);
            Assert.IsNotNull(moved);
            Assert.AreEqual(before[0], verts[0]); Assert.IsFalse(moved[0]);
            Assert.AreEqual(.025f + .008f * .3f, Radius(verts[1]), 1e-5f); Assert.IsTrue(moved[1]);
            Assert.AreEqual(before[1].z, verts[1].z, 1e-6f, "뼈 축 방향으로는 움직이지 않는다");
            Assert.AreEqual(before[2], verts[2]);
            Assert.AreEqual(before[3], verts[3]);
            Assert.AreEqual(before[4], verts[4]);
        }

        [Test]
        public void SmoothNormals_RecomputesOnlyMarkedVertices_AndWeldsSplitOnes()
        {
            // 두 삼각형이 한 변을 나눠 쓰되 그 변의 정점이 UV 솔기처럼 둘로 갈라져 있다: 0-1-2, 3-4-5 (3 = 1, 5 = 2 와 같은 자리)
            var original = new[] { new Vector3(0, 0, 0), new Vector3(1, 0, 0), new Vector3(0, 1, 0), new Vector3(1, 0, 0), new Vector3(1, 1, 0), new Vector3(0, 1, 0) };
            var moved = (Vector3[])original.Clone();
            moved[4] = new Vector3(1, 1, 1);   // 둘째 삼각형이 접힌다
            var normals = new[] { Vector3.forward, Vector3.forward, Vector3.forward, Vector3.forward, Vector3.forward, Vector3.forward };
            var changed = new[] { false, true, false, true, true, false };
            var result = ArmBulk.SmoothNormals(moved, original, new[] { 0, 1, 2, 3, 4, 5 }, normals, changed);
            Assert.AreEqual(Vector3.forward, result[0], "표시 안 된 정점은 그대로");
            Assert.AreEqual(result[1], result[3], "같은 자리의 갈라진 정점은 같은 노멀");
            Assert.AreEqual(1f, result[1].magnitude, 1e-5f);
            Assert.AreNotEqual(Vector3.forward, result[1], "접힌 면이 섞인다");
        }

        // 2026-11-29 (사용자 지시 "바주카 손이 아직도 팔하고 언밸런스 한 부분 이 있는데 그런 부분도 마저 수정해"): 손목 · 손가락 굵히기
        [Test]
        public void Wrist_IsFilledAroundTheForearmAxis_AndEasesOutTowardTheForearmAndThePalm()
        {
            var verts = new[]
            {
                new Vector3(.03f, 0f, .12f),     // t .60: 시작 전 — 그대로
                new Vector3(.022f, 0f, .18f),    // t .90: 손목 — 1.17배
                new Vector3(0f, .018f, .2f),     // t 1.0: 손목(손 가중치) — 1.17배
                new Vector3(.03f, 0f, .24f),     // t 1.20: 손바닥 — 그대로
            };
            var weights = new[] { On(1), On(1), On(2), On(2) };
            var before = (Vector3[])verts.Clone();
            Assert.IsTrue(ArmBulk.FillWrist(verts, weights, Names, Binds(), .70f, .86f, 1f, 1.14f, 1.17f));
            Assert.AreEqual(before[0], verts[0]);
            Assert.AreEqual(.022f * 1.17f, Radius(verts[1]), 1e-5f);
            Assert.AreEqual(.018f * 1.17f, Radius(verts[2]), 1e-5f);
            Assert.AreEqual(before[2].z, verts[2].z, 1e-6f, "뼈 축 방향으로는 움직이지 않는다");
            Assert.AreEqual(before[3], verts[3]);
        }

        [Test]
        public void Fingers_GrowInGirthNotLength_ByTheirFingerWeight_AndThePalmIsLeftAlone()
        {
            var names = new[] { "mixamorig:LeftForeArm", "mixamorig:LeftHand", "mixamorig:LeftHandIndex1", "mixamorig:LeftHandIndex2" };
            var binds = new[]
            {
                Matrix4x4.Translate(Vector3.zero).inverse, Matrix4x4.Translate(new Vector3(0f, 0f, .2f)).inverse,
                Matrix4x4.Translate(new Vector3(0f, 0f, .29f)).inverse, Matrix4x4.Translate(new Vector3(0f, 0f, .32f)).inverse,
            };
            var verts = new[]
            {
                new Vector3(.008f, 0f, .30f),    // 검지 첫 마디 살 — 1.1배
                new Vector3(0f, .008f, .33f),    // 검지 둘째 마디 살(다음 관절이 없어 앞 방향을 씀) — 1.1배
                new Vector3(.008f, 0f, .29f),    // 손바닥과 반씩 — 1.05배
                new Vector3(.04f, 0f, .25f),     // 손바닥 — 그대로
            };
            var weights = new[] { On(2), On(3), new BoneWeight { boneIndex0 = 1, weight0 = .5f, boneIndex1 = 2, weight1 = .5f }, On(1) };
            var before = (Vector3[])verts.Clone();
            Assert.AreEqual(3, ArmBulk.ThickenFingers(verts, weights, names, binds, 1.1f));
            Assert.AreEqual(.0088f, Radius(verts[0]), 1e-6f);
            Assert.AreEqual(.0088f, Radius(verts[1]), 1e-6f);
            Assert.AreEqual(.0084f, Radius(verts[2]), 1e-6f);
            for (int i = 0; i < 3; i++) Assert.AreEqual(before[i].z, verts[i].z, 1e-6f, "길이는 그대로");
            Assert.AreEqual(before[3], verts[3]);
        }

        // 2026-11-29 (사용자 지시 "바주카 손하고 아래팔 고쳐놔"): 아래팔 · 손 · 손가락 뼈를 바인드 공간에서 늘인다
        [Test]
        public void Lengthen_StretchesForearmPalmAndFingers_EvenlyAlongEachBone()
        {
            var names = new[] { "mixamorig:LeftArm", "mixamorig:LeftForeArm", "mixamorig:LeftHand", "mixamorig:LeftHandMiddle1",
                "mixamorig:LeftHandMiddle2", "mixamorig:LeftHandMiddle3", "mixamorig:LeftHandMiddle4" };
            float[] z = { -.27f, 0f, .2f, .29f, .315f, .34f, .36f };
            var binds = new Matrix4x4[z.Length];
            for (int b = 0; b < z.Length; b++) binds[b] = Matrix4x4.Translate(new Vector3(0f, 0f, z[b])).inverse;
            var verts = new[]
            {
                new Vector3(.04f, 0f, -.1f),    // 0 위팔
                new Vector3(.04f, 0f, .1f),     // 1 아래팔 가운데
                new Vector3(.03f, 0f, .2f),     // 2 손목(손 뼈)
                new Vector3(0f, .01f, .3f),     // 3 가운데손가락 첫 마디 시작 근처
                new Vector3(0f, .01f, .37f),    // 4 손끝 살(끝 마디 너머)
            };
            var weights = new[] { On(0), On(1), On(2), On(3), On(5) };
            Assert.IsTrue(ArmBulk.Lengthen(verts, weights, names, binds, 1.2f, 1.1f, 1.25f, 1.1f, out var nb, out var factor));
            Assert.AreEqual(new Vector3(.04f, 0f, -.1f), verts[0], "위팔은 그대로");
            Assert.AreEqual(.1f + .02f, verts[1].z, 1e-5f, "아래팔 가운데는 늘어난 길이의 절반만큼");
            Assert.AreEqual(.04f, verts[1].x, 1e-6f, "굵기는 그대로");
            float wrist = .2f * 1.2f;
            Assert.AreEqual(wrist, ArmBulk.JointPosition(nb[2]).z, 1e-5f);
            float knuckle = wrist + .09f * 1.1f;
            Assert.AreEqual(knuckle, ArmBulk.JointPosition(nb[3]).z, 1e-5f);
            Assert.AreEqual(knuckle + .025f * 1.25f, ArmBulk.JointPosition(nb[4]).z, 1e-5f);
            Assert.AreEqual(wrist, verts[2].z, 1e-5f, "손목 살은 손목 관절과 같이 간다");
            Assert.AreEqual(knuckle + .01f * 1.25f, verts[3].z, 1e-5f, "마디 안에서 고르게");
            float tip3 = ArmBulk.JointPosition(nb[5]).z, tip4 = ArmBulk.JointPosition(nb[6]).z;
            Assert.AreEqual(tip4 + .01f * 1.25f, verts[4].z, 1e-5f, "끝 마디 너머 손끝 살도 같은 비율로");
            Assert.Greater(tip4, tip3);
            CollectionAssert.AreEqual(new[] { 1f, 1f, 1.2f, 1.1f, 1.25f, 1.25f, 1.25f }, factor);
            // 바인드 포즈의 관절 사이 거리 = 뼈 기준 위치 × factor
            for (int b = 2; b < z.Length; b++)
                Assert.AreEqual((z[b] - z[b - 1]) * factor[b], ArmBulk.JointPosition(nb[b]).z - ArmBulk.JointPosition(nb[b - 1]).z, 1e-5f);
        }

        [Test]
        public void Lengthen_OneIsIdentity()
        {
            var verts = new[] { new Vector3(.04f, 0f, .1f), new Vector3(.02f, 0f, .25f) };
            var before = (Vector3[])verts.Clone();
            Assert.IsTrue(ArmBulk.Lengthen(verts, new[] { On(1), On(2) }, Names, Binds(), 1f, 1f, 1f, 1f, out var nb, out _));
            CollectionAssert.AreEqual(before, verts);
            CollectionAssert.AreEqual(Binds(), nb);
        }

        // 2026-11-29 (사용자 지시 "보이는 것 다 고쳐" — 소매의 검은 조각): 어깨 · 척추 가중치를 위팔로
        [Test]
        public void RebindTorso_MovesShoulderAndSpineWeightToTheUpperArm_AndMergesDuplicates()
        {
            var names = new[] { "mixamorig:Spine2", "mixamorig:LeftShoulder", "mixamorig:LeftArm", "mixamorig:LeftForeArm", "mixamorig:LeftHand" };
            var w = new[]
            {
                new BoneWeight { boneIndex0 = 1, weight0 = 0.6f, boneIndex1 = 2, weight1 = 0.3f, boneIndex2 = 0, weight2 = 0.1f },
                new BoneWeight { boneIndex0 = 3, weight0 = 1f },
                new BoneWeight { boneIndex0 = 4, weight0 = 0.7f, boneIndex1 = 3, weight1 = 0.3f },
            };
            Assert.AreEqual(1, ArmBulk.RebindTorso(w, names));
            Assert.AreEqual(2, w[0].boneIndex0);
            Assert.AreEqual(1f, w[0].weight0, 1e-5f, "세 가중치가 위팔 하나로 합쳐진다");
            Assert.AreEqual(0f, w[0].weight1 + w[0].weight2 + w[0].weight3, 1e-5f);
            Assert.AreEqual(3, w[1].boneIndex0, "아래팔은 그대로");
            Assert.AreEqual(4, w[2].boneIndex0, "손은 그대로");
        }

        // 2026-11-30 (상업용 수준 다듬기 — 검수 "오른 소매 끝이 구겨진 덩어리"): 종처럼 벌어진 소매 끝단을 팔 굵기 안으로
        [Test]
        public void TightenCuff_PullsTheFlaredCuffToCapTimesTheForearmGirth_AndLeavesTheRestAlone()
        {
            var names = new[] { "mixamorig:LeftArm", "mixamorig:LeftForeArm", "mixamorig:LeftHand" };
            var binds = new[] { Matrix4x4.Translate(new Vector3(0f, 0f, -.27f)).inverse, Matrix4x4.identity, Matrix4x4.Translate(new Vector3(0f, 0f, .2f)).inverse };
            var verts = new System.Collections.Generic.List<Vector3>();
            for (int k = 0; k < 8; k++)   // 아래팔 25 % 지점의 고리, 굵기 4 cm
            {
                float a = k * Mathf.PI / 4f;
                verts.Add(new Vector3(Mathf.Cos(a) * .04f, Mathf.Sin(a) * .04f, .05f));
            }
            verts.Add(new Vector3(.08f, 0f, .14f));    // 8 끝단(70 %), 8 cm 로 벌어짐
            verts.Add(new Vector3(0f, .045f, .14f));   // 9 끝단이지만 한도(4.8 cm) 안
            verts.Add(new Vector3(.06f, 0f, .19f));    // 10 손목 쪽(95 %): 범위 밖
            var v = verts.ToArray();
            var w = new BoneWeight[v.Length];
            for (int i = 0; i < w.Length; i++) w[i] = On(i == 10 ? 2 : 1);
            Assert.AreEqual(1, ArmBulk.TightenCuff(v, w, names, binds, 1.2f));
            Assert.AreEqual(.048f, v[8].x, 1e-5f, "벌어진 끝단은 4 cm × 1.2 로");
            Assert.AreEqual(.14f, v[8].z, 1e-6f, "축 방향으로는 움직이지 않는다");
            Assert.AreEqual(new Vector3(0f, .045f, .14f), v[9]);
            Assert.AreEqual(new Vector3(.06f, 0f, .19f), v[10]);
            Assert.AreEqual(0, ArmBulk.TightenCuff(v, w, names, binds, 0f), "0 이면 끔");
        }
    }
}
