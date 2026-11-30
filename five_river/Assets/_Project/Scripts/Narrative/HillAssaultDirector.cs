using System.Collections.Generic;
using FiveRivers.Combat;
using FiveRivers.Core;
using FiveRivers.Data;
using FiveRivers.UI;
using UnityEngine;
using UnityEngine.AI;

namespace FiveRivers.Narrative
{
    // Expanded order (2026-11-09): after the tank, Park Yong-pal leads the ridge assault along the right trench
    // opening and the authored east-slope covers; the surviving riflemen follow (HillAllies). Reporting the crest
    // starts the dawn: the squad holds the summit, the new student soldier Yun Tae-seok climbs up to the player,
    // and after his greeting Park gives him Man-su's place before the names and letters.
    public sealed class HillAssaultDirector : MonoBehaviour
    {
        enum Stage { Exit, LowerSlope, UpperSlope, Ridge, Summit, Hold }

        // 정상 역습 (2026-11-30 전체판 30분 확장): 정상에 닿으면 능선 양 끝(동 · 서 적 출발점)에서 적이 둘씩 올라온다.
        // 다 쓰러뜨리거나 HoldMax 초가 지나면(아군과 버틴 것) 새벽으로. 새로 쓴 대사 · 사건: 기획(D) · 고증 확인 필요.
        // 2026-11-30 (사용자 지시 "긴장감을 끝까지 유지할수있게", 기획 검토 문제 3): 전차(정점) 뒤 전투가 두 번 더 이어져 늘어졌고,
        // 역습에서 쓰러지면 참호 출구부터 다시 올랐다. 역습을 줄이고(8명 · 100초 → 6명 · 70초), 정상에 닿은 뒤 쓰러지면 정상에서
        // 역습만 다시 한다(holdStand — 체크포인트는 그대로 HillAssault, 실패 횟수도 같이 센다).
        public static int HoldTotal = 6;
        public static float HoldFirstDelay = 4f, HoldInterval = 7f, HoldMax = 70f;
        int holdLeft; float nextHoldSpawn, holdUntil; bool holdSpawnedAny;
        bool summitReached; Vector3 holdStand; Quaternion holdFacing; bool summitRetryPending;

        void BeginHold()
        {
            if (!summitReached)
            {
                summitReached = true;
                holdStand = player.transform.position;
                holdFacing = Quaternion.Euler(0f, player.transform.eulerAngles.y, 0f);
            }
            stage = Stage.Hold;
            defenders.Clear();
            pendingDefenders.Clear();
            holdLeft = HoldTotal;
            holdSpawnedAny = false;
            nextHoldSpawn = Time.time + HoldFirstDelay;
            holdUntil = Time.time + HoldMax;
            subtitles.Say(copy.parkCounterattack);
        }

        void TickHold(DemoFlow flow)
        {
            var crest = SummitRock();
            if (holdLeft > 0 && Time.time >= nextHoldSpawn)
            {
                nextHoldSpawn = Time.time + HoldInterval;
                // west and east ends of the crest line (the authored enemy starts furthest from the summit on each side)
                var west = points.enemySpawns[0].position;
                var east = points.enemySpawns[points.enemySpawns.Length - 1].position;
                foreach (var from in new[] { west, east })
                {
                    if (holdLeft <= 0) break;
                    var e = enemies.SpawnCounterattacker(from, crest);
                    if (e == null) continue;
                    defenders.Add(e);
                    holdLeft--;
                    holdSpawnedAny = true;
                }
            }
            int alive = 0;
            foreach (var d in defenders)
                if (d != null && d.Alive) alive++;
            int remaining = alive + holdLeft;
            if ((holdSpawnedAny && remaining == 0) || Time.time >= holdUntil)
            {
                subtitles.Say(copy.parkHoldDone);
                flow.ReportGoalMet(FlowSection.HillAssault);
                return;
            }
            string cueText = string.Format(copy.hillHoldCount, copy.hillHold, remaining);
            ShowGuide(cueText, cueText, crest);
        }
        enum Arrival { Waiting, Climbing, Talking, Closing }

