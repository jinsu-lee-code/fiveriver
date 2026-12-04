using System.Collections.Generic;
using System.Linq;
using FiveRivers.Core;
using FiveRivers.Data;
using FiveRivers.DebugTools;
using FiveRivers.Narrative;
using UnityEngine;
using UnityEngine.AI;

namespace FiveRivers.Combat
{
    // S2 정찰병 · S3 주 공세. 구간 시작에 적을 내보내고, 다 쓰러지면 구간 완료를 보고한다.
    // 철수 명령 · 체크포인트 복구 · 새 회차를 받아 적을 정리한다 (FLOW.md 4번 중복 스폰 방지).
    // 2026-11-18: 일반판은 구간별 밀도(EnemyDensity)를 쓰고, 동시에 플레이어를 겨누는 수를 제한하며,
    // 쓰러진 적은 그 회차 동안 들판에 남는다.
    public sealed class EnemyDirector : MonoBehaviour, IDebugPanel
    {
        [SerializeField] FlowDirector director;
        [SerializeField] WaveConfig config;
        [SerializeField] GameObject smgModel;   // SM_WP_PPSh41 (2026-12-01)
        int spawnedCount;
        // 지금 나는 적 총구 섬광이 기관단총수의 것인가 — AudioDirector 가 같은 호출 안에서 읽어 연사 소리를 고른다
        public static bool SmgMuzzle { get; private set; }
        // 2026-12-02 (사용자 "파파샤도 소총마냥 쏘고있네"): 방금 낸 연사 소리 속 각 발의 시각(초). AudioDirector 가 같은 호출 안에서 채운다.
        // 소리를 못 냈으면(재생 간격 제한) 기본 박자 — 분당 약 900발.
        public static float[] SmgBurst { get; set; }
        static readonly float[] DefaultBurst = { 0f, 0.07f, 0.14f, 0.21f, 0.28f, 0.35f, 0.42f, 0.49f };
        public void ConfigureSmg(GameObject model) => smgModel = model;
        // 2026-12-01: 플레이어가 일어서 몸을 드러냈다 (엄폐한 적이 곧 일어나 쏜다 — EnemyAgent.UpdateCover)
        public bool PlayerExposed => player != null && !player.Crouched;
        public float ExposedMaxWait => config.exposedMaxWait;
        [SerializeField] LevelPoints points;
        [SerializeField] EnemyAgent enemyPrefab;
        [SerializeField] PlayerController player;
        [SerializeField] PlayerHealth playerHealth;
        [SerializeField] FlareDirector flares;
        [SerializeField] Effects effects;

        readonly List<EnemyAgent> alive = new List<EnemyAgent>();
        readonly HashSet<Transform> usedCovers = new HashSet<Transform>();
        Transform[] westCovers;
        Transform westSpawn;
        public bool WestWaveCleared { get; private set; }
        WavePlan plan;
        int spawnIndex;
        bool scoutsActive;

        // ---- 2026-11-18: density, who aims at the player, the fallen ----
        EnemyDensity.Rule rule;
        readonly AimSlots<EnemyAgent> aim = new AimSlots<EnemyAgent>();
        readonly List<EnemyAgent> fallen = new List<EnemyAgent>();
        readonly List<Vector3> fallenAt = new List<Vector3>();
        readonly Dictionary<FlowCheckpoint, float> checkpointBegan = new Dictionary<FlowCheckpoint, float>();
        readonly List<Transform> openSpots = new List<Transform>();
        AllyCombatant[] allies;
        // 2026-11-29 (사용자 지시 "AI끼리 서로 쏘고 죽이는 거 집어넣어"): 참호의 이름 없는 국군 소총수 (일반판). 적과 서로 쏘고 쓰러질 수 있다.
        AllyRiflemen riflemen;
        ShellingDirector shelling;
        // No enemy fires while this is set (the big barrage and the breather after it: ShellingDirector).
        public bool HoldFire { get; set; }
        Camera view;
        readonly Plane[] frustum = new Plane[6];
        float nextBodyCheck;

        public Vector3 PlayerEye => player.CameraPivot.position;
        public int AliveCount => alive.Count;
        // Read-only targets for allied presentation.
        public IReadOnlyList<EnemyAgent> ActiveEnemies => alive;
        public IReadOnlyList<EnemyAgent> Fallen => fallen;
        public int AimingAtPlayer => aim.Count;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public static int DebugShotsAtPlayer, DebugClearShots, DebugEnemyShots;
#endif
        public EnemyDensity.Rule Density => rule;

