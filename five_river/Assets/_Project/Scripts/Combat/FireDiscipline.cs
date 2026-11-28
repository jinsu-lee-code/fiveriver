using UnityEngine;

namespace FiveRivers.Combat
{
    // 2026-11-29 (사용자 지시 "서로 쏴서 맞춰서 대화중에 쏠 수 있고 달리는 중에 조준 안 하고 쏠 수 있는 문제"):
    // 방아쇠를 잡아 두는 경우 모음. 군인의 사격 규율이다: 달리다 곧장 쏘지 않고, 아군에게 총구를 겨누지 않고,
    // 아군과 마주 서서 말하는 동안 쏘지 않는다. 전투 중 분대장 자막(멀리서 나오는 대사)은 막지 않는다.
    public static class FireDiscipline
    {
        // 달리기를 멈춘 뒤 총을 다시 올리기까지 (초)
        public static float SprintRaiseDelay = 0.3f;
        // 마주 보고 말하는 아군이 이 거리 안에서 정면(이 각도 안)에 있으면 쏘지 않는다
        public static float TalkRange = 5f, TalkAngle = 75f;
        // 아군 몸으로 치는 반지름 (m)
        public static float AllyRadius = 0.45f;
        const float AllyChestHeight = 1.0f;
        const float RiflemanChestHeight = 0.75f;

        static bool InLine(Vector3 chest, Vector3 origin, Vector3 forward, float wall)
        {
            float along = Vector3.Dot(chest - origin, forward);
            return along > 0f && along <= wall && Vector3.Distance(chest, origin + forward * along) <= AllyRadius;
        }

        public static bool SprintBlocks(float now, float lastSprint, bool sprintingNow) =>
            sprintingNow || now < lastSprint + SprintRaiseDelay;

        // 방아쇠를 잡아야 하는가: 겨눈 줄 앞에 아군이 있거나, 눈앞의 아군과 대화 중이다.
        public static bool HoldFire(Transform eye, float range, int mask, Transform shooter)
        {
            var allies = Object.FindObjectsByType<AllyCombatant>(FindObjectsSortMode.None);
            var riflemen = AllyRiflemen.LivingBodies;
            if (allies.Length == 0 && riflemen.Count == 0) return false;
            var origin = eye.position;
            var forward = eye.forward;
            // 아군보다 가까운 벽 · 엄폐물이 있으면 아군을 겨눈 게 아니다
            float wall = range;
            if (Physics.Raycast(origin, forward, out var hit, range, mask, QueryTriggerInteraction.Ignore)
                && !hit.collider.transform.IsChildOf(shooter) && hit.collider.GetComponentInParent<AllyCombatant>() == null
                && !AllyRiflemen.IsRiflemanCollider(hit.collider))
                wall = hit.distance;
            foreach (var ally in allies)
            {
                if (ally == null || !ally.isActiveAndEnabled) continue;
                var chest = ally.transform.position + Vector3.up * AllyChestHeight;
                var to = chest - origin;
                float along = Vector3.Dot(to, forward);
                if (along <= 0f) continue;
                if (ally.Talking && to.magnitude <= TalkRange && Vector3.Angle(forward, to) <= TalkAngle) return true;
                if (along > wall) continue;
                if (Vector3.Distance(chest, origin + forward * along) <= AllyRadius) return true;
            }
            // 2026-11-29 (최종 검수): 이름 없는 소총수도 아군이다 (무릎 쏴 자세라 가슴이 낮다)
            foreach (var body in riflemen)
            {
                if (body == null) continue;
                if (InLine(body.position + Vector3.up * RiflemanChestHeight, origin, forward, wall)) return true;
            }
            return false;
        }
    }
}
