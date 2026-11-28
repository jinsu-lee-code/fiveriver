using FiveRivers.Data;
using UnityEngine;

namespace FiveRivers.Combat
{
    // 로켓이 맞힌 것이 전차면 판정을 맡긴다.
    public interface IRocketTarget
    {
        // shooterPosition: 쏜 위치 (측면 판정 기준, BALANCE 2-3)
        void OnRocketHit(Vector3 point, Vector3 shooterPosition);
    }

    // 바주카 로켓. 곧게 날아가며, 맞힌 곳에서 터진다. 전차에는 판정만 넘긴다.
    public sealed class Rocket : MonoBehaviour
    {
        [SerializeField] Transform trail; // VFX_RocketTrail: 터진 뒤에도 연기가 잠깐 남는다

        WeaponConfig config;
        Effects effects;
        Vector3 shooter;
        float dieAt;
        bool live;

        public void Launch(WeaponConfig weaponConfig, Effects owner, Vector3 shooterPosition)
        {
            config = weaponConfig;
            effects = owner;
            shooter = shooterPosition;
            dieAt = Time.time + config.rocketLifetime;
            live = true;
        }

        void Update()
        {
            if (!live) return;
            float step = config.rocketSpeed * Time.deltaTime;
            if (Physics.Raycast(transform.position, transform.forward, out var hit, step + 0.05f, FiveRivers.Core.WorldQuery.All, QueryTriggerInteraction.Ignore))
            {
                Impact(hit);
                return;
            }
            transform.position += transform.forward * step;
            if (Time.time >= dieAt) Explode(transform.position, Vector3.up);
        }

        void Impact(RaycastHit hit)
        {
            live = false;
            var target = hit.collider.GetComponentInParent<IRocketTarget>();
            if (target != null) target.OnRocketHit(hit.point, shooter);
            else Explode(hit.point, hit.normal);
            LeaveTrail();
            Destroy(gameObject);
        }

        // 연기 꼬리를 효과 컨테이너로 옮겨 남은 연기가 사라질 때까지 둔다 (복구 · 새 회차 때 ClearAll로 함께 지워진다)
        void LeaveTrail()
        {
            if (trail == null) return;
            trail.SetParent(effects.Container, true);
            foreach (var ps in trail.GetComponentsInChildren<ParticleSystem>()) ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            Destroy(trail.gameObject, 2.5f);
            trail = null;
        }

        void Explode(Vector3 point, Vector3 normal)
        {
            live = false;
            effects.Spawn(EffectKind.RocketExplosion, point, Quaternion.LookRotation(normal));
            // 2026-11-29 (사용자 지시 "...영웅적인 다 때려 부수고 다닌다는 아니게 해주고"): 로켓은 전차 · 진지용이다. 보병은
            // 터진 곳에서 가까운 몇 명(rocketInfantryMaxVictims)만, 좁은 반경(rocketInfantryRadius) 안에서만 쓰러진다. 그 밖은 변함없다.
            var seen = new System.Collections.Generic.HashSet<IDamageable>();
            var enemies = new System.Collections.Generic.List<EnemyAgent>();
            var enemyDistance = new System.Collections.Generic.List<float>();
            foreach (var col in Physics.OverlapSphere(point, config.rocketBlastRadius, FiveRivers.Core.WorldQuery.All, QueryTriggerInteraction.Ignore))
            {
                var d = col.GetComponentInParent<IDamageable>();
                if (d == null || !seen.Add(d)) continue;
                if (d is EnemyAgent enemy)
                {
                    enemies.Add(enemy);
                    enemyDistance.Add(Vector3.Distance(point, col.ClosestPoint(point)));
                }
                else if (!(d is PlayerHealth)) d.TakeDamage(config.rocketBlastDamage, point);
            }
            foreach (int i in InfantryBlast.Victims(enemyDistance, InfantryBlast.Radius(config), config.rocketInfantryMaxVictims))
                enemies[i].TakeBlast(config.rocketBlastDamage, point); // thrown by it (2026-11-26)
            LeaveTrail();
            Destroy(gameObject);
        }
    }
}

namespace FiveRivers.Combat
{
    // 로켓 폭발이 쓰러뜨리는 보병을 고른다 (순수 계산, EditMode 테스트용).
    public static class InfantryBlast
    {
        public static float Radius(WeaponConfig c) => c.rocketInfantryRadius > 0f ? Mathf.Min(c.rocketInfantryRadius, c.rocketBlastRadius) : c.rocketBlastRadius;

        // distances[i] 가 radius 이내인 것 중 가까운 순으로 최대 max 명의 번호 (max <= 0 이면 제한 없음)
        public static System.Collections.Generic.List<int> Victims(System.Collections.Generic.IReadOnlyList<float> distances, float radius, int max)
        {
            var idx = new System.Collections.Generic.List<int>();
            for (int i = 0; i < distances.Count; i++) if (distances[i] <= radius) idx.Add(i);
            idx.Sort((a, b) => distances[a].CompareTo(distances[b]));
            if (max > 0 && idx.Count > max) idx.RemoveRange(max, idx.Count - max);
            return idx;
        }
    }
}