        // 2026-11-28 (사용자 지시 "얼마나 버텨야 하는지를 보여주고"): 왼쪽 위 남은 공세 표시(UI/HoldTimerDisplay)가 읽는다.
        // 구간 완료 판정(plan.Done)과 같은 값만 내보낸다. 읽기 전용.
        public bool AssaultUnderway => plan != null;
        public int AssaultTotal => plan != null ? plan.Total : 0;
        public int AssaultLeft => plan != null ? plan.Left : 0;
        public int AssaultWave => plan != null ? plan.CurrentWave + 1 : 0;
        public int AssaultWaves => plan != null ? plan.WaveCount : 0;
        // 다음 물결이 나오기까지 남은 게임 시간(초). 기다리는 물결이 없으면 -1
        public float NextWaveIn
        {
            get
            {
                if (plan == null || !plan.HasWaves) return -1f;
                float at = plan.NextWaveAt;
                if (at < 0f) return -1f;
                float left = plan.StartTime + at - Time.time;
                return left > 0f ? left : -1f;
            }
        }
        public int ScoutsLeft
        {
            get
            {
                if (!scoutsActive) return 0;
                int n = 0;
                foreach (var e in alive) if (e != null && e.Alive) n++;
                return n;
            }
        }

        public event System.Action<Vector3> ShotMissedNearPlayer; // 총알 스침 소리 위치
        public event System.Action<Vector3> EnemyFired;
        public event System.Action<Vector3> EnemySpawned;

        void Start()
        {
            var flow = director.Flow;
            flow.SectionChanged += OnSectionChanged;
            flow.EnemiesRetreatRequested += RetreatAll;
            flow.RetryRequested += OnRetry;
            allies = FindObjectsByType<AllyCombatant>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            shelling = FindFirstObjectByType<ShellingDirector>();
            view = Camera.main;
            SetRule(flow.Section);
            riflemen = gameObject.AddComponent<AllyRiflemen>();
            riflemen.Init(this, director, config, points, effects, playerHealth);
            riflemen.OnSection(flow.Section);
        }

        // AllyRiflemen 이 쓰러짐 동작(A_KPA_Death_01)을 찾는 곳: 적 프리팹의 컨트롤러
        public RuntimeAnimatorController EnemyControllerForClips()
        {
            var animator = enemyPrefab != null ? enemyPrefab.GetComponentInChildren<Animator>(true) : null;
            return animator != null ? animator.runtimeAnimatorController : null;
        }

        void SetRule(FlowSection section)
        {
            rule = EnemyDensity.For(section, director.Flow.IsExpanded, config);
            aim.Max = rule.aimAtPlayer;
        }

        void OnSectionChanged(FlowTransition t)
        {
            SetRule(t.To);
            if (riflemen != null) riflemen.OnSection(t.To);
            var checkpoint = CheckpointState.For(t.To);
            if (checkpoint != FlowCheckpoint.None && t.From != t.To) checkpointBegan[checkpoint] = Time.time;
            switch (t.To)
            {
                case FlowSection.Scout:
                    BeginScouts();
                    break;
                case FlowSection.Assault:
                    // 상한으로 넘어오면 생존 정찰병이 주 공세에 합류한다 (GDD 4번 S2)
                    int joined = alive.Count(e => e.Alive && !e.Retreating);
                    BeginAssault(joined);
                    break;
                case FlowSection.WestAssault:
                    BeginWest();
                    break;
                case FlowSection.Title:
                case FlowSection.Tutorial:
                    ClearAll();
                    checkpointBegan.Clear();
                    break;
                // 임무 2: 구간마다 다른 곳 · 다른 날. 지난 구간의 적 · 쓰러진 몸은 치우고, 새 적은 Mission2Director 가 세운다
                case FlowSection s when s.IsMission2():
                    plan = null;
                    scoutsActive = false;
                    ClearAll();
                    break;
                default:
                    plan = null;
                    scoutsActive = false;
                    RetreatAll();
                    break;
            }
        }

        // 체크포인트 복구: 살아 있는 적은 모두 치우고, 그 구간에서 쓰러진 몸도 치운다(같은 싸움을 다시 하므로).
        // 앞선 구간에서 쓰러진 몸은 남는다.
        void OnRetry(FlowCheckpoint checkpoint)
        {
            ClearLiving();
            if (checkpointBegan.TryGetValue(checkpoint, out float since)) ClearFallenSince(since);
            checkpointBegan[checkpoint] = Time.time;
            SetRule(director.Flow.Section);
            if (riflemen != null) riflemen.OnRetry(director.Flow.Section);
            if (checkpoint == FlowCheckpoint.FirstContact) BeginScouts();
            else if (checkpoint == FlowCheckpoint.MainAssault) BeginAssault(0);
            else if (checkpoint == FlowCheckpoint.WestAssault) BeginWest();
        }

