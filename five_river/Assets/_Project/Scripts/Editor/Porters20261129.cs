using System.Linq;
using FiveRivers.Core;
using FiveRivers.Narrative;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace FiveRivers.EditorTools
{
    // 2026-11-29 (사용자 지시 "둘 다 만들어 봐"): VARCO 로 만든 지게부대 노무자 · 지게를 가져오기 설정하고 씬에 PorterTrain 을 놓는다.
    // 원본: source/characters/porter_20261129 (기준 그림), 모델 Art/Characters/Porter_20261129.
    public static class Porters20261129
    {
        const string Folder = "Assets/_Project/Art/Characters/Porter_20261129/";
        const string Body = Folder + "SK_Porter_1950.fbx";
        const string Jige = Folder + "SM_Jige_AmmoLoad.fbx";
        static readonly string[] Clips = { Folder + "A_Porter_Walk_Loaded.fbx", Folder + "A_Porter_Walk_Empty.fbx", Folder + "A_Porter_Kneel.fbx" };

        [MenuItem("FiveRivers/Setup/Porters 20261129")]
        public static string Run()
        {
            string r = "";
            // 몸: 인간형
            var body = (ModelImporter)AssetImporter.GetAtPath(Body);
            if (body == null) return "no body";
            body.animationType = ModelImporterAnimationType.Human;
            body.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            body.importAnimation = false;
            body.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            body.SaveAndReimport();
            var avatar = AssetDatabase.LoadAllAssetsAtPath(Body).OfType<Avatar>().FirstOrDefault();
            r += "avatar " + (avatar != null && avatar.isHuman) + "; ";
            // 동작: 같은 아바타, 제자리, 걸음은 반복
            foreach (var path in Clips)
            {
                var mi = (ModelImporter)AssetImporter.GetAtPath(path);
                if (mi == null) { r += "missing " + path + "; "; continue; }
                mi.animationType = ModelImporterAnimationType.Human;
                mi.avatarSetup = ModelImporterAvatarSetup.CopyFromOther;
                mi.sourceAvatar = avatar;
                mi.importAnimation = true;
                mi.materialImportMode = ModelImporterMaterialImportMode.None;
                var takes = mi.defaultClipAnimations;
                foreach (var t in takes)
                {
                    t.loopTime = true;
                    t.lockRootRotation = true; t.keepOriginalOrientation = true;
                    t.lockRootHeightY = true; t.keepOriginalPositionY = true;
                    t.lockRootPositionXZ = true; t.keepOriginalPositionXZ = true;
                }
                mi.clipAnimations = takes;
                mi.SaveAndReimport();
                r += System.IO.Path.GetFileNameWithoutExtension(path) + " clips " + takes.Length + "; ";
            }
            var jige = (ModelImporter)AssetImporter.GetAtPath(Jige);
            if (jige != null) { jige.animationType = ModelImporterAnimationType.None; jige.importAnimation = false; jige.SaveAndReimport(); }

            // 씬: PorterTrain 하나
            var scene = EditorSceneManager.GetActiveScene();
            var train = Object.FindFirstObjectByType<PorterTrain>(FindObjectsInactive.Include);
            if (train == null)
            {
                var go = new GameObject("PorterTrain");
                train = go.AddComponent<PorterTrain>();
                r += "created; ";
            }
            var so = new SerializedObject(train);
            so.FindProperty("director").objectReferenceValue = Object.FindFirstObjectByType<FlowDirector>();
            so.FindProperty("porterPrefab").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>(Body);
            so.FindProperty("jigePrefab").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>(Jige);
            so.FindProperty("loadedWalk").objectReferenceValue = FirstClip(Clips[0]);
            so.FindProperty("emptyWalk").objectReferenceValue = FirstClip(Clips[1]);
            so.FindProperty("kneel").objectReferenceValue = FirstClip(Clips[2]);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            return r + "scene saved";
        }

        static AnimationClip FirstClip(string path) =>
            AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__preview__"));
    }
}
