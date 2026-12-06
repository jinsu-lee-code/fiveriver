using System.Collections.Generic;
using FiveRivers.Data;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace FiveRivers.Combat
{
    // 전투 흔적 데칼 (부족한 점 5번, 2026-11-26). 얇은 어댑터: 효과가 생기는 자리(Effects.SpawnedAt)에 총알 자국 · 그을음을,
    // 쓰러진 몸이 멈춘 자리(EnemyAgent.BodySettled)에 몸 아래 흙에 스민 핏자국을 URP 데칼로 남긴다.
    // 데칼은 효과 컨테이너 밑이라 체크포인트 복구 · 새 회차(Effects.ClearAll)에 함께 지워진다(핵심 규칙 3 · 4).
    // 종류마다 상한(BattleTraceConfig)을 넘으면 가장 오래된 것부터 지운다. 점수 · 처치 피드백이 아니라 땅에 남는 흔적일 뿐(규칙 6).
    // 메뉴 FiveRivers/Setup/Battle Decals 가 재질 · 렌더러 기능 · 이 컴포넌트를 연결한다.
    public sealed class BattleDecals : MonoBehaviour
    {
        [SerializeField] BattleTraceConfig config;
        [SerializeField] Effects effects;
        [SerializeField] Material bulletMaterial, scorchMaterial, bloodMaterial;
        [SerializeField] Material spatterMaterial;   // 2026-12-01 튄 핏자국 (메뉴 FiveRivers/Setup/Blood Effects)

        readonly Queue<DecalProjector> bullets = new Queue<DecalProjector>(), scorches = new Queue<DecalProjector>(), bloods = new Queue<DecalProjector>(), spatters = new Queue<DecalProjector>();
        // 번지는 웅덩이: 데칼 · 다 번진 크기 · 시작 시각
        readonly List<(DecalProjector decal, float size, float at)> pools = new List<(DecalProjector, float, float)>();
        Transform eye;
        int seed;

        public int Count => bullets.Count + scorches.Count + bloods.Count + spatters.Count;

        public void Configure(BattleTraceConfig traceConfig, Effects owner, Material bullet, Material scorch, Material blood)
        {
            config = traceConfig; effects = owner; bulletMaterial = bullet; scorchMaterial = scorch; bloodMaterial = blood;
        }

        public void ConfigureSpatter(Material spatter) => spatterMaterial = spatter;

        void OnEnable()
        {
            if (effects == null || config == null) { enabled = false; return; }
            effects.SpawnedAt += OnEffect;
            EnemyAgent.BodySettled += OnBody;
            BloodHits.Wounded += OnWound;
            LyingBodyRest.Settled += OnLying;
        }

        void OnDisable()
        {
            if (effects != null) effects.SpawnedAt -= OnEffect;
            EnemyAgent.BodySettled -= OnBody;
            BloodHits.Wounded -= OnWound;
            LyingBodyRest.Settled -= OnLying;
        }

        // 사람이 맞았다: 피 분출 효과 (회전의 앞 = 총알 방향). 튄 핏자국은 그 효과가 생길 때(OnEffect) 남긴다
        void OnWound(Vector3 point, Vector3 direction)
        {
            if (Time.frameCount == effects.LastClearFrame) return;
            var spray = effects.Spawn(EffectKind.BloodSpray, point, Quaternion.LookRotation(direction));
            // 2026-12-01 저녁 (사용자 지시 "피튀는거 보이는거 총맞는순간에 우리팀하고 적군모두 보이게"): 적 · 아군은 대개 50~100 m 밖이라
            // 같은 크기로는 화면에서 몇 픽셀이었다. 25 m 밖부터 거리에 비례해 키운다(최대 2.5배, 파티클은 계층 크기를 따른다).
            // 2026-12-02 (완주 사진: 최만수 컷신에서 등 뒤로 칼날 같은 긴 줄): 플레이어 카메라만 보고 키워서, 컷신 카메라가 코앞에 있어도
            // 멀리 선 플레이어 기준으로 커졌다 → 지금 그리고 있는 카메라 가운데 가장 가까운 것 기준
            if (spray != null)
                spray.transform.localScale = Vector3.one * Mathf.Clamp(NearestViewer(point) / BloodNearDistance, 1f, BloodFarScale);
        }

        public static float BloodNearDistance = 25f, BloodFarScale = 2.5f;

        static float NearestViewer(Vector3 point)
        {
            float best = float.MaxValue;
            foreach (var c in Camera.allCameras) best = Mathf.Min(best, Vector3.Distance(c.transform.position, point));
            return best == float.MaxValue ? 0f : best;
        }

        static readonly RaycastHit[] spatterHits = new RaycastHit[8];
        static bool IsBody(Collider c) => c.GetComponentInParent<IDamageable>() != null || c.GetComponentInParent<Animator>() != null
            || c.GetComponentInParent<CharacterController>() != null || c.attachedRigidbody != null;

        // 맞은 자리 뒤로: 총알 방향 spatterReach 안의 땅 · 벽 · 모래주머니, 없으면 그 끝 아래 땅에 (피는 앞으로 날아가 떨어진다)
        void Spatter(Vector3 point, Vector3 direction)
        {
            if (spatterMaterial == null) return;
            var dir = direction.normalized;
            int n = Physics.RaycastNonAlloc(point + dir * 0.15f, dir, spatterHits, config.spatterReach, FiveRivers.Core.WorldQuery.Solid, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue; RaycastHit hit = default;
            for (int i = 0; i < n; i++) if (!IsBody(spatterHits[i].collider) && spatterHits[i].distance < best) { best = spatterHits[i].distance; hit = spatterHits[i]; }
            Vector3 at, normal;
            if (best < float.MaxValue) { at = hit.point; normal = hit.normal; }
            else
            {
                var end = point + dir * (config.spatterReach * 0.6f);
                var ground = Terrain.activeTerrain;
                if (ground == null) return;
                at = new Vector3(end.x, ground.SampleHeight(end) + ground.transform.position.y, end.z);
                normal = Vector3.up;
            }
            // 핏자국 그림의 긴 쪽(+V)이 날아간 방향을 따르게 돌린다
            var along = Vector3.ProjectOnPlane(dir, normal);
            float size = Mathf.Lerp(config.spatterSize.x, config.spatterSize.y, Hash(seed++));
            var decal = Take(spatters, config.spatterMost, spatterMaterial);
            if (decal == null) return;
            var look = Quaternion.LookRotation(-normal, along.sqrMagnitude > 1e-4f ? along : Vector3.ProjectOnPlane(Vector3.forward, normal));
            decal.transform.SetPositionAndRotation(at, look);
            decal.size = new Vector3(size * 0.7f, size, config.depth);
            decal.pivot = Vector3.zero;
            decal.fadeFactor = config.spatterOpacity;
            decal.gameObject.SetActive(true);
            spatters.Enqueue(decal);
        }

        // 아군 · 최만수 (적은 EnemyAgent.BodySettled 가 맡는다)
        void OnLying(Animator animator)
        {
            if (animator == null || animator.GetComponentInParent<EnemyAgent>() != null) return;
            var under = animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Spine) : animator.transform;
            var p = under != null ? under.position : animator.transform.position;
            if (!InRange(p)) return;
            var ground = Terrain.activeTerrain;
            if (ground != null) p.y = ground.SampleHeight(p) + ground.transform.position.y;
            Pool(p);
        }

        // 웅덩이: 처음엔 작게 놓고 poolGrowSeconds 에 걸쳐 다 번진다
        void Pool(Vector3 p)
        {
            var last = Place(bloods, config.bloodMost, bloodMaterial, p, Vector3.up, config.bloodSize, config.bloodOpacity);
            if (last == null) return;
            float full = last.size.x;
            last.size = new Vector3(full * config.poolStartShare, full * config.poolStartShare, config.depth);
            pools.Add((last, full, Time.time));
        }

        // 순수 계산 (테스트): 웅덩이가 번진 비율 — 처음엔 빨리, 끝으로 갈수록 천천히
        public static float PoolShare(float since, float seconds, float start)
        {
            float u = seconds <= 0f ? 1f : Mathf.Clamp01(since / seconds);
            return Mathf.Lerp(start, 1f, 1f - (1f - u) * (1f - u));
        }

        // 2026-12-06 (lead review 6: dark smudges on standing soldiers' faces and uniforms, beside fresh blood): a
        // projector's box printed on any man standing inside it too. Decals now take only DecalGround, and the ground and
        // the scene's fixed meshes get that bit added once per scene (never a renderer under an Animator: soldiers, their
        // rifles, the viewmodel). The bit is added, nothing is taken away, and no light uses it, so the lighting is as it was.
        // Needs Decal Layers on in the renderer's Decal feature (Settings/PC_Renderer). Rendering layer 5 is named
        // "DecalGround" in Tags and Layers: no light may use it. Marked when the effects start (not on the first hit, a
        // whole-scene pass in the first frame of a fight); something made later calls MarkGround(root).
        public const uint DecalGround = 1u << 5;
        int groundScene = -1;

        void Start() => MarkGround();

        void MarkGround()
        {
            int scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle;
            if (scene == groundScene) return;
            groundScene = scene;
            foreach (var t in Terrain.activeTerrains) if (t != null) t.renderingLayerMask |= DecalGround;
            foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None)) Mark(r);
        }

        // ground, walls, sandbags, wrecks: yes. Anyone under an Animator (soldiers, their rifles) or a camera (the
        // first-person rifle and hands): no
        public static void MarkGround(GameObject root)
        {
            if (root != null) foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true)) Mark(r);
        }

        static void Mark(MeshRenderer r)
        {
            if (r.GetComponentInParent<Animator>(true) == null && r.GetComponentInParent<Camera>(true) == null) r.renderingLayerMask |= DecalGround;
        }

        DecalProjector Take(Queue<DecalProjector> ring, int most, Material material)
        {
            if (material == null || most <= 0 || Time.frameCount == effects.LastClearFrame) return null;
            MarkGround();
            DecalProjector decal;
            if (ring.Count >= most) { decal = ring.Dequeue(); if (decal == null) decal = Make(material); }
            else decal = Make(material);
            return decal;
        }

        bool InRange(Vector3 p)
        {
            if (eye == null) { var player = FindFirstObjectByType<PlayerController>(); if (player != null) eye = player.CameraPivot; }
            return eye == null || (eye.position - p).sqrMagnitude <= config.range * config.range;
        }

        void OnEffect(EffectKind kind, Vector3 position, Quaternion rotation)
        {
            if (!InRange(position)) return;
            switch (kind)
            {
                case EffectKind.ImpactDirt:
                    // the impact faces out of the surface (LookRotation(normal)): project back into it — but only into
                    // ground, sandbags and walls. A round that struck a man (M1Rifle spawns the same puff) leaves no hole
                    // floating where he stood.
                    var surfaceOut = rotation * Vector3.forward;
                    if (!Physics.Raycast(position + surfaceOut * 0.1f, -surfaceOut, out var under, 0.3f, FiveRivers.Core.WorldQuery.All, QueryTriggerInteraction.Ignore)
                        || under.collider.GetComponentInParent<IDamageable>() != null || under.collider.GetComponentInParent<Animator>() != null || under.collider.attachedRigidbody != null || under.collider.GetComponentInParent<TankController>() != null) return;
                    Place(bullets, config.bulletMost, bulletMaterial, position, surfaceOut, config.bulletSize, config.bulletOpacity);
                    break;
                case EffectKind.RocketExplosion:
                    Place(scorches, config.scorchMost, scorchMaterial, position, Vector3.up, config.rocketScorchSize, config.scorchOpacity);
                    break;
                case EffectKind.CannonBlast:
                    Place(scorches, config.scorchMost, scorchMaterial, position, Vector3.up, config.shellScorchSize, config.scorchOpacity);
                    break;
                case EffectKind.BloodSpray:
                    Spatter(position, rotation * Vector3.forward);
                    break;
            }
        }

        void OnBody(EnemyAgent body)
        {
            if (body == null) return;
            var anim = body.GetComponentInChildren<Animator>();
            var under = anim != null && anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.Spine) : body.transform;
            var p = under != null ? under.position : body.transform.position;
            if (!InRange(p)) return;
            var ground = Terrain.activeTerrain;
            if (ground != null) p.y = ground.SampleHeight(p) + ground.transform.position.y;
            Pool(p);
        }

        DecalProjector Place(Queue<DecalProjector> ring, int most, Material material, Vector3 at, Vector3 surfaceOut, Vector2 sizeRange, float opacity)
        {
            // the frame of a retry / new run: a body settling or a round landing in that same frame must not leave a
            // trace behind the clear (one was left once, 2026-11-26)
            var decal = Take(ring, most, material);
            if (decal == null) return null;
            float roll = Hash(seed++) * 360f;
            float size = Mathf.Lerp(sizeRange.x, sizeRange.y, Hash(seed++));
            if (surfaceOut.sqrMagnitude < 1e-4f) surfaceOut = Vector3.up;
            // the projector looks into the surface; its depth straddles it so a slightly uneven ground still takes it
            decal.transform.SetPositionAndRotation(at, Quaternion.LookRotation(-surfaceOut.normalized) * Quaternion.Euler(0f, 0f, roll));
            decal.size = new Vector3(size, size, config.depth);
            decal.pivot = Vector3.zero;
            decal.fadeFactor = opacity;
            decal.gameObject.SetActive(true);
            ring.Enqueue(decal);
            return decal;
        }

        DecalProjector Make(Material material)
        {
            var go = new GameObject("BattleDecal_" + material.name);
            go.transform.SetParent(effects.Container, false);
            var d = go.AddComponent<DecalProjector>();
            d.material = material;
            d.renderingLayerMask = DecalGround;
            d.drawDistance = config.range;
            d.fadeScale = 0.9f;
            return d;
        }

        // a fixed scatter (the same run looks the same)
        static float Hash(int i)
        {
            uint h = (uint)(i + 1) * 2654435761u; h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
            return (h & 0xffff) / 65535f;
        }

        // the effect container was emptied (retry / new run): the rings hold destroyed projectors
        void LateUpdate()
        {
            if (bullets.Count > 0 && bullets.Peek() == null) bullets.Clear();
            if (scorches.Count > 0 && scorches.Peek() == null) scorches.Clear();
            if (bloods.Count > 0 && bloods.Peek() == null) bloods.Clear();
            if (spatters.Count > 0 && spatters.Peek() == null) spatters.Clear();
            for (int i = pools.Count - 1; i >= 0; i--)
            {
                var (decal, size, at) = pools[i];
                if (decal == null) { pools.RemoveAt(i); continue; }
                float s = size * PoolShare(Time.time - at, config.poolGrowSeconds, config.poolStartShare);
                decal.size = new Vector3(s, s, config.depth);
                if (Time.time - at >= config.poolGrowSeconds) pools.RemoveAt(i);
            }
        }
    }
}
