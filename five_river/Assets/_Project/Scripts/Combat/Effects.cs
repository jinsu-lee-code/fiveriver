using System;
using UnityEngine;

namespace FiveRivers.Combat
{
    // 값은 끝에만 추가한다.
    public enum EffectKind
    {
        MuzzleFlashM1 = 0,
        ImpactDirt = 1,
        BazookaBackblast = 2,
        RocketExplosion = 3,
        TankRicochet = 4,
        TankHitExplosion = 5,
        CannonBlast = 6,
        EnemyMuzzle = 7,
        ClipEject = 8, // M1 빈 클립이 튀어나감 (8발째, ANIM_SPEC 3-3 "사격 이벤트 ClipEject로 코드에서 처리")
        TankDestroyed = 9, // 측면 2발째 · 전차 정지 순간의 큰 폭발 (VFX_Tank_DestroyExplosion)
        TankMuzzle = 10,
        BloodSpray = 11, // 2026-12-01 사람이 총에 맞은 자리: 회전의 앞(+Z)이 총알 방향 (VFX_Blood_Spray, BloodHits)
    }

    // 일회성 효과(VFX_ 프리팹)를 만들고, 체크포인트 복구 · 새 회차 때 한꺼번에 지운다 (ART_SPEC 공통 체크 V5).
    public sealed class Effects : MonoBehaviour
    {
        [Serializable]
        public struct Entry
        {
            public EffectKind kind;
            public GameObject prefab;
            public float lifetime;
        }

        [SerializeField] Entry[] entries = Array.Empty<Entry>();

        Transform container;

        // 소리 연결용 (AudioDirector가 효과 종류별 소리를 같은 위치에서 낸다)
        public event Action<EffectKind, Vector3> Spawned;

        public Transform Container
        {
            get
            {
                if (container == null)
                {
                    container = new GameObject("[Effects]").transform;
                    container.SetParent(transform, false);
                }
                return container;
            }
        }

        // with the effect's rotation too (an impact faces out of the surface it struck): BattleDecals (2026-11-26)
        public event Action<EffectKind, Vector3, Quaternion> SpawnedAt;

        public GameObject Spawn(EffectKind kind, Vector3 position, Quaternion rotation)
        {
            Spawned?.Invoke(kind, position);
            SpawnedAt?.Invoke(kind, position, rotation);
            return SpawnVisual(kind, position, rotation);
        }

        // 모습만 (소리 · 탄흔 알림 없음) — 기관단총 점사의 둘째 발부터 (2026-12-02)
        public GameObject SpawnVisual(EffectKind kind, Vector3 position, Quaternion rotation)
        {
            // The muzzle flashes share a visual prefab but emit distinct audio events.
            var visualKind = kind == EffectKind.TankMuzzle ? EffectKind.EnemyMuzzle : kind;
            foreach (var e in entries)
            {
                if (e.kind != visualKind || e.prefab == null) continue;
                var go = Instantiate(e.prefab, position, rotation, Container);
                if (e.lifetime > 0f) Destroy(go, e.lifetime);
                return go;
            }
            return null;
        }

        // 효과 컨테이너 밑에 붙여 함께 지울 오브젝트 (로켓 등)
        public T SpawnTracked<T>(T prefab, Vector3 position, Quaternion rotation) where T : Component
        {
            return Instantiate(prefab, position, rotation, Container);
        }

        public int LastClearFrame { get; private set; } = -1;

        public void ClearAll()
        {
            LastClearFrame = Time.frameCount;
            M1SurfaceImpact.Clear();
            if (container == null) return;
            for (int i = container.childCount - 1; i >= 0; i--)
                Destroy(container.GetChild(i).gameObject);
        }
    }
}
