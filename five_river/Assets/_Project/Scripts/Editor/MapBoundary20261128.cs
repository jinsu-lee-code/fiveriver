using FiveRivers.Core;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace FiveRivers.EditorTools
{
    // 2026-11-28 (사용자: 실행 빌드에서 "맵 밖으로 나가는 부분이 있었다"): 지형(135 × 180 m) 밖에도 걸을 수 있는 배경 능선
    // 메시(Ridges_Continuous_Backdrop, 3,000 m)가 이어져 있어, 참호 뒤로 걸어 나가면 지형 남쪽 · 서쪽(일부 동쪽) 끝을 넘어
    // 배경 위를 계속 걸을 수 있었다(1.5 m 격자로 걸어서 닿는 곳을 따라가니 지형 밖 22,868칸).
    // 지형 네 변에서 Inset 안쪽에 플레이어만 막는 보이지 않는 벽(레이어 8 PlayerBlocker: 플레이어하고만 충돌, 총알 · 시야 ·
    // 적 · 아군 길찾기에는 없음, WorldQuery 참고)을 세운다. 여러 번 실행해도 같다(있던 것을 지우고 다시 만든다). 씬을 저장한다.
    public static class MapBoundary20261128
    {
        public const string RootName = "__PlayerMapBoundary";
        public const float Inset = 3f, Thickness = 2f, Below = 15f, Above = 40f;

        [MenuItem("FiveRivers/Setup/Map Boundary 20261128")]
        public static string Apply()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new System.InvalidOperationException("Play 모드를 종료한 뒤 실행하세요.");
            var terrain = Terrain.activeTerrain;
            if (terrain == null) throw new System.InvalidOperationException("Dabudong 씬을 연 상태에서 실행하세요.");
            var old = GameObject.Find("/" + RootName);
            if (old != null) Object.DestroyImmediate(old);

            var p = terrain.transform.position; var size = terrain.terrainData.size;
            float yLow = p.y - Below, yHigh = p.y + size.y + Above, h = yHigh - yLow, yMid = (yLow + yHigh) * 0.5f;
            float x0 = p.x + Inset, x1 = p.x + size.x - Inset, z0 = p.z + Inset, z1 = p.z + size.z - Inset;
            var root = new GameObject(RootName) { layer = WorldQuery.PlayerBlockerLayer }; // not static: kept out of any NavMesh bake
            void Wall(string name, Vector3 centre, Vector3 extent)
            {
                var go = new GameObject(name) { layer = WorldQuery.PlayerBlockerLayer };
                go.transform.SetParent(root.transform, false);
                go.transform.position = centre;
                var box = go.AddComponent<BoxCollider>();
                box.size = extent;
            }
            float w = x1 - x0 + 2f * Thickness, d = z1 - z0 + 2f * Thickness;
            Wall("South", new Vector3((x0 + x1) * 0.5f, yMid, z0 - Thickness * 0.5f), new Vector3(w, h, Thickness));
            Wall("North", new Vector3((x0 + x1) * 0.5f, yMid, z1 + Thickness * 0.5f), new Vector3(w, h, Thickness));
            Wall("West", new Vector3(x0 - Thickness * 0.5f, yMid, (z0 + z1) * 0.5f), new Vector3(Thickness, h, d));
            Wall("East", new Vector3(x1 + Thickness * 0.5f, yMid, (z0 + z1) * 0.5f), new Vector3(Thickness, h, d));

            var scene = terrain.gameObject.scene;
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            return $"map boundary: x {x0:0.#}..{x1:0.#}, z {z0:0.#}..{z1:0.#}, y {yLow:0}..{yHigh:0} (4 walls, layer {WorldQuery.PlayerBlockerLayer})";
        }
    }
}