        void BeginScouts()
        {
            plan = null;
            scoutsActive = true;
            for (int i = 0; i < config.scouts; i++)
            {
                var cover = points.scoutCovers[i % points.scoutCovers.Length];
                var e = Spawn(cover);
                e.IsScout = true;
            }
        }

        void BeginAssault(int joined)
        {
            scoutsActive = false;
            plan = rule.HasWaves
                ? new WavePlan(rule.waveCounts, rule.waveStarts, rule.maxActive, rule.interval, joined, Time.time)
                : new WavePlan(rule.total, rule.maxActive, rule.interval, joined, Time.time);
            // 합류한 정찰병은 주 공세 엄폐 지점으로 옮긴다
            foreach (var e in alive.Where(e => e.Alive && e.IsScout))
            {
                Release(e.Cover);
                var cover = PickCover(e.transform.position.z, far: true);
                usedCovers.Add(cover);
                e.MoveToCover(cover);
            }
        }

        void BeginWest()
        {
            ClearLiving(); // the dead of the main assault stay on the field
            WestWaveCleared = false;
            westSpawn = points.enemySpawns.OrderBy(p => p.position.x).First();
            westCovers = points.assaultCovers.Concat(points.scoutCovers)
                .OrderBy(p => p.position.x).Take(4).ToArray();
            plan = new WavePlan(rule.total, rule.maxActive, rule.interval, 0, Time.time);
        }

        // Hill defenders hold their authored cover. The hill director owns their objective.
        public EnemyAgent SpawnDefender(Transform cover)
        {
            if (cover == null || !NavMesh.SamplePosition(cover.position, out var hit, 4f, NavMesh.AllAreas))
                return null;
            return SpawnAt(cover, hit.position, cover.rotation);
        }

        // More men on the ridge (general run): beside an authored cover, on open ground a few metres off.
        public EnemyAgent SpawnDefenderBeside(Transform cover)
        {
            if (cover == null) return null;
            var spot = OpenSpotNear(cover.position, 4f, 7.5f);
            if (spot == null) return null;
            spot.rotation = cover.rotation;
            return SpawnAt(spot, spot.position, cover.rotation);
        }

        public int HillExtraDefenders => director.Flow.IsExpanded ? config.hillExtraDefenders : 0;

        // 2026-11-30 (전체판 30분 확장, 정상 역습): 정상 너머 비탈(from)에서 나타나 정상(hold) 앞 열린 땅으로 달려 올라온다.
        // 자리를 못 찾으면 null — 부르는 쪽이 다음에 다시 시도한다.
        public EnemyAgent SpawnCounterattacker(Vector3 from, Vector3 hold)
        {
            if (!NavMesh.SamplePosition(Scatter(from), out var start, 5f, NavMesh.AllAreas)) return null;
            var spot = OpenSpotNear(hold, CounterattackStandMin, CounterattackStandMax);
            if (spot == null) return null;
            var facing = hold - spot.position; facing.y = 0f;
            if (facing.sqrMagnitude > .01f) spot.rotation = Quaternion.LookRotation(facing);
            return SpawnAt(spot, start.position, spot.rotation);
        }
        public static float CounterattackStandMin = 9f, CounterattackStandMax = 16f;

        // 2026-11-30 (전체판 30분 확장, 참호 안 침투): 참호 끝 밖(from)에서 들어와 참호 안 정한 자리(spot)까지 달려와 싸운다.
        public EnemyAgent SpawnRushTo(Vector3 from, Vector3 spot, Vector3 face)
        {
            if (!NavMesh.SamplePosition(from, out var start, 4f, NavMesh.AllAreas)) return null;
            if (!NavMesh.SamplePosition(spot, out var stand, 2f, NavMesh.AllAreas)) return null;
            var cover = new GameObject("InfiltrationSpot").transform;
            cover.SetParent(transform, false); // cleared with everything else on a new run
            cover.position = stand.position;
            var facing = face - stand.position; facing.y = 0f;
            cover.rotation = facing.sqrMagnitude > .01f ? Quaternion.LookRotation(facing) : Quaternion.identity;
            openSpots.Add(cover);
            return SpawnAt(cover, start.position, cover.rotation);
        }

