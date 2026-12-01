using System.Collections;
using System.Collections.Generic;
using FiveRivers.Combat;
using FiveRivers.Core;
using FiveRivers.Data;
using FiveRivers.UI;
using UnityEngine;

namespace FiveRivers.Narrative
{
    // 2026-11-30 전체판 30분 확장 (사용자: "추천 순서대로" — 구상 문서 우선순위 4 "참호 안 침투"):
    // 정적(만수 추모 · 탄약 보충)이 끝날 때 일반판은 곧바로 전차로 가지 않는다. 고요 속에 분대장이 소리를 듣고, 참호
    // 서쪽 끝 밖 비탈에서 적 몇이 참호 안으로 뛰어든다. 좁은 참호 안 가까운 싸움 — 아군도 응사한다(AllyCombatant.ExtraFight).
    // 다 쓰러뜨리거나 FightMax 초가 지나면 한 줄 뒤 정적 구간 완료를 보고한다(→ 전차). 시연판은 정적을 건너뛰므로 없다.
    // 새로 쓴 사건 · 대사: 기획(D) · 고증 확인 필요.
    public sealed class InfiltrationDirector : MonoBehaviour
    {
        public static bool Enabled = true;
        public static int Count = 4;
        public static float WarnToRush = 3.2f, BetweenMen = 1.4f, FightMax = 75f, AfterFight = 3.5f;
        // trench west end: men come in from the hillside outside it and stop at points along the trench, short of the player
        public static Vector3 OutsideWestEnd = new Vector3(-28f, 1f, -1f);
        public static float[] StopX = { -19f, -21f, -18f, -22.5f };
        // 플레이어는 박용팔(x -6.5)을 지나 서쪽으로 가서 싸운다 — 목표 표시는 그 앞, 참호 안 이 자리
        public static float GoToX = -15f;
        public static float TrenchZ = -0.8f;

        // 2026-11-30 (사용자 지시 "긴장감을 끝까지 유지할수있게", 기획 검토 문제 4): 정적 구간에는 체크포인트가 없어 여기서 쓰러지면
        // 바로 옆에 적이 있는 채로 그 자리에서 일어났다(RunCoordinator) — 싸움이 아무래도 상관없게 읽혔다. 이제 쓰러지면 남은 적을
        // 거두고 플레이어를 박용팔 곁(RetryStand)으로 돌려 침투를 처음부터 다시 한다. 시간 · 실패 기록은 그대로다.
        public static Vector3 RetryStand = new Vector3(-7.6f, -0.9f, -1.1f);
        public static float RetryAfterRestore = 1.0f;
        PlayerHealth health;
        bool diedInFight;

        FlowDirector director;
        EnemyDirector enemies;
        PlayerController player;
        SubtitleDisplay subtitles;
        ObjectiveDisplay objective;
        GameText text;
        Coroutine running;
        readonly List<EnemyAgent> men = new List<EnemyAgent>();
        public bool Running => running != null;

        public void Configure(FlowDirector flow, SubtitleDisplay subtitleDisplay, ObjectiveDisplay objectiveDisplay, GameText copy)
        {
            director = flow;
            subtitles = subtitleDisplay;
            objective = objectiveDisplay;
            text = copy;
        }

        void Start()
        {
            enemies = FindFirstObjectByType<EnemyDirector>();
            player = FindFirstObjectByType<PlayerController>();
            health = player != null ? player.GetComponent<PlayerHealth>() : null;
            if (health != null) health.Died += OnPlayerDied;
            if (director != null) director.Flow.SectionChanged += OnSectionChanged;
        }

        void OnDestroy()
        {
            if (director != null) director.Flow.SectionChanged -= OnSectionChanged;
            if (health != null) health.Died -= OnPlayerDied;
            AllyCombatant.ExtraFight = false;
        }

        void OnSectionChanged(FlowTransition t)
        {
            if (running != null && t.To != FlowSection.Silence) Stop();
        }

        // NarrativeDirector calls this where the silence would end. True: the fight runs and reports the section itself.
        public bool TryBegin()
        {
            var flow = director != null ? director.Flow : null;
            if (running != null) return true; // 이미 싸우는 중: 끝나면 이 감독이 구간 완료를 보고한다
            if (!Enabled || flow == null || !flow.IsExpanded || enemies == null || text == null)
                return false;
            if (flow.Section != FlowSection.Silence) return false;
            running = StartCoroutine(Fight());
            return true;
        }

        void OnPlayerDied()
        {
            if (running != null) diedInFight = true;
        }