        // Tae-seok appears out of view on the slope below the crest and walks the last stretch up.
        // WalkClipSpeed: ground speed of the students' walk at rate 1 (A_ROK_Walk_Tired_v2, AOC_ROK_Student: 1.0 m/s; was 1.3
        // for the old clip, 2026-11-24). ClimbSpeed 1.8 -> 1.4: at 1.8x the tired walk turned into short quick shuffling steps
        // 2026-12-01: 학도병 지친 걷기를 다시 만들어 디딘 발이 0.68 m/s(DawnDirector.StudentWalkClipSpeed) — 오르는 속도도 1.4 → 1.0 (재생 약 1.47배)
        const float ClimbStartDistance = 18f, ClimbSpeed = 1.0f, MeetDistance = 3.2f, StandOff = 2.6f;
        static float WalkClipSpeed => DawnDirector.StudentWalkClipSpeed;
        // The crest is captured by reaching the highest boulder on the hill top (the player cannot stand on it).
        const float GreetTurn = 2f, GreetTurnSpeed = 160f, FaceHeight = 1.5f;
        float greetUntil;
        const float SummitReach = 3.5f, SummitRockSearch = 40f;
        static readonly int SpeedId = Animator.StringToHash("Speed");

        FlowDirector director;
        DawnDirector dawn;
        LevelPoints points;
        PlayerController player;
        EnemyDirector enemies;
        ObjectiveDisplay objective;
        SubtitleDisplay subtitles;
        Camera view;
        GameText copy;
        Stage stage;
        // 0 at the trench exit, 1 at the summit boulder; DawnDirector lets the sky lighten only this far
        public float ClimbProgress => started ? Mathf.Clamp01((float)stage / (float)Stage.Summit) : 0f;
        bool started;
        readonly List<Transform> pendingDefenders = new List<Transform>();
        float nextSpawnAttempt;
        readonly List<EnemyAgent> defenders = new List<EnemyAgent>();
        readonly Plane[] planes = new Plane[6];
        HillAllies alliesInstance; // created on demand: field initialisers do not run on every play-mode entry path
        HillAllies allies => alliesInstance ??= new HillAllies();

        Arrival arrival;
        bool arrivalStarted;
        Transform climber;
        Animator climberAnimator;
        // the river beat at the end (2026-11-25): how long the view is drawn to the river, how fast, how long it stays after
        public static float RiverLookSeconds = 3.2f, RiverTurnSpeed = 38f, RiverHoldAfter = 2.4f;
        Vector3 river; float riverLookUntil; bool riverCrossSaid;
        Transform riverPoint;

        // where the Nakdong shows (the scene's RiverLookPoint); if the river was not laid, down the valley to the south-west
        Vector3 RiverPoint()
        {
            if (riverPoint == null) { var go = GameObject.Find("RiverLookPoint"); if (go != null) riverPoint = go.transform; }
            return riverPoint != null ? riverPoint.position : player.transform.position + Quaternion.Euler(0f, -145f, 0f) * Vector3.forward * 300f;
        }
        bool climberWalking;
        readonly List<Vector3> climbPath = new List<Vector3>();
        int climbCorner;
        float nextClimbPath;
        float nextLineAt;
        NavMeshPath navPathInstance;
        NavMeshPath navPath => navPathInstance ??= new NavMeshPath();
        Vector3? summitRock;

        public void Configure(FlowDirector flow, DawnDirector arrivalDirector, LevelPoints level, Camera camera)
        {
            director = flow;
            dawn = arrivalDirector;
            copy = FindFirstObjectByType<NarrativeDirector>().Text;
            points = level;
            view = camera;
            player = FindFirstObjectByType<PlayerController>();
            enemies = FindFirstObjectByType<EnemyDirector>();
            objective = FindFirstObjectByType<ObjectiveDisplay>();
            subtitles = FindFirstObjectByType<SubtitleDisplay>();
        }

        void Start()
        {
            director.Flow.RetryRequested += OnRetry;
            director.Flow.SectionChanged += OnSectionChanged;
        }

