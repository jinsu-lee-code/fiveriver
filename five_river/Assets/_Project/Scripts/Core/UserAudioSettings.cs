using FiveRivers.Data;
using UnityEngine;

namespace FiveRivers.Core
{
    // 2026-11-29 (사용자 지시 "빌드 했을때 게임내에서 게임 종료나 음향조절가능한 기능들을 집어넣고"): 사용자 음량 설정.
    // 전체 · 음악 · 효과음을 0~100% (10% 단계)로 저장한다. 대사(vo)는 전체 소리만 따른다.
    // 전체 소리는 AudioListener.volume 으로 한 번만 적용하고, 음악 · 효과음은 AudioDirector.Volume 에서 곱한다.
    // 매 프레임 호출되는 BusScale 은 float 필드만 읽는다(할당 없음).
    public static class UserAudioSettings
    {
        public const float StepSize = 0.1f;
        public const int BarCells = 10;
        const string MasterKey = "FiveRivers.Audio.Master";
        const string MusicKey = "FiveRivers.Audio.Music";
        const string SfxKey = "FiveRivers.Audio.Sfx";
        const string MutedKey = "FiveRivers.Audio.Muted";

        static float master = 1f;
        static float music = 1f;
        static float sfx = 1f;
        static bool muted;

        public static float Master => master;
        public static float Music => music;
        public static float Sfx => sfx;
        public static bool Muted => muted;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Load()
        {
            master = Snap(PlayerPrefs.GetFloat(MasterKey, 1f));
            music = Snap(PlayerPrefs.GetFloat(MusicKey, 1f));
            sfx = Snap(PlayerPrefs.GetFloat(SfxKey, 1f));
            muted = PlayerPrefs.GetInt(MutedKey, 0) != 0;
            Apply();
        }

        // 순수 계산 (EditMode 테스트 대상) ------------------------------------------------

        // 0..1 로 자르고 0.1 단위로 맞춘다
        public static float Snap(float value) => Mathf.Round(Mathf.Clamp01(value) * BarCells) / BarCells;

        // direction 만큼(+1 · -1) 한 단계 움직인다. 0 과 1 에서 멈춘다.
        public static float Step(float value, int direction) => direction == 0 ? Snap(value) : Snap(Snap(value) + (direction > 0 ? StepSize : -StepSize));

        public static int Percent(float value) => Mathf.RoundToInt(Snap(value) * 100f);

        // "◀ ■■■■■■■■■■ ▶ 70%": 찬 칸은 강조색, 빈 칸은 어둡게(같은 글자라 칸 폭이 고르다 — 2026-11-29 화면 확인, ■ · □ 를 섞으니 칸이 들쭉날쭉했다)
        public const string FilledColor = "#F2B84D", EmptyColor = "#5A5A5A";
        public static string Bar(float value)
        {
            int filled = Mathf.RoundToInt(Snap(value) * BarCells);
            return "◀ <color=" + FilledColor + ">" + new string('■', filled) + "</color><color=" + EmptyColor + ">" + new string('■', BarCells - filled) + "</color> ▶ " + Percent(value) + "%";
        }

        // 버스별 사용자 배율. bgm → 음악, vo → 1(전체 소리만), 나머지(sfx · amb · ui) → 효과음
        public static float BusScale(SoundBus bus, float musicValue, float sfxValue)
        {
            switch (bus)
            {
                case SoundBus.Bgm: return musicValue;
                case SoundBus.Vo: return 1f;
                default: return sfxValue;
            }
        }

        public static float BusScale(string bus)
        {
            switch (bus)
            {
                case "bgm": return music;
                case "vo": return 1f;
                default: return sfx;
            }
        }

        // 설정 바꾸기 ---------------------------------------------------------------------

        public static void StepMaster(int direction) { master = Step(master, direction); Apply(); Save(MasterKey, master); }
        public static void StepMusic(int direction) { music = Step(music, direction); Save(MusicKey, music); }
        public static void StepSfx(int direction) { sfx = Step(sfx, direction); Save(SfxKey, sfx); }

        public static void ToggleMuted()
        {
            muted = !muted;
            Apply();
            PlayerPrefs.SetInt(MutedKey, muted ? 1 : 0);
            PlayerPrefs.Save();
        }

        static void Apply() => AudioListener.volume = muted ? 0f : master;

        static void Save(string key, float value)
        {
            PlayerPrefs.SetFloat(key, value);
            PlayerPrefs.Save();
        }
    }
}
