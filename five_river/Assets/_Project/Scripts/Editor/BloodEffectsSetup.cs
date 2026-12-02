using System.IO;
using System.Text;
using FiveRivers.Combat;
using FiveRivers.Data;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace FiveRivers.EditorTools
{
    // 피 효과 (2026-12-01, 사용자 지시 "고어는 아니지만 피튀기는 19금으로"). 여러 번 실행해도 결과가 같다. 편집 모드에서만.
    //  - VFX_Blood_Spray 프리팹: 총알이 나아가던 방향(+Z)으로 튀는 핏방울(늘어난 작은 방울, 중력) + 붉은 안개 한 번 + 들어간 쪽의 작은 방울.
    //    빛 받는 파티클 재질(M_VFX_DebrisLit · M_VFX_SmokeLit, BattleVfxLook20261127)이라 밤 · 조명탄 빛을 따른다. 색은 시작색.
    //  - 튄 핏자국 데칼 텍스처 · 재질(T/M_Decal_BloodSpatter): 한쪽(+V)으로 길게 뻗은 방울들.
    //  - [Systems] 의 Effects 에 BloodSpray 항목을 더하고(있으면 바꿈), BattleDecals 에 핏자국 재질을 잇는다. 장면 저장.
    // 신체 훼손은 없다. 수치: BALANCE.md 2-8 · BattleTraceConfig.
    public static class BloodEffectsSetup
    {
        const string VfxPath = "Assets/_Project/Art/VFX/VFX_Blood_Spray.prefab";
        const string DecalFolder = "Assets/_Project/Art/Decals";
        // 2026-12-01 저녁 (사용자 지시 "피튀는거 보이는거 총맞는순간에 우리팀하고 적군모두 보이게 해놔"): 검붉은 1~2.6 cm 방울 ·
        // 10~22 cm 안개는 밤에 50 m 밖에서 보이지 않았다 → 갓 나온 피의 선홍(빛 받는 재질이라 어둠 · 조명탄 빛을 따른다),
        // 방울 수 · 크기 늘림, 맞는 순간 퍼지는 붉은 안개(약 0.3 → 1 m, 0.5~0.9초). 먼 사람은 BattleDecals 가 거리만큼 키운다.
        // 빛 안 받는 재질(아래 UnlitCopy)이라 이 색이 화면에 그대로 나온다: 밤에 혼자 빛나 보이지 않을 만큼만
        public static readonly Color Blood = new Color(0.36f, 0.02f, 0.015f), BloodDark = new Color(0.20f, 0.008f, 0.006f);
        public const float SprayLifetime = 1.6f;

        [MenuItem("FiveRivers/Setup/Blood Effects")]
        public static string Apply()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return "edit mode only";
            var sb = new StringBuilder();
            var prefab = SprayPrefab(sb);
            var spatter = SpatterMaterial();
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != DabudongSetup.ScenePath) scene = EditorSceneManager.OpenScene(DabudongSetup.ScenePath);
            var effects = Object.FindFirstObjectByType<Effects>(FindObjectsInactive.Include);
            if (effects == null) return sb.AppendLine("no Effects in the scene").ToString();
            var so = new SerializedObject(effects);
            var list = so.FindProperty("entries");
            int at = -1;
            for (int i = 0; i < list.arraySize; i++) if (list.GetArrayElementAtIndex(i).FindPropertyRelative("kind").intValue == (int)EffectKind.BloodSpray) at = i;
            if (at < 0) { at = list.arraySize; list.arraySize++; }
            var e = list.GetArrayElementAtIndex(at);
            e.FindPropertyRelative("kind").intValue = (int)EffectKind.BloodSpray;
            e.FindPropertyRelative("prefab").objectReferenceValue = prefab;
            e.FindPropertyRelative("lifetime").floatValue = SprayLifetime;
            so.ApplyModifiedPropertiesWithoutUndo();
            var decals = effects.GetComponent<BattleDecals>();
            if (decals != null) { decals.ConfigureSpatter(spatter); EditorUtility.SetDirty(decals); }
            sb.AppendLine($"Effects entry BloodSpray #{at}, BattleDecals spatter {(decals != null ? "linked" : "MISSING (run Battle Decals first)")}");
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[BloodEffects]\n" + sb);
            return sb.ToString();
        }

        static GameObject SprayPrefab(StringBuilder sb)
        {
            var drop = AssetDatabase.LoadAssetAtPath<Material>(BattleVfxLook20261127.DebrisLitPath);
            var mist = AssetDatabase.LoadAssetAtPath<Material>(BattleVfxLook20261127.SmokeLitPath);
            if (drop == null || mist == null) throw new System.InvalidOperationException("빛 받는 파티클 재질이 없다 — FiveRivers/Setup 의 Battle VFX Look 을 먼저");
            // 2026-12-01 저녁: 빛 받는 재질은 조명탄이 없는 어둠에서 피를 검은 연기로 만들었다(고지 10 m 사진). 같은 모양 · 섞기의
            // 빛 안 받는 피 전용 재질로 바꿔 어둠에서도 붉은색이 남게 한다. 색은 시작색이 그대로 나오므로 아래 Blood 를 낮춰 둔다.
            drop = UnlitCopy(drop, "Assets/_Project/Art/Materials/M_VFX_BloodDrop.mat");
            // 흙 파편 그림(여러 조각)을 늘리면 빗살 무늬가 됐다(최만수 사진) → 가운데가 진하고 가장자리가 부드러운 둥근 방울 하나
            drop.SetTexture("_BaseMap", DropTexture());
            mist = UnlitCopy(mist, "Assets/_Project/Art/Materials/M_VFX_BloodMist.mat");
            var root = new GameObject("VFX_Blood_Spray");
            try
            {
                // 나가는 쪽: 총알 방향으로 좁은 원뿔, 빠른 방울
                Drops(root.transform, "Exit", drop, 48, 1.8f, 6f, 20f, 0.016f, 0.035f, 0.45f, 0.85f, Quaternion.identity);
                // 들어간 쪽: 반대로 몇 방울
                Drops(root.transform, "Entry", drop, 14, 0.8f, 2.2f, 38f, 0.014f, 0.028f, 0.3f, 0.5f, Quaternion.Euler(0f, 180f, 0f));
                Mist(root.transform, mist);
                Directory.CreateDirectory(Path.GetDirectoryName(VfxPath));
                var prefab = PrefabUtility.SaveAsPrefabAsset(root, VfxPath);
                sb.AppendLine("prefab " + VfxPath);
                return prefab;
            }
            finally { Object.DestroyImmediate(root); }
        }

        static Texture2D DropTexture()
        {
            const string path = "Assets/_Project/Art/VFX/Textures/T_VFX_BloodDrop.png";
            const int n = 64;
            var px = new Color[n * n];
            for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
            {
                float u = (x + 0.5f) / n * 2f - 1f, v = (y + 0.5f) / n * 2f - 1f;
                float r = Mathf.Sqrt(u * u + v * v);
                float a = Mathf.Clamp01((1f - r) * 3f);
                px[y * n + x] = new Color(1f, 1f, 1f, a * a * (3f - 2f * a));
            }
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
            tex.SetPixels(px); tex.Apply();
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            if (imp != null && (!imp.alphaIsTransparency || imp.mipmapEnabled == false || imp.wrapMode != TextureWrapMode.Clamp))
            {
                imp.alphaIsTransparency = true; imp.mipmapEnabled = true; imp.wrapMode = TextureWrapMode.Clamp;
                imp.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static Material UnlitCopy(Material source, string path)
        {
            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null) throw new System.InvalidOperationException("Particles/Unlit 셰이더가 없다");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(source); AssetDatabase.CreateAsset(m, path); }
            else m.CopyPropertiesFromMaterial(source);
            m.shader = shader;
            m.shaderKeywords = source.shaderKeywords;
            m.renderQueue = source.renderQueue;
            EditorUtility.SetDirty(m);
            return m;
        }

        static ParticleSystem System(Transform parent, string name, Quaternion turn)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localRotation = turn;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.duration = 0.2f; main.loop = false; main.playOnAwake = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            var emission = ps.emission; emission.rateOverTime = 0f;
            return ps;
        }

        static void Drops(Transform parent, string name, Material mat, int count, float speedMin, float speedMax, float cone, float sizeMin, float sizeMax, float lifeMin, float lifeMax, Quaternion turn)
        {
            var ps = System(parent, name, turn);
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifeMin, lifeMax);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speedMin, speedMax);
            main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
            main.startColor = new ParticleSystem.MinMaxGradient(Blood, BloodDark);
            main.gravityModifier = 1f;
            main.maxParticles = count + 4;
            var emission = ps.emission;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)(count * 0.8f), (short)count) });
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone; shape.angle = cone; shape.radius = 0.02f;
            var drag = ps.limitVelocityOverLifetime; drag.enabled = true; drag.drag = 1.2f; drag.limit = 30f;
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat; r.normalDirection = 0f;
            // 0.045 → 0.03 도 가까이서 칼날처럼 길었다(최만수 컷신, 12-02 완주 사진: 등 뒤로 15~20 cm 빨간 줄 수십 개가 부채꼴) → 짧은 방울로
            r.renderMode = ParticleSystemRenderMode.Stretch; r.velocityScale = 0.018f; r.lengthScale = 1.25f; r.cameraVelocityScale = 0f;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
        }

        static void Mist(Transform parent, Material mat)
        {
            var ps = System(parent, "Mist", Quaternion.identity);
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 0.9f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 1.8f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.22f, 0.40f);
            main.startColor = new Color(Blood.r, Blood.g, Blood.b, 0.85f);
            main.gravityModifier = 0.1f;
            main.maxParticles = 14;
            var emission = ps.emission;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 8, 11) });
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone; shape.angle = 28f; shape.radius = 0.03f;
            var size = ps.sizeOverLifetime; size.enabled = true; size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 2.4f));
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.5f, 0.4f), new GradientAlphaKey(0f, 1f) });
            col.color = new ParticleSystem.MinMaxGradient(g);
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat; r.normalDirection = 0f;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
        }

        // ---- 튄 핏자국: 가운데 굵은 자국에서 +V 쪽으로 가늘어지는 방울 줄기들 (고정 씨앗이라 늘 같은 그림)
        const int N = 128;
        static Material SpatterMaterial()
        {
            Directory.CreateDirectory(DecalFolder);
            string texPath = DecalFolder + "/T_Decal_BloodSpatter.png", matPath = DecalFolder + "/M_Decal_BloodSpatter.mat";
            var px = new Color[N * N];
            var rnd = new System.Random(1950);
            var blobs = new System.Collections.Generic.List<Vector3> { new Vector3(0f, -0.45f, 0.22f), new Vector3(0.08f, -0.3f, 0.14f), new Vector3(-0.1f, -0.35f, 0.12f) };
            for (int k = 0; k < 7; k++)   // 줄기
            {
                float ang = ((float)rnd.NextDouble() - 0.5f) * 0.9f;
                float len = 0.6f + (float)rnd.NextDouble() * 0.7f;
                int beads = 4 + rnd.Next(5);
                for (int b = 0; b < beads; b++)
                {
                    float t = (b + 1f) / beads;
                    float r = Mathf.Lerp(0.07f, 0.018f, t) * (0.7f + 0.6f * (float)rnd.NextDouble());
                    blobs.Add(new Vector3(Mathf.Sin(ang) * len * t, -0.45f + Mathf.Cos(ang) * len * t, r));
                }
            }
            for (int k = 0; k < 18; k++) blobs.Add(new Vector3(((float)rnd.NextDouble() - 0.5f) * 1.4f, ((float)rnd.NextDouble() - 0.3f) * 1.2f, 0.01f + 0.015f * (float)rnd.NextDouble()));
            for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
            {
                float u = (x - N / 2f) / (N / 2f), v = (y - N / 2f) / (N / 2f);
                float inside = 0f;
                foreach (var b in blobs) { float d = Mathf.Sqrt((u - b.x) * (u - b.x) + (v - b.y) * (v - b.y)) / b.z; inside = Mathf.Max(inside, 1f - d); }
                float a = Mathf.Clamp01(inside * 4f);
                if (Mathf.Abs(u) > 0.97f || Mathf.Abs(v) > 0.97f) a = 0f;
                var c = Color.Lerp(new Color(0.22f, 0.02f, 0.015f), new Color(0.09f, 0.01f, 0.008f), Mathf.Clamp01(inside * 2f));
                px[y * N + x] = new Color(c.r, c.g, c.b, a);
            }
            var tex = new Texture2D(N, N, TextureFormat.RGBA32, false);
            tex.SetPixels(px); tex.Apply();
            File.WriteAllBytes(texPath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(texPath);
            var imp = (TextureImporter)AssetImporter.GetAtPath(texPath);
            imp.alphaIsTransparency = true; imp.wrapMode = TextureWrapMode.Clamp; imp.mipmapEnabled = true; imp.sRGBTexture = true;
            imp.SaveAndReimport();
            var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null) { mat = new Material(Shader.Find("Shader Graphs/Decal")) { name = "M_Decal_BloodSpatter" }; AssetDatabase.CreateAsset(mat, matPath); }
            mat.SetTexture("Base_Map", AssetDatabase.LoadAssetAtPath<Texture2D>(texPath));
            mat.enableInstancing = true;
            EditorUtility.SetDirty(mat);
            return mat;
        }
    }
}