        void OnDestroy()
        {
            if (director == null || director.Flow == null) return;
            director.Flow.RetryRequested -= OnRetry;
            director.Flow.SectionChanged -= OnSectionChanged;
        }

        void OnSectionChanged(FlowTransition change)
        {
            // The captured crest stays manned through the dawn; everything is sent home when the episode closes.
            if (change.From == FlowSection.HillAssault && change.To == FlowSection.Dawn)
            {
                ResetArrival();
                return;
            }
            if (change.From == FlowSection.HillAssault || change.To == FlowSection.HillAssault
                || change.From == FlowSection.Dawn || change.To == FlowSection.Dawn)
                ResetAssault();
        }

        void OnRetry(FlowCheckpoint checkpoint)
        {
            if (checkpoint != FlowCheckpoint.HillAssault) return;
            if (summitReached)
            {
                // 정상 역습에서 쓰러졌다: 고지는 이미 올랐다. 다음 프레임(다른 감독이 플레이어를 전차 자리로 옮긴 뒤)에 정상으로 되돌린다.
                defenders.Clear();
                summitRetryPending = true;
                return;
            }
            ResetAssault();
        }

        void ApplySummitRetry()
        {
            summitRetryPending = false;
            var at = new GameObject("SummitRetry").transform;
            at.SetPositionAndRotation(holdStand, holdFacing);
            player.Teleport(at);
            Destroy(at.gameObject);
            player.SetHillExit(null);
            var weapons = player.GetComponent<WeaponHolder>();
            if (weapons != null) weapons.ReturnToRifle();
            BeginHold();
        }

        void ResetAssault()
        {
            started = false;
            summitReached = false;
            summitRetryPending = false;
            if (markerOwned) { ObjectiveMarker.Clear(); markerOwned = false; }
            pendingDefenders.Clear();
            nextSpawnAttempt = 0f;
            stage = Stage.Exit;
            defenders.Clear(); // EnemyDirector owns actual agent cleanup on retry/exit.
            allies.End();
            player.SetHillExit(null);
            ResetArrival();
        }

        void ResetArrival()
        {
            arrival = Arrival.Waiting;
            climbWaitSince = -1f;
            arrivalStarted = false;
            climber = null; // DawnDirector owns and destroys the body
            climberAnimator = null;
            climberWalking = false;
            climbPath.Clear();
            climbCorner = 0;
            nextClimbPath = 0f;
            nextLineAt = 0f;
        }

