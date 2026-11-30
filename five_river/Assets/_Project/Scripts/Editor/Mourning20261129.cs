using System.Linq;
using FiveRivers.Data;
using UnityEditor;
using UnityEngine;

namespace FiveRivers.EditorTools
{
    // 2026-11-29 (사용자 지시 "최만수가 죽었을때 지금 별감정이 안느껴지니까 슬픈감정이 느껴지게 설계해놔"):
    // 회상 음악(BGM_Remembrance = 이미 있던 BGM_Title_Remembrance_Loop, 쓰이지 않고 있었다)과 편지 줍는 소리(SFX_Letter_Pickup,
    // source/audio/mourning_20261129/make_letter_pickup.py)를 SoundLibrary 에 등록한다.
    public static class Mourning20261129
    {
        const string LibraryPath = "Assets/_Project/Data/SoundLibrary.asset";

        [MenuItem("FiveRivers/Setup/Mourning Sounds 20261129")]
        public static string Run()
        {
            var library = AssetDatabase.LoadAssetAtPath<SoundLibrary>(LibraryPath);
            if (library == null) return "no library";
            var list = library.entries.ToList();
            string report = "";
            foreach (var (id, path, bus, volume, loop) in new[]
            {
                ("BGM_Remembrance", "Assets/_Project/Audio/BGM/BGM_Title_Remembrance_Loop.wav", SoundBus.Bgm, 0.8f, true),
                ("SFX_Letter_Pickup", "Assets/_Project/Audio/SFX/Foley/SFX_Letter_Pickup.wav", SoundBus.Sfx, 0.7f, false),
            })
            {
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                if (clip == null) { report += id + ": no clip; "; continue; }
                var e = list.FirstOrDefault(x => x.id == id);
                if (e == null) { e = new SoundLibrary.Entry { id = id }; list.Add(e); }
                e.clips = new[] { clip };
                e.bus = bus;
                e.volume = volume;
                e.pitchVariance = 0f;
                e.spatial = false;
                e.loop = loop;
                e.cooldown = 0f;
                report += id + " ok; ";
            }
            library.entries = list.ToArray();
            EditorUtility.SetDirty(library);
            AssetDatabase.SaveAssetIfDirty(library);
            return report;
        }
    }
}
