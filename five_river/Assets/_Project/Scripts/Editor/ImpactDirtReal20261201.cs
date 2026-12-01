using System.Text;
using FiveRivers.Combat;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace FiveRivers.EditorTools
{
    // 2026-12-01 (사용자 지시 "흙튀는것도 리얼하게 바꾸고"): 총알이 흙에 박히는 효과(VFX_Impact_Dirt)를 실제 탄착처럼 네 겹으로 다시 짠다.
    //  - Spout: 가늘고 빠르게 솟는 고운 흙 기둥(좁은 원뿔, 중력 · 공기 저항, 빠를 때 늘어나 보임)
    //  - Clods: 비스듬히 튀었다 떨어지는 작은 흙덩이
    //  - Puff:  천천히 부풀며 흩어지는 옅은 흙먼지(가장 오래 남는다)
    //  - Skirt: 땅을 따라 옆으로 퍼지는 낮은 먼지
    // 프리팹의 +Z 가 땅의 법선(쏜 자리의 위)이다(M1Rifle · NightRunDirector 가 그렇게 돌려 놓는다). 빛 받는 재질이라 조명탄 빛을 따른다.
    // 여러 번 실행해도 같다. 편집 모드에서만. Effects 의 ImpactDirt 수명도 먼지가 다 걷힐 때까지로 늘린다.
    public static class ImpactDirtReal20261201
    {
        const string PrefabPath = "Assets/_Project/Art/VFX/VFX_Impact_Dirt.prefab";
        public const float Lifetime = 2.6f;
        static readonly Color SoilDark = new Color(0.20f, 0.15f, 0.10f), Soil = new Color(0.34f, 0.27f, 0.18f), Dust = new Color(0.92f, 0.82f, 0.66f, 0.55f);

        // M_VFX_DebrisLit 는 흙덩이 9칸(3×3) 그림이다 — 알갱이마다 한 칸을 무작위로 골라 그대로 쓴다(전체를 그리면 격자무늬 네모가 된다)
        static void OneTile(ParticleSystem ps)
        {
            var uv = ps.textureSheetAnimation; uv.enabled = true;
            uv.mode = ParticleSystemAnimationMode.Grid; uv.numTilesX = 3; uv.numTilesY = 3;
            uv.animation = ParticleSystemAnimationType.WholeSheet;
            uv.frameOverTime = new ParticleSystem.MinMaxCurve(0f, 0.9999f);
            uv.startFrame = 0f; uv.cycleCount = 1;
        }

        [MenuItem("FiveRivers/Setup/Impact Dirt Real 20261201")]
        public static string Apply()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return "edit mode only";
            var grain = AssetDatabase.LoadAssetAtPath<Material>(BattleVfxLook20261127.DebrisLitPath);
            var smoke = AssetDatabase.LoadAssetAtPath<Material>(BattleVfxLook20261127.SmokeLitPath);
            if (grain == null || smoke == null) throw new System.InvalidOperationException("빛 받는 파티클 재질이 없다 — FiveRivers/Setup 의 Battle VFX Look 을 먼저");
            var sb = new StringBuilder("[ImpactDirtReal]\n");
            using (var scope = new PrefabUtility.EditPrefabContentsScope(PrefabPath))
            {
                var root = scope.prefabContentsRoot;
                for (int i = root.transform.childCount - 1; i >= 0; i--) Object.DestroyImmediate(root.transform.GetChild(i).gameObject);
                foreach (var ps in root.GetComponents<ParticleSystem>()) { Object.DestroyImmediate(root.GetComponent<ParticleSystemRenderer>()); Object.DestroyImmediate(ps); }
                Spout(root.transform, grain);
                Clods(root.transform, grain);
                Puff(root.transform, smoke);
                Skirt(root.transform, smoke);
                sb.AppendLine("  VFX_Impact_Dirt: Spout · Clods · Puff · Skirt");
            }
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != DabudongSetup.ScenePath) scene = EditorSceneManager.OpenScene(DabudongSetup.ScenePath);
            var effects = Object.FindFirstObjectByType<Effects>(FindObjectsInactive.Include);
            if (effects != null)
            {
                var so = new SerializedObject(effects);
                var list = so.FindProperty("entries");
                for (int i = 0; i < list.arraySize; i++)
                {
                    var e = list.GetArrayElementAtIndex(i);
                    if (e.FindPropertyRelative("kind").intValue != (int)EffectKind.ImpactDirt) continue;
                    e.FindPropertyRelative("lifetime").floatValue = Lifetime;
                    sb.AppendLine($"  Effects ImpactDirt lifetime -> {Lifetime}");
                }
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
            }
            AssetDatabase.SaveAssets();
            Debug.Log(sb);
            return sb.ToString();
        }

        static ParticleSystem System(Transform parent, string name, Material mat, int min, int max, float lifeMin, float lifeMax,
            float speedMin, float speedMax, float sizeMin, float sizeMax, float cone, float gravity)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.duration = 0.2f; main.loop = false; main.playOnAwake = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifeMin, lifeMax);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speedMin, speedMax);
            main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.gravityModifier = gravity;
            main.maxParticles = max + 2;
            var emission = ps.emission; emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)min, (short)max) });
            var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Cone; shape.angle = cone; shape.radius = 0.025f;
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat; r.normalDirection = 0f;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            return ps;
        }

        static void Fade(ParticleSystem ps, float peakAlpha, float holdUntil)
        {
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(peakAlpha, 0f), new GradientAlphaKey(peakAlpha, holdUntil), new GradientAlphaKey(0f, 1f) });
            col.color = new ParticleSystem.MinMaxGradient(g);
        }

        static void Drag(ParticleSystem ps, float drag)
        {
            var d = ps.limitVelocityOverLifetime; d.enabled = true; d.drag = drag; d.limit = 40f; d.multiplyDragByParticleSize = false;
        }

        // 고운 흙 기둥: 0.6~1.2 m 솟았다 떨어진다
        static void Spout(Transform parent, Material grain)
        {
            var ps = System(parent, "Spout", grain, 44, 60, 0.55f, 0.95f, 4.5f, 8.5f, 0.008f, 0.02f, 8f, 1f);
            var main = ps.main; main.startColor = new ParticleSystem.MinMaxGradient(SoilDark, Soil);
            OneTile(ps);
            Drag(ps, 0.9f);
            Fade(ps, 1f, 0.75f);
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Stretch; r.velocityScale = 0.035f; r.lengthScale = 1.2f; r.cameraVelocityScale = 0f;
        }

        // 흙덩이: 비스듬히 튀어 0.8 m 안에 떨어진다
        static void Clods(Transform parent, Material grain)
        {
            var ps = System(parent, "Clods", grain, 6, 10, 0.7f, 1.1f, 1.8f, 3.6f, 0.03f, 0.065f, 32f, 1f);
            var main = ps.main; main.startColor = new ParticleSystem.MinMaxGradient(SoilDark, Soil);
            OneTile(ps);
            Drag(ps, 0.6f);
            Fade(ps, 1f, 0.85f);
            var rot = ps.rotationOverLifetime; rot.enabled = true; rot.z = new ParticleSystem.MinMaxCurve(-6f, 6f);
        }

        // 흙먼지: 위로 조금 솟아 부풀며 흩어진다
        static void Puff(Transform parent, Material smoke)
        {
            var ps = System(parent, "Puff", smoke, 5, 7, 1.4f, 2.4f, 0.8f, 2.2f, 0.25f, 0.45f, 16f, -0.015f);
            var main = ps.main; main.startColor = Dust;
            Drag(ps, 1.6f);
            Fade(ps, 1f, 0.12f);
            var size = ps.sizeOverLifetime; size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.5f), new Keyframe(0.25f, 1.6f), new Keyframe(1f, 3.2f)));
            var rot = ps.rotationOverLifetime; rot.enabled = true; rot.z = new ParticleSystem.MinMaxCurve(-0.6f, 0.6f);
            var noise = ps.noise; noise.enabled = true; noise.strength = 0.12f; noise.frequency = 0.6f;
        }

        // 바닥 먼지: 땅을 따라 옆으로 낮게 퍼진다
        static void Skirt(Transform parent, Material smoke)
        {
            var ps = System(parent, "Skirt", smoke, 5, 8, 0.8f, 1.5f, 0.9f, 1.8f, 0.16f, 0.3f, 80f, 0f);
            var main = ps.main; main.startColor = new Color(Dust.r * 0.9f, Dust.g * 0.9f, Dust.b * 0.9f, 0.4f);
            var shape = ps.shape; shape.radius = 0.06f;
            Drag(ps, 3.2f);
            Fade(ps, 1f, 0.1f);
            var size = ps.sizeOverLifetime; size.enabled = true; size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.7f, 1f, 2.2f));
        }
    }
}