        void Update()
        {
            var flow = director.Flow;
            if (!flow.IsExpanded || flow.Paused) return;
            // 2026-11-28 (사용자 지시 "객관적으로 바위에 위치 안내 해주는 것"): 이 연출 구간이 아니면 화면 마커를 내린다.
            if (flow.Section != FlowSection.HillAssault && flow.Section != FlowSection.Dawn)
            {
                if (markerOwned) { ObjectiveMarker.Clear(); markerOwned = false; }
            }
            if (flow.Section == FlowSection.Dawn)
            {
                UpdateArrival(flow);
                return;
            }
            if (flow.Section != FlowSection.HillAssault) return;
            if (summitRetryPending) { ApplySummitRetry(); return; }
            if (!started)
            {
                started = true;
                allies.Begin(ExitPoint);
                player.SetHillExit(ExitPoint.x);
                subtitles.Say(copy.parkDeparts);
            }

            if (pendingDefenders.Count > 0 && Time.time >= nextSpawnAttempt)
            {
                nextSpawnAttempt = Time.time + 1f;
                for (int i = pendingDefenders.Count - 1; i >= 0; i--)
                {
                    var defender = enemies.SpawnDefender(pendingDefenders[i]);
                    if (defender == null) continue;
                    defenders.Add(defender);
                    pendingDefenders.RemoveAt(i);
                }
            }
            var goal = StageGoal();
            allies.Tick(player.transform.position, goal - player.transform.position);
            int remaining = pendingDefenders.Count;
            foreach (var defender in defenders)
                if (defender != null && defender.Alive) remaining++;
            string target = StageName();
            string cueText = remaining > 0 ? string.Format(copy.hillDefenderCount, target, remaining) : target;
            if (stage == Stage.Summit)
            {
                // Reaching the top boulder captures the crest and brings the dawn; a last defender does not block it.
                // 2026-11-30 (전체판 30분 확장): 일반판은 새벽 전에 정상 역습을 한 번 막는다. 시연판은 그대로 새벽.
                if (Distance(goal) <= SummitReach)
                {
                    if (HoldTotal <= 0) flow.ReportGoalMet(FlowSection.HillAssault);
                    else BeginHold();
                }
                else ShowGuide(cueText, Guide(cueText, goal), goal);
                return;
            }
            if (stage == Stage.Hold)
            {
                TickHold(flow);
                return;
            }
            if (remaining != 0 || Distance(goal) > (stage == Stage.Exit ? 4f : 5.5f))
            {
                ShowGuide(cueText, Guide(cueText, goal), goal);
                return;
            }
            stage++;
            defenders.Clear();
            switch (stage)
            {
                case Stage.LowerSlope:
                    Spawn(points.assaultCovers[8]);
                    subtitles.Say(copy.parkLower);
                    break;
                case Stage.UpperSlope:
                    Spawn(points.assaultCovers[2]);
                    Spawn(points.assaultCovers[1]);
                    subtitles.Say(copy.parkUpper);
                    break;
                case Stage.Ridge:
                    Spawn(points.assaultCovers[9]);
                    subtitles.Say(copy.parkRidge);
                    break;
                case Stage.Summit:
                    Spawn(points.enemySpawns[2]);
                    subtitles.Say(copy.parkSummit);
                    break;
            }
        }

        // Dawn on the crest: hold the squad, bring Tae-seok up the slope, greet him; then Park shows them the Nakdong far
        // off down the valley and says they will cross it the other way one day (2026-11-25), which ends the episode.
        void UpdateArrival(DemoFlow flow)
        {
            if (!arrivalStarted)
            {
                arrivalStarted = true;
                allies.Hold(player.transform.position);
            }
            allies.Settle();
            if (CutsceneRig.Running > 0) return; // the summit dawn sequence plays first
            switch (arrival)
            {
                case Arrival.Waiting:
                    if (!TrySpawnClimber())
                    {
                        ShowGuide(copy.watchTruck, copy.watchTruck);
                        return;
                    }
                    arrival = Arrival.Climbing;
                    break;
                case Arrival.Climbing:
                    if (climber == null) { arrival = Arrival.Waiting; return; }
                    TickClimber();
                    bool near = Distance(climber.position) <= MeetDistance;
                    string key = near ? copy.meetTaeSeok : copy.findTaeSeok;
                    ShowGuide(key, near ? key : Guide(key, climber.position), climber.position);
                    if (near && player.Gate.CanAct && player.Controls.Resupply.WasPressedThisFrame())
                    {
                        StopClimber();
                        objective.Hide();
                        if (markerOwned) { ObjectiveMarker.Clear(); markerOwned = false; }
                        lastGuideKey = lastGuideText = null;
                        subtitles.Say(copy.taeSeokMeets);
                        nextLineAt = Time.time + copy.taeSeokMeets.duration + .3f;
                        greetUntil = Time.time + GreetTurn;
                        arrival = Arrival.Talking;
                    }
                    break;
                case Arrival.Talking:
                    FaceClimberToPlayer();
                    // he stands lower on the slope: bring his face into frame as the greeting starts, then leave the view alone
                    if (Time.time < greetUntil && climber != null)
                        player.LookToward(climber.position + Vector3.up * FaceHeight, GreetTurnSpeed * Time.deltaTime);
                    if (Time.time < nextLineAt) return;
                    // 2026-11-25 (사용자 지시 "마지막에 능선에서 만수자리에 엎드리라고 이야기하는건 모습도 이상하고 이해도 되지않으니까
                    // 지우고 다음장을 암시하는 장면 하나 넣어주고", 사용자 선택 "강을 내려다봄"): no more "만수 자리다. 거기 엎드려라"
                    // and Tae-seok going down on one knee on the open crest. Park points out the Nakdong far down the valley
                    // (RiverHint20261125); everyone turns to it; the second line says they will cross it the other way.
                    subtitles.Say(copy.parkRiverSeen);
                    river = RiverPoint();
                    AllySignals.Signal(AllySignals.Park, ArmSignalKind.Direction, river);   // 2026-11-29 (사용자 지시 "손짓 애니메이션도 만들어서 넣어"): 박용팔이 "저 강"을 말하며 낙동강 쪽을 가리킨다
                    riverLookUntil = Time.time + RiverLookSeconds;
                    allies.Hold(river);   // the squad turns from the newcomer to the river
                    nextLineAt = Time.time + copy.parkRiverSeen.duration + .4f;
                    riverCrossSaid = false;
                    arrival = Arrival.Closing;
                    break;
                case Arrival.Closing:
                    // Tae-seok turns to look where Park looks; the player's view is drawn round to it for a moment, then left free
                    if (climber != null)
                    {
                        var toRiver = river - climber.position; toRiver.y = 0f;
                        if (toRiver.sqrMagnitude > .01f) climber.rotation = Quaternion.RotateTowards(climber.rotation, Quaternion.LookRotation(toRiver), 90f * Time.deltaTime);
                    }
                    if (Time.time < riverLookUntil) player.LookToward(river + Vector3.up * 6f, RiverTurnSpeed * Time.deltaTime);
                    if (Time.time < nextLineAt) break;
                    if (!riverCrossSaid)
                    {
                        subtitles.Say(copy.parkRiverCross);
                        nextLineAt = Time.time + copy.parkRiverCross.duration + RiverHoldAfter;
                        riverCrossSaid = true;
                    }
                    else flow.ReportGoalMet(FlowSection.Dawn);
                    break;
            }
        }

