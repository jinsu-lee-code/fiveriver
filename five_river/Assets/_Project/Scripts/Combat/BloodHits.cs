using System;
using UnityEngine;

namespace FiveRivers.Combat
{
    // 2026-12-01 (사용자 지시 "고어는 아니지만 피튀기는 19금으로"): 사람이 총에 맞은 자리와 총알이 나아가던 방향을 알린다.
    // 적 사망(EnemyAgent.Die) · 아군 소총수 쓰러짐(AllyRiflemen.Fall) · 최만수 쓰러짐(NarrativeDirector.West)이 부르고,
    // 장면 쪽 BattleDecals 가 받아 피 분출(EffectKind.BloodSpray)과 뒤쪽 땅 · 벽의 튄 핏자국을 남긴다.
    // 신체 훼손(절단 · 내장)은 없다. 점수 · 처치 피드백이 아니다(핵심 규칙 6) — 화면 표시 · 소리 없이 세계 안의 흔적만.
    public static class BloodHits
    {
        public static event Action<Vector3, Vector3> Wounded;

        // point: 맞은 자리(몸 위), direction: 총알이 나아가던 방향(정규화하지 않아도 된다)
        public static void Wound(Vector3 point, Vector3 direction)
        {
            if (direction.sqrMagnitude < 1e-6f) direction = Vector3.forward;
            Wounded?.Invoke(point, direction.normalized);
        }

        // 맞은 자리를 모를 때: 가슴뼈 (없으면 몸 높이 1.2 m)
        public static Vector3 Chest(Animator animator, Transform body)
        {
            var chest = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Chest) : null;
            return chest != null ? chest.position : body.position + Vector3.up * 1.2f;
        }
    }
}
