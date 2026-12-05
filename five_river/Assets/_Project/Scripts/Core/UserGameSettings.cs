using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace FiveRivers.Core
{
    // 2026-12-02 (사용자 지시 "다른게임에 다 있는 기본 설정은 집어넣고"): 마우스 감도 · 상하 반전 · 밝기 · 수직 동기화 · 그래픽 품질.
    // 이 PC 에 저장(PlayerPrefs)하고 시작할 때 적용한다. 소리는 UserAudioSettings, 화면 모드 · 해상도는 UI.ScreenSetting.
    //  - 밝기: 다른 연출(새벽 · 조명탄)이 노출값을 쓰므로 쓰지 않는 감마(Lift Gamma Gain, 기본 중립)를 우선순위 높은 볼륨으로 얹는다.
    //  - 그래픽 품질: 렌더 해상도 비율(URP renderScale). 에디터에서는 프로젝트 설정 파일이 바뀌지 않게 적용하지 않는다.
    public static class UserGameSettings
    {
        const string Prefix = "FiveRivers.Game.";
        public const int BrightnessSteps = 5;
        public static readonly float[] QualityScale = { 0.7f, 0.85f, 1f };

        public static float Sensitivity { get; private set; } = 1f;   // 0.3 ~ 2.0
        public static bool InvertY { get; private set; }
        public static int Brightness { get; private set; }            // -5 ~ +5
        public static bool VSync { get; private set; } = true;
        public static int Quality { get; private set; } = 2;          // 0 낮음 · 1 중간 · 2 높음

        static Volume volume;
        static LiftGammaGain gamma;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Load()
        {
            Sensitivity = Mathf.Clamp(PlayerPrefs.GetFloat(Prefix + "Sensitivity", 1f), 0.3f, 2f);
            InvertY = PlayerPrefs.GetInt(Prefix + "InvertY", 0) != 0;
            Brightness = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "Brightness", 0), -BrightnessSteps, BrightnessSteps);
            VSync = PlayerPrefs.GetInt(Prefix + "VSync", 1) != 0;
            Quality = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "Quality", 2), 0, QualityScale.Length - 1);
            ApplyAll();
        }

        public static void StepSensitivity(int dir) { Sensitivity = Mathf.Clamp(Mathf.Round((Sensitivity + 0.1f * dir) * 10f) / 10f, 0.3f, 2f); Save(); }
        public static void ToggleInvertY() { InvertY = !InvertY; Save(); }
        public static void StepBrightness(int dir) { Brightness = Mathf.Clamp(Brightness + dir, -BrightnessSteps, BrightnessSteps); Save(); ApplyBrightness(); }
        public static void ToggleVSync() { VSync = !VSync; Save(); ApplyVSync(); }
        public static void StepQuality(int dir) { Quality = Mathf.Clamp(Quality + dir, 0, QualityScale.Length - 1); Save(); ApplyQuality(); }

        static void Save()
        {
            PlayerPrefs.SetFloat(Prefix + "Sensitivity", Sensitivity);
            PlayerPrefs.SetInt(Prefix + "InvertY", InvertY ? 1 : 0);
            PlayerPrefs.SetInt(Prefix + "Brightness", Brightness);
            PlayerPrefs.SetInt(Prefix + "VSync", VSync ? 1 : 0);
            PlayerPrefs.SetInt(Prefix + "Quality", Quality);
            PlayerPrefs.Save();
        }

        static void ApplyAll() { ApplyVSync(); ApplyQuality(); ApplyBrightness(); }

        static void ApplyVSync() => QualitySettings.vSyncCount = VSync ? 1 : 0;

        static void ApplyQuality()
        {
            if (Application.isEditor) return;
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp) urp.renderScale = QualityScale[Quality];
        }

        static void ApplyBrightness()
        {
            if (volume == null)
            {
                var go = new GameObject("UserBrightness");   // 2026-12-05: DontSave 는 에디터에서 플레이를 끝내도 지워지지 않아 밝기 볼륨이 쌓였다 (DontDestroyOnLoad 만으로 충분)
                Object.DontDestroyOnLoad(go);
                volume = go.AddComponent<Volume>();
                volume.isGlobal = true;
                volume.priority = 1000f;
                volume.profile = ScriptableObject.CreateInstance<VolumeProfile>();
                gamma = volume.profile.Add<LiftGammaGain>(true);
            }
            gamma.gamma.Override(new Vector4(1f, 1f, 1f, Brightness * 0.06f));
        }
    }
}