        IEnumerator Fight()
        {
            bool retry = false;
            while (true)
            {
                diedInFight = false;
                var round = Round(retry);
                while (round.MoveNext())
                {
                    if (diedInFight) break;
                    yield return round.Current;
                }
                if (!diedInFight) break;
                // 쓰러졌다: 암전 · 부활(RunCoordinator)을 기다린 뒤 남은 적을 거두고 처음부터
                AllyCombatant.ExtraFight = false;
                ObjectiveMarker.Clear();
                while (health != null && health.Current <= 0f) yield return null;
                foreach (var e in men) if (e != null && e.Alive) enemies.Despawn(e); // 쓰러진 몸은 남는다
                men.Clear();
                player.Teleport(RetryStand, -90f); // 서쪽(-x)을 보고
                var weapons = player.GetComponent<WeaponHolder>();
                if (weapons != null) weapons.ResetLoadout(false, WeaponSlot.M1);
                yield return new WaitForSeconds(RetryAfterRestore);
                retry = true;
            }
            running = null;
            if (director.Flow.Section == FlowSection.Silence) director.Flow.ReportGoalMet(FlowSection.Silence);
        }

        IEnumerator Round(bool retry)
        {
            men.Clear();
            if (!retry) subtitles.Say(text.infiltrationHush);
            yield return new WaitForSeconds(retry ? 1.2f : WarnToRush);
            subtitles.Say(text.infiltrationShout);
            AllyCombatant.ExtraFight = true;
            // 2026-12-01 (사용자 지시 "참호안에 적이 들어왔는지 확인이 잘안되는데 그걸 보이게"): 밤 · 40 m 떨어진 참호 서쪽 끝이라
            // 들어온 적이 보이지 않았다 → 외치는 순간 우리 쪽이 참호 서쪽 끝 위로 조명탄을 올리고(싸움 동안 FlareEvery 초마다),
            // 뛰어드는 쪽에서 인민군 함성이 들린다.
            Light();
            nextFlare = Time.time + FlareEvery;
            if (sound == null) sound = FindFirstObjectByType<FiveRivers.Audio.AudioDirector>();
            if (sound != null) sound.PlaySpatial("SFX_KPA_Shout_Distant", OutsideWestEnd + Vector3.up * 1.6f);
            ObjectiveMarker.Set(new Vector3(GoToX, -1f, TrenchZ));
            var face = player.transform.position;
            for (int i = 0; i < Count; i++)
            {
                var from = OutsideWestEnd + new Vector3(Random.Range(-1.5f, 1.5f), 0f, Random.Range(-1.2f, 1.2f));
                var stop = new Vector3(StopX[i % StopX.Length], -1f, TrenchZ + (i % 2 == 0 ? -0.35f : 0.35f));
                var e = enemies.SpawnRushTo(from, stop, face);
                if (e != null) men.Add(e);
                ShowCount();
                yield return new WaitForSeconds(BetweenMen);
            }
            float until = Time.time + FightMax;
            while (Time.time < until && Alive() > 0)
            {
                ShowCount();
                if (Time.time >= nextFlare) { Light(); nextFlare = Time.time + FlareEvery; }
                if (player.transform.position.x < GoToX + 3f) ObjectiveMarker.Clear(); // 다 왔으면 표시는 내린다
                yield return null;
            }
            AllyCombatant.ExtraFight = false;
            ObjectiveMarker.Clear();
            objective.Hide();
            subtitles.Say(text.infiltrationAfter);
            yield return new WaitForSeconds(AfterFight);
            // 2026-11-30 기획 검토 문제 1: 박격포 · 부상병은 재정비 첫머리로 옮겼다(MortarDirector). 여기서는 곧장 정적 완료.
        }

        public static float FlareEvery = 14f;
        public static Vector3 FlareOver = new Vector3(-20f, 0f, 5f);   // 참호 서쪽 끝 바로 앞 위
        float nextFlare;
        FlareDirector flares;
        FiveRivers.Audio.AudioDirector sound;
        void Light()
        {
            if (flares == null) flares = FindFirstObjectByType<FlareDirector>();
            if (flares != null) flares.LaunchAt(FlareOver.x + Random.Range(-3f, 3f), FlareOver.z + Random.Range(-1f, 2f));
        }

        int Alive()
        {
            int n = 0;
            foreach (var e in men) if (e != null && e.Alive) n++;
            return n;
        }

        void ShowCount()
        {
            string want = string.Format(text.infiltrationCount, text.infiltrationObjective, Alive());
            if (objective.Current != want) objective.Show(want);
        }

        void Stop()
        {
            if (running != null) StopCoroutine(running);
            running = null;
            AllyCombatant.ExtraFight = false;
            ObjectiveMarker.Clear();
        }
    }
}