        // Pick a NavMesh spot on the slope below the crest that the player cannot see right now.
        bool TrySpawnClimber()
        {
            var crest = player.transform.position;
            var downhill = points.assaultCovers[9].position - crest; // the way the assault came up
            downhill.y = 0f;
            if (downhill.sqrMagnitude < .01f) downhill = -player.transform.forward;
            downhill.Normalize();
            GeometryUtility.CalculateFrustumPlanes(view, planes);
            // 2026-11-25: he must come up the slope inside the map. Fanned out to the side he came up along the crest by
            // the map's north edge, and when the player turned to greet him the land round the map stood behind him (the
            // seam between the terrain and the backdrop). Spots near the terrain's edge are left out; if every spot left is
            // in view for a while, the one furthest from the middle of the view is taken.
            var terrain = Terrain.activeTerrain;
            bool Inside(Vector3 p)
            {
                if (terrain == null) return true;
                var tp = terrain.transform.position; var ts = terrain.terrainData.size;
                return p.x > tp.x + ClimbEdgeMargin && p.x < tp.x + ts.x - ClimbEdgeMargin && p.z > tp.z + ClimbEdgeMargin && p.z < tp.z + ts.z - ClimbEdgeMargin;
            }
            if (climbWaitSince < 0f) climbWaitSince = Time.time;
            bool anyway = Time.time - climbWaitSince > ClimbWaitMax;
            float bestScore = float.MaxValue; NavMeshHit best = default; bool haveBest = false;
            for (int i = 0; i < 7; i++)
            {
                // Straight down the slope first, then fanning out to either side (not past 90 degrees).
                float yaw = (i % 2 == 0 ? 1 : -1) * ((i + 1) / 2) * 30f;
                var candidate = crest + Quaternion.Euler(0f, yaw, 0f) * downhill * ClimbStartDistance;
                if (!NavMesh.SamplePosition(candidate, out var hit, 6f, NavMesh.AllAreas) || (!Inside(hit.position) && Time.time - climbWaitSince < ClimbWaitMax * 2f)) continue;   // (never stalls: after 8 s the edge is allowed)
                // Generous box: a spawn just past the screen edge would still read as popping in.
                var body = new Bounds(hit.position + Vector3.up, new Vector3(5f, 5f, 5f));
                if (GeometryUtility.TestPlanesAABB(planes, body))
                {
                    var toHit = hit.position - view.transform.position;
                    float score = Vector3.Dot(view.transform.forward, toHit.normalized);   // smaller: nearer the edge of the view
                    if (score < bestScore) { bestScore = score; best = hit; haveBest = true; }
                    if (!anyway || i < 6) continue;
                }
                else { best = hit; haveBest = true; bestScore = float.MinValue; }
                break;
            }
            if (haveBest && (bestScore == float.MinValue || anyway))
            {
                var hit = best;
                climbWaitSince = -1f;
                var facing = crest - hit.position;
                facing.y = 0f;
                climber = dawn.SpawnClimber(hit.position, facing.sqrMagnitude > .01f ? Quaternion.LookRotation(facing) : Quaternion.identity);
                if (climber == null) return false;
                climberAnimator = climber.GetComponentInChildren<Animator>();
                if (climberAnimator != null)
                {
                    var placement = climberAnimator.GetComponent<AlliedTerrainFootPlacement>();
                    if (placement == null) placement = climberAnimator.gameObject.AddComponent<AlliedTerrainFootPlacement>();
                    placement.ConfigureClimber(climber);
                }
                nextClimbPath = 0f;
                return true;
            }
            return false;
        }
        const float ClimbEdgeMargin = 10f, ClimbWaitMax = 4f;
        float climbWaitSince = -1f;

