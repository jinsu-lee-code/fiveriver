using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace FiveRivers.EditorTools
{
    // Windows 실행 빌드. 결과 요약(성공 · 크기 · 시간 · 오류 · 경고)을 Temp/fiveriver_build.txt에 남긴다.
    // 출력: five_river/Builds/ (git 무시). 개발 빌드는 디버그 창(F1) · 점검 모드(-fiverivers-smoke)가 켜진다.
    static class BuildRunner
    {
        const string SummaryPath = "Temp/fiveriver_build.txt";

        [MenuItem("FiveRivers/Build/Windows Development")]
        public static void BuildDevelopment() => Build(true);

        [MenuItem("FiveRivers/Build/Windows Release")]
        public static void BuildRelease() => Build(false);

        static void ApplyPlayerSettings()
        {
            PlayerSettings.companyName = "FiveRivers";
            PlayerSettings.productName = "FiveRivers";
            PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
            PlayerSettings.defaultScreenWidth = 1920;
            PlayerSettings.defaultScreenHeight = 1080;
            PlayerSettings.runInBackground = false;
            PlayerSettings.resizableWindow = true;
        }

        static void Build(bool development)
        {
            if (File.Exists(SummaryPath)) File.Delete(SummaryPath);
            // 실행 빌드는 창이 뒤로 가면 멈추지만(runInBackground 끔), 에디터 Play는 계속 돌아야 하므로
            // 빌드가 끝나면 원래 값으로 되돌린다 (2026-11-25, TASKS 11-10 "runInBackground 결정 필요")
            bool editorRunInBackground = PlayerSettings.runInBackground;
            // 2026-11-28 (최종 검수): the build left the APV baking set saved with its cell data references emptied
            // ({fileID: 0}, 7 of them) - the night / dawn indirect light would be lost in the editor. Keep the files as
            // they were before the build and put them back if the build changed them.
            var bakingSets = new System.Collections.Generic.Dictionary<string, byte[]>();
            foreach (var guid in AssetDatabase.FindAssets("t:ProbeVolumeBakingSet"))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (File.Exists(path)) bakingSets[path] = File.ReadAllBytes(path);
            }
            ApplyPlayerSettings();
            try { BuildPlayer(development); }
            finally
            {
                foreach (var kv in bakingSets)
                    if (!File.ReadAllBytes(kv.Key).SequenceEqual(kv.Value))
                    {
                        File.WriteAllBytes(kv.Key, kv.Value);
                        AssetDatabase.ImportAsset(kv.Key, ImportAssetOptions.ForceUpdate);
                        Debug.Log("[Build] restored " + kv.Key);
                    }
                // runInBackground back to the editor's value and written to ProjectSettings.asset (it stayed 0 on disk:
                // only a real change marks the settings dirty, so set the other value first)
                PlayerSettings.runInBackground = !editorRunInBackground;
                PlayerSettings.runInBackground = editorRunInBackground;
                AssetDatabase.SaveAssets();
                foreach (var kv in bakingSets)
                    if (!File.ReadAllBytes(kv.Key).SequenceEqual(kv.Value)) { File.WriteAllBytes(kv.Key, kv.Value); AssetDatabase.ImportAsset(kv.Key, ImportAssetOptions.ForceUpdate); }
            }
        }

        static void BuildPlayer(bool development)
        {
            string dir = development ? "Builds/WindowsDev" : "Builds/Windows";
            var options = new BuildPlayerOptions
            {
                scenes = new[] { DabudongSetup.ScenePath, Mission2MapBuilder.IncheonPath, Mission2MapBuilder.NorthPath }, // 임무 2 인천 · 임무 3 북진: 다부동 위에 추가 로드
                locationPathName = dir + "/FiveRivers.exe",
                target = BuildTarget.StandaloneWindows64,
                options = development ? BuildOptions.Development : BuildOptions.None,
            };
            var report = BuildPipeline.BuildPlayer(options);
            var s = report.summary;
            var sb = new StringBuilder();
            sb.AppendLine($"result={s.result} development={development}");
            sb.AppendLine($"output={Path.GetFullPath(dir)}");
            sb.AppendLine($"size={s.totalSize / (1024f * 1024f):0.0}MB time={s.totalTime.TotalSeconds:0}s errors={s.totalErrors} warnings={s.totalWarnings}");
            foreach (var m in report.steps.SelectMany(st => st.messages).Where(m => m.type == LogType.Error || m.type == LogType.Exception))
                sb.AppendLine("error: " + m.content);
            File.WriteAllText(SummaryPath, sb.ToString());
            Debug.Log("[Build] " + sb);
        }
    }
}
