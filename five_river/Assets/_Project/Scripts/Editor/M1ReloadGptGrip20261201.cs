using System.IO;
using FiveRivers.Combat;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace FiveRivers.EditorTools
{
    // 2026-12-01 (사용자 지시 "gpt가 만지는거 이어받아서 만져봐"): GPT(Codex)가 Blender 에서 고친 M1 장전 손을 게임 데이터에 넣는다.
    // GPT 수정(Codex/2026-11-30/gks/work/m1_reload_fix/fix_v2.py → after_review.blend): 클립을 쥐고 넣는 18~76% 동안 손목을 엄지 뿌리
    // 기준으로 30° 돌리고, 엄지 끝은 클립 맨 위 탄 위로 · 네 손가락은 클립 맞은편을 감싸도록 IK 로 풀었다.
    // source/anim/m1_reload_fingers_20261201/export_gpt_grip.py 가 그 손을 Unity 축으로 되돌려 gpt_clip_grip.json 으로 내보냈다
    // (축 검증: GPT 가 손대지 않은 프레임에서 회전 0.00° · 손목 위치 같음).
    // 먼저 M1 Reload Fingers 20261201 (원본 → 네 손가락 한 흐름 · 엄지 펴기)을 다시 계산하고, 그 위에 GPT 구간을 덮어쓴다. 여러 번 실행해도 같다.
    public static class M1ReloadGptGrip20261201
    {
        const string AssetPath = "Assets/_Project/Art/Resources/M1_ReloadMotion.asset";
        const string JsonPath = "../source/anim/m1_reload_fingers_20261201/gpt_clip_grip.json";

        [MenuItem("FiveRivers/Setup/M1 Reload GPT Grip 20261201")]
        public static string Apply()
        {
            M1ReloadFingers20261201.Apply();
            if (!File.Exists(JsonPath)) return "missing " + JsonPath;
            var m = AssetDatabase.LoadAssetAtPath<M1ReloadMotion>(AssetPath);
            if (m == null || !m.IsValid) return "invalid " + AssetPath;
            var j = JObject.Parse(File.ReadAllText(JsonPath));
            var frames = j["frames"].ToObject<int[]>();
            var bones = (JObject)j["bones"];
            var wp = (JArray)j["wristPos"]; var wr = (JArray)j["wristRot"];
            int n = m.frames + 1, written = 0;
            for (int b = 0; b < m.bones.Length; b++)
            {
                var arr = bones[m.bones[b]] as JArray;
                if (arr == null) continue;
                for (int k = 0; k < frames.Length; k++)
                {
                    var q = arr[k];
                    m.boneRotation[b * n + frames[k]] = new Quaternion((float)q[0], (float)q[1], (float)q[2], (float)q[3]).normalized;
                    written++;
                }
            }
            for (int k = 0; k < frames.Length; k++)
            {
                m.wristPosition[frames[k]] = new Vector3((float)wp[k][0], (float)wp[k][1], (float)wp[k][2]);
                m.wristRotation[frames[k]] = new Quaternion((float)wr[k][0], (float)wr[k][1], (float)wr[k][2], (float)wr[k][3]).normalized;
            }
            EditorUtility.SetDirty(m);
            AssetDatabase.SaveAssetIfDirty(m);
            Debug.Log($"[M1ReloadGptGrip] {frames.Length} frames, {written} bone keys from GPT");
            return written + " keys";
        }
    }
}