        void TickClimber()
        {
            if (Distance(climber.position) <= StandOff)
            {
                StopClimber();
                FaceClimberToPlayer();
                return;
            }
            if (Time.time >= nextClimbPath)
            {
                nextClimbPath = Time.time + 1f;
                climbPath.Clear();
                climbCorner = 1;
                if (NavMesh.SamplePosition(player.transform.position, out var goal, 3f, NavMesh.AllAreas)
                    && NavMesh.CalculatePath(climber.position, goal.position, NavMesh.AllAreas, navPath)
                    && navPath.status != NavMeshPathStatus.PathInvalid)
                    climbPath.AddRange(navPath.corners);
            }
            if (climbCorner >= climbPath.Count)
            {
                StopClimber();
                FaceClimberToPlayer();
                return;
            }
            var next = climbPath[climbCorner];
            var flat = next - climber.position;
            flat.y = 0f;
            if (flat.sqrMagnitude < .04f)
            {
                climbCorner++;
                return;
            }
            climber.rotation = Quaternion.RotateTowards(climber.rotation, Quaternion.LookRotation(flat), 240f * Time.deltaTime);
            var position = Vector3.MoveTowards(climber.position, next, ClimbSpeed * Time.deltaTime);
            var terrain = Terrain.activeTerrain;
            if (terrain != null) position.y = terrain.SampleHeight(position) + terrain.transform.position.y + .008f;
            climber.position = position;
            if (!climberWalking && climberAnimator != null)
            {
                climberAnimator.speed = ClimbSpeed / WalkClipSpeed; // feet keep pace with the ground speed
                climberAnimator.SetFloat(SpeedId, ClimbSpeed);
                climberAnimator.CrossFadeInFixedTime("Walk_Tired", .15f);
            }
            climberWalking = true;
        }

        void StopClimber()
        {
            if (!climberWalking) return;
            climberWalking = false;
            if (climberAnimator == null) return;
            climberAnimator.speed = 1f;
            climberAnimator.SetFloat(SpeedId, 0f);
            climberAnimator.CrossFadeInFixedTime("Idle_Stand", .25f);
        }

        void FaceClimberToPlayer()
        {
            if (climber == null) return;
            var toPlayer = player.transform.position - climber.position;
            toPlayer.y = 0f;
            if (toPlayer.sqrMagnitude > .01f)
                climber.rotation = Quaternion.RotateTowards(climber.rotation, Quaternion.LookRotation(toPlayer), 180f * Time.deltaTime);
        }