        void Update()
        {
            var flow = director.Flow;
            if (!flow.IsRunning) return;

            if (flow.Section == FlowSection.Scout && scoutsActive && alive.Count(e => e.Alive) == 0)
            {
                scoutsActive = false;
                // 2026-11-18 (general run): the scouts are down, and before the main assault the barrage comes in
                // across the field up to the parapet. The section is reported complete when the breather after it
                // is over, so the new objective, the flare and the assault all come after the quiet.
                if (shelling == null || !shelling.TryOpeningBarrage(ScoutsDone)) flow.ReportGoalMet(FlowSection.Scout);
            }

            if ((flow.Section == FlowSection.Assault || flow.Section == FlowSection.WestAssault) && plan != null)
            {
                bool west = flow.Section == FlowSection.WestAssault;
                if (west)
                {
                    if (NavMesh.SamplePosition(Scatter(westSpawn.position), out var hit, 4f, NavMesh.AllAreas)
                        && plan.TrySpawn(Time.time))
                        SpawnAt(PickCover(float.PositiveInfinity, far: true), hit.position, westSpawn.rotation);
                }
                else if (plan.TrySpawn(Time.time))
                {
                    if (plan.HasWaves && rule.HasWaves) SpawnFromSide(rule.waveSides[plan.SpawnWave]);
                    else Spawn(PickCover(float.PositiveInfinity, far: true));
                }
                if (plan.Done)
                {
                    plan = null;
                    if (west) WestWaveCleared = true;
                    else flow.ReportGoalMet(FlowSection.Assault);
                }
            }
            TendFallen();
        }

        void ScoutsDone()
        {
            var flow = director.Flow;
            if (flow.Section == FlowSection.Scout) flow.ReportGoalMet(FlowSection.Scout);
        }

        // 일반판: 출현 지점에서 옆으로 흩어져 나온다 (다섯 지점에서 같은 줄로 달려오지 않게)
        Vector3 Scatter(Vector3 position)
        {
            if (!director.Flow.IsExpanded || config.spawnSpread <= 0f) return position;
            return position + new Vector3(Random.Range(-config.spawnSpread, config.spawnSpread), 0f, Random.Range(-config.spawnSpread * 0.5f, config.spawnSpread * 0.5f));
        }

        public float SpeedScale() => director.Flow.IsExpanded ? 1f + Random.Range(-config.speedSpread, config.speedSpread) : 1f;

        EnemyAgent Spawn(Transform cover)
        {
            var spawn = points.enemySpawns[spawnIndex++ % points.enemySpawns.Length];
            var at = Scatter(spawn.position);
            if (at != spawn.position && NavMesh.SamplePosition(at, out var hit, 4f, NavMesh.AllAreas)) at = hit.position;
            else at = spawn.position;
            return SpawnAt(cover, at, spawn.rotation);
        }

        // 2026-11-24 general run: the main assault comes in waves from the front, the right slope, the left slope.
        // side -1 / 0 / 1: start points and covers left of x -12, between, right of x 12 (the field runs along z).
        static int SideOf(Vector3 p) => p.x < -12f ? -1 : p.x > 12f ? 1 : 0;

        EnemyAgent SpawnFromSide(int side)
        {
            var starts = points.enemySpawns.Where(s => SideOf(s.position) == side).ToArray();
            if (starts.Length == 0) starts = points.enemySpawns;
            var spawn = starts[spawnIndex++ % starts.Length];
            var at = Scatter(spawn.position);
            if (at != spawn.position && NavMesh.SamplePosition(at, out var hit, 4f, NavMesh.AllAreas)) at = hit.position;
            else at = spawn.position;
            return SpawnAt(PickCoverOnSide(side), at, spawn.rotation);
        }

        // a free cover on that side, the farther ones first; when they are taken he goes to ground near one of them
        Transform PickCoverOnSide(int side)
        {
            var mine = points.assaultCovers.Where(c => SideOf(c.position) == side).ToArray();
            if (mine.Length == 0) return PickCover(float.PositiveInfinity, far: true);
            var free = mine.Where(c => !usedCovers.Contains(c)).ToList();
            if (free.Count > 0) return free.OrderByDescending(c => c.position.z).Take(2).OrderBy(_ => Random.value).First();
            var near = mine[Random.Range(0, mine.Length)];
            var open = OpenSpotNear(near.position, 3.5f, 7f);
            return open != null ? open : PickCover(float.PositiveInfinity, far: true);
        }

        EnemyAgent SpawnAt(Transform cover, Vector3 position, Quaternion rotation)
        {
            var e = Instantiate(enemyPrefab, position, rotation, transform);
            e.Gone += OnGone;
            e.Init(this, config, cover);
            // 2026-12-01: 나오는 적 smgEvery 명마다 한 명은 PPSh-41 기관단총수 (모델은 메뉴 FiveRivers/Setup/Enemy PPSh 20261201 이 잇는다)
            if (smgModel != null && config.smgEvery > 0 && spawnedCount++ % config.smgEvery == 1) e.ArmWithSmg(smgModel);
            usedCovers.Add(cover);
            alive.Add(e);
            EnemySpawned?.Invoke(position);
            return e;
        }

