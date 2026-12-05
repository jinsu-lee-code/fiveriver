using System.Collections;
using FiveRivers.Combat;
using FiveRivers.Core;
using FiveRivers.UI;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace FiveRivers.Narrative
{
    public sealed partial class NarrativeDirector
    {
        [SerializeField] AnimationClip mansuFall;
        [SerializeField] float mansuTalkDistance = 3.3f;
        [SerializeField] float mansuLossAt = 30f;

        AllyCombatant mansu;
        EnemyDirector westEnemies;
        Coroutine westBeat;
        PlayableGraph fallGraph;
        Transform mansuRifle;
        Transform rifleParent;
        Vector3 rifleLocalPosition;
        Quaternion rifleLocalRotation;
        Vector3 rifleLocalScale;
        bool mansuLostThisRun;
        LyingBodyRest mansuRest;
        FallenPose mansuPose;
        // Where the fall clip is joined. It stands upright until 0.7 s; joined there (as it was until 2026-11-13) the
        // kneeling man sprang to his feet in a fifth of a second and only then went down. Joined where the clip has
        // already buckled at the knees, he sags from his kneel and falls back.
        const float MansuFallStart = 1.55f, MansuFallBlend = 0.32f;
        // Hit on his feet (nobody in his sights at that moment, so he was not kneeling): joined that late, the clip had
        // 0.45 s left and he went from upright to flat on his back in six frames, like a plank (seen frame by frame,
        // 2026-11-17). Standing, the clip is joined where its body first gives way (0.27 s of 1.5 s), so the whole
        // fall plays: thrown back, sagging at the knees, down. Standing = hips above this share of his standing height.
        const float MansuFallStartStanding = 0.27f, MansuFallBlendStanding = 0.2f, MansuStandingHips = 0.62f;
        Vector3 blanketOriginalPosition;
        Quaternion blanketOriginalRotation;

        void OnWestSectionChanged(FlowTransition transition)
        {
            StopWestBeat();
            StopRegroupCalls();
            // 2026-11-28: a regroup ended by its time cap (90 -> 60 s) stopped his talk mid-line and his head stayed turned
            // to the player through the western assault
            if (mansu != null) mansu.TalkTo(null);
            ParkToPost(); // before his own section handler or the hill assault reads where he stands
            if (transition.To == FlowSection.Title || transition.To == FlowSection.Tutorial)
            {
                RestoreMansu();
                return;
            }
            if (!director.Flow.IsExpanded) return;

            switch (transition.To)
            {
                case FlowSection.Regroup:
                    ResolveWestActors();
                    EnsureLetter();
                    resupplied = false;
                    mansuSpeaking = false;
                    objective.Show(text.objectiveRegroupSupply);
                    // 2026-11-29 (사용자 지시 "스토리가 있는지 안 느껴지는 부분을 고쳐놓기"): the main assault used to end
                    // without a word in the general run (the "they are pulling back" line is the exhibit run's silence).
                    // One line of narration for the turn of the night, then the squad leader.
                    subtitles.Say(text.regroupNarration);
                    subtitles.Say(text.regroupLeader);
                    westBeat = StartCoroutine(RegroupDialogue());
                    break;
                case FlowSection.WestAssault:
                    StartWestBeat();
                    break;
                case FlowSection.Silence:
                    // 2026-11-18: he used to turn into a blanket on the first frame of the silence, in plain view of a
                    // player who was looking at him. He lies as he fell until the cut to the body (CoverMansu).
                    break;
                default:
                    CoverMansu(); // the silence was left before its cut (forced on, or jumped): he is covered by then
                    break;
            }
        }

        // The blanket goes over him where he lies and the way he lies. It used to be laid where he had stood, along
        // the front wall: the body lay 0.7 m away and turned 40 degrees from it, so at the cut to the silence the dead
        // man jumped aside under his blanket (seen from above, 2026-11-17 night). The blanket's long axis is its
        // forward, the boot showing at its back end.
        void CoverWhereHeLies()
        {
            var animator = mansu.GetComponentInChildren<Animator>();
            var head = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Head) : null;
            var leftFoot = head != null ? animator.GetBoneTransform(HumanBodyBones.LeftFoot) : null;
            var rightFoot = head != null ? animator.GetBoneTransform(HumanBodyBones.RightFoot) : null;
            if (head == null || leftFoot == null || rightFoot == null)
            {
                blanketBody.transform.position = mansu.transform.position;
                return;
            }
            var feet = (leftFoot.position + rightFoot.position) * 0.5f;
            var along = Vector3.ProjectOnPlane(head.position - feet, Vector3.up);
            var middle = (head.position + feet) * 0.5f;
            middle.y = TrenchFloor(middle, mansu.transform, null) + 0.04f;
            blanketBody.transform.SetPositionAndRotation(middle,
                along.sqrMagnitude > 0.04f ? Quaternion.LookRotation(along.normalized, Vector3.up) : blanketBody.transform.rotation);
        }

        // ---- the squad leader's lines have a man saying them (2026-11-18) ----
        // "분대장" gave every order of the night and was nobody on screen. The rifleman on the player's right in the
        // trench (Ally_2) is the squad leader: when one of his lines starts and he is not in a fight (the lull, the
        // tank, the support call), he turns to the player to say it and back to the field afterwards. In a fight he
        // shouts over his rifle, as before. Presentation only.
        public const string SquadLeaderName = "Ally_2";
        AllyCombatant squadLeader;
        Coroutine leaderTurn;

        void OnSquadLeaderLine(FiveRivers.Data.GameText.Line line)
        {
            if (line.speaker != text.scoutSpotted.speaker) return;
            var section = director.Flow.Section;
            if (section != FlowSection.Silence && section != FlowSection.Tank && section != FlowSection.AllySupport
                && section != FlowSection.Regroup) return;
            if (CutsceneRig.Running > 0) return;
            if (squadLeader == null)
                foreach (var ally in FindObjectsByType<AllyCombatant>(FindObjectsSortMode.None))
                    if (ally.gameObject.name == SquadLeaderName) squadLeader = ally;
            // 2026-11-29 (사용자 지시 "손짓 애니메이션도 만들어서 넣어"): "탄부터 채워라"와 함께 손짓으로도 부른다
            if (section == FlowSection.Regroup && director.Flow.IsExpanded && regroupCalls == null
                && line.text == text.regroupLeader.text)
                regroupCalls = StartCoroutine(RegroupCalls());
            if (squadLeader == null || !squadLeader.isActiveAndEnabled || squadLeader.Engaged || squadLeader.Advancing) return;
            if (leaderTurn != null) StopCoroutine(leaderTurn);
            leaderTurn = StartCoroutine(LeaderSpeaks(Mathf.Max(1.2f, line.duration)));
        }

        // 2026-11-25 (사용자 지시 "나랑 이야기할때 고개만 돌아가게 해 몸전체를 나한테 돌리면 총구가 내쪽으로 오니까"):
        // he looks round at the player (AllyCombatant.TalkTo), his body and rifle stay on the field
        IEnumerator LeaderSpeaks(float seconds)
        {
            squadLeader.TalkTo(player.CameraPivot);
            for (float t = 0f; t < seconds; t += Time.deltaTime)
            {
                if (squadLeader.Engaged || squadLeader.Advancing) break; // the fight has him again
                yield return null;
            }
            squadLeader.TalkTo(null);
            leaderTurn = null;
        }

        void StopLeaderTurn()
        {
            if (leaderTurn == null) return;
            StopCoroutine(leaderTurn);
            leaderTurn = null;
            if (squadLeader != null) squadLeader.TalkTo(null);   // (2026-11-25: his body no longer turns, only his head)
        }

        // ---- 재정비: 글 없이도 어디로 갈지 알게 손짓으로 부른다 ----
        // 2026-11-29 (사용자 지시 "손짓 애니메이션도 만들어서 넣어" · "글이나 대사 없어도 이해가 되는 부분으로 구성해"):
        // 분대장이 "탄부터 채워라"를 말할 때 플레이어를 보고 수신호를 한다. 탄약 상자가 그의 곁(CrateBesideLeader 안)에
        // 있으면 "이리 와"(JoinMe), 떨어져 있으면 상자 쪽을 가리킨다(Direction). 플레이어가 아직 멀면(RegroupCallBeyond)
        // RegroupCallEvery초 뒤 다시 한다. 보급을 마친 뒤에는 최만수가 직접 "이리 와"를 한다. 모두 합쳐 RegroupCallsMost번까지.
        public static float RegroupCallAfter = 0.5f, RegroupCallEvery = 7f, RegroupCallBeyond = 6f, CrateBesideLeader = 5f, MansuCallBeyond = 2f;
        public static int RegroupCallsMost = 3;
        Coroutine regroupCalls;
        bool mansuSpeaking;

        IEnumerator RegroupCalls()
        {
            int calls = 0;
            float wait = RegroupCallAfter;
            while (calls < RegroupCallsMost)
            {
                for (float t = 0f; t < wait; t += Time.deltaTime) yield return null;
                if (director.Flow.Section != FlowSection.Regroup || westBeat == null || mansuSpeaking) break;
                if (mortarRunning) { yield return null; continue; }   // 탄막 · 지혈 중에는 손짓하지 않는다
                wait = 1f;   // 지금은 할 수 없거나 할 필요가 없다: 조금 뒤 다시 본다
                if (director.Flow.Paused || CutsceneRig.Running > 0 || !player.Gate.CanAct) continue;
                var pivot = player.CameraPivot;
                var from = player.transform.position;
                bool called = false;
                if (!resupplied)
                {
                    if (squadLeader == null) continue;
                    var crate = NearestCrate();
                    if (!crate.HasValue) called = calls == 0 && squadLeader.Signal(ArmSignalKind.JoinMe, pivot.position, pivot);
                    else if (calls == 0 || Vector3.Distance(from, crate.Value) > RegroupCallBeyond)
                        called = Vector3.Distance(squadLeader.transform.position, crate.Value) <= CrateBesideLeader
                            ? squadLeader.Signal(ArmSignalKind.JoinMe, pivot.position, pivot)
                            : squadLeader.Signal(ArmSignalKind.Direction, crate.Value, pivot);
                }
                else if (mansu != null && mansu.isActiveAndEnabled
                    && Vector3.Distance(from, mansu.transform.position) > mansuTalkDistance + MansuCallBeyond)
                    called = mansu.Signal(ArmSignalKind.JoinMe, pivot.position, pivot);
                if (called) { calls++; wait = RegroupCallEvery; }
            }
            regroupCalls = null;
        }

        void StopRegroupCalls()
        {
            if (regroupCalls == null) return;
            StopCoroutine(regroupCalls);
            regroupCalls = null;
        }

        // ---- 서쪽 공세: "서쪽이다" 하고 외치는 박용팔이 그쪽을 가리킨다 ----
        // 2026-11-29 (같은 지시): 적이 나오는 서쪽 끝(EnemyDirector.BeginWest와 같은 곳: x가 가장 작은 적 출발점)을
        // 방향 수신호로 가리킨다. 박용팔이 못 하면 플레이어 가까이, 시야 앞의 아군이 한다.
        public static float WestPointAfter = 0.7f, SignalNearPlayer = 14f;
        Coroutine westPoint;

        IEnumerator PointWest()
        {
            for (float t = 0f; t < WestPointAfter; t += Time.deltaTime) yield return null;
            westPoint = null;
            if (director.Flow.Section != FlowSection.WestAssault || director.Flow.Paused || CutsceneRig.Running > 0) yield break;
            if (points == null || points.enemySpawns == null) yield break;
            Transform west = null;
            foreach (var spawn in points.enemySpawns)
                if (spawn != null && (west == null || spawn.position.x < west.position.x)) west = spawn;
            if (west == null) yield break;
            if (!AllySignals.Signal(AllySignals.Park, ArmSignalKind.Direction, west.position))
                AllySignals.SignalNearest(player.transform.position, SignalNearPlayer, ArmSignalKind.Direction, west.position, null, player.CameraPivot);
        }

        // ---- the silence after he was seen to fall (2026-11-18) ----
        // Park shouted his name as he went down, so "has anyone seen Man-su?" from a man standing at his own post,
        // facing the field, 7.5 m from the covered body, contradicted what had just been shown. When the fall was
        // witnessed, Park is at the body, facing it, and only says his name.
        public bool MansuSeenToFall => director.Flow.IsExpanded && mansuLostThisRun;
        bool mansuCovered;

        // The body is covered: the blanket goes where he lies and the man himself is put away. Done on a cut.
        void CoverMansu()
        {
            if (mansuCovered || mansu == null || !mansuLostThisRun) return;
            mansuCovered = true;
            CoverWhereHeLies();
            blanketBody.SetActive(true);
            mansu.gameObject.SetActive(false);
            StopFall();
        }
        public static float ParkBesideBody = 2.05f;
        AllyCombatant parkAtBody;
        HeadBow parkBow;
        Vector3 parkPostPosition;
        Quaternion parkPostRotation;

        void ParkToBody()
        {
            if (parkAtBody != null || !blanketBody.activeInHierarchy) return;
            AllyCombatant park = null;
            foreach (var ally in FindObjectsByType<AllyCombatant>(FindObjectsSortMode.None))
                if (ally.gameObject.name == "ParkYongpal") park = ally;
            if (park == null) return;
            parkAtBody = park;
            parkPostPosition = park.transform.position;
            parkPostRotation = park.transform.rotation;
            // the cut decides which side of the body he stands on (never where the player is standing)
            var spot = blanketCut.StandSpot(ParkBesideBody);
            spot.y = TrenchFloor(spot, park.transform, null);
            park.transform.SetPositionAndRotation(spot, blanketCut.StandFacing);
            parkBow = HeadBow.On(park.transform); // he looks down at him
        }

        void ParkToPost()
        {
            if (parkAtBody == null) return;
            if (parkBow != null) Destroy(parkBow);
            parkBow = null;
            parkAtBody.transform.SetPositionAndRotation(parkPostPosition, parkPostRotation);
            parkAtBody = null;
        }

        void ResolveWestActors()
        {
            if (westEnemies == null) westEnemies = FindFirstObjectByType<EnemyDirector>();
            if (mansu != null) return;
            foreach (var ally in FindObjectsByType<AllyCombatant>(FindObjectsSortMode.None))
            {
                if (ally.gameObject.name != "Ally_1") continue;
                mansu = ally;
                blanketOriginalPosition = blanketBody.transform.position;
                blanketOriginalRotation = blanketBody.transform.rotation;
                return;
            }
            Debug.LogError("Western trench rifleman Ally_1 is missing.", this);
        }

        public static float MortarAfterRegroupStart = 2.2f;
        bool mortarRunning;

        IEnumerator RegroupDialogue()
        {
            // 2026-11-30 (사용자 지시 "긴장감을 끝까지 유지할수있게", 기획 검토 문제 1): 주 공세가 물러간 직후 박격포 탄막과 부상병 지혈.
            // 부상병은 살아서 걸어 나간다 — 먼저 안심시키고, 만수의 죽음은 그 뒤에 온다. 탄막 동안 재정비 시계는 멈춘다(MortarDirector).
            if (mortar != null)
            {
                yield return new WaitForSeconds(MortarAfterRegroupStart);
                // 2026-12-05 (API 코드 리뷰): 노무자 도착 컷신(재정비 1초 뒤, 7초) 위로 탄막 · 지혈 시간이 흐르지 않게 컷신이 끝난 뒤 시작한다
                while (CutsceneRig.Running > 0 || director.Flow.Paused) yield return null;
                if (mortar.Wanted)
                {
                    mortarRunning = true;
                    yield return mortar.Run();
                    mortarRunning = false;
                    if (director.Flow.Section == FlowSection.Regroup && !resupplied) objective.Show(text.objectiveRegroupSupply);
                }
            }
            // 2026-11-29 (사용자 지시 "최만수가 죽었을때 … 슬픈감정이 느껴지게"): 편지 이야기를 놓치면 전사 장면의 편지가 아무 뜻이 없다.
            // 시연판 재정비는 짧아(보급 뒤 14 m) 영상용 통플레이도 닿지 못했다 — 재정비가 MansuTalkLate 초 남으면 그가 먼저 말을 건다(자막).
            yield return new WaitUntil(() => resupplied || RegroupLate());
            // 2026-11-30 전체판: 탄약 보충 뒤 앞 흉벽 두 군데를 한 단 더 쌓는다(FortifyDirector). 시간이 모자라면 건너뛴다.
            if (fortify != null && fortify.Wanted && !RegroupLate()) yield return fortify.Run(RegroupLate);
            objective.Show(text.objectiveRegroupTalk);
            yield return new WaitUntil(() => mansu != null && (RegroupLate() ||
                Vector3.Distance(player.transform.position, mansu.transform.position) <= mansuTalkDistance));
            objective.Hide();
            subtitles.Say(text.mansuLetter);
            subtitles.Say(text.mansuMorning);
            // 2026-11-18: he asked the favour with his back to the man he was asking, still facing the field. While he
            // speaks he looks round at the player. 2026-11-25 (사용자 지시 "나랑 이야기할때 고개만 돌아가게 해"): only his
            // head turns (AllyCombatant.TalkTo); his body and the shouldered rifle stay on the field, the muzzle off the player.
            mansuSpeaking = true;   // 2026-11-29: 그를 부르던 손짓(RegroupCalls)은 여기서 끝난다
            if (mansu != null) mansu.TalkTo(player.CameraPivot);
            while (subtitles.Speaking || director.Flow.Paused) yield return null;
            if (mansu != null) mansu.TalkTo(null);
            westBeat = null;
            director.Flow.ReportGoalMet(FlowSection.Regroup);
        }

        public static float MansuTalkLate = 10f;
        bool RegroupLate() => director.Flow.Section == FlowSection.Regroup && director.Flow.SectionTime >= director.Flow.RegroupCap - MansuTalkLate;

        void OnWestRetry(FlowCheckpoint checkpoint)
        {
            StopRegroupCalls();
            ParkToPost();
            if (checkpoint == FlowCheckpoint.WestAssault) StartWestBeat();
        }

        void StartWestBeat()
        {
            StopWestBeat();
            ResolveWestActors();
            EnsureLetter();
            objective.Show(text.objectiveWest);
            subtitles.Say(text.westWarning);
            westBeat = StartCoroutine(WestAssaultBeat());
            westPoint = StartCoroutine(PointWest());   // 2026-11-29: 외치면서 서쪽을 가리킨다
        }

        IEnumerator WestAssaultBeat()
        {
            if (!mansuLostThisRun)
            {
                // Fast volleys can finish the wave early. Play the loss on the last volley in that case.
                yield return new WaitUntil(() => !director.Flow.Paused &&
                    (director.Flow.SectionTime >= mansuLossAt || westEnemies.WestWaveCleared));
                // the view goes to him a moment before he is hit (MansuFallDirector)
                bool staged = mansuCut != null && mansu != null && mansuCut.Begin(mansu.transform);
                if (staged)
                    yield return new WaitUntil(() => !mansuCut.Playing || mansuCut.Elapsed >= MansuFallDirector.HitAt);
                ShowMansuLoss();
                if (!staged) DropLetterBeside();   // 2026-11-29: 연출이 꺼져 있어도 편지는 그 옆에 떨어진다
            }
            // ... and until his sequence has played out. A quick shot clears the wave before he is hit; the section then
            // ended as soon as the line was spoken, three seconds into the 7.6 s sequence, and the cut went straight
            // from the man falling to the blanket (played through by hand, 2026-11-17 night).
            yield return new WaitUntil(() => westEnemies.WestWaveCleared &&
                !subtitles.Speaking && !director.Flow.Paused && (mansuCut == null || !mansuCut.Playing));
            // 2026-11-29 (사용자 지시 "최만수가 죽었을때 지금 별감정이 안느껴지니까 슬픈감정이 느껴지게 설계해놔"): 싸움이 멎으면 곧장
            // 다음 구간(시연판은 전차)으로 넘어갔다 — 그를 잃은 뒤 멈춰 설 틈이 없었다. 이제 화면 표시가 바닥의 편지를 가리키고, 다가가면
            // 플레이어가 편지를 줍는다. 박용팔이 주공세 때 한 말("편지는 살아서 부쳐야제")을 받아 한 줄. 잠깐 선 채로 회상 음악을 듣고 넘어간다.
            // 오지 않으면 MourningWait 초 뒤 그대로 넘어간다(시연 · 영상 흐름을 막지 않는다).
            if (mansuLostThisRun && mansuLetter != null && mansuLetter.Now != MansuLetter.State.Taken)
                yield return Mourning();
            westBeat = null;
            director.Flow.ReportGoalMet(FlowSection.WestAssault);
        }

        // ---- 2026-11-29: 만수의 편지 (MansuLetter) ----
        public static float MourningWait = 14f, MourningHold = 2.4f, LetterBesideBody = 0.7f;
        MansuLetter mansuLetter;
        bool letterMarker;
        FiveRivers.Audio.AudioDirector westSound;

        void EnsureLetter()
        {
            if (mansu == null) return;
            if (mansuLetter == null) mansuLetter = MansuLetter.Attach(mansu.transform);
            if (mansuCut != null) mansuCut.Letter = mansuLetter;
        }

        void DropLetterBeside()
        {
            if (mansuLetter == null || mansuLetter.Now != MansuLetter.State.Pocket || mansu == null) return;
            var spot = MansuLetter.LandingPoint(mansu.transform.position, player.transform.position, LetterBesideBody);
            spot.y = TrenchFloor(spot, mansu.transform, null);
            mansuLetter.Drop(spot, player.transform.position);
        }

        IEnumerator Mourning()
        {
            // 편지가 아직 떨어지는 중이면 내려앉을 때까지
            while (mansuLetter.Now == MansuLetter.State.Falling) yield return null;
            if (mansuLetter.Now != MansuLetter.State.Lying) yield break;
            // 그를 보는 동안 회차 시계는 멈춘다(서쪽 공세 상한에 이 순간이 잘리지 않게)
            HoldClock(true);
            objective.Show(text.objectiveMansuLetter);
            ObjectiveMarker.Set(mansuLetter.RestPoint + Vector3.up * 0.15f);
            letterMarker = true;
            float waited = 0f;
            while (waited < MourningWait && !mansuLetter.InReach(player.transform.position))
            {
                if (!director.Flow.Paused) waited += Time.deltaTime;
                yield return null;
            }
            ClearLetterMarker();
            objective.Hide();
            if (!mansuLetter.InReach(player.transform.position)) { HoldClock(false); yield break; }
            mansuLetter.Take();
            if (westSound == null) westSound = FindFirstObjectByType<FiveRivers.Audio.AudioDirector>();
            if (westSound != null) westSound.Play2D("SFX_Letter_Pickup");
            subtitles.Say(text.parkLetterLine);
            while (subtitles.Speaking || director.Flow.Paused) yield return null;
            float held = 0f;
            while (held < MourningHold) { if (!director.Flow.Paused) held += Time.deltaTime; yield return null; }
            HoldClock(false);
        }

        bool clockHeld;
        float clockBeforeHold = 1f;
        void HoldClock(bool hold)
        {
            if (hold == clockHeld) return;
            clockHeld = hold;
            if (hold) { clockBeforeHold = director.ClockScale; director.ClockScale = 0f; }
            else director.ClockScale = clockBeforeHold;
        }

        void ClearLetterMarker()
        {
            if (!letterMarker) return;
            letterMarker = false;
            ObjectiveMarker.Clear();
        }

        void ShowMansuLoss()
        {
            mansuLostThisRun = true;
            subtitles.Say(text.mansuLost);
            if (mansu == null) return;
            mansu.enabled = false;
            // 2026-11-29 (시연 영상 통플레이): 선 사람 크기의 몸통 캡슐이 누운 몸 위에 남아 바로 옆 편지로 가는 길을 막았다 — 쓰러진 소총수처럼 끈다
            foreach (var c in mansu.GetComponents<CapsuleCollider>()) c.enabled = false;
            var animator = mansu.GetComponentInChildren<Animator>();
            if (animator == null || mansuFall == null)
            {
                mansu.gameObject.SetActive(false);
                return;
            }
            // 2026-12-01: 앞(적 쪽)에서 온 총알이 가슴에 맞아 등 뒤로 피가 튄다
            var wound = BloodHits.Chest(animator, mansu.transform);
            BloodHits.Wound(wound, -mansu.transform.forward + Vector3.down * 0.15f);
            // AlliedM1 normally follows both hands in AllyCombatant.LateUpdate. Until 2026-11-15 it was hung on the
            // firing hand for the fall, and that hand is flung up and stays up in the clip: the rifle stood in the
            // air over him for the rest of the scene. He lets go of it when he is hit and it drops where he knelt.
            mansuRifle = mansu.transform.Find("AlliedM1");
            if (mansuRifle != null)
            {
                rifleParent = mansuRifle.parent;
                rifleLocalPosition = mansuRifle.localPosition;
                rifleLocalRotation = mansuRifle.localRotation;
                rifleLocalScale = mansuRifle.localScale;
                if (rifleDrop != null) StopCoroutine(rifleDrop);
                rifleDrop = StartCoroutine(DropMansuRifle(mansuRifle, mansu.transform));
            }
            // he goes down from the pose he is in (kneeling at his post), not from the controller's standing default
            var hipBone = animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Hips) : null;
            // humanScale is in the avatar's own units; his model is scaled 0.777, so without lossyScale a man standing
            // (hips 0.71 m over his root) read as kneeling (threshold 0.73) and the plank fall stayed (filmed 2026-11-17 evening)
            bool onHisFeet = hipBone != null && hipBone.position.y - animator.transform.position.y
                > MansuStandingHips * animator.humanScale * animator.transform.lossyScale.y;
            PoseBlendIn.Attach(animator, onHisFeet ? MansuFallBlendStanding : MansuFallBlend, mansuRifle);
            fallGraph = PlayableGraph.Create("Choi Mansu fall");
            fallGraph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
            var output = AnimationPlayableOutput.Create(fallGraph, "Body", animator);
            var fall = AnimationClipPlayable.Create(fallGraph, mansuFall);
            // the clip spends its first 0.7 s standing upright; he is at his post, so start where it starts to go down
            float joinAt = Mathf.Min(MansuFallStart, mansuFall.length * .7f);
            fall.SetTime(onHisFeet ? Mathf.Min(MansuFallStartStanding, joinAt) : joinAt);
            output.SetSourcePlayable(fall);
            fallGraph.Play();
            // From his feet the whole fall plays and carries him back 1.6 m; the rear wall is 1.3 m behind his post, so
            // he went down against it and lay propped up on it, stiff, boots in the air (filmed 2026-11-17 evening).
            // Spun by the hit, he turns as he goes down towards where the trench floor has room for him.
            if (onHisFeet)
            {
                float turn = FallTurn(mansu.transform);
                if (mansuTurn != null) StopCoroutine(mansuTurn);
                mansuTurn = Mathf.Abs(turn) > 1f ? StartCoroutine(TurnAsHeFalls(mansu.transform, turn)) : null;
            }
            // the clip ends lying on the plane he knelt on; the trench floor falls away under his legs (2026-11-13)
            mansuRest = LyingBodyRest.Attach(animator);
            // and its last pose is spread-eagled: the arms come down and the head rolls once he is on his back
            mansuPose = FallenPose.Attach(animator);
            // from his feet he reaches the ground that much later: the arms go slack only once he is down
            if (mansuPose != null && onHisFeet) mansuPose.Delay = joinAt - MansuFallStartStanding;
        }

        // The rifle leaves his hands as he is hit: it tips out of them, lands flat on the trench floor at his right
        // and rocks once. Scripted rather than a rigid body so the shot is the same every time.
        Coroutine rifleDrop;
        // his right, up, his front (the front wall is ~0.5 m ahead): the butt end lies 0.38 m from where his feet stay
        public static Vector3 MansuRifleRest = new Vector3(0.75f, 0f, 0.05f);

        // The floor the rifle lands on: the highest solid surface under the point, not the terrain height (the trench is
        // dug below it), leaving out Choi Mansu himself and the rifle.
        static readonly RaycastHit[] floorHits = new RaycastHit[12];
        static float TrenchFloor(Vector3 point, Transform owner, Transform rifle)
        {
            int n = Physics.RaycastNonAlloc(point + Vector3.up * 1.2f, Vector3.down, floorHits, 3f, FiveRivers.Core.WorldQuery.Solid, QueryTriggerInteraction.Ignore);
            float best = float.NegativeInfinity;
            for (int i = 0; i < n; i++)
            {
                var t = floorHits[i].collider.transform;
                if (t.IsChildOf(owner) || (rifle != null && t.IsChildOf(rifle))) continue;
                best = Mathf.Max(best, floorHits[i].point.y);
            }
            if (!float.IsNegativeInfinity(best)) return best;
            var terrain = Terrain.activeTerrain;
            return terrain != null ? terrain.SampleHeight(point) + terrain.transform.position.y : owner.position.y;
        }
        public static float MansuRifleDropTime = 0.55f;

        IEnumerator DropMansuRifle(Transform rifle, Transform owner)
        {
            var fromPosition = rifle.position;
            var fromRotation = rifle.rotation;
            var rest = owner.position + owner.right * MansuRifleRest.x + owner.forward * MansuRifleRest.z;
            rest.y = TrenchFloor(rest, owner, rifle) + 0.035f;
            // Flat on its side along the trench, muzzle away from him. Laid the way it pointed (at the front wall, which
            // is half a metre in front of him) and at the terrain height above the trench, the barrel went into the wall
            // and only the butt stood up out of it; laid muzzle towards him it reached back under his boots (both
            // filmed 2026-11-17 evening).
            var along = Vector3.ProjectOnPlane(owner.right, Vector3.up).normalized;
            var restRotation = Quaternion.LookRotation(Quaternion.AngleAxis(-10f, Vector3.up) * along, Vector3.up) * Quaternion.Euler(0f, 0f, 84f);
            // 2026-12-01 재검수 "소총이 수평 그대로, 중력과 다른 빠르기로 떨어짐": 손을 떠난 소총은 정지에서 중력으로 떨어지며(체공
            // √(2h/g)) 돌고, 개머리판 쪽이 먼저 바닥에 닿은 뒤 총열 쪽이 그 끝을 축으로 넘어가 눕는다(점점 빨리).
            var tipped = restRotation * Quaternion.Euler(-28f, 0f, 0f);   // 뒤 끝(로컬 -Z)이 아래로 기운 채 닿는다
            var endLocal = new Vector3(0f, 0f, -0.55f);
            var endOnFloor = rest + restRotation * endLocal;               // 다 누웠을 때 그 끝의 자리 = 먼저 닿는 자리
            var touch = endOnFloor - tipped * endLocal;                    // 그 끝이 닿는 순간 소총의 자리
            float fall = Mathf.Max(0.05f, fromPosition.y - touch.y);
            float airTime = Mathf.Sqrt(2f * fall / 9.81f);
            for (float t = 0f; t < airTime; t += Time.deltaTime)
            {
                if (rifle == null) yield break;
                float u = t / airTime;
                var p = Vector3.Lerp(fromPosition, touch, u);
                p.y = fromPosition.y - 0.5f * 9.81f * t * t;
                rifle.SetPositionAndRotation(p, Quaternion.Slerp(fromRotation, tipped, u));
                yield return null;
            }
            // 닿은 끝을 축으로 넘어간다 (점점 빨리)
            for (float t = 0f; t < 0.16f; t += Time.deltaTime)
            {
                if (rifle == null) yield break;
                float u = t / 0.16f; u *= u;
                var r = Quaternion.Slerp(tipped, restRotation, u);
                rifle.SetPositionAndRotation(endOnFloor - r * endLocal, r);
                yield return null;
            }
            // one small bounce of the muzzle end
            for (float t = 0f; t < 0.22f; t += Time.deltaTime)
            {
                if (rifle == null) yield break;
                float u = t / 0.22f;
                rifle.SetPositionAndRotation(rest + Vector3.up * (0.025f * Mathf.Sin(u * Mathf.PI)),
                    restRotation * Quaternion.Euler(-3f * Mathf.Sin(u * Mathf.PI), 0f, 0f));
                yield return null;
            }
            if (rifle != null) rifle.SetPositionAndRotation(rest, restRotation);
            rifleDrop = null;
        }

        // How far he is turned as he falls from his feet: the smallest turn (either way, up to MansuMaxTurn) whose
        // backward line is clear for MansuFallRoom along the trench floor at shin height; else the clearest one.
        Coroutine mansuTurn;
        public static float MansuFallRoom = 2.0f, MansuMaxTurn = 75f, MansuTurnFor = 0.55f;
        static readonly RaycastHit[] roomHits = new RaycastHit[12];

        static float FallTurn(Transform body)
        {
            var origin = body.position;
            var start = new Vector3(origin.x, TrenchFloor(origin, body, null) + 0.35f, origin.z);
            var back = Vector3.ProjectOnPlane(-body.forward, Vector3.up).normalized;
            float bestTurn = 0f, bestRoom = Room(start, back, body);
            if (bestRoom >= MansuFallRoom) return 0f;
            for (float turn = 15f; turn <= MansuMaxTurn + 0.1f; turn += 15f)
                foreach (float sign in new[] { 1f, -1f })
                {
                    float room = Room(start, Quaternion.AngleAxis(sign * turn, Vector3.up) * back, body);
                    if (room >= MansuFallRoom) return sign * turn;
                    if (room > bestRoom) { bestRoom = room; bestTurn = sign * turn; }
                }
            return bestTurn;
        }

        static float Room(Vector3 start, Vector3 direction, Transform body)
        {
            int n = Physics.RaycastNonAlloc(start, direction, roomHits, MansuFallRoom + 1f, FiveRivers.Core.WorldQuery.Solid, QueryTriggerInteraction.Ignore);
            float room = MansuFallRoom + 1f;
            for (int i = 0; i < n; i++)
                if (!roomHits[i].collider.transform.IsChildOf(body)) room = Mathf.Min(room, roomHits[i].distance);
            return room;
        }

        // Turns him about where he stands over the first part of the fall (the knees are going, he staggers round).
        IEnumerator TurnAsHeFalls(Transform body, float degrees)
        {
            var pivot = body.position;
            float done = 0f;
            for (float t = 0f; t < MansuTurnFor; t += Time.deltaTime)
            {
                if (body == null) yield break;
                float step = degrees * Mathf.SmoothStep(0f, 1f, t / MansuTurnFor) - done;
                body.RotateAround(pivot, Vector3.up, step);
                done += step;
                yield return null;
            }
            if (body != null) body.RotateAround(pivot, Vector3.up, degrees - done);
            mansuTurn = null;
        }

        void StopWestBeat()
        {
            if (westPoint != null) { StopCoroutine(westPoint); westPoint = null; }
            ClearLetterMarker();
            HoldClock(false);
            if (mortarRunning) { mortarRunning = false; ObjectiveMarker.Clear(); }   // 2026-12-05: 탄막 도중 끊기면 MortarDirector.Run 의 finally 가 돌지 않아 부상병 마커가 남았다
            if (westBeat == null) return;
            StopCoroutine(westBeat);
            westBeat = null;
        }

        void StopFall()
        {
            if (fallGraph.IsValid()) fallGraph.Destroy();
        }

        void RestoreMansu()
        {
            mansuCovered = false;
            ClearLetterMarker();
            if (mansu != null) { var face = mansu.GetComponentInChildren<FaceRig>(true); if (face != null) face.EyesShut = 0f; }
            StopFall();
            if (rifleDrop != null) { StopCoroutine(rifleDrop); rifleDrop = null; }
            if (mansuTurn != null) { StopCoroutine(mansuTurn); mansuTurn = null; }
            if (mansuRest != null) mansuRest.Release();
            mansuRest = null;
            if (mansuPose != null) mansuPose.Release();
            mansuPose = null;
            if (mansu != null)
            {
                if (mansuRifle != null && rifleParent != null)
                {
                    mansuRifle.SetParent(rifleParent, false);
                    mansuRifle.SetLocalPositionAndRotation(rifleLocalPosition, rifleLocalRotation);
                    mansuRifle.localScale = rifleLocalScale;
                    rifleParent = null;
                }
                blanketBody.transform.SetPositionAndRotation(blanketOriginalPosition, blanketOriginalRotation);
                mansu.gameObject.SetActive(true);
                mansu.enabled = true;
                foreach (var c in mansu.GetComponents<CapsuleCollider>()) c.enabled = true;
                // His own Title handler may have run while he was disabled; reset him here as well.
                mansu.ResetForNewRun();
                if (mansuLostThisRun)
                {
                    var animator = mansu.GetComponentInChildren<Animator>();
                    if (animator != null) { animator.Rebind(); animator.Update(0f); }
                }
            }
            // 2026-11-29: 편지는 주머니로 — 2026-12-05: 선 자세로 돌아온 뒤에 붙인다 (쓰러진 가슴뼈 기준으로 붙으면 틀어진 채 남았다)
            if (mansuLetter != null) mansuLetter.Restore();
            mansuLostThisRun = false;
        }

        void OnDestroy() => StopFall();
    }
}
