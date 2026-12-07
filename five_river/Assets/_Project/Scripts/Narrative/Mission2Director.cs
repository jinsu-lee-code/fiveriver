using System.Collections;
using System.Collections.Generic;
using FiveRivers.Combat;
using FiveRivers.Core;
using FiveRivers.Data;
using FiveRivers.UI;
using TMPro;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace FiveRivers.Narrative
{
    // 2026-12-02 임무 2 인천 · 임무 3 북진 그레이박스 틀 (Docs/M2_북진_평양_틀_20261202.md).
    // 다부동 결과 화면 다음: 인천(M2Incheon) → 가산(M2Gasan) … 평양(M2City) → 결말(M2Result) → 시작 화면. 구간마다 날짜 카드 → (검은 화면 아래에서) 자리 · 조명 · 적 → 목표 → 다음.
    // 장소는 따로 된 씬이다(사용자 지시 "다부동 밑에 새로운 씬으로 … 자연스럽게 이어지게", "인천은 다부동에서 전환되는 새로운 미션으로 … 별도의 장면으로"):
    //   임무 2 인천 = M02_Incheon, 임무 3 북진 = M03_North. 다부동 씬의 시스템(회차 · 플레이어 · UI · 소리)은 그대로 두고 추가 로드한다.
    //   다음 씬을 미리 읽어 두고(allowSceneActivation=false) 날짜 카드의 검은 화면 아래에서 앞 씬을 끄고 → 다음 씬을 켜고 → 앞 씬을 내린다(두 씬이 같은 좌표대라 겹치지 않게).
    // 임무 동안에는 다부동 지형을 끈다(Terrain.activeTerrain 을 쓰는 코드가 임무 지형을 보게). 시작 화면으로 가면 모두 내리고 되돌린다.
    public sealed class Mission2Director : MonoBehaviour
    {
        public const string IncheonScene = "M02_Incheon", NorthScene = "M03_North";
        static readonly string[] Scenes = { IncheonScene, NorthScene };
        public static string SceneFor(FlowSection s) => s == FlowSection.M2Incheon ? IncheonScene : NorthScene;
        AsyncOperation preload;
        string preloadName, activeScene;
        bool switching;
        bool unloading;   // 2026-12-05: UnloadAll 이 씬을 내리는 중 (SwitchTo 가 이 뒤에 줄을 선다)
        bool opening;     // 2026-12-05: Open 이 날짜 카드가 걷히길 기다리는 중 (그동안의 재시도는 Open 이 연다)
        bool placePending; // 2026-12-05: SwitchTo 가 임무 씬을 켰고 아직 시작 자리로 옮기지 않았다 (앞 Open 의 전환이 켠 경우 포함)

        void OnEnable() => SceneManager.sceneLoaded += HideOnLoad;
        void OnDisable() => SceneManager.sceneLoaded -= HideOnLoad;

        // 2026-12-05 (API 상태 기계 검토): 임무 씬은 켜지는 순간(첫 렌더 · Start 전) 끈다 — 내리려고 마저 켠 미리 읽기가
        // 시작 화면의 다부동 위에 한 프레임 겹쳐 보이지 않게. 쓸 때는 SwitchTo 가 다시 켠다 (씬 내용은 모두 Mission2Points 루트 밑)
        static void HideOnLoad(Scene s, LoadSceneMode mode)
        {
            if (System.Array.IndexOf(Scenes, s.name) < 0) return;
            var p = PointsIn(s.name);
            if (p != null) p.gameObject.SetActive(false);
        }
        Terrain homeTerrain;
        FlowDirector director;
        PlayerController player;
        SubtitleDisplay subtitles;
        ObjectiveDisplay objective;
        GameText text;
        Mission2Points m2;
        LevelPoints home;
        EnemyDirector enemies;
        PlayerHealth health;
        WeaponHolder weapons;
        Effects effects;
        IntroCard card;
        UiFonts fonts;
        Light sun;

        bool inMission;
        Coroutine run;
        readonly List<EnemyAgent> foes = new List<EnemyAgent>();
        readonly HoldTask hold = new HoldTask { Seconds = 2f, Reach = 2.2f };
        GameObject ending;

        public void Configure(FlowDirector flowDirector, PlayerController playerController, SubtitleDisplay subtitleDisplay, ObjectiveDisplay objectiveDisplay, GameText gameText)
        {
            director = flowDirector; player = playerController; subtitles = subtitleDisplay; objective = objectiveDisplay; text = gameText;
        }

        void Start()
        {
            home = FindFirstObjectByType<LevelPoints>();
            enemies = FindFirstObjectByType<EnemyDirector>();
            health = player.GetComponent<PlayerHealth>();
            weapons = FindFirstObjectByType<WeaponHolder>();
            effects = FindFirstObjectByType<Effects>();
            card = FindFirstObjectByType<IntroCard>(FindObjectsInactive.Include);
            fonts = FindFirstObjectByType<UiFonts>();
            var moon = GameObject.Find("Moon");
            sun = moon != null ? moon.GetComponent<Light>() : null;
            director.Flow.SectionChanged += OnSectionChanged;
            director.Flow.RetryRequested += OnRetry;
        }

        // ───────── 구간 전환 ─────────

        void OnSectionChanged(FlowTransition t)
        {
            // 다부동 편지를 읽는 동안 인천 씬을 미리 읽어 둔다 (켜는 것은 인천 구간에서)
            // 2026-12-05 (API 코드 리뷰): 전시판은 결과 화면 뒤가 시작 화면이라 읽지 않는다. 결과에서 시작 화면으로 나가면 반쯤 읽어 둔 것을 내린다
            if (t.To == FlowSection.Result && director.Flow.IsExpanded) Preload(IncheonScene);
            if (!t.To.IsMission2())
            {
                if (inMission || switching || AnyLoaded()) Leave();
                else if (preload != null && t.To == FlowSection.Title) StartCoroutine(UnloadAll());
                return;
            }
            StopRun();
            if (t.To == FlowSection.M2Result) { run = StartCoroutine(Ending()); return; }
            int i = t.To.Mission2Index();
            bool reveal = false;
            // 날짜 카드의 검은 화면 아래에서 씬을 바꾸고 자리를 옮긴 뒤 구간을 연다
            if (card != null && !card.Playing)
                card.Play(Pick(text.m2Dates, i), Pick(text.m2Places, i), Pick(text.m2Contexts, i), () => reveal = true, player.Gate);
            else reveal = true;
            run = StartCoroutine(Open(t.To, () => reveal));
        }

        IEnumerator Open(FlowSection section, System.Func<bool> revealed)
        {
            string target = SceneFor(section);
            // 2026-12-05 (API 코드 리뷰): 씬 전환은 run 과 따로 돌린다 — run 이 멈춰도(구간 이동 · 재시도 · 시작 화면) 전환은 끝까지 가서 switching 이 true 로 굳지 않게
            opening = true;
            // 2026-12-05 (API 상태 기계 검토): 검은 판이 다 덮인 뒤에 앞 씬을 끈다 (덮이기 전이면 세계가 사라지는 게 보이고 발밑이 없어진다)
            while (card != null && card.Playing && !card.Covered) yield return null;
            while (switching || unloading) yield return null;
            if (activeScene != target || m2 == null)
            {
                // 2026-12-06 (P3 진단): yield return StartCoroutine 으로 기다리면 run(Open)을 멈출 때(시작 화면 · 구간 이동) SwitchTo 도 함께 멈춰
                // finally 가 돌지 않고 switching 이 굳었다 (switchBeat 가 나간 프레임에서 멈춤) — 전환은 따로 돌리고 플래그로만 기다린다
                StartCoroutine(SwitchTo(target));
                while (switching) yield return null;
            }
            // 2026-12-06 (API 전체 소스 검토): 오류로 나갈 때도 opening 을 푼다 — 남으면 다음 구간 전환까지 재시도가 모두 무시된다
            if (m2 == null) { opening = false; Debug.LogError($"[Mission2] {target} 씬에 Mission2Points 가 없다 — 메뉴 FiveRivers/Setup/Mission Scenes (Incheon + North, Graybox)", this); yield break; }
            // 다부동 지형을 방금 껐다 — 날짜 카드가 걷힐 때까지 빈 하늘에서 떨어지지 않게 검은 화면 아래에서 먼저 옮긴다
            // (같은 씬 안의 구간 이동은 지형이 그대로라 예전처럼 Begin 이 카드가 걷힐 때 옮긴다 — 카드가 막 켜질 때 자리가 튀어 보이지 않게)
            // 2026-12-05: 나갔다 곧바로 돌아오면 앞 Open 의 전환이 씬을 켜 두어 이 Open 은 전환하지 않는다 — 그래도 옮겨야 한다
            if (placePending)
            {
                placePending = false;
                if (section == FlowSection.M2Incheon) ResetBoat();
                var start = m2.StartOf(section);
                if (start != null) player.Teleport(start);
            }
            while (!revealed()) yield return null;
            opening = false;
            run = null;
            Begin(section);
        }

        static bool Loaded(string scene) => SceneManager.GetSceneByName(scene).isLoaded;
        static bool AnyLoaded() => Loaded(IncheonScene) || Loaded(NorthScene);

        // 읽어만 두고 켜지 않는다 (한 번에 하나 — 켜지 않은 읽기가 있으면 다른 씬 읽기 · 내리기가 그 뒤에 줄을 선다)
        void Preload(string scene)
        {
            // 2026-12-06 (API 전체 소스 검토): 내리는 중에는 걸지 않는다 — 켜기 보류된 읽기가 있으면 뒤의 UnloadSceneAsync 가 끝나지 않아 unloading 이 굳는다
            if (switching || unloading || preload != null || Loaded(scene) || !Application.CanStreamedLevelBeLoaded(scene)) return;
            if (!inMission) homeTerrain = Terrain.activeTerrain;
            preload = SceneManager.LoadSceneAsync(scene, LoadSceneMode.Additive);
            preloadName = scene;
            if (preload != null) preload.allowSceneActivation = false;
        }

        // 2026-12-06 (API 굳음 제거): 씬 읽기 · 켜기 · 내리기 한 번을 기다리는 실시간 한도 (초)
        const float OpLimit = 15f;
        // 2026-12-06 (굳음 진단): 씬 전환이 지금 어느 단계인지 · 대기 반복문이 마지막으로 돈 프레임 (점검 도구가 읽는다)
        string switchStep = "";
        int switchBeat;

        // 2026-12-06 (API 굳음 제거): 한도를 넘었으면 오류를 남기고 true 를 돌려준다 — 부른 쪽은 그 대기만 포기하고 다음으로 간다
        bool OverLimit(float since, string what)
        {
            if (Time.realtimeSinceStartup - since < OpLimit) return false;
            Debug.LogError($"[Mission2] {what} 시간 초과 ({OpLimit:0}초) — 대기를 포기하고 다음으로 간다", this);
            return true;
        }

        // 미리 읽어 둔 것을 켠다. 켜자마자 그 씬의 임무 물체는 끈다(쓸 때 SwitchTo 가 다시 켠다 — 지금 씬과 겹치지 않게)
        IEnumerator FinishPreload()
        {
            if (preload == null) yield break;
            var op = preload; string name = preloadName;
            preload = null; preloadName = null;
            // 2026-12-06 (API 굳음 제거): 보류 상태(progress 0.9)에 실제로 닿은 뒤에만 켠다 — 읽기 시작 직후(0.00) 켜면 isDone 이 끝내 오지 않아 switching 이 굳었다 (P3 · 결과 화면 곧바로 넘김)
            switchStep = "FP 0.9 대기 " + name;
            float since = Time.realtimeSinceStartup;
            while (!op.isDone && op.progress < 0.9f)
            {
                switchBeat = Time.frameCount;
                if (OverLimit(since, $"{name} 미리 읽기(0.9 도달)")) break;   // 2026-12-06 (API 굳음 제거): 넘어도 아래에서 켜기는 건다 — 보류된 채 남으면 뒤의 읽기 · 내리기가 모두 막힌다
                yield return null;
            }
            op.allowSceneActivation = true;
            switchStep = "FP 켜기 대기 " + name;
            since = Time.realtimeSinceStartup;   // 2026-12-06 (API 굳음 제거): 켜기 대기도 한도 안에서만
            while (!op.isDone)
            {
                switchBeat = Time.frameCount;
                if (OverLimit(since, $"{name} 켜기")) break;
                yield return null;
            }
            switchStep = "FP 끝 " + name;
            var loaded = PointsIn(name);
            if (loaded != null && loaded != m2) loaded.gameObject.SetActive(false);
        }

        IEnumerator SwitchTo(string target)
        {
            switching = true;
            switchStep = "SW 시작 " + target;
            // 2026-12-06 (API 굳음 제거): 정상 · 나감 · 시간 초과 · 예외 어디서 끝나든 finally 에서 switching 을 푼다 — 굳으면 Open · UnloadAll 이 영원히 줄을 선다
            try
            {
                if (!inMission && homeTerrain == null) homeTerrain = Terrain.activeTerrain;
                // 앞 임무 씬은 먼저 끈다 (같은 좌표대 — 겹치지 않게)
                if (m2 != null) m2.gameObject.SetActive(false);
                m2 = null;
                yield return FinishPreload();
                if (!Loaded(target) && Application.CanStreamedLevelBeLoaded(target))
                {
                    switchStep = "SW 읽기 " + target;
                    var op = SceneManager.LoadSceneAsync(target, LoadSceneMode.Additive);
                    float since = Time.realtimeSinceStartup;   // 2026-12-06 (API 굳음 제거): 읽기 대기 한도
                    while (op != null && !op.isDone)
                    {
                        switchBeat = Time.frameCount;
                        if (OverLimit(since, $"{target} 읽기")) break;
                        yield return null;
                    }
                }
                // 다른 임무 씬은 내린다
                foreach (var other in Scenes)
                    if (other != target && Loaded(other))
                    {
                        switchStep = "SW 내리기 " + other;
                        var op = SceneManager.UnloadSceneAsync(other);
                        float since = Time.realtimeSinceStartup;   // 2026-12-06 (API 굳음 제거): 내리기 대기 한도 — 넘으면 남은 씬은 다음 UnloadAll 이 다시 내린다
                        while (op != null && !op.isDone)
                        {
                            switchBeat = Time.frameCount;
                            if (OverLimit(since, $"{other} 내리기(전환 중)")) break;
                            yield return null;
                        }
                    }
                if (!director.Flow.Section.IsMission2())   // 읽는 사이 시작 화면 등으로 나갔다 → 켜지 않는다 (내리기는 Leave 의 UnloadAll 이 switching 이 풀리길 기다렸다가 한다)
                {
                    var stray = PointsIn(target);
                    if (stray != null) stray.gameObject.SetActive(false);   // 내리기 전까지 다부동과 겹치지 않게
                    switchStep = "SW 나감(켜지 않음) " + target;
                    switching = false;
                    yield break;
                }
                switchStep = "SW 켬 " + target;
                activeScene = target;
                inMission = true;
                m2 = PointsIn(target);   // 2026-12-06 (API 굳음 제거): 시간 초과로 못 켰으면 null — Open 이 이것을 보고 오류 경로로 간다
                switching = false;
                if (m2 == null) yield break;
                m2.gameObject.SetActive(true);
                placePending = true;
                // 다부동 지형을 끈다 → Terrain.activeTerrain 이 임무 지형이 된다
                if (homeTerrain != null && homeTerrain != m2.terrain) homeTerrain.gameObject.SetActive(false);
                m2.homeTerrain = homeTerrain;
                // NavMesh: 씬을 켤 때 한 번 굽는다 (검은 화면 아래)
                var surface = m2.GetComponent<NavMeshSurface>();
                if (surface != null && surface.navMeshData == null) surface.BuildNavMesh();
            }
            finally
            {
                switching = false;   // 2026-12-06 (API 굳음 제거): 반드시 풀린다
                switchStep += " · 끝";
            }
        }


        static Mission2Points PointsIn(string scene)
        {
            foreach (var p in FindObjectsByType<Mission2Points>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (p.gameObject.scene.name == scene) return p;
            return null;
        }

        void OnRetry(FlowCheckpoint checkpoint)
        {
            if (checkpoint != FlowCheckpoint.Mission2 || !inMission || switching || m2 == null) return;   // 씬 전환 중에는 다시 하지 않는다
            if (opening) return;   // 날짜 카드가 걷히길 기다리는 중 — 카드가 걷히면 Open 이 그 구간을 처음부터 연다
            StopRun();
            // 2026-12-05 (API 코드 리뷰): 한 프레임 미룬다 — EnemyDirector.OnRetry 의 ClearLiving 이 이 뒤에 돌면 방금 세운 적(가산 · 비행장)을 지워
            // 구간이 바로 통과됐다 (두 구독의 순서는 Start 순서라 정해져 있지 않다)
            run = StartCoroutine(RetryNextFrame(director.Flow.Section));
        }

        IEnumerator RetryNextFrame(FlowSection section)
        {
            yield return null;
            while (card != null && card.Playing) yield return null;   // 카드가 걷히는 중이면 다 걷힌 뒤 (카드 아래에서 구간이 시작되지 않게)
            run = null;
            Begin(section);   // 그 구간 시작 자리에서 다시
        }

        void Leave()
        {
            inMission = false;
            StopRun();
            ClearFoes();
            PlayerController.SpeedCap = 0f;
            ObjectiveMarker.Clear();
            objective.Hide();
            if (ending != null) Destroy(ending);
            if (m2 != null) m2.gameObject.SetActive(false);
            m2 = null;
            activeScene = null;
            placePending = false;
            if (homeTerrain != null) homeTerrain.gameObject.SetActive(true);
            StartCoroutine(UnloadAll());
            // 시작 화면 뒤 다부동 참호로 (빈 하늘 아래로 떨어지지 않게)
            if (home != null && home.playerSpawn != null) player.Teleport(home.playerSpawn);
            if (enemies != null) enemies.Mission2Light = 1f;
        }

        // 임무 씬을 모두 내린다. 미리 읽던 것이 있으면 켠 뒤 내린다
        IEnumerator UnloadAll()
        {
            while (switching || unloading) yield return null;
            if (inMission) yield break;   // 기다리는 사이 임무가 다시 시작됐다 — 방금 켠 씬을 내리지 않는다
            // 2026-12-05 (API 회귀 검토): 미리 읽기를 마저 켜는 몇 초 사이 임무가 다시 시작되면 SwitchTo 가 켠 씬을 이 뒤에서 내렸다 — 내리는 동안 SwitchTo 를 세운다
            unloading = true;
            // 2026-12-06 (API 굳음 제거): 시간 초과 · 예외에도 finally 에서 unloading 을 푼다
            try
            {
                yield return FinishPreload();
                foreach (var s in Scenes)
                    if (!inMission && Loaded(s))
                    {
                        var op = SceneManager.UnloadSceneAsync(s);
                        float since = Time.realtimeSinceStartup;   // 2026-12-06 (API 굳음 제거): 내리기 대기 한도
                        while (op != null && !op.isDone)
                        {
                            if (OverLimit(since, $"{s} 내리기")) break;
                            yield return null;
                        }
                    }
            }
            finally
            {
                unloading = false;
            }
        }

        void Begin(FlowSection section)
        {
            if (director.Flow.Section != section) return;
            placePending = false;   // Begin 이 그 구간 시작 자리로 옮긴다
            ClearFoes();
            PlayerController.SpeedCap = 0f;
            if (section == FlowSection.M2Incheon) ResetBoat();   // 상륙정을 처음 자리로 (플레이어 자리가 배 안이다)
            var start = m2.StartOf(section);
            if (start != null) player.Teleport(start);
            health.Restore();
            weapons.ResetLoadout(false, WeaponSlot.M1);
            Atmosphere(section);
            subtitles.Clear();
            run = StartCoroutine(Section(section));
            // 인천을 하는 동안 북진 씬을 미리 읽어 둔다
            if (section == FlowSection.M2Incheon) Preload(NorthScene);
        }

        void StopRun()
        {
            if (run != null) StopCoroutine(run);
            run = null;
            opening = false;
            player.Gate.Unblock(this);   // 사다리(Climb) 도중에 멈추면 입력 막힘이 남는다
        }

        IEnumerator Section(FlowSection s)
        {
            switch (s)
            {
                case FlowSection.M2Incheon: yield return Incheon(); break;
                case FlowSection.M2Gasan: yield return Gasan(); break;
                case FlowSection.M2Road: yield return Road(); break;
                case FlowSection.M2Imjin: yield return Imjin(); break;
                case FlowSection.M2Armor: yield return Armor(); break;
                case FlowSection.M2Mines: yield return Mines(); break;
                case FlowSection.M2Airfield: yield return Airfield(); break;
                case FlowSection.M2City: yield return City(); break;
            }
            ObjectiveMarker.Clear();
            objective.Hide();
            while (subtitles.Speaking || director.Flow.Paused) yield return null;
            yield return new WaitForSeconds(0.8f);
            run = null;
            director.Flow.ReportGoalMet(s);
        }

        // ───────── 구간들 ─────────

        // 상륙정 램프가 닫힌 채 앞으로 기운 각도(도). 블렌더 출력값. 내림 각도 = 90 - RampLean → 내리면 수평
        public const float RampLean = 11.35f;

        // 임무 2 · 9.15 오후 인천 (국군 해병 신병 시점): 상륙정을 타고 함포 사격 속에 방파제로 → 램프가 내려가면 사다리(F 길게)로
        // 방파제를 넘고 → 방파제 뒤 진지를 치우고 → 첫 골목으로. 상륙정이 가는 동안은 시점만 (배와 함께 몸이 실려 간다)
        IEnumerator Incheon()
        {
            var boat = m2.incheonBoat;
            subtitles.Say(text.m2IncheonStart);
            if (boat != null && m2.incheonBoatEnd != null)
            {
                player.Gate.Mode = ControlMode.LookOnly;
                var from = boat.position; var to = m2.incheonBoatEnd.position;
                const float ride = 24f;
                float t = 0f, nextShell = Time.time + 1f;
                while (t < ride)
                {
                    if (!director.Flow.Paused)
                    {
                        t += Time.deltaTime;
                        var at = Vector3.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t / ride));
                        at.y = from.y + Mathf.Sin(Time.time * 1.7f) * 0.08f;   // 물결에 조금 흔들린다
                        player.Carry(at - boat.position);
                        boat.position = at;
                        // 함포 사격: 방파제 너머 해안에 떨어진다
                        if (Time.time >= nextShell && m2.incheonShore != null && m2.incheonShore.Length > 0)
                        {
                            effects.Spawn(EffectKind.CannonBlast, m2.incheonShore[Random.Range(0, m2.incheonShore.Length)].position, Quaternion.identity);
                            nextShell = Time.time + Random.Range(1.2f, 2.6f);
                        }
                        objective.Show(text.m2ObjIncheonRide);
                    }
                    yield return null;
                }
                // 램프를 내린다 (앞 아래 모서리를 축으로 앞으로 눕는다)
                subtitles.Say(text.m2IncheonRamp);
                for (float a = 0f; a < 1f; a += Time.deltaTime / 0.8f)
                {
                    if (m2.incheonRamp != null) m2.incheonRamp.localRotation = Quaternion.Euler((90f - RampLean) * a, 0f, 0f);
                    yield return null;
                }
                if (m2.incheonRamp != null) m2.incheonRamp.localRotation = Quaternion.Euler(90f - RampLean, 0f, 0f);
                player.Gate.Mode = ControlMode.Full;
            }
            // 사다리: 가장 가까운 사다리 아래에서 F 길게 → 방파제 위로
            int ladder = Nearest(m2.ladderBottoms, player.transform.position);
            if (ladder >= 0)
            {
                yield return Hold(text.m2ObjLadder, m2.ladderBottoms[ladder].position);
                yield return Climb(m2.ladderBottoms[ladder].position, m2.ladderTops[ladder].position);
            }
            // 올라서서 숨 한 번 고를 틈 (돌무더기 뒤로) — 그 뒤 진지에서 쏘기 시작한다
            subtitles.Say(text.m2IncheonTop);
            for (float t = 0f; t < 1.5f; t += Time.deltaTime) yield return null;
            Spawn(m2.incheonCovers);
            var goal = m2.GoalOf(FlowSection.M2Incheon);
            yield return ClearFoesObjective(text.m2ObjIncheonNests, goal);
            subtitles.Say(text.m2IncheonAlley);
            yield return Walk(text.m2ObjIncheonAlley, goal.position, 4f);
            subtitles.Say(text.m2IncheonDone);
        }

        void ResetBoat()
        {
            if (m2.incheonBoat == null || m2.incheonBoatStart == null) return;
            m2.incheonBoat.SetPositionAndRotation(m2.incheonBoatStart.position, m2.incheonBoatStart.rotation);
            if (m2.incheonRamp != null) m2.incheonRamp.localRotation = Quaternion.identity;
        }

        // 사다리 오르기 (그레이박스: 손 동작 없이 몸이 위로 → 앞으로 옮겨진다, 시점은 그대로)
        IEnumerator Climb(Vector3 bottom, Vector3 top)
        {
            player.Gate.Block(this);
            var up = new Vector3(bottom.x, top.y + 2.2f, bottom.z + 0.6f);
            var path = new[] { player.transform.position, new Vector3(bottom.x, player.transform.position.y, bottom.z), up, top + Vector3.up * 0.1f };
            float[] seconds = { 0.4f, 1.6f, 0.6f };
            for (int i = 1; i < path.Length; i++)
                for (float t = 0f; t < 1f; t += Time.deltaTime / seconds[i - 1])
                {
                    player.Carry(Vector3.Lerp(path[i - 1], path[i], Mathf.SmoothStep(0f, 1f, t)) - player.transform.position);
                    yield return null;
                }
            player.Carry(path[path.Length - 1] - player.transform.position);
            player.Gate.Unblock(this);
        }

        static int Nearest(Transform[] list, Vector3 p)
        {
            int best = -1; float d = float.MaxValue;
            if (list != null)
                for (int i = 0; i < list.Length; i++)
                    if (list[i] != null && (list[i].position - p).sqrMagnitude < d) { d = (list[i].position - p).sqrMagnitude; best = i; }
            return best;
        }

        // 9.21 가산 산성: 무너진 틈으로 올라 성 안의 적을 치운다
        IEnumerator Gasan()
        {
            subtitles.Say(text.m2GasanStart);
            Spawn(m2.gasanCovers);
            yield return ClearFoesObjective(text.m2ObjGasan, m2.GoalOf(FlowSection.M2Gasan));
            subtitles.Say(text.m2GasanDone);
        }

        // 9.22 다부동 너머: 버려진 장비 사이로 걷고, 손 든 인민군의 총을 거둔다
        IEnumerator Road()
        {
            subtitles.Say(text.m2RoadStart);
            if (m2.prisoners != null && m2.prisoners.Length > 0)
            {
                yield return Walk(text.m2ObjRoad, m2.prisoners[0].position, 7f);
                subtitles.Say(text.m2Prisoner);
                foreach (var pow in m2.prisoners)
                {
                    if (pow == null) continue;
                    yield return Hold(text.m2ObjPrisoner, pow.position);
                    pow.localScale = new Vector3(1f, 0.96f, 1f);   // 그레이박스: 총을 내려놓고 고개 숙임 (동작은 다음 단계)
                }
            }
            yield return Walk(text.m2ObjRoad, m2.GoalOf(FlowSection.M2Road).position, 5f);
            subtitles.Say(text.m2RoadDone);
        }

        // 10.11 새벽 고랑포 임진강: 강을 걸어서 건너고(물속은 느리게), 철조망 틈으로 들어가 토치카를 치운다
        IEnumerator Imjin()
        {
            subtitles.Say(text.m2ImjinStart);
            bool spawned = false;   // 토치카의 적은 강물에 들어서는 순간 쏘기 시작한다 (둑에 서자마자 맞지 않게)
            var water = m2.imjinWater != null ? m2.imjinWater.bounds : new Bounds();
            float northBank = water.size.sqrMagnitude > 0f ? water.max.z + 2f : player.transform.position.z + 70f;
            var goal = m2.GoalOf(FlowSection.M2Imjin);
            while (player.transform.position.z < northBank)
            {
                var p = player.transform.position;
                bool inWater = water.size.sqrMagnitude > 0f && p.x > water.min.x && p.x < water.max.x && p.z > water.min.z && p.z < water.max.z;
                PlayerController.SpeedCap = inWater ? 1.5f : 0f;
                if (inWater && !spawned) { spawned = true; Spawn(m2.imjinCovers); }
                Show(text.m2ObjImjinWade, new Vector3(goal.position.x, p.y, northBank + 8f));
                yield return null;
            }
            PlayerController.SpeedCap = 0f;
            if (!spawned) Spawn(m2.imjinCovers);
            subtitles.Say(text.m2ImjinWire);
            yield return ClearFoesObjective(text.m2ObjImjinBunker, goal);
            subtitles.Say(text.m2ImjinDone);
        }

        // 10.15 미 전차와 북진: 전차 뒤를 따르다 굽은 길에서 적 전차 매복 → 엎드리면 산다, 아군 전차가 잡는다
        IEnumerator Armor()
        {
            subtitles.Say(text.m2ArmorStart);
            subtitles.Say(text.m2ArmorPark);
            var route = m2.armorRoute;
            var tank = m2.usTank;
            if (m2.enemyTank != null) m2.enemyTank.gameObject.SetActive(false);
            if (tank != null && route != null && route.Length > 0) Place(tank, route[0].position, route.Length > 1 ? route[1].position : route[0].position + Vector3.forward);
            const float tankSpeed = 2.4f, holdBack = 14f;
            int leg = 1;
            bool ambushed = false;
            while (tank != null && route != null && leg < route.Length)
            {
                // 전차는 플레이어가 너무 처지면 기다린다 (같이 간다)
                float gap = Flat(tank.position - player.transform.position).magnitude;
                if (!director.Flow.Paused && gap < holdBack)
                {
                    var target = route[leg].position;
                    var next = Vector3.MoveTowards(Flat(tank.position), Flat(target), tankSpeed * Time.deltaTime);
                    Place(tank, next, target);
                    if (Flat(tank.position - target).magnitude < 0.3f) leg++;
                }
                Show(text.m2ObjArmor, tank.position + Vector3.up * 3f);
                if (!ambushed && leg >= 4)
                {
                    ambushed = true;
                    yield return Ambush(tank);
                }
                yield return null;
            }
            yield return Walk(text.m2ObjArmor, m2.GoalOf(FlowSection.M2Armor).position, 6f);
        }

        IEnumerator Ambush(Transform usTank)
        {
            var enemy = m2.enemyTank;
            if (enemy == null) yield break;
            enemy.gameObject.SetActive(true);
            subtitles.Say(text.m2ArmorAmbush);
            objective.Show(text.m2ObjArmorDown);
            ObjectiveMarker.Clear();
            for (float t = 0f; t < 2.2f; t += Time.deltaTime) yield return null;
            // 적 전차의 첫 발: 길 앞에 떨어진다. 서 있으면 파편을 맞는다
            effects.Spawn(EffectKind.TankMuzzle, enemy.position + enemy.forward * 4f + Vector3.up * 2f, enemy.rotation);
            var near = player.transform.position + (enemy.position - player.transform.position).normalized * 7f;
            effects.Spawn(EffectKind.CannonBlast, Ground(near), Quaternion.identity);
            if (!player.Crouched) health.TakeDamage(40f, near);
            for (float t = 0f; t < 1.6f; t += Time.deltaTime) yield return null;
            effects.Spawn(EffectKind.TankMuzzle, usTank.position + usTank.forward * 4f + Vector3.up * 2f, usTank.rotation);
            effects.Spawn(EffectKind.TankHitExplosion, enemy.position + Vector3.up * 1.5f, Quaternion.identity);
            subtitles.Say(text.m2ArmorKill);
            for (float t = 0f; t < 2f; t += Time.deltaTime) yield return null;
        }

        // 10.19 아침: 포로가 가리킨 안전한 길(말뚝 사이)만 밟는다. 벗어나면 경고, 더 벗어나면 지뢰
        IEnumerator Mines()
        {
            subtitles.Say(text.m2MinesStart);
            // 시작 자리부터 첫 표시까지도 안전한 길 (시작 자리가 표시 줄보다 몇 m 뒤에 있다)
            // 끝은 도착 목표 (포로가 거기까지 가야 따라간 플레이어도 닿는다)
            var lane = new Transform[m2.mineLane.Length + 2];
            lane[0] = m2.StartOf(FlowSection.M2Mines);
            System.Array.Copy(m2.mineLane, 0, lane, 1, m2.mineLane.Length);
            lane[lane.Length - 1] = m2.GoalOf(FlowSection.M2Mines);
            var guide = m2.guidePrisoner;
            float half = m2.mineLaneHalfWidth;
            bool warned = false, smokeSaid = false;
            float guideAt = 0f;   // 포로가 간 거리 (길을 따라)
            float laneLength = LaneLength(lane);
            var goal = m2.GoalOf(FlowSection.M2Mines);
            while (Flat(player.transform.position - goal.position).magnitude > 4f)
            {
                var p = player.transform.position;
                float along = LaneProgress(lane, p, out float off);
                // 포로는 플레이어보다 5 m 앞에서 걷는다
                guideAt = Mathf.MoveTowards(guideAt, Mathf.Min(laneLength, along + 5f), 1.6f * Time.deltaTime);
                if (guide != null) { var g = LanePoint(lane, guideAt); Place(guide, g, LanePoint(lane, guideAt + 1f)); }
                if (off > half + 0.4f && !warned) { warned = true; subtitles.Say(text.m2MinesOff); }
                if (off < half) warned = false;
                if (off > half + 1.4f && !director.Flow.CombatLocked)
                {
                    effects.Spawn(EffectKind.RocketExplosion, p, Quaternion.identity);
                    subtitles.Say(text.m2MineHit);
                    health.TakeDamage(1000f, p);
                    // 쓰러짐 → 체크포인트(이 구간 시작)에서 다시 — OnRetry 가 이 코루틴을 멈추고 새로 연다.
                    // 무적(SmokeRunner · 디버그)이라 살아 있으면 4초 뒤 시작 자리로 돌려 영원히 멈추지 않게 한다
                    for (float until = Time.time + 4f; Time.time < until || health.Current <= 0f;) yield return null;   // 죽었으면 OnRetry 가 올 때까지 그대로
                    player.Teleport(lane[0]);
                    guideAt = 0f; warned = false;
                    continue;
                }
                if (!smokeSaid && along > laneLength * 0.5f) { smokeSaid = true; subtitles.Say(text.m2MinesSmoke); }
                Show(text.m2ObjMines, (guide != null ? guide.position : goal.position) + Vector3.up * 1.9f);
                yield return null;
            }
        }

        // 10.19 14:40 동평양 미림비행장: 가장자리 진지를 치우고 격납고 앞으로
        IEnumerator Airfield()
        {
            subtitles.Say(text.m2AirfieldStart);
            Spawn(m2.airfieldCovers);
            var goal = m2.GoalOf(FlowSection.M2Airfield);
            yield return ClearFoesObjective(text.m2ObjAirfield, goal);
            yield return Walk(text.m2ObjHangar, goal.position, 4f);
            subtitles.Say(text.m2AirfieldDone);
        }

        // 10.20 아침 평양: 종소리 · 거리 · 시청 앞까지 걷는다 (총은 쏘지 않는다)
        IEnumerator City()
        {
            subtitles.Say(text.m2CityStart);
            var goal = m2.GoalOf(FlowSection.M2City);
            float total = Flat(goal.position - player.transform.position).magnitude;
            bool parkSaid = false;
            while (Flat(player.transform.position - goal.position).magnitude > 4f)
            {
                if (!parkSaid && Flat(player.transform.position - goal.position).magnitude < total * 0.5f) { parkSaid = true; subtitles.Say(text.m2CityPark); }
                Show(text.m2ObjCity, goal.position + Vector3.up * 2f);
                yield return null;
            }
        }

        // 결말: 검은 화면에 날짜 · 사실 · 석구의 편지. Enter 로 시작 화면
        IEnumerator Ending()
        {
            objective.Hide();
            ObjectiveMarker.Clear();
            subtitles.Clear();
            var canvas = objective.GetComponentInParent<Canvas>();
            if (canvas == null) { yield return null; run = null; director.Flow.ReportGoalMet(FlowSection.M2Result); yield break; }   // 전환 알림 안에서 다음 전환을 일으키지 않게 한 프레임 뒤
            ending = new GameObject("Mission2Ending", typeof(RectTransform));
            var root = (RectTransform)ending.transform;
            root.SetParent(canvas.rootCanvas.transform, false);
            root.anchorMin = Vector2.zero; root.anchorMax = Vector2.one; root.offsetMin = root.offsetMax = Vector2.zero;
            root.SetAsLastSibling();
            var group = ending.AddComponent<CanvasGroup>();
            var black = new GameObject("Black", typeof(RectTransform)).AddComponent<Image>();
            black.rectTransform.SetParent(root, false);
            black.rectTransform.anchorMin = Vector2.zero; black.rectTransform.anchorMax = Vector2.one;
            black.rectTransform.offsetMin = black.rectTransform.offsetMax = Vector2.zero;
            black.color = Color.black;
            var serif = fonts != null ? fonts.Letter : null;
            var sans = fonts != null ? fonts.Ui : null;
            var title = Label(root, text.m2EndTitle, serif, 52f, new Vector2(0f, 330f), new Vector2(1400f, 80f));
            var facts = Label(root, text.m2EndFacts, sans, 28f, new Vector2(0f, 190f), new Vector2(1400f, 160f));
            var letter = Label(root, text.m2EndLetter, serif, 30f, new Vector2(0f, -120f), new Vector2(1200f, 340f));
            var back = Label(root, text.m2EndReturn, sans, 22f, new Vector2(0f, -440f), new Vector2(600f, 40f));
            facts.alpha = letter.alpha = back.alpha = 0f;
            for (float t = 0f; t < 1.5f; t += Time.unscaledDeltaTime) { group.alpha = t / 1.5f; yield return null; }
            group.alpha = 1f;
            yield return Fade(facts, 1.2f, 2.5f);
            yield return Fade(letter, 1.5f, 3f);
            back.alpha = 1f;
            while (true)
            {
                var k = Keyboard.current;
                if (k != null && (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame || k.spaceKey.wasPressedThisFrame)) break;
                yield return null;
            }
            run = null;
            director.Flow.ReportGoalMet(FlowSection.M2Result);
        }

        // ───────── 도움 ─────────

        IEnumerator ClearFoesObjective(string line, Transform marker)
        {
            while (true)
            {
                int left = 0;
                EnemyAgent nearest = null; float best = float.MaxValue;
                foreach (var e in foes)
                {
                    if (e == null || !e.Alive) continue;
                    left++;
                    float d = (e.transform.position - player.transform.position).sqrMagnitude;
                    if (d < best) { best = d; nearest = e; }
                }
                if (left == 0) yield break;
                // 표시: 멀면 목표 자리, 가까워지면(40 m) 가장 가까운 적 쪽
                var at = nearest != null && best < 1600f ? nearest.transform.position + Vector3.up * 1.6f : marker.position + Vector3.up * 2f;
                Show(line + " · " + string.Format(text.m2EnemiesLeft, left), at);
                yield return null;
            }
        }

        IEnumerator Walk(string line, Vector3 to, float within)
        {
            while (Flat(player.transform.position - to).magnitude > within)
            {
                Show(line, to + Vector3.up * 1.8f);
                yield return null;
            }
        }

        IEnumerator Hold(string line, Vector3 at)
        {
            hold.Reset();
            while (true)
            {
                if (director.Flow.Paused) { yield return null; continue; }
                bool near = Flat(player.transform.position - at).magnitude <= hold.Reach;
                bool pressing = player.Gate.CanAct && player.Controls.Resupply.IsPressed();
                ObjectiveMarker.Set(at + Vector3.up * 1.6f);
                objective.Show(line + (near ? "  " + hold.Bar() : ""));
                if (hold.Tick(near, pressing, Time.deltaTime)) yield break;
                yield return null;
            }
        }

        void Show(string line, Vector3 marker)
        {
            objective.Show(line);
            ObjectiveMarker.Set(marker);
        }

        void Spawn(Transform[] covers)
        {
            if (covers == null || enemies == null) return;
            foreach (var c in covers) if (c != null) foes.Add(enemies.SpawnHolding(c));
        }

        void ClearFoes()
        {
            foes.Clear();   // 살아 있는 적 · 쓰러진 몸은 EnemyDirector 가 구간 전환 · 복구 때 치운다
        }

        // 구간마다 시간대 (그레이박스 값 — 아트 단계에서 다듬는다). DawnDirector 가 결과 화면에서 새벽(blend 1)으로 둔 것 위에 덮어쓴다.
        // light 는 적 명중률의 밝기 (0 = 어둠, 1 = 조명탄 아래). 낮이라도 1 이면 성벽 틈 같은 길목에서 두 발에 쓰러져(완주 봇 4회 사망, 12-02)
        // 싸우는 구간은 중간쯤으로 둔다 — 사람 손 완주로 다시 맞춘다.
        void Atmosphere(FlowSection s)
        {
            Color sunColor, sky, equator, fog; float intensity, fogDensity, light; Vector3 euler;
            switch (s)
            {
                // 인천 9.15 오후 만조 무렵 — 해 질 녘, 함포 연기
                case FlowSection.M2Incheon: sunColor = new Color(1f, .58f, .36f); intensity = .95f; euler = new Vector3(7f, 255f, 0f); sky = new Color(.45f, .37f, .38f); equator = new Color(.36f, .29f, .27f); fog = new Color(.5f, .43f, .41f); fogDensity = .012f; light = .25f; break;
                case FlowSection.M2Gasan:   sunColor = new Color(.86f, .87f, .9f); intensity = 1.1f; euler = new Vector3(35f, 160f, 0f); sky = new Color(.55f, .58f, .62f); equator = new Color(.45f, .46f, .47f); fog = new Color(.62f, .64f, .67f); fogDensity = .006f; light = .45f; break;
                case FlowSection.M2Imjin:   sunColor = new Color(1f, .72f, .52f); intensity = .8f; euler = new Vector3(8f, 100f, 0f); sky = new Color(.34f, .32f, .38f); equator = new Color(.3f, .27f, .26f); fog = new Color(.56f, .52f, .52f); fogDensity = .01f; light = .3f; break;
                case FlowSection.M2Mines:   sunColor = new Color(.9f, .88f, .85f); intensity = 1.2f; euler = new Vector3(25f, 120f, 0f); sky = new Color(.5f, .52f, .56f); equator = new Color(.42f, .42f, .42f); fog = new Color(.6f, .62f, .65f); fogDensity = .008f; light = .85f; break;
                case FlowSection.M2Airfield: sunColor = new Color(1f, .92f, .8f); intensity = 1.5f; euler = new Vector3(38f, 215f, 0f); sky = new Color(.6f, .64f, .72f); equator = new Color(.5f, .48f, .45f); fog = new Color(.72f, .74f, .78f); fogDensity = .003f; light = .5f; break;
                case FlowSection.M2City:    sunColor = new Color(1f, .93f, .82f); intensity = 1.4f; euler = new Vector3(28f, 130f, 0f); sky = new Color(.62f, .68f, .78f); equator = new Color(.52f, .52f, .5f); fog = new Color(.75f, .78f, .85f); fogDensity = .002f; light = 1f; break;
                default:                    sunColor = new Color(1f, .95f, .86f); intensity = 1.5f; euler = new Vector3(48f, 150f, 0f); sky = new Color(.6f, .66f, .75f); equator = new Color(.5f, .5f, .48f); fog = new Color(.7f, .74f, .8f); fogDensity = .003f; light = 1f; break;
            }
            if (sun != null) { sun.color = sunColor; sun.intensity = intensity; sun.transform.rotation = Quaternion.Euler(euler); }
            RenderSettings.ambientSkyColor = sky;
            RenderSettings.ambientEquatorColor = equator;
            RenderSettings.fogColor = fog;
            RenderSettings.fogDensity = fogDensity;
            if (enemies != null) enemies.Mission2Light = light;
        }

        static string Pick(string[] list, int i) => list != null && i >= 0 && i < list.Length ? list[i] : "";
        static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

        static Vector3 Ground(Vector3 p)
        {
            var t = Terrain.activeTerrain;
            if (t != null) p.y = t.SampleHeight(p) + t.transform.position.y;
            return p;
        }

        static void Place(Transform tr, Vector3 at, Vector3 lookAt)
        {
            at = Ground(at);
            var dir = Flat(lookAt - at);
            tr.position = at;
            if (dir.sqrMagnitude > 1e-4f) tr.rotation = Quaternion.LookRotation(dir);
        }

        static float LaneLength(Transform[] lane)
        {
            float sum = 0f;
            for (int i = 1; i < lane.Length; i++) sum += Flat(lane[i].position - lane[i - 1].position).magnitude;
            return sum;
        }

        static Vector3 LanePoint(Transform[] lane, float distance)
        {
            for (int i = 1; i < lane.Length; i++)
            {
                float seg = Flat(lane[i].position - lane[i - 1].position).magnitude;
                if (distance <= seg) return Vector3.Lerp(lane[i - 1].position, lane[i].position, seg > 0f ? distance / seg : 0f);
                distance -= seg;
            }
            return lane[lane.Length - 1].position;
        }

        // 길을 따라 간 거리와 길 가운데에서 벗어난 거리
        static float LaneProgress(Transform[] lane, Vector3 p, out float off)
        {
            off = float.MaxValue;
            float along = 0f, walked = 0f;
            for (int i = 1; i < lane.Length; i++)
            {
                var a = Flat(lane[i - 1].position); var b = Flat(lane[i].position); var q = Flat(p);
                var ab = b - a; float len = ab.magnitude;
                float t = len > 0f ? Mathf.Clamp01(Vector3.Dot(q - a, ab) / (len * len)) : 0f;
                float d = (q - (a + ab * t)).magnitude;
                if (d < off) { off = d; along = walked + len * t; }
                walked += len;
            }
            return along;
        }

        TextMeshProUGUI Label(RectTransform parent, string value, TMP_FontAsset font, float size, Vector2 at, Vector2 box)
        {
            var label = new GameObject("Label", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
            label.rectTransform.SetParent(parent, false);
            label.rectTransform.anchoredPosition = at;
            label.rectTransform.sizeDelta = box;
            if (font != null) label.font = font;
            label.fontSize = size;
            label.alignment = TextAlignmentOptions.Center;
            label.color = UiStyle.Text;
            label.text = value;
            label.raycastTarget = false;
            return label;
        }

        static IEnumerator Fade(TMP_Text label, float fade, float hold)
        {
            for (float t = 0f; t < fade; t += Time.unscaledDeltaTime) { label.alpha = t / fade; yield return null; }
            label.alpha = 1f;
            for (float t = 0f; t < hold; t += Time.unscaledDeltaTime) yield return null;
        }
    }
}
