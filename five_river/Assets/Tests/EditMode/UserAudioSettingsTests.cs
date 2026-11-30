using FiveRivers.Core;
using FiveRivers.Data;
using NUnit.Framework;

namespace FiveRivers.Tests
{
    // 2026-11-29 (사용자 지시 "빌드 했을때 게임내에서 게임 종료나 음향조절가능한 기능들을 집어넣고"): 사용자 음량 설정의 순수 계산.
    public sealed class UserAudioSettingsTests
    {
        [Test]
        public void StepMovesByOneTenthAndStopsAtTheEnds()
        {
            Assert.AreEqual(0.7f, UserAudioSettings.Step(0.6f, 1), 1e-4f);
            Assert.AreEqual(0.5f, UserAudioSettings.Step(0.6f, -1), 1e-4f);
            Assert.AreEqual(1f, UserAudioSettings.Step(1f, 1), 1e-4f);
            Assert.AreEqual(0f, UserAudioSettings.Step(0f, -1), 1e-4f);
        }

        [Test]
        public void TenStepsUpFromZeroReachExactlyFullWithoutDrift()
        {
            float v = 0f;
            for (int i = 0; i < 10; i++) v = UserAudioSettings.Step(v, 1);
            Assert.AreEqual(1f, v, 1e-6f);
            Assert.AreEqual(100, UserAudioSettings.Percent(v));
        }

        [Test]
        public void SnapClampsAndRoundsToTenths()
        {
            Assert.AreEqual(0f, UserAudioSettings.Snap(-3f), 1e-6f);
            Assert.AreEqual(1f, UserAudioSettings.Snap(4f), 1e-6f);
            Assert.AreEqual(0.3f, UserAudioSettings.Snap(0.29f), 1e-6f);
        }

        [Test]
        public void BarShowsFilledCellsAndPercent()
        {
            Assert.AreEqual("◀ <color=#F2B84D>■■■■■■■</color><color=#5A5A5A>■■■</color> ▶ 70%", UserAudioSettings.Bar(0.7f));
            Assert.AreEqual("◀ <color=#F2B84D></color><color=#5A5A5A>■■■■■■■■■■</color> ▶ 0%", UserAudioSettings.Bar(0f));
            Assert.AreEqual("◀ <color=#F2B84D>■■■■■■■■■■</color><color=#5A5A5A></color> ▶ 100%", UserAudioSettings.Bar(1f));
        }

        [Test]
        public void MusicFollowsMusicSfxAmbAndUiFollowEffectsAndDialogueFollowsNeither()
        {
            const float music = 0.3f, sfx = 0.8f;
            Assert.AreEqual(music, UserAudioSettings.BusScale(SoundBus.Bgm, music, sfx));
            Assert.AreEqual(sfx, UserAudioSettings.BusScale(SoundBus.Sfx, music, sfx));
            Assert.AreEqual(sfx, UserAudioSettings.BusScale(SoundBus.Amb, music, sfx));
            Assert.AreEqual(sfx, UserAudioSettings.BusScale(SoundBus.Ui, music, sfx));
            Assert.AreEqual(1f, UserAudioSettings.BusScale(SoundBus.Vo, music, sfx));
        }
    }
}