        // 2026-11-30 (침투 재시도): 살아 있는 적 하나를 장부까지 함께 치운다(직접 Destroy 하면 alive 에 끊긴 참조가 남는다)
        // 2026-12-01 (사용자 지시 "탄가지러 나갈때도 적이 없어서 … 숙이고 조명탄에서 멈출이유가 없어"): 밤 이동 동안 청음초 너머
        // 적 엄폐 지점(z minZ~maxZ) 가운데 near 쪽에 가까운 곳에 감시병을 세운다. 감시병은 엄폐한 채 지켜보기만 하고(스스로 쏘거나
        // 전진하지 않음), 들켰을 때 NightRunDirector 가 그 자리에서 연사를 낸다.
        public System.Collections.Generic.List<EnemyAgent> SpawnSentries(Vector3 near, int count, float minZ, float maxZ)
        {
            var list = new System.Collections.Generic.List<EnemyAgent>();
            var spots = points.assaultCovers.Concat(points.scoutCovers)
                .Where(c => c != null && c.position.z >= minZ && c.position.z <= maxZ)
                .OrderBy(c => Mathf.Abs(c.position.x - near.x) + Mathf.Abs(c.position.z - (minZ + maxZ) * 0.5f) * 0.3f)
                .Take(count);
            foreach (var c in spots)
            {
                var face = Quaternion.LookRotation(new Vector3(near.x - c.position.x, 0f, near.z - c.position.z));
                var e = SpawnAt(c, c.position, face);
                e.Sentry = true;
                list.Add(e);
            }
            return list;
        }

        // 임무 2 는 낮 · 새벽: 조명탄 대신 장면이 정한 밝기 (Mission2Director, 2026-12-02)
        public float Mission2Light { get; set; } = 1f;
        public float Illumination => director.Flow.Section.IsMission2() ? Mission2Light : flares != null ? flares.Illumination : 0f;

        // 임무 2: 진지를 지키며 쏘는 적 하나 (전진 · 후퇴 요청 없음 — RequestAdvance 가 임무 2 에서는 아무것도 안 한다)
        public EnemyAgent SpawnHolding(Transform cover) => SpawnAt(cover, cover.position, cover.rotation);

        // 감시병의 총구 섬광 한 번 (기관단총 연사 소리와 함께) — 판정 · 피해는 없다
        public void SentryFlash(EnemyAgent e)
        {
            if (e == null || !e.Alive) return;
            e.SentryFire();
            MuzzleFlash(e, e.MuzzlePosition, true);
        }

        // 총구 섬광 + 소리. 기관단총수는 소리 속 발마다 섬광이 이어진다(EnemyAgent.BeginBurst → SmgRound).
        void MuzzleFlash(EnemyAgent e, Vector3 muzzle, bool smg)
        {
            SmgMuzzle = smg;
            SmgBurst = null;
            effects.Spawn(EffectKind.EnemyMuzzle, muzzle, Quaternion.identity);
            SmgMuzzle = false;
            if (smg) e.BeginBurst(SmgBurst ?? DefaultBurst);   // smg 는 e 가 있을 때만 참
        }

        // 점사의 둘째 발부터: 섬광만(소리는 첫 발에 낸 연사 소리에 들어 있다). 플레이어를 겨눈 점사면 가끔 곁의 흙이 튄다.
        public void SmgRound(EnemyAgent e)
        {
            effects.SpawnVisual(EffectKind.EnemyMuzzle, e.MuzzlePosition, Quaternion.identity);
            if (e.Sentry || !aim.Holds(e) || Random.value > 0.35f) return;
            var miss = PlayerEye + new Vector3(Random.Range(-2.5f, 2.5f), Random.Range(-1.4f, -0.4f), Random.Range(0.5f, 3f));
            if (Physics.Linecast(e.MuzzlePosition, miss, out var dirt, FiveRivers.Core.WorldQuery.All, QueryTriggerInteraction.Ignore)
                && dirt.collider.GetComponentInParent<PlayerHealth>() == null)
                effects.Spawn(EffectKind.ImpactDirt, dirt.point, Quaternion.LookRotation(dirt.normal));
        }

        public void Despawn(EnemyAgent e)
        {
            if (e == null) return;
            e.Gone -= OnGone;
            OnGone(e);
            e.gameObject.SetActive(false);
            Destroy(e.gameObject);
        }

        void OnGone(EnemyAgent e)
        {
            alive.Remove(e);
            aim.Release(e);
            Release(e.Cover);
            plan?.OnEnemyGone();
        }

        void Release(Transform cover)
        {
            if (cover != null) usedCovers.Remove(cover);
        }

