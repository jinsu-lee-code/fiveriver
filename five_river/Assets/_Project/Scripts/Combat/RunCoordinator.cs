using System;
using System.Collections;
using FiveRivers.Core;
using UnityEngine;

namespace FiveRivers.Combat
{
    // 회차 시작 · 사망 · 체크포인트 복구 때 플레이어를 되돌린다 (FLOW.md 4 · 5번의 플레이어 칸).
    // 적 · 전차 · 조명탄 · 효과는 각자 RetryRequested · SectionChanged를 받아 정리한다.
    public sealed class RunCoordinator : MonoBehaviour
    {
        [SerializeField] FlowDirector director;
        [SerializeField] LevelPoints points;
        [SerializeField] PlayerController player;
        [SerializeField] PlayerHealth health;
        [SerializeField] WeaponHolder weapons;
        [SerializeField] Effects effects;
        [SerializeField] float deathFadeTime = 1.2f;

        bool retried;
        Coroutine deathRoutine;

        public bool Dying => deathRoutine != null;

        // 화면 어둡게 (0~1). UI가 그린다.
        public float Fade { get; private set; }

        public event Action PlayerRestored;

        void Start()
        {
            var flow = director.Flow;
            flow.SectionChanged += OnSectionChanged;
            flow.RetryRequested += OnRetry;
            health.Died += OnDied;
        }

        void OnSectionChanged(FlowTransition t)
        {
            if (t.Reason == TransitionReason.RunStart)
            {
                StopDeath();
                effects.ClearAll();
                Restore(points.playerSpawn, bazooka: false);
                player.ResetTutorialCounters();
            }
            else if (t.Reason == TransitionReason.DebugJump && t.To.IsMission2())
            {
                // 임무 2 자리로는 Mission2Director 가 지역을 켠 뒤 옮긴다 (2026-12-02)
                StopDeath();
                effects.ClearAll();
                health.Restore();
                weapons.ResetLoadout(false, WeaponSlot.M1);
            }
            else if (t.Reason == TransitionReason.DebugJump)
            {
                StopDeath();
                bool late = t.To == FlowSection.Tank || t.To == FlowSection.AllySupport ||
                    t.To == FlowSection.Dawn || t.To == FlowSection.HillAssault || t.To == FlowSection.Result;
                Restore(late ? points.tankCheckpoint : points.playerSpawn, bazooka: late);
            }
            else if (t.To == FlowSection.Tank && t.From != FlowSection.Tank)
            {
                weapons.GiveBazooka();
            }
            else if (t.To == FlowSection.HillAssault)
            {
                weapons.ReturnToRifle();
            }
            else if (t.To == FlowSection.Title)
            {
                StopDeath();
                effects.ClearAll();
            }
        }

        void OnRetry(FlowCheckpoint checkpoint)
        {
            retried = true;
            effects.ClearAll();
            if (checkpoint == FlowCheckpoint.Mission2)
            {
                // 임무 2: 자리는 Mission2Director 가 그 구간 시작으로 옮긴다
                health.Restore();
                weapons.ResetLoadout(false, WeaponSlot.M1);
                PlayerRestored?.Invoke();
                return;
            }
            bool tank = checkpoint == FlowCheckpoint.Tank || checkpoint == FlowCheckpoint.HillAssault;
            Restore(tank ? points.tankCheckpoint : points.playerSpawn, bazooka: tank);
        }

        void OnDied()
        {
            if (deathRoutine == null) deathRoutine = StartCoroutine(DeathSequence());
        }

        IEnumerator DeathSequence()
        {
            var flow = director.Flow;
            var deathSection = flow.Section;
            var checkpoint = CheckpointState.For(deathSection);
            int failuresAtDeath = flow.Checkpoints.Failures(checkpoint);
            retried = false;
            player.Gate.Block(this); // 쓰러진 동안 조작 막기
            for (float t = 0f; t < deathFadeTime; t += Time.unscaledDeltaTime)
            {
                Fade = t / deathFadeTime;
                yield return null;
            }
            Fade = 1f;
            // 암전 중 구간 상한이나 전차 재시도가 먼저 처리됐으면 지난 사망을 다시 보고하지 않는다.
            // 2026-12-05 (API 코드 리뷰): 암전 중 메뉴의 "체크포인트에서 다시"로 이미 되돌아갔으면(retried) 두 번 재시도하지 않는다
            if (!retried && flow.Section == deathSection && flow.Checkpoints.Failures(checkpoint) == failuresAtDeath)
                flow.ReportPlayerDied();
            // 8:15 이후 · 체크포인트 없는 구간이면 복구가 오지 않는다 → 그 자리에서 일으킨다
            if (!retried) health.Restore();
            for (float t = 0f; t < deathFadeTime * 0.6f; t += Time.unscaledDeltaTime)
            {
                Fade = 1f - t / (deathFadeTime * 0.6f);
                yield return null;
            }
            Fade = 0f;
            deathRoutine = null;
            player.Gate.Unblock(this);
        }

        void StopDeath()
        {
            if (deathRoutine != null) StopCoroutine(deathRoutine);
            deathRoutine = null;
            Fade = 0f;
            player.Gate.Unblock(this);
        }

        void Restore(Transform at, bool bazooka)
        {
            player.Teleport(at);
            health.Restore();
            weapons.ResetLoadout(bazooka, WeaponSlot.M1);
            PlayerRestored?.Invoke();
        }
    }
}
