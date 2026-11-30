using FiveRivers.Data;
using FiveRivers.Narrative;
using NUnit.Framework;
using UnityEngine;

namespace FiveRivers.Tests
{
    // 2026-11-30 전체판 밤 이동(NightRunDirector): 청음초 자리와 새 대사의 읽기 속도.
    public sealed class NightRunTests
    {
        [Test]
        public void PostIsOutsideTheTrenchAndShortOfTheBlockerWall()
        {
            // 참호 앞벽(z 0.57) 밖, 플레이어를 막는 벽(z 약 24.8) 앞
            Assert.Greater(NightRunDirector.Post.z, NightRunDirector.OutsideZ + 5f);
            Assert.Less(NightRunDirector.Post.z, 23f);
            // 경고 한 번 뒤에 맞는다: 빛 속 유예는 조명탄 간격보다 훨씬 짧다
            Assert.Less(NightRunDirector.Grace, NightRunDirector.FlareEvery / 4f);
        }

        [Test]
        public void NewLinesCanBeRead()
        {
            var text = ScriptableObject.CreateInstance<GameText>();
            foreach (var line in new[] { text.nightRunOrder, text.nightRunHow, text.nightRunFreeze, text.nightRunHome })
            {
                int chars = line.text.Replace(" ", "").Length;
                Assert.LessOrEqual(chars / line.duration, 7.5f, line.text);
            }
            Object.DestroyImmediate(text);
        }
    }
}