        // 빈 엄폐 지점 고르기. far면 먼 쪽부터, 아니면 지금보다 가까운(플레이어 쪽) 곳.
        Transform PickCover(float currentZ, bool far)
        {
            var covers = director.Flow.Section == FlowSection.WestAssault ? westCovers : points.assaultCovers;
            var free = covers.Where(c => !usedCovers.Contains(c)).ToList();
            if (free.Count == 0)
            {
                if (!far) return null;
                // 2026-11-18: more men than covers. Rather than two men in one spot, he goes to ground in the open
                // a few metres from a cover (the general run fields more than the ten authored covers).
                var near = covers[Random.Range(0, covers.Length)];
                var open = director.Flow.IsExpanded ? OpenSpotNear(near.position, 3.5f, 7f) : null;
                return open != null ? open : near;
            }
            if (far) return free.OrderByDescending(c => c.position.z).Take(3).OrderBy(_ => Random.value).First();
            var closer = free.Where(c => c.position.z < currentZ - 4f).OrderByDescending(c => c.position.z).FirstOrDefault();
            return closer;
        }

        // A spot on walkable ground between min and max metres from the centre, at least 2.5 m from every enemy,
        // every other spot in use and every cover.
        Transform OpenSpotNear(Vector3 centre, float min, float max)
        {
            for (int attempt = 0; attempt < 10; attempt++)
            {
                float angle = Random.Range(0f, Mathf.PI * 2f), distance = Random.Range(min, max);
                var p = centre + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * distance;
                if (!NavMesh.SamplePosition(p, out var hit, 2.5f, NavMesh.AllAreas)) continue;
                bool crowded = false;
                foreach (var e in alive)
                    if (e != null && (e.transform.position - hit.position).sqrMagnitude < 6.25f) { crowded = true; break; }
                if (!crowded)
                    foreach (var c in usedCovers)
                        if (c != null && (c.position - hit.position).sqrMagnitude < 6.25f) { crowded = true; break; }
                if (!crowded)
                    foreach (var c in points.assaultCovers)
                        if (c != null && (c.position - hit.position).sqrMagnitude < 6.25f) { crowded = true; break; }
                if (crowded) continue;
                Transform spot = null;
                foreach (var s in openSpots)
                    if (s != null && !usedCovers.Contains(s)) { spot = s; break; }
                if (spot == null)
                {
                    spot = new GameObject("OpenGround").transform;
                    spot.SetParent(transform, false); // cleared with everything else on a new run
                    openSpots.Add(spot);
                }
                spot.position = hit.position;
                return spot;
            }
            return null;
        }

        public void RequestAdvance(EnemyAgent e)
        {
            if (director.Flow.Section == FlowSection.HillAssault || director.Flow.Section.IsMission2() || (e.IsScout && director.Flow.Section == FlowSection.Scout)) return;
            var next = PickCover(e.transform.position.z, far: false);
            if (next == null || Random.value < 0.4f) return;
            Release(e.Cover);
            usedCovers.Add(next);
            e.MoveToCover(next);
        }

        // ---- who he fires at ----
        public void ReleaseAim(EnemyAgent e) => aim.Release(e);
        public bool AimsAtPlayer(EnemyAgent e) => aim.Max != EnemyDensity.Unlimited && aim.Holds(e);

        // A man lying in the open beside a cover (one of the extra men of the general run) is not one of those who
        // fire at the player: he fights the squad. The player's opponents are the men at the authored covers, as
        // before 2026-11-18. Measured: with the open-ground men also taking places, a player standing still went
        // down in 28 s instead of 70 s (the open ground gives them a clear line where a cover blocks it).
        bool MayAimAtPlayer(EnemyAgent e) => aim.Max == EnemyDensity.Unlimited || e.Cover == null || !openSpots.Contains(e.Cover);

        // The player, if he holds (or can take) one of the places; otherwise the nearest man in the trench
        // (a named ally or one of the unnamed riflemen, whichever is closer).
        public Vector3 AimPointFor(EnemyAgent e)
        {
            if (aim.Max == EnemyDensity.Unlimited || aim.Holds(e) || aim.Count < aim.Max && MayAimAtPlayer(e)) return PlayerEye;
            var from = e.transform.position;
            var ally = NearestAlly(from);
            float allySqr = ally != null ? (ally.transform.position - from).sqrMagnitude : float.MaxValue;
            if (riflemen != null && riflemen.NearestPoint(from, out var rifleman, out float riflemanSqr) && riflemanSqr < allySqr) return rifleman;
            return ally != null ? ally.transform.position + Vector3.up * 1.2f : PlayerEye;
        }

        AllyCombatant NearestAlly(Vector3 from)
        {
            AllyCombatant best = null;
            float distance = float.MaxValue;
            foreach (var a in allies)
            {
                if (a == null || !a.isActiveAndEnabled) continue;
                float d = (a.transform.position - from).sqrMagnitude;
                if (d < distance) { distance = d; best = a; }
            }
            return best;
        }

