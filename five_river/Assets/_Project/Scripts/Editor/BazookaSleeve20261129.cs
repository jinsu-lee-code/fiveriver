using FiveRivers.Combat;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace FiveRivers.EditorTools
{
    // 2026-11-29 (사용자 지시 "손자연스럽다고 느낄때 까지 만져서 내놔 소매를 차라리 집어넣어"): 바주카 1인칭 팔을 걷은 소매(11-27, 맨살 팔뚝)에서
    // 손목까지 내린 긴 소매로 되돌린다. 맨살 팔뚝은 굵기 · 길이 · 손목 이음새를 여러 번 맞춰도(작업정리 39 · 70 · 75 · 77) 고무관 · 옛 소매 띠 자국이
    // 남아 "사람 팔"로 읽히지 않았다. 천 소매는 그 모두를 덮고, 손만 맨살로 남긴다.
    //  - 메시: 소매를 걷기 전 Tripo 팔(dea1249^ 의 SM_SK_CH_ROK_Arm_*_Tripo, 뼈 · 가중치 · UV 같음)을 *_Sleeve 로 따로 둔다(걷은 메시는 그대로).
    //  - 텍스처 *_Sleeve.png: 옛 피부 마스크로 손(맨살)은 오늘의 사람 손 텍스처(*_Human, 손톱 · 주름 · 탄 피부), 나머지는 걷기 전 소매 천.
    //  - 재질 M_CH_ROK_Arms_Tripo_Sleeve.mat(원래 재질 복사, 텍스처만 바꿈).
    //  - BazookaArmBulk.sleevesRolled = false: 천 소매 두께(pad).
    // 되돌리기 메뉴로 걷은 소매로 돌아간다.
    public static class BazookaSleeve20261129
    {
        const string Dir = "Assets/_Project/Art/Models/Characters/ROK_Arms/TripoArms";
        public const float SleevePad = .012f, SleevePadWrist = .004f;

        [MenuItem("FiveRivers/Setup/Bazooka Long Sleeves 20261129")]
        public static string Apply() => Swap(true);

        [MenuItem("FiveRivers/Setup/Bazooka Long Sleeves 20261129 (Revert)")]
        public static string Revert() => Swap(false);

        static void Import(string path, bool srgb, bool normal)
        {
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            if (ti == null) return;
            bool dirty = false;
            if (ti.sRGBTexture != srgb) { ti.sRGBTexture = srgb; dirty = true; }
            var type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            if (ti.textureType != type) { ti.textureType = type; dirty = true; }
            if (ti.maxTextureSize != 4096) { ti.maxTextureSize = 4096; dirty = true; }
            if (dirty) ti.SaveAndReimport();
        }

        static Material SleeveMaterial()
        {
            string src = $"{Dir}/M_CH_ROK_Arms_Tripo.mat", dst = $"{Dir}/M_CH_ROK_Arms_Tripo_Sleeve.mat";
            if (AssetDatabase.LoadAssetAtPath<Material>(dst) == null) AssetDatabase.CopyAsset(src, dst);
            var mat = AssetDatabase.LoadAssetAtPath<Material>(dst);
            string b = $"{Dir}/T_CH_ROK_Arms_Tripo_BaseColor_Sleeve.png", n = $"{Dir}/T_CH_ROK_Arms_Tripo_Normal_Sleeve.png",
                m = $"{Dir}/T_CH_ROK_Arms_Tripo_MetallicSmoothness_Sleeve.png", k = $"{Dir}/T_CH_ROK_Arms_Tripo_SkinMask_Sleeve.png";
            Import(b, true, false); Import(n, false, true); Import(m, false, false); Import(k, false, false);
            var baseMap = AssetDatabase.LoadAssetAtPath<Texture2D>(b);
            mat.SetTexture("_BaseMap", baseMap); if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", baseMap);
            mat.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(n));
            mat.SetTexture("_MetallicGlossMap", AssetDatabase.LoadAssetAtPath<Texture2D>(m));
            mat.SetTexture("_DetailMask", AssetDatabase.LoadAssetAtPath<Texture2D>(k));
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static string Swap(bool sleeves)
        {
            AssetDatabase.Refresh();
            var bulk = Object.FindFirstObjectByType<BazookaArmBulk>(FindObjectsInactive.Include);
            if (bulk == null) return "BazookaArmBulk not found (open Dabudong)";
            var so = new SerializedObject(bulk);
            var arms = so.FindProperty("arms");
            var mat = sleeves ? SleeveMaterial() : AssetDatabase.LoadAssetAtPath<Material>($"{Dir}/M_CH_ROK_Arms_Tripo.mat");
            string report = "";
            for (int i = 0; i < arms.arraySize; i++)
            {
                var skin = (SkinnedMeshRenderer)arms.GetArrayElementAtIndex(i).objectReferenceValue;
                if (skin == null) continue;
                string side = skin.name.Contains("Left") ? "Left" : "Right";
                var mesh = AssetDatabase.LoadAssetAtPath<Mesh>($"{Dir}/SM_SK_CH_ROK_Arm_{side}_Tripo{(sleeves ? "_Sleeve" : "")}.asset");
                if (mesh == null) return "mesh missing for " + side;
                Undo.RecordObject(skin, "Bazooka sleeves");
                skin.sharedMesh = mesh;
                skin.sharedMaterial = mat;
                report += $"{skin.name}->{mesh.name} ";
            }
            so.FindProperty("sleevesRolled").boolValue = !sleeves;
            // 천 소매 두께: 18일 값(가운데 3.1 cm · 손목 2.4 cm)은 화면에서 솜옷처럼 부풀었다(긴 소매 메시가 이미 천 굵기). 얇은 무명 군복 한 겹만
            var pad = so.FindProperty("pad");
            pad.animationCurveValue = sleeves
                ? new AnimationCurve(new Keyframe(0f, 0f), new Keyframe(.12f, 0f), new Keyframe(.25f, SleevePad), new Keyframe(.70f, SleevePad),
                    new Keyframe(1f, SleevePadWrist), new Keyframe(1.15f, SleevePadWrist))
                : BazookaArmBulk.DefaultPad();
            so.ApplyModifiedProperties();
            EditorSceneManager.MarkSceneDirty(bulk.gameObject.scene);
            EditorSceneManager.SaveScene(bulk.gameObject.scene);
            AssetDatabase.SaveAssets();
            return report + "mat=" + mat.name + " rolled=" + !sleeves;
        }
    }
}
