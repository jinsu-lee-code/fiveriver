using FiveRivers.Combat;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace FiveRivers.EditorTools
{
    // 2026-12-01 (사용자 지시 "ppsh-41소리 만들면 그 총도 적군 몇명에게 들려줄 거 모델 만들어"): 장면의 EnemyDirector 에 PPSh-41 모델
    // (SM_WP_PPSh41 — 10-29 아트 납품분, 드럼 탄창 방향 · 몸통을 12-01 에 바로잡음: source/art/ppsh41_drum_fix_20261201)을 잇는다.
    // 몇 명마다 한 명이 드는지는 WaveConfig.smgEvery. 여러 번 실행해도 같다. 편집 모드에서만.
    public static class EnemyPpsh20261201
    {
        const string ModelPath = "Assets/_Project/Art/Models/Weapons/PPSh41/SM_WP_PPSh41.fbx";

        [MenuItem("FiveRivers/Setup/Enemy PPSh 20261201")]
        public static string Apply()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return "edit mode only";
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            if (model == null) return "missing " + ModelPath;
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != DabudongSetup.ScenePath) scene = EditorSceneManager.OpenScene(DabudongSetup.ScenePath);
            var director = Object.FindFirstObjectByType<EnemyDirector>(FindObjectsInactive.Include);
            if (director == null) return "no EnemyDirector";
            director.ConfigureSmg(model);
            EditorUtility.SetDirty(director);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[EnemyPpsh] EnemyDirector smgModel = " + ModelPath);
            return "linked";
        }
    }
}