        // 적 사격 판정: 시야가 막히면 빗나감. 어두울수록 · Z 자세일수록 덜 맞는다. 실패 보조 배율 적용.
        // 2026-11-18: 플레이어를 겨누는 자리가 다 찼으면 이 한 발은 참호의 아군 쪽으로 간다 (플레이어 피해 없음).
        public void EnemyShot(EnemyAgent e, Vector3 muzzle)
        {
            if (HoldFire) return;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            DebugEnemyShots++;
#endif
            MuzzleFlash(e, muzzle, e != null && e.Smg);
            EnemyFired?.Invoke(muzzle);
            if (aim.Max != EnemyDensity.Unlimited && (!MayAimAtPlayer(e) || !aim.TryTake(e)))
            {
                ShotAtAllies(e, muzzle);
                return;
            }
            var eye = PlayerEye;
            if (Vector3.Distance(muzzle, eye) > config.sightRange) return;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            DebugShotsAtPlayer++;
#endif

            bool clear = !Physics.Linecast(muzzle, eye, out var hit, FiveRivers.Core.WorldQuery.All, QueryTriggerInteraction.Ignore)
                         || hit.collider.GetComponentInParent<PlayerHealth>() != null;
            float accuracy = Mathf.Lerp(config.accuracyDark, config.accuracyLit, Illumination) * director.EnemyAccuracyScale;
            if (player.Crouched) accuracy *= config.crouchedFactor;
            else accuracy = Mathf.Min(0.9f, accuracy * config.exposedAccuracyScale);   // 2026-12-01: 일어선 사람은 맞히기 쉽다
            if (e != null && e.Advancing) accuracy *= config.advanceAccuracyScale;      // 달리다 멈춰 쏜 한 발

#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (clear) DebugClearShots++;
#endif
            if (clear && Random.value < accuracy)
            {
                float damage = director.Flow.IsExpanded ? config.expandedDamage : config.damage;
                playerHealth.TakeDamage(damage * director.EnemyDamageScale, muzzle);
                return;
            }
            // 빗나간 탄: 플레이어 근처 흙 · 모래주머니에 튄다
            var miss = eye + new Vector3(Random.Range(-2f, 2f), Random.Range(-1.4f, -0.4f), Random.Range(0.5f, 2.5f));
            if (Physics.Linecast(muzzle, miss, out var dirt, FiveRivers.Core.WorldQuery.All, QueryTriggerInteraction.Ignore))
                effects.Spawn(EffectKind.ImpactDirt, dirt.point, Quaternion.LookRotation(dirt.normal));
            ShotMissedNearPlayer?.Invoke(miss);
        }

        // A round at the men in the trench: it strikes the earth or the sandbags near one of them. The named men are never
        // hurt (they flinch). A nearer unnamed rifleman (AllyRiflemen) may be: that round is his.
        void ShotAtAllies(EnemyAgent e, Vector3 muzzle)
        {
            var ally = NearestAlly(e.transform.position);
            float allySqr = ally != null ? (ally.transform.position - e.transform.position).sqrMagnitude : float.MaxValue;
            if (riflemen != null && riflemen.EnemyRound(e.transform.position, muzzle, allySqr)) return;
            if (ally == null || Random.value > 0.6f) return;
            if (Random.value < 0.15f) ally.Flinch();
            var near = ally.transform.position + new Vector3(Random.Range(-2.5f, 2.5f), Random.Range(0.1f, 0.9f), Random.Range(0.4f, 2.2f));
            // not into the player's face: a round landing right beside him would read as fire at him
            if ((near - PlayerEye).sqrMagnitude < 9f) return;
            if (Physics.Linecast(muzzle, near, out var dirt, FiveRivers.Core.WorldQuery.All, QueryTriggerInteraction.Ignore)
                && dirt.collider.GetComponentInParent<AllyCombatant>() == null && dirt.collider.GetComponentInParent<PlayerHealth>() == null)
                effects.Spawn(EffectKind.ImpactDirt, dirt.point, Quaternion.LookRotation(dirt.normal));
        }

        // Called by AllyCombatant as one of its rounds goes at the target. The squad's fire thins the assault, but
        // only down to the player's share, and never a man who is firing at the player (those are the player's).
        // No score, no sound of its own: he just goes down like any other.
        public void AllyShotAt(EnemyAgent target) => AllyRound(target, config.allyKillChance, PlayerEye);

        // A round from one of the unnamed riflemen (AllyRiflemen): the same rules (the player's share stays), its own chance.
        public void RiflemanShotAt(EnemyAgent target, Vector3 from) => AllyRound(target, AllyRiflemen.KillChance, from);

