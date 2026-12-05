using System;
using System.Collections.Generic;
using System.IO;
using FiveRivers.Narrative;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace FiveRivers.EditorTools
{
    // Review outside Assets first. Import into an Editor folder only after truck visual approval.
    public static class SetupDawnTruck
    {
        const string Folder = "Assets/_Project/Art/DawnTruck20261102";
        const string PrefabPath = Folder + "/PF_DawnTruck.prefab";
        const string ModelPath = Folder + "/GMC_Truck_Open.fbx";

        [MenuItem("FiveRivers/Setup/Build Dawn Truck Prefab")]
        public static void BuildPrefab()
        {
            EnsureEditMode();
            // 2026-12-05 (API 검토): Materials() 의 유리 연결이 FBX 를 다시 가져오므로 모델은 그 뒤에 읽는다 (앞서 읽은 참조가 무효가 되지 않게)
            var (truckMaterial, woodMaterial, rampMaterial) = Materials();
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            if (model == null) throw new InvalidOperationException("Missing reviewed truck: " + ModelPath);
            var root = new GameObject("PF_DawnTruck");
            try
            {
                var visual = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform);
                visual.name = "TruckVisual";
                foreach (var renderer in visual.GetComponentsInChildren<Renderer>(true))
                {
                    var materials = renderer.sharedMaterials;
                    for (int i = 0; i < materials.Length; i++)
                        materials[i] = materials[i] != null && materials[i].name.StartsWith("Wood", StringComparison.Ordinal)
                            ? woodMaterial : truckMaterial;
                    renderer.sharedMaterials = materials;
                }
                var sequence = root.AddComponent<DawnTruckSequence>();
                sequence.approachDuration = .6f;
                sequence.stopSettle = .6f;
                sequence.departureInterval = .9f;
                sequence.wheelRadius = .48f;
                var sockets = Child(root.transform, "PassengerSockets");
                sequence.passengerSockets = new Transform[4];
                float[] z = { -2.5f, -1.65f, -.8f, .05f };
                for (int i = 0; i < z.Length; i++)
                {
                    var socket = Point(sockets, "Passenger_" + (i + 1), new Vector3(0f, 1.38f, z[i]));
                    socket.localRotation = Quaternion.Euler(0f, 180f, 0f);
                    sequence.passengerSockets[i] = socket;
                }
                var exit = Child(root.transform, "ExitPath");
                sequence.exitPath = new[]
                {
                    Point(exit, "RearAisle", new Vector3(0f, 1.38f, -2.9f)),
                    Point(exit, "RampLip", new Vector3(0f, 1.38f, -3.3f)),
                    Point(exit, "RampFoot", new Vector3(0f, 0f, -6.9f)),
                };
                // These local points run around the truck's right side, outside its 1.5 m half-width.
                // Root can shorten/change the prefab join route for the final verified arrival orientation.
                var join = Child(root.transform, "JoinPath");
                sequence.joinPath = new[] { Point(join, "RearClear", new Vector3(2f, 0f, -7f)) };
                sequence.exitRamp = BuildRamp(root.transform, rampMaterial);
                sequence.exitRamp.SetActive(false);
                var wheels = new List<Transform>();
                foreach (var t in visual.GetComponentsInChildren<Transform>(true))
                    if (t.name.StartsWith("Wheel_", StringComparison.Ordinal)
                        && (t.parent == null || !t.parent.name.StartsWith("Wheel_", StringComparison.Ordinal))) wheels.Add(t);
                sequence.wheelPivots = wheels.ToArray();
                var engine = root.AddComponent<AudioSource>();
                engine.clip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/_Project/Audio/Supplemental/SFX/SFX_GMC_Engine_Loop.wav");
                engine.playOnAwake = false;
                engine.loop = true;
                engine.spatialBlend = 1f;
                engine.rolloffMode = AudioRolloffMode.Linear;
                engine.minDistance = 3f;
                engine.maxDistance = 55f;
                engine.volume = .45f;
                sequence.engineSource = engine;
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                AssetDatabase.SaveAssets();
                Debug.Log("[DawnTruck] Prefab ready: open stake-side bed, rear ramp slope 21 degrees; 4 original-student sockets. Scene route not changed.");
            }
            finally { Object.DestroyImmediate(root); }
        }

        // Intentionally no default scene-route menu: supply positions after checking the actual player view.
        public static void ConnectScene(Vector3 start, Vector3 stop, float yaw)
        {
            EnsureEditMode();
            var dawn = Object.FindFirstObjectByType<DawnDirector>();
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (dawn == null || prefab == null) throw new InvalidOperationException("DawnDirector or built truck prefab missing.");
            var route = dawn.transform.Find("DawnTruckRoute");
            if (route == null) route = Child(dawn.transform, "DawnTruckRoute");
            var begin = route.Find("ArrivalStart");
            if (begin == null) begin = Child(route, "ArrivalStart");
            var end = route.Find("ArrivalStop");
            if (end == null) end = Child(route, "ArrivalStop");
            Ground(ref start); Ground(ref stop);
            begin.SetPositionAndRotation(start, Quaternion.Euler(0f, yaw, 0f));
            end.SetPositionAndRotation(stop, Quaternion.Euler(0f, yaw, 0f));
            var serialized = new SerializedObject(dawn);
            serialized.FindProperty("truckPrefab").objectReferenceValue = prefab.GetComponent<DawnTruckSequence>();
            serialized.FindProperty("truckArrivalStart").objectReferenceValue = begin;
            serialized.FindProperty("truckArrivalStop").objectReferenceValue = end;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(dawn);
            EditorSceneManager.MarkSceneDirty(dawn.gameObject.scene);
            // Caller visually verifies, then explicitly saves the scene.
        }

        // 재질만 다시 만든다 (프리팹 · 씬은 그대로). 12-05 트럭 다듬기: 가림 · 금속매끈함 · 나무 노멀 추가, 4096 텍스처.
        [MenuItem("FiveRivers/Setup/Refresh Dawn Truck Materials")]
        public static void RefreshMaterials() { Materials(); AssetDatabase.SaveAssets(); }

        static (Material truck, Material wood, Material ramp) Materials()
        {
            var ms = Tex("T_GMC_Truck_MetallicSmoothness.png", srgb: false);
            // 매끈함은 금속매끈함 맵 알파가 정한다 (맵이 없으면 예전 값 .28)
            var truck = MaterialAsset(Folder + "/M_DawnTruck.mat", Color.white, .1f, ms ? 1f : .28f);
            truck.SetTexture("_BaseMap", Tex("T_GMC_Truck_BaseColor.jpg"));
            Map(truck, "_BumpMap", "_NORMALMAP", Tex("T_GMC_Truck_Normal.jpg", TextureImporterType.NormalMap, false));
            Map(truck, "_OcclusionMap", "_OCCLUSIONMAP", Tex("T_GMC_Truck_Occlusion.png", srgb: false));
            Map(truck, "_MetallicGlossMap", "_METALLICSPECGLOSSMAP", ms);
            truck.SetFloat("_SmoothnessTextureChannel", 0f);
            // 11-05 open stake-side cargo bed (Docs/Art/DawnTruck_20261105): the FBX "Wood" slot gets painted wood.
            // 12-05: 본체 칠을 올리브(78,80,58)로 옮긴 뒤 나무(평균 89,84,62)가 누렇게 떠서 색조로 맞춘다
            var wood = MaterialAsset(Folder + "/M_DawnTruck_Wood.mat", new Color(.9f, .95f, .93f), 0f, .12f);
            wood.SetTexture("_BaseMap", Tex("T_DawnTruck_Wood.png"));
            Map(wood, "_BumpMap", "_NORMALMAP", Tex("T_DawnTruck_Wood_Normal.png", TextureImporterType.NormalMap, false));
            // 경사판: 새 아틀라스 왼쪽 아래의 고른 칠 판만 늘여 찍는다 (UV 가로 0~1, 세로 0~4)
            var ramp = MaterialAsset(Folder + "/M_DawnTruck_Ramp.mat", new Color(.55f, .55f, .48f), .22f, .15f);
            ramp.SetTexture("_BaseMap", Tex("T_GMC_Truck_BaseColor.jpg"));
            ramp.SetTextureScale("_BaseMap", new Vector2(.085f, .042f));
            ramp.SetTextureOffset("_BaseMap", new Vector2(.012f, .28f));
            Glass();
            // 무광 칠: 새벽 하늘 반사가 앞쪽 판을 노랗게 띄워 올리브 칠과 따로 놀았다 → 주변 반사만 끈다 (전차와 같은 처리)
            foreach (var m in new[] { truck, wood, ramp })
            {
                m.SetFloat("_EnvironmentReflections", 0f);
                m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            }
            return (truck, wood, ramp);
        }

        // 12-05 앞유리: FBX 재질 칸 "Glass" 를 반투명 유리로 바꿔치기한다 (프리팹은 칸 0만 덮어쓰므로 그대로)
        static void Glass()
        {
            var glass = MaterialAsset(Folder + "/M_DawnTruck_Glass.mat", new Color(.36f, .41f, .40f, .24f), 0f, .9f);
            glass.SetFloat("_Surface", 1f);
            glass.SetFloat("_Blend", 0f);
            glass.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            glass.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            glass.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            glass.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            glass.SetFloat("_ZWrite", 0f);
            glass.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            glass.SetOverrideTag("RenderType", "Transparent");
            glass.renderQueue = (int)RenderQueue.Transparent;
            glass.SetShaderPassEnabled("ShadowCaster", false);
            var model = AssetImporter.GetAtPath(ModelPath) as ModelImporter;
            var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), "Glass");
            if (model == null || (model.GetExternalObjectMap().TryGetValue(id, out var current) && current == glass)) return;
            model.AddRemap(id, glass);
            model.SaveAndReimport();
        }

        static void Map(Material material, string slot, string keyword, Texture2D texture)
        {
            if (texture == null) return;
            material.SetTexture(slot, texture);
            material.EnableKeyword(keyword);
        }

        static Texture2D Tex(string file, TextureImporterType type = TextureImporterType.Default, bool srgb = true)
        {
            string path = Folder + "/" + file;
            if (AssetImporter.GetAtPath(path) is TextureImporter im && (im.textureType != type || im.sRGBTexture != srgb || im.maxTextureSize < 4096))
            {
                im.textureType = type; im.sRGBTexture = srgb; im.maxTextureSize = 4096;
                im.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static Material MaterialAsset(string path, Color color, float metallic, float smoothness)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                var shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader == null) throw new InvalidOperationException("URP Lit shader missing.");
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Metallic", metallic);
            material.SetFloat("_Smoothness", smoothness);
            EditorUtility.SetDirty(material);
            return material;
        }

        static GameObject BuildRamp(Transform parent, Material material)
        {
            var ramp = Child(parent, "RearRamp");
            Vector3 top = new Vector3(0f, 1.38f, -3.3f), foot = new Vector3(0f, 0f, -6.9f);
            var mesh = new Mesh { name = "DawnTruck_RearRamp" };
            float half = .45f, thickness = .06f;
            mesh.vertices = new[]
            {
                top + Vector3.left * half, top + Vector3.right * half,
                foot + Vector3.left * half, foot + Vector3.right * half,
                top + Vector3.left * half - Vector3.up * thickness, top + Vector3.right * half - Vector3.up * thickness,
                foot + Vector3.left * half - Vector3.up * thickness, foot + Vector3.right * half - Vector3.up * thickness
            };
            mesh.triangles = new[] { 0,1,2, 2,1,3, 4,6,5, 6,7,5, 0,4,1, 1,4,5, 2,3,6, 3,7,6, 0,2,4, 2,6,4, 1,5,3, 3,5,7 };
            mesh.uv = new[] { new Vector2(0,0),new Vector2(1,0),new Vector2(0,4),new Vector2(1,4),new Vector2(0,0),new Vector2(1,0),new Vector2(0,4),new Vector2(1,4) };
            mesh.RecalculateNormals(); mesh.RecalculateBounds(); mesh.RecalculateTangents();
            const string meshPath = Folder + "/DawnTruck_RearRamp.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            if (existing == null) AssetDatabase.CreateAsset(mesh, meshPath);
            else { EditorUtility.CopySerialized(mesh, existing); Object.DestroyImmediate(mesh); mesh = existing; }
            ramp.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            ramp.gameObject.AddComponent<MeshRenderer>().sharedMaterial = material;
            ramp.gameObject.AddComponent<MeshCollider>().sharedMesh = mesh;
            for (int i = 1; i < 14; i++)
            {
                var slat = GameObject.CreatePrimitive(PrimitiveType.Cube);
                slat.name = "GripSlat_" + i;
                slat.transform.SetParent(ramp, false);
                slat.transform.localPosition = Vector3.Lerp(top, foot, i / 14f) + Vector3.up * .009f;
                slat.transform.localRotation = Quaternion.Euler(-Mathf.Atan2(1.38f, 3.6f) * Mathf.Rad2Deg, 0f, 0f);
                slat.transform.localScale = new Vector3(.86f, .018f, .035f);
                slat.GetComponent<Renderer>().sharedMaterial = material;
                Object.DestroyImmediate(slat.GetComponent<Collider>());
            }
            return ramp.gameObject;
        }

        static Transform Child(Transform parent, string name)
        {
            var child = new GameObject(name).transform; child.SetParent(parent, false); return child;
        }
        static Transform Point(Transform parent, string name, Vector3 local)
        {
            var point = Child(parent, name); point.localPosition = local; return point;
        }
        static void Ground(ref Vector3 point)
        {
            var terrain = Terrain.activeTerrain;
            if (terrain != null) point.y = terrain.SampleHeight(point) + terrain.transform.position.y + .008f;
        }
        static void EnsureEditMode()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play mode before dawn truck setup.");
        }
    }
}


