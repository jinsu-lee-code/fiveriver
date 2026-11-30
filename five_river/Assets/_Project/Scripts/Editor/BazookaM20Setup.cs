using System;
using System.IO;
using FiveRivers.Combat;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FiveRivers.EditorTools
{
    // 2026-11-29 (사용자 지시 "이거 두개보고 바주카 다시 만들고 손도 다시 파지하는걸로 fable5.2한테 블랜더에서 만지라고 시켜"):
    // 1인칭 바주카를 실물 M20(박물관 사진 · 미군 교범 제원: 전체 60 in, 앞 · 뒤 관 30 in, 구경 3.5 in)대로 다시 만든 모델
    // SM_WP_Bazooka_M20_20261129 로 바꾸고, 두 손을 Blender 에서 잡은 파지 자세로 맞춘다. 옛 모델(SM_WP_Bazooka_FPBody)과 옛 손
    // 설정은 그대로 두고 메뉴로 오간다. 원본: source/weapons/bazooka_m20_20261129/ (build_m20.py · pack_textures.py · grip_pose.py).
    // 편집 모드에서만. 여러 번 실행해도 결과가 같다.
    public static class BazookaM20Setup
    {
        const string Folder = "Assets/_Project/Art/Models/Weapons/Bazooka/";
        const string Fbx = Folder + "SM_WP_Bazooka_M20_20261129.fbx";
        const string Tex = Folder + "Textures/T_WP_Bazooka_M20_";
        const string Mat = "Assets/_Project/Art/Materials/M_WP_Bazooka_M20.mat";
        const string PosePath = Folder + "M20_GripPose_20261129.json";      // Blender(grip_pose.py)가 쓴다
        const string OldBody = Folder + "SM_WP_Bazooka_FPBody.asset", OldMat = "Assets/_Project/Art/Materials/M_WP_Bazooka.mat";
        const string Arms = "Assets/_Project/Art/Models/Characters/ROK_Arms/TripoArms/";

        [Serializable] class HandPose { public float[] wristPosition, wristRotation, angles, spread; public float lift, axisDepth; }
        [Serializable] class PoseFile { public bool leftElbowBehindHand, rightElbowBehindHand; public float armScale; public float[] triggerPoint, hipViewPosition, hipViewEuler; public HandPose left, right; }

        static Vector3 V(float[] a) => new Vector3(a[0], a[1], a[2]);

        [MenuItem("FiveRivers/Setup/Bazooka M20 20261129/Use new M20 model + grip")]
        public static void Use()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play first");
            var pres = Find(out var shot, out var model, out var curl);
            var importer = (ModelImporter)AssetImporter.GetAtPath(Fbx);
            if (importer == null) throw new FileNotFoundException("run source/weapons/bazooka_m20_20261129/build_m20.py first", Fbx);
            if (!importer.bakeAxisConversion || importer.materialImportMode != ModelImporterMaterialImportMode.None || importer.importAnimation)
            {
                importer.bakeAxisConversion = true; importer.materialImportMode = ModelImporterMaterialImportMode.None;
                importer.importAnimation = false; importer.importCameras = false; importer.importLights = false; importer.isReadable = false;
                importer.importNormals = ModelImporterNormals.Import; importer.importTangents = ModelImporterTangents.CalculateMikk;
                importer.SaveAndReimport();
            }
            Mesh mesh = null;
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(Fbx)) if (o is Mesh m) mesh = m;
            if (mesh == null) throw new InvalidOperationException("no mesh in " + Fbx);
            // 틀 확인: 총구 +Z 0.94, 뒤 -0.58, 손잡이는 아래(-Y)
            var b = mesh.bounds;
            if (Mathf.Abs(b.max.z - 0.94f) > 0.01f || Mathf.Abs(b.min.z + 0.58f) > 0.01f || b.min.y > -0.15f)
                throw new InvalidOperationException($"M20 mesh is not in the launcher frame: {b.min:F3} .. {b.max:F3}");

            model.GetComponent<MeshFilter>().sharedMesh = mesh;
            model.GetComponent<MeshRenderer>().sharedMaterial = Material();
            var bore = model.Find("Rear_Bore"); if (bore != null) bore.gameObject.SetActive(false);   // 새 모델은 관 속까지 한 메시
            Place(shot, "Muzzle_Visual", new Vector3(0f, 0f, 0.94f));
            Place(shot, "Rocket_RearMouth", new Vector3(0f, 0f, -0.58f));

            var so = new SerializedObject(pres);
            if (File.Exists(PosePath))
            {
                var pose = JsonUtility.FromJson<PoseFile>(File.ReadAllText(PosePath));
                Place(shot, "Trigger_Point", V(pose.triggerPoint));
                so.FindProperty("leftHoldDirect").boolValue = true;
                so.FindProperty("leftElbowBehindHand").boolValue = pose.leftElbowBehindHand;
                so.FindProperty("rightElbowBehindHand").boolValue = pose.rightElbowBehindHand;
                so.FindProperty("leftHoldDirectPosition").vector3Value = V(pose.left.wristPosition);
                so.FindProperty("leftHoldDirectRotation").quaternionValue = Q(pose.left.wristRotation);
                var right = shot.Find("Grip_Right");
                right.localPosition = V(pose.right.wristPosition); right.localRotation = Q(pose.right.wristRotation);
                so.FindProperty("rightGripShift").vector3Value = Vector3.zero;
                so.FindProperty("armScale").floatValue = pose.armScale;
                so.FindProperty("hipViewPosition").vector3Value = V(pose.hipViewPosition);
                so.FindProperty("hipViewEuler").vector3Value = V(pose.hipViewEuler);
                Fill(curl.left, pose.left); Fill(curl.right, pose.right);
                // 2026-11-30 (사용자 결정 위임 "5분정도 답이없으면 스스로 판단해서 가장좋은 방향으로", 결정필요 1번 조준 자세): 실물 M20 사수는
                // 관을 오른 어깨에 얹고 얼굴을 관 왼쪽에 붙여 왼쪽 반사 조준기를 본다. 옛 값은 눈을 관 가운데 20 cm 위에 둬서 관이 화면 아래
                // 가운데를 막대처럼 가렸다. 눈 = 조준선 표식 sightRear(-0.09, 0.052, 0.088)에서 왼쪽 1.5 · 위 0.8 · 뒤 28.8 cm(어깨 받침 위 뺨 자리).
                // 관은 화면 오른쪽 아래, 가운데(조준점)는 트인다. 조준선은 관과 나란하므로 회전 없음.
                so.FindProperty("aimViewPosition").vector3Value = new Vector3(.105f, -.06f, .20f);
                so.FindProperty("aimViewRotation").quaternionValue = Quaternion.identity;
            }
            else Debug.LogWarning("[BazookaM20Setup] " + PosePath + " 가 없다: 모델만 바꿨다(손은 옛 자리). grip_pose.py 를 먼저 돌릴 것");
            so.ApplyModifiedPropertiesWithoutUndo();
            // 2026-11-29 (사용자 지시 "이어서 고쳐"): 손가락 늘이기 1.22 는 굵은 옛 손잡이를 감게 하려던 값이다. 실물 굵기의 새 손잡이에서는
            // 손가락이 사람 비례보다 길어 검지가 방아쇠를 지나쳐 버렸다(끝마디가 방아쇠에서 17 mm) → 사람 비례(1.0)로. 아래팔 1.22 · 손바닥 1.06 도
            // 앞 손잡이가 55 cm 앞에 있던 옛 모델용: 손잡이가 몸 가까이 온 지금은 팔이 남아 팔꿈치가 깊이 접히고 아래팔이 가파르게 서서
            // 손목이 꺾였다 → 모두 1.0.
            SetArmLengths(pres, 1f, 1f, 1f);
            SetRocketGirth(pres, .68f);   // (Opus: 손에 든 로켓 지름 9.4 cm → 8.5 cm, 새 관 안지름 8.9 cm 보다 가늘게. 길이 0.45 m 그대로)
            // 손잡이 거리장: 새 모델은 두 손이 붙어 있어(방아쇠울 앞 기둥 · 권총 손잡이) 한 장을 두 손이 같이 쓴다. 띠가 얇아 5 mm 칸.
            // (굽는 데 1분쯤 걸린다: 모델 파일이 거리장보다 새로울 때만 다시 굽는다)
            var field = AssetDatabase.LoadAssetAtPath<GripField>(Arms + "GripField_M20.asset");
            if (field == null || File.GetLastWriteTimeUtc(Fbx) > File.GetLastWriteTimeUtc(Arms + "GripField_M20.asset"))
                field = BazookaArmSetup.BakeField(shot, shot.TransformPoint(new Vector3(0f, -0.125f, 0.150f)), Arms + "GripField_M20.asset", 0.13f, 0.005f);
            curl.left.field = curl.right.field = field;
            Save(pres, curl, shot);
            Debug.Log($"[BazookaM20Setup] M20 on: {mesh.triangles.Length / 3} tris, {mesh.vertexCount} verts");
        }

        // 옛 모델 · 옛 손 설정으로(2026-11-29 저녁의 씬 값)
        [MenuItem("FiveRivers/Setup/Bazooka M20 20261129/Revert to old model + grip")]
        public static void Revert()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play first");
            var pres = Find(out var shot, out var model, out var curl);
            model.GetComponent<MeshFilter>().sharedMesh = AssetDatabase.LoadAssetAtPath<Mesh>(OldBody);
            model.GetComponent<MeshRenderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(OldMat);
            var bore = model.Find("Rear_Bore"); if (bore != null) bore.gameObject.SetActive(true);
            Place(shot, "Muzzle_Visual", new Vector3(0f, 0.028f, 0.94f));
            Place(shot, "Rocket_RearMouth", new Vector3(0f, 0.004f, -0.582f));
            Place(shot, "Trigger_Point", new Vector3(0f, -0.111217f, 0.175523743f));
            var right = shot.Find("Grip_Right");
            right.localPosition = new Vector3(0.047f, -0.198f, -0.033f); right.localRotation = new Quaternion(0.688417f, -0.260683715f, -0.280815661f, 0.6158478f);
            var so = new SerializedObject(pres);
            so.FindProperty("leftHoldDirect").boolValue = false;
            so.FindProperty("leftElbowBehindHand").boolValue = false;
            so.FindProperty("rightElbowBehindHand").boolValue = false;
            so.FindProperty("rightGripShift").vector3Value = new Vector3(0.0256f, 0.0213f, 0.0272f);
            so.FindProperty("armScale").floatValue = 1.55f;
            so.FindProperty("hipViewPosition").vector3Value = new Vector3(0.19f, -0.11f, 0.44f);
            so.FindProperty("hipViewEuler").vector3Value = new Vector3(7f, -10f, 8f);
            so.FindProperty("aimViewPosition").vector3Value = new Vector3(0f, -0.19762857f, -0.09953484f);
            so.FindProperty("aimViewRotation").quaternionValue = new Quaternion(0.0113186035f, 0f, 0f, 0.999936f);
            so.ApplyModifiedPropertiesWithoutUndo();
            SetArmLengths(pres, 1.22f, 1.06f, 1.22f);
            SetRocketGirth(pres, .75f);
            curl.left.usePose = curl.right.usePose = false;
            curl.left.axisDepth = 0.0703f; curl.right.axisDepth = 0.0827f;
            curl.left.field = AssetDatabase.LoadAssetAtPath<GripField>(Arms + "GripField_Left.asset");
            curl.right.field = AssetDatabase.LoadAssetAtPath<GripField>(Arms + "GripField_Right.asset");
            Save(pres, curl, shot);
            Debug.Log("[BazookaM20Setup] old bazooka model on");
        }

        // 장전 때 손에 드는 로켓(rocketInHand 아래 모델)의 굵기만 바꾼다 — 길이 배율(z)은 그대로
        static void SetRocketGirth(BazookaPresentation pres, float girth)
        {
            var so = new SerializedObject(pres);
            var hand = so.FindProperty("rocketInHand").objectReferenceValue as Transform;
            var r = hand != null ? hand.GetComponentInChildren<Renderer>(true) : null;
            if (r == null) { Debug.LogWarning("[BazookaM20Setup] rocket in hand not found", pres); return; }
            Undo.RecordObject(r.transform, "Rocket girth");
            var s = r.transform.localScale; r.transform.localScale = new Vector3(girth, girth, s.z);
            EditorUtility.SetDirty(r.transform);
        }

        static void SetArmLengths(BazookaPresentation pres, float forearm, float palm, float finger)
        {
            // (코드 리뷰: 같은 물체에 없으면 조용히 넘어가 팔 길이가 옛 값으로 남았다 — 아래 물체까지 찾고, 그래도 없으면 알린다)
            var bulk = pres.GetComponentInChildren<BazookaArmBulk>(true);
            if (bulk == null) { Debug.LogWarning("[BazookaM20Setup] BazookaArmBulk not found: arm lengths unchanged", pres); return; }
            var so = new SerializedObject(bulk);
            so.FindProperty("forearmLength").floatValue = forearm; so.FindProperty("palmLength").floatValue = palm; so.FindProperty("fingerLength").floatValue = finger;
            so.ApplyModifiedPropertiesWithoutUndo(); EditorUtility.SetDirty(bulk);
        }

        static Quaternion Q(float[] a) => new Quaternion(a[0], a[1], a[2], a[3]);

        static void Fill(FirstPersonFingerCurl.Hand h, HandPose p)
        {
            h.usePose = true; h.poseLift = p.lift; h.axisDepth = p.axisDepth; h.posePosition = V(p.wristPosition);
            h.poseAngles = new Vector3[5];
            for (int c = 0; c < 5; c++) h.poseAngles[c] = new Vector3(p.angles[c * 3], p.angles[c * 3 + 1], p.angles[c * 3 + 2]);
            h.poseSpread = (float[])p.spread.Clone();
        }

        static BazookaPresentation Find(out Transform shot, out Transform model, out FirstPersonFingerCurl curl)
        {
            var pres = Object.FindFirstObjectByType<BazookaPresentation>(FindObjectsInactive.Include);
            if (pres == null) throw new InvalidOperationException("no BazookaPresentation in the open scene (open Dabudong)");
            shot = pres.transform.Find("FP_ReloadFrame/FP_Anim/ShotPresentation");
            model = shot != null ? shot.Find("Model") : null;
            curl = pres.GetComponentInChildren<FirstPersonFingerCurl>(true);
            if (model == null || curl == null) throw new InvalidOperationException("VM_Bazooka is not laid out as expected (ShotPresentation/Model, FirstPersonFingerCurl)");
            return pres;
        }

        static void Place(Transform shot, string name, Vector3 at)
        {
            var t = shot.Find(name); if (t == null) return;
            t.localPosition = at; EditorUtility.SetDirty(t);
        }

        static void Save(BazookaPresentation pres, FirstPersonFingerCurl curl, Transform shot)
        {
            EditorUtility.SetDirty(curl); EditorUtility.SetDirty(pres);
            foreach (var t in shot.GetComponentsInChildren<Transform>(true)) EditorUtility.SetDirty(t.gameObject);
            EditorSceneManager.MarkSceneDirty(pres.gameObject.scene);
            EditorSceneManager.SaveScene(pres.gameObject.scene);
            AssetDatabase.SaveAssets();
        }

        static Material Material()
        {
            Import(Tex + "BaseColor.png", true, false); Import(Tex + "Normal.png", false, true); Import(Tex + "MetallicSmoothness.png", false, false);
            var mat = AssetDatabase.LoadAssetAtPath<Material>(Mat);
            if (mat == null) { mat = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(mat, Mat); }
            var baseMap = AssetDatabase.LoadAssetAtPath<Texture2D>(Tex + "BaseColor.png");
            mat.SetTexture("_BaseMap", baseMap); if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", baseMap); mat.SetColor("_BaseColor", new Color(.70f, .70f, .66f, 1f));   // (Opus, 검수 "밤 장면에서 관이 민트 회색으로 떠 보인다": 옛 재질처럼 0.7 배로 누름)
            mat.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Tex + "Normal.png")); mat.SetFloat("_BumpScale", 1f); mat.EnableKeyword("_NORMALMAP");
            mat.SetTexture("_MetallicGlossMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Tex + "MetallicSmoothness.png")); mat.EnableKeyword("_METALLICSPECGLOSSMAP");
            mat.SetFloat("_Metallic", 1f); mat.SetFloat("_Smoothness", 1f); mat.SetFloat("_SmoothnessTextureChannel", 0f);
            mat.SetTexture("_OcclusionMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Tex + "MetallicSmoothness.png")); mat.SetFloat("_OcclusionStrength", 1f); mat.EnableKeyword("_OCCLUSIONMAP");
            mat.SetFloat("_Cull", 2f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static void Import(string path, bool srgb, bool normal)
        {
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            if (ti == null) throw new FileNotFoundException("run pack_textures.py first", path);
            var type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            if (ti.textureType == type && ti.sRGBTexture == srgb && ti.maxTextureSize == 2048 && ti.anisoLevel == 8) return;
            ti.textureType = type; ti.sRGBTexture = srgb; ti.maxTextureSize = 2048; ti.mipmapEnabled = true; ti.anisoLevel = 8;
            ti.alphaSource = !srgb && !normal ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
            ti.textureCompression = TextureImporterCompression.Compressed;
            ti.SaveAndReimport();
        }
    }
}