        void AllyRound(EnemyAgent target, float chance, Vector3 from)
        {
            if (target == null || CutsceneRig.Running > 0) return;
            int living = 0;
            foreach (var e in alive) if (e != null && e.Alive && !e.Retreating) living++;
            if (!EnemyDensity.AllyMayKill(rule, living, false) || Random.value >= chance) return;
            // The man he aimed at, unless that one is the player's. Then the round is taken to have found another
            // man who is up and in the open (coming forward, or risen to fire): from the trench the two cannot be
            // told apart, and the squad's fire still thins the assault at the rate the numbers ask for.
            var victim = target.Alive && !target.Retreating && EnemyDensity.AllyMayKill(rule, living, aim.Holds(target)) ? target : Exposed();
            if (victim != null)
            {
                victim.Kill(-1, from); // the squad fires from the friendly line beside the player
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                DebugAllyKills++;
#endif
            }
        }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public static int DebugAllyKills; // review tools: how many of the fallen the squad's fire took (2026-11-24)
#endif

        EnemyAgent Exposed()
        {
            EnemyAgent standing = null;
            int seen = 0;
            foreach (var e in alive)
            {
                if (e == null || !e.Alive || e.Retreating || aim.Holds(e)) continue;
                // one of those coming forward, picked evenly; failing that, one who has stood up to fire
                if (e.Advancing) { if (Random.Range(0, ++seen) == 0) standing = e; }
                else if (seen == 0 && e.Standing && standing == null) standing = e;
            }
            return standing;
        }

        void RetreatAll()
        {
            plan?.StopSpawning();
            foreach (var e in alive.ToArray())
            {
                if (!e.Alive) continue;
                var p = points.retreatPoints.OrderBy(r => Vector3.Distance(r.position, e.transform.position)).First();
                Release(e.Cover);
                e.Retreat(p);
            }
        }

        // ---- the fallen ----
        public void KeepBody(EnemyAgent e)
        {
            fallen.Add(e);
        }

        void TendFallen()
        {
            if (Time.time < nextBodyCheck) return;
            nextBodyCheck = Time.time + 0.5f;
            for (int i = fallen.Count - 1; i >= 0; i--)
            {
                var e = fallen[i];
                if (e == null) { fallen.RemoveAt(i); continue; }
                if (!e.Settled && Time.time - e.FellAt >= config.bodySettleAfter) e.Settle();
            }
            // over the limit: the furthest one out of view goes first; one in view only if it is far away
            int guard = 4;
            while (fallen.Count > config.maxBodies && guard-- > 0)
            {
                fallenAt.Clear();
                foreach (var e in fallen) fallenAt.Add(e.transform.position);
                if (view != null) GeometryUtility.CalculateFrustumPlanes(view, frustum);
                var eye = view != null ? view.transform.position : PlayerEye;
                int pick = FallenKeeper.PickToRemove(fallenAt, InView, eye, config.bodyCullDistance);
                if (pick < 0) break;
                fallen[pick].Remove();
                fallen.RemoveAt(pick);
            }
        }

        bool InView(int i) => view != null && GeometryUtility.TestPlanesAABB(frustum, new Bounds(fallenAt[i] + Vector3.up * 0.4f, new Vector3(2.4f, 1.2f, 2.4f)));

        void ClearFallenSince(float time)
        {
            for (int i = fallen.Count - 1; i >= 0; i--)
            {
                var e = fallen[i];
                if (e == null) { fallen.RemoveAt(i); continue; }
                if (e.FellAt < time) continue;
                e.Remove();
                fallen.RemoveAt(i);
            }
        }

        // 살아 있는 적만 치운다 (쓰러진 몸은 남는다)
        void ClearLiving()
        {
            plan = null;
            scoutsActive = false;
            foreach (var e in alive.ToArray())
                if (e != null) { e.Gone -= OnGone; e.gameObject.SetActive(false); Destroy(e.gameObject); }
            alive.Clear();
            usedCovers.Clear();
            aim.Clear();
            HoldFire = false;
        }

        // 새 회차: 적 · 쓰러진 몸 · 떨어진 소총까지 전부
        public void ClearAll()
        {
            ClearLiving();
            fallen.Clear();
            openSpots.Clear();
            for (int i = transform.childCount - 1; i >= 0; i--) Destroy(transform.GetChild(i).gameObject);
        }

        public string DebugTitle => "적";

        public void DrawDebug()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            GUILayout.Label($"활동 {alive.Count(e => e.Alive)} (상한 {rule.maxActive}) · 플레이어 겨눔 {aim.Count} · 남은 출현 {(plan != null ? plan.Remaining : 0)} · 쓰러진 몸 {fallen.Count} · 조명 {flares.Illumination:0.00}");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("적 전부 쓰러뜨리기"))
                foreach (var e in alive.ToArray()) if (e != null && e.Alive) e.TakeDamage(9999f, e.transform.position);
            if (GUILayout.Button("조명탄 발사")) flares.Launch();
            GUILayout.EndHorizontal();
#endif
        }
    }
}
