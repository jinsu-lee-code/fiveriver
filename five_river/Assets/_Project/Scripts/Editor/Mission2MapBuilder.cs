using System.Collections.Generic;
using System.Linq;
using FiveRivers.Core;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace FiveRivers.EditorTools
{
    // 2026-12-02 임무 2 「북으로」 그레이박스 씬 (M02_North.unity). 다부동 씬 위에 추가 로드(Additive)로만 불린다:
    // 카메라 · 조명 · 플레이어 · UI 를 넣지 않고 다부동 씬의 시스템을 그대로 쓴다.
    // 좌표는 다부동에서 멀리 떨어진 x+4000 (지형 x 4000~5000, z 0~1000). 구간 차례: 가산 · 길 · 임진강 · 전차 · 지뢰 · 비행장 · 평양 · 결말.
    // 몇 번 실행해도 같은 결과: 씬의 루트를 모두 지우고 다시 만든다. 재질은 Art/Mission2/ 에 있으면 그대로 쓰고, 지형 에셋은 덮어쓴다.
    // 층(레이어)은 다부동 맵 물체와 같은 Default — 총알 · 시야(WorldQuery.All/Solid)에 걸린다. 철조망 충돌체만 플레이어 전용 차단 레이어.
    public static class Mission2MapBuilder
    {
        // 2026-12-02 (사용자 "인천은 다부동에서 전환되는 새로운 미션으로 … 별도의 장면으로"): 씬 둘.
        // 임무 2 인천 = M02_Incheon, 임무 3 북진(가산 … 평양) = M03_North. 빌드 목록: Dabudong → M02_Incheon → M03_North.
        // 두 씬은 같은 좌표대(x 4000~5000)를 쓰지만 동시에 켜지지 않는다(Mission2Director 가 앞 씬을 끈 뒤 다음 씬을 켠다).
        public const string IncheonPath = "Assets/_Project/Scenes/M02_Incheon.unity";
        public const string NorthPath = "Assets/_Project/Scenes/M03_North.unity";
        const string OldNorthPath = "Assets/_Project/Scenes/M02_North.unity";   // 처음 만든 이름 → M03_North 로 옮김 (GUID 유지)
        public static readonly string[] ScenePaths = { IncheonPath, NorthPath };
        const string ArtDir = "Assets/_Project/Art/Mission2";
        static string TerrainPath => ArtDir + (incheon ? "/M2_Incheon_TerrainData.asset" : "/M2_TerrainData.asset");
        static bool incheon;   // 지금 만드는 씬이 인천인가 (지형 높이 · 물체가 다르다)
        const int HeightRes = 513;
        static readonly Vector3 Origin = new(4000f, 0f, 0f), Size = new(1000f, 60f, 1000f);

        // ---- 지형 수치 (월드 y, 미터) ----
        const float Base = 10f, GasanTop = 32f, RiverBed = 8.9f, WaterLevel = 9.7f, FlatFade = 6f;
        static readonly Vector2 GasanPeak = new(4150f, 150f);
        // 전차 길: 곧게 북쪽 → 동쪽으로 굽음. 굽은 곳은 미 전차 경로(armorRoute) 점을 그대로 따른다
        static readonly Vector2[] TankRoad = { new(4150, 420), new(4150, 560), new(4190, 610), new(4240, 645), new(4258, 690), new(4260, 700) };
        // 기복 없이 평평하게 둘 구역 (x 최소, x 최대, z 최소, z 최대): 길 · 지뢰 길 · 임진강 양안 · 비행장 · 평양 거리
        static readonly Vector4[] FlatZones =
        {
            new(4395, 4405, 75, 325), new(4392, 4408, 415, 665), new(4550, 4750, 160, 255),
            new(4555, 4745, 465, 635), new(4825, 4885, 195, 450),
            new(4805, 4995, 800, 960),   // 인천 방파제 뒤 · 골목
        };
        // 인천 (2026-12-02): 바다 x 4795~4995, z ~796 까지 바닥 5 m, 수면 8.6 m. 방파제 z 797~800 윗면 12 m (뒤 땅 10 m)
        const float SeaFloor = 5f, SeaLevel = 8.6f, WallTop = 12f, WallZ = 798.5f;

        static Transform root, points, people;
        static Terrain terrain;

        [MenuItem("FiveRivers/Setup/Mission Scenes (Incheon + North, Graybox)")]
        public static void BuildMenu() => Build();

        public static bool Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogError("[M2] 플레이 중에는 실행하지 않는다");
                return false;
            }
            var home = SceneManager.GetSceneByPath(DabudongSetup.ScenePath);
            if (!home.isLoaded)
            {
                Debug.LogError("[M2] Dabudong 씬을 연 상태에서 실행한다: " + DabudongSetup.ScenePath);
                return false;
            }
            var map = home.GetRootGameObjects().FirstOrDefault(g => g.name == "[Map]");
            var homeTerrain = HomeTerrain(home, map);
            if (homeTerrain == null) Debug.LogWarning("[M2] 다부동 지형을 찾지 못함 — 지형 레이어 없이 만든다");
            var homeSurface = map != null ? map.GetComponent<NavMeshSurface>() : null;

            // 처음 만든 M02_North 는 M03_North 로 옮긴다 (GUID · 빌드 목록 칸 유지)
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(OldNorthPath) != null && AssetDatabase.LoadAssetAtPath<SceneAsset>(NorthPath) == null)
            {
                string error = AssetDatabase.MoveAsset(OldNorthPath, NorthPath);
                if (!string.IsNullOrEmpty(error)) Debug.LogWarning("[M2] M02_North → M03_North 이동 실패: " + error);
            }

            bool ok = BuildScene(home, IncheonPath, true, homeTerrain, homeSurface) && BuildScene(home, NorthPath, false, homeTerrain, homeSurface);
            AddToBuildSettings();
            AssetDatabase.SaveAssets();
            if (ok) Debug.Log("[M2] 임무 씬 구성 완료: " + string.Join(", ", ScenePaths));
            return ok;
        }

        static bool BuildScene(Scene home, string path, bool incheonScene, Terrain homeTerrain, NavMeshSurface homeSurface)
        {
            var scene = AssetDatabase.LoadAssetAtPath<SceneAsset>(path) != null
                ? EditorSceneManager.OpenScene(path, OpenSceneMode.Additive)
                : EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            incheon = incheonScene;
            try
            {
                foreach (var go in scene.GetRootGameObjects()) Object.DestroyImmediate(go);
                SceneManager.SetActiveScene(scene); // 새 물체가 이 씬에 생기게
                BuildContent(homeTerrain, homeSurface);
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene, path))
                {
                    Debug.LogError("[M2] 씬 저장 실패: " + path);
                    return false;
                }
                return true;
            }
            finally
            {
                SceneManager.SetActiveScene(home);
                EditorSceneManager.CloseScene(scene, true);
                root = points = people = null;
                terrain = null;
                incheon = false;
            }
        }

        // 다부동 씬의 지형 (지형 레이어 · 재질 에셋만 빌려 쓴다. 씬을 건너 참조할 수 없어 homeTerrain 은 런타임이 찾는다)
        static Terrain HomeTerrain(Scene home, GameObject map)
        {
            var t = map != null ? map.transform.Find("Dabudong_Imported/M01_Environment/Terrain") : null;
            if (t != null && t.TryGetComponent(out Terrain found)) return found;
            return home.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Terrain>(true)).FirstOrDefault();
        }

        // 빌드 씬 목록: Dabudong → M02_Incheon → M03_North (옛 M02_North 줄은 지운다)
        static void AddToBuildSettings()
        {
            var scenes = EditorBuildSettings.scenes.Where(s => s.path != OldNorthPath && !ScenePaths.Contains(s.path)).ToList();
            int at = scenes.FindIndex(s => s.path == DabudongSetup.ScenePath) + 1;
            scenes.InsertRange(at, ScenePaths.Select(p => new EditorBuildSettingsScene(p, true)));
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        static void BuildContent(Terrain homeTerrain, NavMeshSurface homeSurface)
        {
            root = new GameObject(incheon ? "[M2_Incheon]" : "[M3_North]").transform;
            terrain = BuildTerrain(homeTerrain);
            points = Group("Points");
            people = Group("People");
            people.gameObject.AddComponent<NavMeshModifier>().ignoreFromBuild = true; // 사람은 바닥이 아니다 (NavMeshBootstrap 과 같은 이유)

            var m2 = root.gameObject.AddComponent<Mission2Points>();
            m2.terrain = terrain;
            m2.starts = new Transform[9];
            m2.goals = new Transform[9];
            if (incheon) BuildIncheon(m2);   // 임무 2 인천 (8번 칸)
            else
            {
                // 임무 3 북진 (0~7번 칸)
                BuildGasan(m2);
                BuildRoad(m2);
                BuildImjin(m2);
                BuildArmor(m2);
                BuildMines(m2);
                BuildAirfield(m2);
                BuildPyongyang(m2);
            }
            // 2026-12-07 그레이박스 위에 바르코 모델을 입힌다 (렌더러만 끄고 "Model" 자식 추가. 충돌체 · 연결은 그대로, 모델 파일이 없으면 그레이박스 유지)
            Mission2Dressing.Apply(root, terrain, incheon);
            EditorUtility.SetDirty(m2);

            // 굽지는 않는다 — 런타임이 M2 진입 때 굽는다. 설정은 다부동 [Map] 과 같게, 층은 NavMeshBootstrap 이 굽기 전에 거르는 것과 같게
            var surface = root.gameObject.AddComponent<NavMeshSurface>();
            surface.collectObjects = CollectObjects.Children;
            surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            surface.layerMask = WorldQuery.All;
            if (homeSurface != null) surface.agentTypeID = homeSurface.agentTypeID;
        }

        // ---- 지형 ----
        static Terrain BuildTerrain(Terrain home)
        {
            GrayboxAssets.EnsureFolder(ArtDir);
            var data = AssetDatabase.LoadAssetAtPath<TerrainData>(TerrainPath);
            if (data == null)
            {
                data = new TerrainData();
                AssetDatabase.CreateAsset(data, TerrainPath);
            }
            data.heightmapResolution = HeightRes; // 해상도를 먼저, 크기를 나중에
            data.size = Size;
            data.alphamapResolution = 512; // new TerrainData() 의 기본값은 낮다
            data.baseMapResolution = 512;
            var heights = new float[HeightRes, HeightRes];
            for (int j = 0; j < HeightRes; j++)
            for (int i = 0; i < HeightRes; i++)
                heights[j, i] = GroundHeight(Origin.x + i * Size.x / (HeightRes - 1), Origin.z + j * Size.z / (HeightRes - 1)) / Size.y;
            data.SetHeights(0, 0, heights);

            // 다부동 지형 레이어 에셋을 그대로 쓰고 첫 레이어로 전체를 칠한다 (나무 · 풀 없음)
            data.terrainLayers = home != null && home.terrainData != null ? home.terrainData.terrainLayers : new TerrainLayer[0];
            if (data.terrainLayers.Length > 0)
            {
                int a = data.alphamapResolution;
                var alpha = new float[a, a, data.terrainLayers.Length];
                for (int j = 0; j < a; j++)
                for (int i = 0; i < a; i++)
                    alpha[j, i, 0] = 1f;
                data.SetAlphamaps(0, 0, alpha);
            }
            EditorUtility.SetDirty(data);

            var go = Terrain.CreateTerrainGameObject(data); // Terrain + TerrainCollider
            go.name = "Terrain_M2";
            go.transform.SetParent(root, false);
            go.transform.position = Origin;
            var t = go.GetComponent<Terrain>();
            if (home != null && home.materialTemplate != null && AssetDatabase.Contains(home.materialTemplate))
                t.materialTemplate = home.materialTemplate;
            t.Flush();
            return t;
        }

        static float GroundHeight(float x, float z)
        {
            // 인천 씬: 평지(방파제 뒤 · 골목) + 방파제 앞 바다만
            float sea = Mathf.Min(Smooth01((796.5f - z) / 2f), Smooth01((z - 500f) / 30f), Smooth01((x - 4795f) / 20f), Smooth01((4995f - x) / 20f));
            if (incheon) return Base - (Base - SeaFloor) * sea;
            var p = new Vector2(x, z);
            float flat = 1f - Smooth01((DistToLine(TankRoad, p) - 5f) / FlatFade);
            foreach (var r in FlatZones)
            {
                float dx = Mathf.Max(r.x - x, 0f, x - r.y), dz = Mathf.Max(r.z - z, 0f, z - r.w);
                flat = Mathf.Max(flat, 1f - Smooth01(Mathf.Sqrt(dx * dx + dz * dz) / FlatFade));
            }
            // 가산: 정상부 반지름 25 m 평평, 반지름 70 m 에서 평지와 만난다
            float hill = 1f - Smooth01((Vector2.Distance(p, GasanPeak) - 25f) / 45f);
            // 아주 약한 기복 ±0.4 m
            float ripple = 0.25f * Mathf.Sin(x * 0.05f + 1.3f) * Mathf.Cos(z * 0.043f) + 0.15f * Mathf.Sin(x * 0.13f + 0.4f) * Mathf.Sin(z * 0.11f + 2.1f);
            // 임진강: x 4560~4740, z 180~200 강바닥, 둑 경사 5 m
            float river = Mathf.Min(Smooth01((z - 175f) / 5f), Smooth01((205f - z) / 5f), Smooth01((x - 4555f) / 5f), Smooth01((4745f - x) / 5f));
            return Base + ripple * (1f - flat) * (1f - hill) + (GasanTop - Base) * hill - (Base - RiverBed) * river;   // 북진 씬에는 바다가 없다
        }

        static float DistToLine(Vector2[] line, Vector2 p)
        {
            float best = float.MaxValue;
            for (int i = 0; i < line.Length - 1; i++)
            {
                var ab = line[i + 1] - line[i];
                float t = Mathf.Clamp01(Vector2.Dot(p - line[i], ab) / ab.sqrMagnitude);
                best = Mathf.Min(best, Vector2.Distance(p, line[i] + ab * t));
            }
            return best;
        }

        static float Smooth01(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
        }

        // ---- A. 가산 산성 ----
        // ---- 0. 인천 (9.15 오후 만조, 적색 해안 방파제) — 2026-12-02 사용자 지시 "인천 상륙은 직접경험하게 … 그레이 박스" ----
        // 국군 해병 신병 시점. 상륙정(움직이는 물체) → 방파제 사다리 → 방파제 뒤 진지 → 첫 골목.
        static void BuildIncheon(Mission2Points m2)
        {
            var g = Group("Incheon");
            // 바다 수면 (충돌체 없음, 보이기만)
            GrayboxAssets.Part(g, PrimitiveType.Cube, "SeaSurface", new Vector3(4895f, SeaLevel, 650f), new Vector3(200f, 0.02f, 294f), Water);
            // 방파제: 바다 바닥에서 윗면 12 m 까지 (뒤 땅 10 m 보다 2 m 높은 턱)
            float wallH = WallTop - SeaFloor + 1f;
            Solid(g, "Seawall", new Vector3(4895f, WallTop - wallH / 2f, WallZ), new Vector3(190f, wallH, 3f), Concrete);
            // 사다리 셋 (방파제 바다 쪽 면) — 보이기만. 오르기는 F 길게(Mission2Director)
            float[] ladders = { 4890f, 4900f, 4910f };
            m2.ladderBottoms = new Transform[ladders.Length];
            m2.ladderTops = new Transform[ladders.Length];
            for (int i = 0; i < ladders.Length; i++)
            {
                float x = ladders[i];
                foreach (float side in new[] { -0.25f, 0.25f })
                    GrayboxAssets.Part(g, PrimitiveType.Cube, $"LadderRail_{i}", new Vector3(x + side, (SeaLevel + WallTop) / 2f + 0.3f, WallZ - 1.6f), new Vector3(0.06f, WallTop - SeaLevel + 1.2f, 0.06f), Marker);
                for (float y = SeaLevel + 0.4f; y < WallTop + 0.8f; y += 0.4f)
                    GrayboxAssets.Part(g, PrimitiveType.Cube, $"LadderRung_{i}", new Vector3(x, y, WallZ - 1.6f), new Vector3(0.5f, 0.04f, 0.04f), Marker);
                var bottom = new GameObject($"LadderBottom_{i}").transform;
                bottom.SetParent(points, false);
                bottom.position = new Vector3(x, SeaLevel + 0.5f, WallZ - 2.2f);
                m2.ladderBottoms[i] = bottom;
                m2.ladderTops[i] = Point($"LadderTop_{i}", x, WallZ + 3f, 0f);
                // 사다리 위 무너진 돌무더기 (높이 1 m) — 올라서자마자 진지 다섯 곳 앞에 맨몸으로 서지 않게 (완주 봇 2회 사망, 12-02)
                Box(g, $"LadderTopRubble_{i}", x, WallZ + 5f, new Vector3(3.2f, 1.2f, 0.9f), Stone);
            }

            // 상륙정 (그레이박스 LCVP 3.2 x 9 m): 바닥 · 옆벽 · 뒷벽 · 앞 램프. 움직이는 물체라 굽기에서 뺀다
            var boat = new GameObject("LCVP").transform;
            boat.SetParent(g, false);
            boat.SetPositionAndRotation(new Vector3(4900f, SeaLevel, 640f), Quaternion.identity);
            boat.gameObject.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
            Solid(boat, "Floor", new Vector3(4900f, SeaLevel + 0.15f, 640f), new Vector3(3.2f, 0.3f, 9f), Metal);
            Solid(boat, "Side_W", new Vector3(4898.3f, SeaLevel + 1.1f, 640f), new Vector3(0.2f, 1.9f, 9f), Metal);
            Solid(boat, "Side_E", new Vector3(4901.7f, SeaLevel + 1.1f, 640f), new Vector3(0.2f, 1.9f, 9f), Metal);
            Solid(boat, "Back", new Vector3(4900f, SeaLevel + 1.1f, 635.5f), new Vector3(3.2f, 1.9f, 0.2f), Metal);
            var ramp = new GameObject("RampHinge").transform;   // 앞 아래 모서리를 축으로 내린다
            ramp.SetParent(boat, false);
            ramp.position = new Vector3(4900f, SeaLevel + 0.3f, 644.5f);
            // 모델 램프에 맞춘 충돌체 (길이 · 두께 = 블렌더 출력값). 내리면 윗면 = 경첩 높이
            const float rampLength = 2.366f, rampThick = 0.541f;
            var rampBox = Solid(ramp, "Ramp", ramp.position, new Vector3(3.2f, rampLength, rampThick), Metal).transform;
            rampBox.localRotation = Quaternion.Euler(FiveRivers.Narrative.Mission2Director.RampLean, 0f, 0f);
            rampBox.localPosition = rampBox.localRotation * new Vector3(0f, rampLength * 0.5f, rampThick * 0.5f);
            m2.incheonBoat = boat;
            m2.incheonRamp = ramp;
            m2.incheonBoatStart = Point("IncheonBoatStart", 4900f, 640f, 0f);
            m2.incheonBoatStart.position = new Vector3(4900f, SeaLevel, 640f);
            // 램프 끝이 방파제 바다 쪽 면(WallZ - 1.5)에 닿는 자리: 배 원점 = 면 - 내린 램프 길이 - 경첩 앞 거리 4.5 (2026-12-07 모델 램프 길이에 맞춤, 전엔 1.5 m 박혔다)
            float boatEndZ = WallZ - 1.5f - rampLength - 4.5f;
            m2.incheonBoatEnd = Point("IncheonBoatEnd", 4900f, boatEndZ, 0f);
            m2.incheonBoatEnd.position = new Vector3(4900f, SeaLevel, boatEndZ);
            // 플레이어 자리: 상륙정 안 가운데 (배의 자식 — 배와 함께 움직인다)
            var start = new GameObject("Start_8_Incheon").transform;
            start.SetParent(boat, false);
            start.SetPositionAndRotation(new Vector3(4900f, SeaLevel + 0.35f, 639f), Quaternion.identity);
            m2.starts[8] = start;
            // 같이 탄 해병 넷 (그레이박스 사람)
            for (int i = 0; i < 4; i++)
            {
                var mate = Person("Marine_" + i, 0f, 0f, 0f);
                mate.SetParent(boat, true);
                mate.position = new Vector3(4899.2f + (i % 2) * 1.6f, SeaLevel + 0.3f, 641.2f - (i / 2) * 2.4f);
            }

            // 방파제 뒤 진지 다섯 (낮은 모래주머니 + 뒤 엄폐 자리, 남쪽 = 방파제 쪽을 본다)
            Vector2[] nests = { new(4874, 822), new(4889, 826), new(4907, 824), new(4922, 820), new(4936, 828) };
            m2.incheonCovers = new Transform[nests.Length];
            for (int i = 0; i < nests.Length; i++)
            {
                Box(g, "Sandbags_" + i, nests[i].x, nests[i].y - 1.2f, new Vector3(3f, 1.1f, 0.9f), Sandbag);
                m2.incheonCovers[i] = Point("IncheonCover_" + i, nests[i].x, nests[i].y, 180f);
            }
            // 함포 사격이 떨어지는 해안 쪽 (방파제 뒤 · 진지 너머)
            Vector2[] shore = { new(4860, 845), new(4930, 850), new(4880, 870), new(4955, 835), new(4845, 830), new(4915, 880) };
            m2.incheonShore = new Transform[shore.Length];
            for (int i = 0; i < shore.Length; i++) m2.incheonShore[i] = Point("IncheonShell_" + i, shore[i].x, shore[i].y, 0f);
            // 첫 골목: 집 사이 폭 6 m (x 4900), z 850~915
            // 2026-12-07 높이 5~7 → 7~9: 바르코 2층 상점 모델(폭 10 에 높이 약 7)이 충돌체보다 높아 위층을 총알이 지나가지 않게
            for (int i = 0; i < 6; i++)
            {
                Box(g, "IncheonHouse_W_" + i, 4891f, 852f + 12f * i, new Vector3(10f, 7f + i % 3, 10f), Concrete);
                Box(g, "IncheonHouse_E_" + i, 4909f, 852f + 12f * i, new Vector3(10f, 8f - i % 2, 10f), Stone);
            }
            m2.goals[8] = Point("Goal_8_Incheon", 4900f, 905f, 0f);
        }

        static void BuildGasan(Mission2Points m2)
        {
            var g = Group("Gasan");
            const float wallR = 30f, gapHalf = 2f, blockLength = 3f;
            // 원을 따라 이은 돌성벽 (두께 1.2, 보이는 높이 약 3 m). 남쪽에 폭 4 m 무너진 틈
            float gapDeg = Mathf.Asin(gapHalf / wallR) * Mathf.Rad2Deg, arc = 360f - 2f * gapDeg;
            int n = Mathf.CeilToInt(wallR * arc * Mathf.Deg2Rad / blockLength);
            float step = arc / n, length = 2f * (wallR + 0.6f) * Mathf.Sin(step * 0.5f * Mathf.Deg2Rad) + 0.05f;
            for (int i = 0; i < n; i++)
            {
                float a = (-90f + gapDeg + (i + 0.5f) * step) * Mathf.Deg2Rad;
                var outward = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                var c = GasanPeak + outward * wallR;
                Box(g, "Wall_" + i, c.x, c.y, new Vector3(length, 3.4f, 1.2f), Stone, Yaw(outward), 0.4f);
            }
            // 틈: 양 끝에 무너진 돌무더기 (0.6 m). 점프가 없어 가운데 1.8 m 는 밟고 지나가는 낮은 자갈만 (보이기만)
            var gate = GasanPeak + Vector2.down * wallR;
            Box(g, "GapRubble_W", gate.x - 1.45f, gate.y, new Vector3(1.1f, 0.9f, 1.6f), Stone, 12f, 0.3f);
            Box(g, "GapRubble_E", gate.x + 1.45f, gate.y, new Vector3(1.1f, 0.9f, 1.6f), Stone, -10f, 0.3f);
            GrayboxAssets.Part(g, PrimitiveType.Sphere, "GapGravel", G(gate.x, gate.y), new Vector3(1.8f, 0.3f, 1.8f), Stone);

            // 성 안 엄폐: 돌무더기 · 무너진 벽 조각 6개 (보이는 높이 1~1.3 m), 그 뒤에 틈을 바라보는 엄폐 자리
            Vector2[] spots = { new(-14, 4), new(12, 6), new(-6, 14), new(7, 18), new(-19, -6), new(18, -8) };
            float[] heights = { 1.2f, 1.1f, 1.3f, 1.0f, 1.25f, 1.15f };
            m2.gasanCovers = new Transform[spots.Length];
            for (int i = 0; i < spots.Length; i++)
            {
                var p = GasanPeak + spots[i];
                var face = (gate - p).normalized;
                var c = p + face * 1.1f;
                bool wall = i % 2 == 1;
                Box(g, (wall ? "BrokenWall_" : "Rubble_") + i, c.x, c.y,
                    new Vector3(wall ? 2.8f : 2.2f, heights[i] + 0.2f, wall ? 0.7f : 1.4f), Stone, Yaw(face) + (wall ? 0f : 8f));
                m2.gasanCovers[i] = Point("GasanCover_" + i, p.x, p.y, Yaw(face));
            }
            Section(m2, 0, "Gasan", new(4150, 90), GasanPeak);
        }

        // ---- B. 다부동 너머 길 ----
        static void BuildRoad(Mission2Points m2)
        {
            var g = Group("Road");
            Plate(g, "RoadStrip", 4400f, 200f, 6f, 240f, Dirt);
            Box(g, "AbandonedTruck", 4402f, 160f, new Vector3(2.4f, 2.2f, 6f), Metal, 15f, 0.05f);

            // 버려진 포: 바퀴 둘 + 남쪽으로 조금 들린 포신. 충돌체는 뿌리 상자 하나
            var gun = new GameObject("AbandonedGun").transform;
            gun.SetParent(g, false);
            gun.position = G(4396f, 200f);
            var col = gun.gameObject.AddComponent<BoxCollider>();
            col.center = new Vector3(0f, 0.75f, -1.2f);
            col.size = new Vector3(2.2f, 1.5f, 4.6f);
            foreach (float side in new[] { -0.9f, 0.9f })
                GrayboxAssets.Part(gun, PrimitiveType.Cylinder, "Wheel", new Vector3(side, 0.6f, 0f), new Vector3(1.2f, 0.12f, 1.2f), Metal, new Vector3(0f, 0f, 90f));
            GrayboxAssets.Part(gun, PrimitiveType.Cylinder, "Barrel", new Vector3(0f, 1.26f, -1.77f), new Vector3(0.16f, 1.8f, 0.16f), Metal, new Vector3(80f, 180f, 0f));

            m2.prisoners = new[] { Person("POW_1", 4404f, 230f, 180f), Person("POW_2", 4397f, 238f, 180f) };
            Section(m2, 1, "Road", new(4400, 90), new(4400, 310));
        }

        // ---- C. 임진강 ----
        static void BuildImjin(Mission2Points m2)
        {
            var g = Group("Imjin");
            GrayboxAssets.Part(g, PrimitiveType.Cube, "WaterSurface", new Vector3(4650f, WaterLevel - 0.01f, 190f), new Vector3(180f, 0.02f, 24f), Water);
            var water = new GameObject("ImjinWater");
            water.transform.SetParent(g, false);
            water.transform.position = new Vector3(4650f, WaterLevel, 190f);
            m2.imjinWater = water.AddComponent<BoxCollider>();
            m2.imjinWater.isTrigger = true;
            m2.imjinWater.size = new Vector3(180f, 2f, 24f);
            water.AddComponent<NavMeshModifier>().ignoreFromBuild = true; // 트리거 상자가 굽기에서 바닥이 되지 않게

            // 북쪽 둑 철조망 (x 4648~4652 틈). 보이는 가는 상자 + 사람만 막는 충돌체 (총알 · 시야는 지나간다 — 철조망 너머 사격전)
            foreach (var (x0, x1, side) in new[] { (4600f, 4648f, "W"), (4652f, 4700f, "E") })
            {
                for (float x = x0; x < x1 - 0.01f; x += 4f)
                    GrayboxAssets.Part(g, PrimitiveType.Cube, "Wire", G(x + 2f, 215f, 0.5f), new Vector3(4f, 1f, 0.1f), Metal);
                var blocker = new GameObject("WireBlocker_" + side) { layer = WorldQuery.PlayerBlockerLayer };
                blocker.transform.SetParent(g, false);
                blocker.transform.position = G((x0 + x1) / 2f, 215f, 0.6f);
                blocker.AddComponent<BoxCollider>().size = new Vector3(x1 - x0, 1.2f, 0.5f);
            }

            // 토치카 둘 (남쪽 면 가로 총안은 모양만). 엄폐 자리는 토치카 양옆 — 상자 안은 시야가 막혀 사격할 수 없다
            var covers = new List<Transform>();
            Vector2[] tochkas = { new(4635, 240), new(4668, 245) };
            for (int i = 0; i < tochkas.Length; i++)
            {
                var t = tochkas[i];
                Box(g, "Tochka_" + i, t.x, t.y, new Vector3(4f, 2.8f, 4f), Concrete, 0f, 0.3f);
                GrayboxAssets.Part(g, PrimitiveType.Cube, "TochkaSlit_" + i, G(t.x, t.y - 2.01f, 1.5f), new Vector3(2.4f, 0.22f, 0.04f), Slit);
                covers.Add(Point($"ImjinCover_T{i}_W", t.x - 2.7f, t.y + 0.3f, 180f));
                covers.Add(Point($"ImjinCover_T{i}_E", t.x + 2.7f, t.y + 0.3f, 180f));
            }
            // 토치카 옆 얕은 참호 흙둑 둘 (보이는 높이 0.9 m)과 그 뒤 엄폐 자리
            Vector2[] berms = { new(4623, 242), new(4680, 247) };
            for (int i = 0; i < berms.Length; i++)
            {
                Box(g, "TrenchBerm_" + i, berms[i].x, berms[i].y, new Vector3(7f, 1.1f, 1.4f), Dirt);
                covers.Add(Point("ImjinCover_Trench_" + i, berms[i].x, berms[i].y + 1.5f, 180f));
            }
            m2.imjinCovers = covers.ToArray();
            Section(m2, 2, "Imjin", new(4650, 140), new(4650, 265));
        }

        // ---- D. 전차 길 ----
        static void BuildArmor(Mission2Points m2)
        {
            var g = Group("ArmorRoad");
            for (int i = 0; i < TankRoad.Length - 1; i++)
                Strip(g, "RoadStrip_" + i, TankRoad[i], TankRoad[i + 1], 6f, Dirt);
            // 길가 흙 둔덕 (x, z, 바닥 반지름, 높이 4~6 m): 곧은 길 동쪽 · 굽은 안쪽에 몰아 굽은 곳 너머(적 전차)가 안 보이게
            Vector4[] mounds =
            {
                new(4168, 470, 8, 5), new(4168, 492, 8, 6), new(4168, 514, 8, 5), new(4168, 536, 8, 6),
                new(4180, 578, 7, 6), new(4205, 600, 8, 5),
                new(4133, 455, 7, 4), new(4134, 515, 7, 5), new(4168, 628, 8, 5), new(4224, 672, 7, 4),
            };
            for (int i = 0; i < mounds.Length; i++) Mound(g, "Mound_" + i, mounds[i]);

            m2.usTank = Tank(g, "US_Tank", 4150f, 440f, 0f, TankUs);
            m2.enemyTank = Tank(g, "Enemy_Tank", 4262f, 668f, 225f, TankEnemy);
            m2.enemyTank.gameObject.SetActive(false);

            Vector2[] route = { new(4150, 440), new(4150, 500), new(4150, 560), new(4190, 610), new(4240, 645), new(4258, 690) };
            m2.armorRoute = new Transform[route.Length];
            for (int i = 0; i < route.Length; i++)
            {
                var d = i + 1 < route.Length ? route[i + 1] - route[i] : route[i] - route[i - 1];
                m2.armorRoute[i] = Point("ArmorRoute_" + i, route[i].x, route[i].y, Yaw(d));
            }
            Section(m2, 3, "Armor", new(4150, 425), new(4260, 700));
        }

        // ---- E. 지뢰 길 ----
        static void BuildMines(Mission2Points m2)
        {
            var g = Group("MineRoad");
            Plate(g, "RoadStrip", 4400f, 540f, 12f, 240f, Dirt);
            float[] offsets = { 0, 2, 4, 3, 0, -3, -4, -2, 0, 1 };
            m2.mineLane = new Transform[offsets.Length];
            for (int i = 0; i < offsets.Length; i++)
                m2.mineLane[i] = Point("MineLane_" + i, 4400f + offsets[i], 430f + 25f * i, 0f);
            // 점 사이 길 양쪽 흰 말뚝 (가운데에서 ±mineLaneHalfWidth, 5 m 간격)
            for (int i = 0; i < offsets.Length - 1; i++)
            {
                Vector2 a = XZ(m2.mineLane[i]), b = XZ(m2.mineLane[i + 1]);
                var dir = (b - a).normalized;
                var side = new Vector2(dir.y, -dir.x) * m2.mineLaneHalfWidth;
                int count = Mathf.RoundToInt(Vector2.Distance(a, b) / 5f);
                for (int k = 0; k < count; k++)
                {
                    var p = Vector2.Lerp(a, b, (k + 0.5f) / count);
                    Box(g, "Stake", p.x + side.x, p.y + side.y, new Vector3(0.1f, 1f, 0.1f), Marker, 0f, 0f);
                    Box(g, "Stake", p.x - side.x, p.y - side.y, new Vector3(0.1f, 1f, 0.1f), Marker, 0f, 0f);
                }
            }
            m2.guidePrisoner = Person("POW_Guide", 4400f, 440f, 180f);
            // 멀리 대동교 쪽 연기 (지름 6, 높이 60, 충돌체 없음)
            m2.bridgeSmoke = GrayboxAssets.Part(g, PrimitiveType.Cylinder, "BridgeSmoke", G(4400f, 990f, 30f), new Vector3(6f, 30f, 6f), Smoke).transform;
            Section(m2, 4, "Mines", new(4400, 425), XZ(m2.mineLane[offsets.Length - 1]) + Vector2.up * 5f);
        }

        // ---- F. 미림비행장 ----
        static void BuildAirfield(Mission2Points m2)
        {
            var g = Group("Airfield");
            Plate(g, "Apron", 4650f, 535f, 180f, 130f, Paving);
            Plate(g, "RunwayStripe", 4650f, 500f, 180f, 18f, Runway, 0.035f);
            // 격납고 30 x 10 x 20: 남쪽 면이 열린 상자 (뒷벽 · 옆벽 · 지붕 · 앞 처마보)
            const float hx = 4650f, hz = 620f;
            Box(g, "Hangar_Back", hx, hz + 9.75f, new Vector3(30f, 10.2f, 0.5f), Metal);
            Box(g, "Hangar_West", hx - 14.75f, hz, new Vector3(0.5f, 10.2f, 20f), Metal);
            Box(g, "Hangar_East", hx + 14.75f, hz, new Vector3(0.5f, 10.2f, 20f), Metal);
            Solid(g, "Hangar_Roof", G(hx, hz, 10.2f), new Vector3(30f, 0.4f, 20f), Metal);
            Solid(g, "Hangar_Header", G(hx, hz - 9.75f, 9f), new Vector3(30f, 2f, 0.5f), Metal);
            // 2026-12-07 문 닫힌 모델에 맞춰 앞면을 막는다 (임무는 문 앞 z 605 까지만 간다). 남쪽 면 z 610.0, 높이 0~10
            Box(g, "Hangar_Front", hx, hz - 9.75f, new Vector3(30f, 10.2f, 0.5f), Metal);
            // 모델 아치 지붕(꼭대기 12 m): 지붕 위 1.8 m 를 두 단으로 덮는다 (10.2~11.1 폭 22, 11.1~12.0 폭 12)
            Solid(g, "Hangar_Arch_0", G(hx, hz, 10.65f), new Vector3(22f, 0.9f, 20f), Metal);
            Solid(g, "Hangar_Arch_1", G(hx, hz, 11.55f), new Vector3(12f, 0.9f, 20f), Metal);

            // 모래주머니 반원 진지 4곳 (남쪽 반원, 반지름 2.2 m, 5 토막). 진지마다 뒤에 2명 자리
            Vector2[] nests = { new(4600, 565), new(4630, 580), new(4672, 578), new(4702, 565) };
            m2.airfieldCovers = new Transform[nests.Length * 2];
            for (int i = 0; i < nests.Length; i++)
            {
                var c = nests[i];
                for (int k = 0; k < 5; k++)
                {
                    float a = (198f + 36f * k) * Mathf.Deg2Rad;
                    var outward = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                    var s = c + outward * 2.2f;
                    Box(g, $"Sandbags_{i}_{k}", s.x, s.y, new Vector3(1.5f, 0.95f, 0.6f), Sandbag, Yaw(outward), 0.05f);
                }
                m2.airfieldCovers[i * 2] = Point($"AirfieldCover_{i}_0", c.x - 1f, c.y - 0.6f, 180f);
                m2.airfieldCovers[i * 2 + 1] = Point($"AirfieldCover_{i}_1", c.x + 1f, c.y - 0.6f, 180f);
            }
            Section(m2, 5, "Airfield", new(4650, 440), new(4650, 605));
        }

        // ---- G. 평양 거리 ----
        static void BuildPyongyang(Mission2Points m2)
        {
            var g = Group("Pyongyang");
            Plate(g, "Street", 4850f, 310f, 10f, 220f, Paving);
            // 거리 양쪽 건물 (폭 · 깊이 10, 높이 8~14): 중심 간격 12 m 로 7개씩, z 225 부터
            for (int i = 0; i < 7; i++)
            {
                Box(g, "House_W_" + i, 4839f, 225f + 12f * i, new Vector3(10f, 8.2f + i * 5 % 7, 10f), Concrete);
                Box(g, "House_E_" + i, 4861f, 225f + 12f * i, new Vector3(10f, 8.2f + (i * 5 + 2) % 7, 10f), Concrete);
            }
            // 교회 12 x 10(높이) x 16 + 남쪽 끝 지붕 위 종탑 4 x 10(높이) x 4. 종 = 종탑 꼭대기
            Box(g, "Church", 4872f, 330f, new Vector3(10.75f, 10.2f, 16f), Stone);
            float roof = Y(4872f, 324f) + 10f;
            Solid(g, "BellTower", new Vector3(4872f, roof + 5f, 324f), new Vector3(4f, 10f, 4f), Stone);
            m2.bell = new GameObject("Bell").transform;
            m2.bell.SetParent(g, false);
            m2.bell.position = new Vector3(4872f, roof + 10f, 324f);
            // 시청 30 x 16(높이) x 14, 남쪽 면이 거리 끝을 바라본다
            Box(g, "CityHall", 4850f, 435f, new Vector3(30f, 14.77f, 14f), Concrete);

            Section(m2, 6, "Pyongyang", new(4850, 210), new(4850, 410));
            m2.starts[7] = Point("Start_7_Ending", 4850f, 410f, 0f); // 결말: 시청 앞 (goal 없음)
        }

        // ---- 공용 도구 ----
        static Transform Group(string name)
        {
            var t = new GameObject(name).transform;
            t.SetParent(root, false);
            return t;
        }

        static float Y(float x, float z) => terrain.SampleHeight(new Vector3(x, 0f, z)) + terrain.transform.position.y;
        static Vector3 G(float x, float z, float lift = 0f) => new(x, Y(x, z) + lift, z);
        static Vector2 XZ(Transform t) => new(t.position.x, t.position.z);
        static float Yaw(Vector2 d) => Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg;

        static Transform Point(string name, float x, float z, float yaw)
        {
            var t = new GameObject(name).transform;
            t.SetParent(points, false);
            t.SetPositionAndRotation(G(x, z), Quaternion.Euler(0f, yaw, 0f));
            return t;
        }

        static void Section(Mission2Points m2, int i, string name, Vector2 start, Vector2 goal)
        {
            m2.starts[i] = Point($"Start_{i}_{name}", start.x, start.y, 0f); // 모두 북쪽을 본다
            m2.goals[i] = Point($"Goal_{i}_{name}", goal.x, goal.y, 0f);
        }

        // 충돌체(BoxCollider) 있는 상자
        static GameObject Solid(Transform parent, string name, Vector3 center, Vector3 size, Material mat, float yaw = 0f)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(center, Quaternion.Euler(0f, yaw, 0f));
            go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return go;
        }

        // 바닥을 지형보다 sink 만큼 묻은 상자 (기복 · 비탈에서 뜨지 않게)
        static GameObject Box(Transform parent, string name, float x, float z, Vector3 size, Material mat, float yaw = 0f, float sink = 0.2f)
            => Solid(parent, name, G(x, z, size.y / 2f - sink), size, mat, yaw);

        // 지형 위 얇은 판 (보이기만 — 아래 지형이 평평해 바닥은 지형이 맡는다)
        static void Plate(Transform parent, string name, float x, float z, float sx, float sz, Material mat, float lift = 0.02f)
            => GrayboxAssets.Part(parent, PrimitiveType.Cube, name, G(x, z, lift), new Vector3(sx, 0.04f, sz), mat);

        static void Strip(Transform parent, string name, Vector2 a, Vector2 b, float width, Material mat)
        {
            var mid = (a + b) / 2f;
            var d = b - a;
            GrayboxAssets.Part(parent, PrimitiveType.Cube, name, G(mid.x, mid.y, 0.02f), new Vector3(width, 0.04f, d.magnitude + width * 0.5f), mat, new Vector3(0f, Yaw(d), 0f));
        }

        // 흙 둔덕 (x, z, 바닥 반지름, 높이): 세로로 늘린 구를 높이만큼 묻는다. 늘린 구는 SphereCollider 로 모양이 안 맞아 MeshCollider
        static void Mound(Transform parent, string name, Vector4 m)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<SphereCollider>());
            go.AddComponent<MeshCollider>().sharedMesh = go.GetComponent<MeshFilter>().sharedMesh;
            go.transform.SetParent(parent, false);
            go.transform.position = G(m.x, m.y, -m.w);
            float width = 2f * m.z / 0.866f; // 반지름 2h 의 절반을 묻으면 바닥 폭은 지름의 0.866 배
            go.transform.localScale = new Vector3(width, 4f * m.w, width);
            go.GetComponent<MeshRenderer>().sharedMaterial = Dirt;
        }

        // 그레이박스 사람 (캡슐 1.75 m)
        static Transform Person(string name, float x, float z, float yaw)
        {
            const float height = 1.75f;
            var go = new GameObject(name);
            go.transform.SetParent(people, false);
            go.transform.SetPositionAndRotation(G(x, z), Quaternion.Euler(0f, yaw, 0f));
            var col = go.AddComponent<CapsuleCollider>();
            col.height = height;
            col.radius = 0.3f;
            col.center = new Vector3(0f, height / 2f, 0f);
            GrayboxAssets.Part(go.transform, PrimitiveType.Capsule, "Body", col.center, new Vector3(0.6f, height / 2f, 0.6f), Cloth);
            return go.transform;
        }

        // 그레이박스 전차: 차체 3.5x1.4x7 + 포탑 2.4x1x2.6 + 포신 4 m. 움직이는 물체라 굽기에서 뺀다
        static Transform Tank(Transform parent, string name, float x, float z, float yaw, Material paint)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(G(x, z), Quaternion.Euler(0f, yaw, 0f));
            var hull = go.AddComponent<BoxCollider>();
            hull.center = new Vector3(0f, 0.7f, 0f);
            hull.size = new Vector3(3.5f, 1.4f, 7f);
            var turret = go.AddComponent<BoxCollider>();
            turret.center = new Vector3(0f, 1.9f, -0.3f);
            turret.size = new Vector3(2.4f, 1f, 2.6f);
            GrayboxAssets.Part(go.transform, PrimitiveType.Cube, "Hull", hull.center, hull.size, paint);
            GrayboxAssets.Part(go.transform, PrimitiveType.Cube, "Turret", turret.center, turret.size, paint);
            GrayboxAssets.Part(go.transform, PrimitiveType.Cylinder, "Barrel", new Vector3(0f, 1.95f, 3f), new Vector3(0.18f, 2f, 0.18f), paint, new Vector3(90f, 0f, 0f));
            go.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
            return go.transform;
        }

        // ---- 재질 (회색조: 돌 · 콘크리트 · 나무 · 흙길 · 물만 구분). 이미 있으면 그대로 쓴다 ----
        static Material Mat(string name, Color color, float smoothness = 0.15f)
        {
            string path = $"{ArtDir}/M_M2_{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat != null) return mat;
            GrayboxAssets.EnsureFolder(ArtDir);
            mat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "M_M2_" + name };
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Smoothness", smoothness);
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        static Material Stone => Mat("Stone", new Color(0.42f, 0.41f, 0.39f));
        static Material Concrete => Mat("Concrete", new Color(0.56f, 0.56f, 0.54f));
        static Material Dirt => Mat("Dirt", new Color(0.36f, 0.31f, 0.24f));
        static Material Water => Mat("Water", new Color(0.12f, 0.16f, 0.18f), 0.85f);
        static Material Paving => Mat("Paving", new Color(0.30f, 0.30f, 0.30f));
        static Material Runway => Mat("Runway", new Color(0.62f, 0.62f, 0.60f));
        static Material Sandbag => Mat("Sandbag", new Color(0.45f, 0.40f, 0.31f));
        static Material Metal => Mat("Metal", new Color(0.20f, 0.20f, 0.21f));
        static Material Slit => Mat("Slit", new Color(0.03f, 0.03f, 0.03f));
        static Material Marker => Mat("Marker", new Color(0.85f, 0.85f, 0.82f));
        static Material Smoke => Mat("Smoke", new Color(0.40f, 0.40f, 0.42f));
        static Material Cloth => Mat("Cloth", new Color(0.48f, 0.47f, 0.44f));
        static Material TankUs => Mat("TankUS", new Color(0.33f, 0.35f, 0.30f));
        static Material TankEnemy => Mat("TankEnemy", new Color(0.18f, 0.22f, 0.18f));
    }
}