        Vector3 ExitPoint => points.moundTop.position + new Vector3(6f, 0f, 8f);

        Vector3 StageGoal()
        {
            switch (stage)
            {
                case Stage.Exit: return ExitPoint;
                case Stage.LowerSlope: return points.assaultCovers[8].position;
                case Stage.UpperSlope: return points.assaultCovers[2].position;
                case Stage.Ridge: return points.assaultCovers[9].position;
                default: return SummitRock();
            }
        }

        // The highest boulder within reach of the authored summit point, found once per scene.
        Vector3 SummitRock()
        {
            if (summitRock.HasValue) return summitRock.Value;
            var anchor = points.enemySpawns[2].position;
            Vector3 best = anchor;
            float bestHeight = float.NegativeInfinity;
            foreach (var rock in FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                var parent = rock.transform.parent;
                if (parent == null || !parent.name.StartsWith("Granite_Boulder")) continue;
                var centre = rock.bounds.center;
                if (new Vector2(centre.x - anchor.x, centre.z - anchor.z).magnitude > SummitRockSearch) continue;
                if (centre.y > bestHeight) { bestHeight = centre.y; best = centre; }
            }
            summitRock = best;
            return best;
        }

        string StageName()
        {
            switch (stage)
            {
                case Stage.Exit: return copy.hillExit;
                case Stage.LowerSlope: return copy.hillLower;
                case Stage.UpperSlope: return copy.hillUpper;
                case Stage.Ridge: return copy.hillRidge;
                default: return copy.hillSummit;
            }
        }

        void Spawn(Transform cover)
        {
            var defender = enemies.SpawnDefender(cover);
            if (defender == null)
                pendingDefenders.Add(cover);
            else defenders.Add(defender);
            // 2026-11-18 (general run): the ridge is held by more than one man a cover; the others kneel in the open
            // beside it. The squad's fire brings these down (EnemyDirector.AllyShotAt), the last one is the player's.
            for (int i = 0; i < enemies.HillExtraDefenders; i++)
            {
                var extra = enemies.SpawnDefenderBeside(cover);
                if (extra != null) defenders.Add(extra);
            }
        }


        float Distance(Vector3 target)
        {
            var delta = target - player.transform.position;
            return new Vector2(delta.x, delta.z).magnitude;
        }

        // The objective sound and entrance play only when the objective itself changes; live direction
        // and distance updates replace the text silently.
        string lastGuideKey, lastGuideText;
        bool markerOwned; // 이 연출이 화면 마커를 켜 두었는가 (다른 연출의 마커를 끄지 않기 위해)
        void ShowGuide(string key, string text, Vector3? markerPoint = null)
        {
            // 2026-11-28 (사용자 지시 "객관적으로 바위에 위치 안내 해주는 것"): 안내 문구와 같은 목표 위치를 화면에도 표시
            if (markerPoint.HasValue) { ObjectiveMarker.Set(markerPoint.Value); markerOwned = true; }
            else if (markerOwned) { ObjectiveMarker.Clear(); markerOwned = false; }
            if (key != lastGuideKey || objective.Current != lastGuideText) objective.Show(text, true);
            else objective.UpdateText(text, true);
            lastGuideKey = key;
            lastGuideText = text;
        }

        string Guide(string text, Vector3 target)
        {
            var delta = target - player.transform.position;
            delta.y = 0f;
            float angle = Vector3.SignedAngle(player.transform.forward, delta, Vector3.up);
            string heading = Mathf.Abs(angle) < 25f ? copy.hillAhead : Mathf.Abs(angle) > 150f ? copy.hillBehind : angle > 0 ? copy.hillRight : copy.hillLeft;
            // Five-metre bands keep the existing objective entrance animation readable while walking.
            int metres = Mathf.Max(5, Mathf.RoundToInt(delta.magnitude / 5f) * 5);
            return string.Format(copy.hillNavigation, text, heading, metres);
        }
    }
}
