using System.Collections.Generic;
using System.Linq;
using FiveRivers.Data;
using UnityEditor;
using UnityEngine;

namespace FiveRivers.EditorTools
{
    // 2026-11-29 (사용자 지시 "둘 다 만들어 봐", 고증: 인민군 돌격 신호 = 초록 신호탄 + 호루라기 + 함성):
    // 합성한 먼 호루라기 · 함성(Audio/SFX/Env/SFX_KPA_*.wav, 생성 스크립트 source/audio/kpa_call_20261129/make_kpa_sfx.py)을
    // SoundLibrary 에 3D 소리로 등록한다. 임시 합성음 — VARCO 등으로 같은 파일명 교체 가능.
    public static class KpaCallSounds20261129
    {
        const string LibraryPath = "Assets/_Project/Data/SoundLibrary.asset";
        const string Folder = "Assets/_Project/Audio/SFX/Env/";

        [MenuItem("FiveRivers/Setup/KPA Call Sounds 20261129")]
        public static string Run()
        {
            var library = AssetDatabase.LoadAssetAtPath<SoundLibrary>(LibraryPath);
            if (library == null) return "no library";
            var list = library.entries.ToList();
            string report = "";
            foreach (var (id, volume, max) in new[] { ("SFX_KPA_Whistle_Distant", 0.85f, 420f), ("SFX_KPA_Shout_Distant", 0.75f, 420f) })
            {
                var clips = new List<AudioClip>();
                for (int i = 1; i <= 9; i++)
                {
                    var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(Folder + id + "_" + i.ToString("00") + ".wav");
                    if (clip != null) clips.Add(clip);
                }
                if (clips.Count == 0) { report += id + ": no clips; "; continue; }
                var e = list.FirstOrDefault(x => x.id == id);
                if (e == null) { e = new SoundLibrary.Entry { id = id }; list.Add(e); }
                e.clips = clips.ToArray();
                e.bus = SoundBus.Sfx;
                e.volume = volume;
                e.pitchVariance = 0.03f;
                e.spatial = true;
                e.maxDistance = max;
                e.loop = false;
                e.cooldown = 4f;
                report += id + ": " + clips.Count + " clips; ";
            }
            library.entries = list.ToArray();
            EditorUtility.SetDirty(library);
            AssetDatabase.SaveAssetIfDirty(library);
            return report;
        }
    }
}
