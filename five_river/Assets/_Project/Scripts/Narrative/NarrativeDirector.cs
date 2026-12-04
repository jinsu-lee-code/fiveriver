using System.Collections;
using FiveRivers.Combat;
using FiveRivers.Core;
using FiveRivers.Data;
using FiveRivers.UI;
using UnityEngine;

namespace FiveRivers.Narrative
{
    // 구간별 목표 문구 · 분대장 · 박용팔 대사(자막)와 S4 정적 연출.
    // S4: 탄약 보충 + 박용팔의 호출(만수의 부재)이 끝나면 구간 완료를 보고한다 (GDD 4 · 8번). 정적 구간에는 음악 없음.
    public sealed partial class NarrativeDirector : MonoBehaviour
    {
        [SerializeField] FlowDirector director;
        [SerializeField] GameText text;
        [SerializeField] ObjectiveDisplay objective;
        [SerializeField] SubtitleDisplay subtitles;
        [SerializeField] LevelPoints points;
        [SerializeField] PlayerController player;
        [SerializeField] Resupplier resupplier;
        [SerializeField] FlareDirector flares;
        [SerializeField] TankController tank;
        [SerializeField] GameObject blanketBody;
        [SerializeField] Animator parkAnimator; // AC_ROK "Call" (박용팔 리그가 오면 연결)
        [SerializeField] float moundRadius = 9f;
        [Header("S4 정적 연출 (초, 구간 시작 기준)")]
        [SerializeField] float parkCall1At = 4f;
        [SerializeField] float parkCall2At = 9f;
        [SerializeField] float silenceSettleAfterCall = 4f;
        [Tooltip("일반판(확장 흐름)에서 담요 컷이 끝난 뒤 전차가 오기까지의 조용한 시간. BALANCE 1-3 S4.")]
        [SerializeField] float silenceSettleAfterCut = 8f;

        public GameText Text => text;

        FlowSection lastCombatHintSection = FlowSection.Title;
        bool lastCombatHintBright;
        bool flareLineSaid;
        bool darkLineSaid;
        bool ricochetLineSaid;
        bool lullLineSaid;      // 2026-11-29: 박용팔이 최만수를 챙기는 한 줄 (주 공세 첫 어둠, 회차에 한 번)
        bool regroupHurrySaid;  // 2026-11-29: 재정비 상한 15초 전 분대장의 재촉 (재정비마다 한 번)
        bool tankFrontLineSaid; // 2026-11-29: 정면에서 쏘려 할 때 분대장의 한 줄 (전차 시도마다 한 번)
        bool resupplied;
        InfiltrationDirector infiltration;
        NightRunDirector nightRun;
        FortifyDirector fortify;
        MortarDirector mortar;
        public MortarDirector Mortar => mortar;
        Coroutine silence;
        WeaponHolder weapons;
        TankEntranceDirector tankEntrance;
        MansuFallDirector mansuCut;
        BlanketCutDirector blanketCut;
        readonly TankObjectiveTracker tankObjective = new TankObjectiveTracker();

        void OnEnable()
        {
            if (tank != null) tank.SideHit += OnTankSideHit;
        }

        void OnDisable()
        {
            if (tank != null) tank.SideHit -= OnTankSideHit;
        }

        void OnTankSideHit(int hits)
        {
            if (hits != 1 || director.Flow.Section != FlowSection.Tank) return;
            subtitles.Say(text.tankFirstHit);
        }

        void Start()
        {
            objective.SetLabel(text.objectiveLabel);
            weapons = player.GetComponent<WeaponHolder>();
            var flow = director.Flow;
            flow.SectionChanged += OnSectionChanged;
            flow.RetryRequested += OnRetry;
            flares.Launched += () =>
            {
                if (director.Flow.Section != FlowSection.Assault || flareLineSaid) return;
                flareLineSaid = true;
                subtitles.Say(text.flareUp);
            };
            tank.Ricocheted += () =>
            {
                if (ricochetLineSaid) return;
                ricochetLineSaid = true;
                subtitles.Say(text.tankRicochet);
            };
            resupplier.Resupplied += () => resupplied = true;
            subtitles.LineStarted += OnSquadLeaderLine;
            blanketBody.SetActive(false);
            // staged entrance of the tank (TankConfig.entranceTake; 0 = none, the section starts as before)
            tankEntrance = gameObject.AddComponent<TankEntranceDirector>();
            tankEntrance.Configure(director, tank, player, points, subtitles, objective, text, flares);
            // staged first flare of the main assault (expanded run, once per run)
            gameObject.AddComponent<FlareRevealDirector>().Configure(director, player, flares, objective, text);
            mansuCut = gameObject.AddComponent<MansuFallDirector>();
            mansuCut.Configure(director, player, objective, text);
            blanketCut = gameObject.AddComponent<BlanketCutDirector>();
            blanketCut.Configure(director, player);
            // opening of the run: squad leader's first words, the "hold your place" beat and the facing guide (2026-11-26)
            gameObject.AddComponent<TrenchIntroDirector>().Configure(director, subtitles, objective, text, points);
            // 2026-11-30 전체판: 정적 끝의 참호 안 침투
            (infiltration = gameObject.AddComponent<InfiltrationDirector>()).Configure(director, subtitles, objective, text);
            (nightRun = gameObject.AddComponent<NightRunDirector>()).Configure(director, player, points, flares, subtitles, objective, text);
            (fortify = gameObject.AddComponent<FortifyDirector>()).Configure(director, player, subtitles, objective, text);
            (mortar = gameObject.AddComponent<MortarDirector>()).Configure(director, player, subtitles, objective, text);
            // 2026-12-02 임무 2 「북으로」: 다부동 결과 화면 다음 (Docs/M2_북진_평양_틀_20261202.md)
            gameObject.AddComponent<Mission2Director>().Configure(director, player, subtitles, objective, text);
        }

        void OnRetry(FlowCheckpoint checkpoint)
        {
            subtitles.Clear();
            OnWestRetry(checkpoint);
            lastCombatHintSection = FlowSection.Title;
            if (checkpoint != FlowCheckpoint.Tank) return;
            tankDownDone = false; tankDownAt = -1f;
            tankObjective.Reset();
            ricochetLineSaid = false;
            tankFrontLineSaid = false;
            objective.Show(text.objectiveTankMove);
        }

        void OnSectionChanged(FlowTransition t)
        {
            StopLeaderTurn(); // before this section's first line is said: that line may start him turning again
            lastCombatHintSection = FlowSection.Title;
            SetMarker(null); // each section points at its own place (Update sets it again where there is one)
            regroupHurrySaid = false;
            if (silence != null)
            {
                StopCoroutine(silence);
                silence = null;
            }
            switch (t.To)
            {
                case FlowSection.Title:
                    subtitles.Clear();
                    objective.Hide();
                    tankObjective.Reset();
                    blanketBody.SetActive(false);
                    break;
                case FlowSection.Tutorial:
                    subtitles.Clear();
                    flareLineSaid = darkLineSaid = ricochetLineSaid = lullLineSaid = false;
                    blanketBody.SetActive(false);
                    // 2026-11-26: 학습 중에는 목표 줄을 숨긴다 — 가운데 위 조작 안내와 같은 말이라 화면만 붐볐다.
                    // 학습을 마치면 TrenchIntroDirector가 "참호에서 골짜기 쪽을 지켜라"를 처음 목표로 띄운다.
                    objective.Hide();
                    break;
                case FlowSection.Scout:
                    objective.Show(text.objectiveScout);
                    subtitles.Say(text.scoutSpotted);
                    break;
                case FlowSection.Assault:
                    objective.Show(text.objectiveAssault);
                    break;
                case FlowSection.Silence:
                    subtitles.Clear();
                    subtitles.Say(text.retreat);
                    objective.Show(text.objectiveSilence);
                    // The covered body is Choi Man-su: in the expanded run it appears only after he has fallen.
                    // when his fall was shown, the blanket comes with the cut to the body (CoverMansu)
                    blanketBody.SetActive(!director.Flow.IsExpanded);
                    silence = StartCoroutine(SilenceSequence());
                    break;
                case FlowSection.Tank:
                    tankObjective.Reset();
                    tankFrontLineSaid = false;
                    tankDownDone = false; tankDownAt = -1f;
                    if (t.From != FlowSection.Tank)
                    {
                        subtitles.Clear();
                        // a staged entrance says the line itself, at its own moment
                        if (tankEntrance == null || !tankEntrance.WillPlay(t)) subtitles.Say(text.tankArrives);
                    }
                    objective.Show(text.objectiveTankMove);
                    break;
                case FlowSection.AllySupport:
                    subtitles.Clear();
                    subtitles.Say(text.allySupport);
                    objective.Show(text.objectiveAllySupport);
                    break;
                case FlowSection.Dawn:
                    subtitles.Clear();
                    objective.Show(text.objectiveDawn, ignoreParentGroups: true);
                    break;
                case FlowSection.Result:
                    objective.Hide();
                    break;
            }
            OnWestSectionChanged(t);
        }

        IEnumerator SilenceSequence()
        {
            resupplied = false;
            float start = Time.time;
            yield return new WaitUntil(() => Time.time - start >= parkCall1At);
            if (parkAnimator != null) parkAnimator.SetTrigger("Call");
            if (MansuSeenToFall)
            {
                // He saw him fall and shouted his name: he does not ask where he is. He is at the body and says the
                // name once (2026-11-18). The move to the body happens on the cut; without the cut he stays at his post.
                CoverMansu();
                bool cut = blanketCut != null && blanketCut.Begin(blanketBody.transform);
                if (cut) ParkToBody();
                yield return new WaitForSeconds(cut ? 1.0f : 0f);
                subtitles.Say(text.parkCall1);
                if (cut) yield return new WaitWhile(() => blanketCut.Playing);
                else yield return GlanceAtBlanket();
                yield return new WaitForSeconds(silenceSettleAfterCut);
                yield return EndSilence();
                yield break;
            }
            subtitles.Say(text.parkCall1);
            yield return new WaitUntil(() => Time.time - start >= parkCall2At);
            subtitles.Say(text.parkCall2);
            // the covered body, seen once from close by (BlanketCutDirector); otherwise the view is drawn to it
            if (blanketCut != null && blanketCut.Begin(blanketBody.transform))
                yield return new WaitWhile(() => blanketCut.Playing);
            else yield return GlanceAtBlanket();
            yield return new WaitForSeconds(silenceSettleAfterCall);
            yield return EndSilence();
        }

        // 정적의 끝(두 갈래 공통): 보충 → 고요 → 일반판은 청음초 밤 이동 → 참호 안 침투, 아니면 곧장 정적 완료
        IEnumerator EndSilence()
        {
            float quietFrom = Time.time;
            yield return new WaitUntil(() => resupplied);
            yield return QuietBeforeInfiltration(quietFrom);
            if (nightRun.Wanted) yield return nightRun.Run(); // 2026-11-30 밤 이동
            silence = null;
            if (infiltration != null && infiltration.TryBegin()) yield break;
            director.Flow.ReportGoalMet(FlowSection.Silence);
        }

        // 2026-11-30 (사용자 지시 "긴장감을 끝까지 유지할수있게", 기획 검토 문제 1): 만수의 죽음 뒤 정적은 애도의 쉼표다. 담요 컷 뒤
        // 적어도 SilenceQuietMin 초는 아무 일도 일어나지 않는다(탄약을 일찍 채워도). 그 고요를 침투가 깬다. 시연판 · 전시판은 그대로.
        public static float SilenceQuietMin = 14f;
        IEnumerator QuietBeforeInfiltration(float quietFrom)
        {
            if (!director.Flow.IsExpanded || infiltration == null || !InfiltrationDirector.Enabled) yield break;
            while (Time.time - quietFrom < SilenceQuietMin && director.Flow.Section == FlowSection.Silence) yield return null;
        }

        // 2026-11-18: the covered body is what the silence is about (GDD 8), but the only objective on screen sends the
        // player to the ammunition crate, so a visitor could go through the section without ever looking at it. As
        // Park asks "has anyone seen Man-su?", the view is drawn gently to the blanket; the player keeps control and
        // can look away at once. Nothing happens when he is already looking at it or the blanket is not there.
        public static float GlanceDelay = 1.1f, GlanceSeconds = 2.4f, GlanceRate = 38f, GlanceEnough = 7f;
        IEnumerator GlanceAtBlanket()
        {
            if (blanketBody == null || !blanketBody.activeInHierarchy) yield break;
            yield return new WaitForSeconds(GlanceDelay);
            var target = blanketBody.transform.position + Vector3.up * 0.15f;
            for (float t = 0f; t < GlanceSeconds; t += Time.deltaTime)
            {
                var pivot = player.CameraPivot;
                if (Vector3.Angle(pivot.forward, target - pivot.position) < GlanceEnough) break;
                if (!director.Flow.Paused && player.Gate.CanAct) player.LookToward(target, GlanceRate * Time.deltaTime);
                yield return null;
            }
        }

        void Update()
        {
            var flow = director.Flow;
            if (flow.Section == FlowSection.Scout || flow.Section == FlowSection.Assault)
            {
                // Read the same illumination that drives enemy accuracy. Do not
                // announce movement at fade start while the flare is still bright.
                bool bright = flares.Illumination > 0.1f;
                string plainGoal = flow.Section == FlowSection.Scout ? text.objectiveScout : text.objectiveAssault;
                // 2026-11-29: the staged first flare (FlareRevealDirector) puts the bare goal back when it hands the view
                // back, and the light/dark hint stayed off until the next change of light. Put it back at once.
                bool hintLost = flow.Section == FlowSection.Assault && objective.Current == plainGoal && CutsceneRig.Running == 0;
                if (flow.Section != lastCombatHintSection || bright != lastCombatHintBright || hintLost)
                {
                    if (!bright && lastCombatHintBright && lastCombatHintSection == FlowSection.Assault && !darkLineSaid)
                    {
                        darkLineSaid = true;
                        subtitles.Say(text.flareDown);
                        // 2026-11-29 (사용자 지시 "스토리가 있는지 안 느껴지는 부분을 고쳐놓기"): in the first dark of the
                        // assault Park looks after Man-su - the letter (regroup) and his fall (west) then mean something
                        if (flow.IsExpanded && !lullLineSaid)
                        {
                            lullLineSaid = true;
                            subtitles.Say(text.assaultParkToMansu);
                            subtitles.Say(text.assaultMansuReply);
                        }
                    }
                    string goal = plainGoal;
                    string hint = bright ? text.combatBrightHint : text.combatDarkHint;
                    objective.Show(string.IsNullOrEmpty(hint) ? goal : goal + " · " + hint);
                    lastCombatHintSection = flow.Section;
                    lastCombatHintBright = bright;
                }
            }
            // 보충은 끝났고 호출을 듣는 중 — 정적 목표 줄만 내린다(밤 이동 · 침투가 띄운 목표 줄은 두고. 2026-11-30 검수: 매 프레임
            // 숨겼다 다시 띄워 목표 줄이 거의 안 보이고 표시 소리가 계속 났다)
            if (flow.Section == FlowSection.Silence && resupplied && objective.Current == text.objectiveSilence)
                objective.Hide();

            // 2026-11-29 (사용자 지시 "지점 위치 표시 해주고"): 목표가 장소 · 사람이면 화면에도 그 자리를 표시한다.
            // 탄약 상자는 가장 가까운 상자(감독이 상자를 더 놓는다), 최만수는 그 사람, 전차 전 참호 끝은 아래 전차 단계에서.
            Vector3? mark = null;
            if (flow.Section == FlowSection.Regroup && flow.IsExpanded)
            {
                // still on the way (supply or walking to Man-su, not yet talking) with 15 s left on the clock shown on screen
                if (!regroupHurrySaid && !string.IsNullOrEmpty(objective.Current) && !subtitles.Speaking && !flow.Paused
                    && flow.TimeToNextBoundary <= RegroupHurryAt)
                {
                    regroupHurrySaid = true;
                    subtitles.Say(text.regroupHurry);
                }
                if (objective.Current == text.objectiveRegroupSupply && !resupplied) mark = NearestCrate();
                else if (objective.Current == text.objectiveRegroupTalk && mansu != null && mansu.isActiveAndEnabled) mark = mansu.transform.position;
            }
            else if (flow.Section == FlowSection.Silence && !resupplied && objective.Current == text.objectiveSilence)
                mark = NearestCrate();
            if (flow.Section == FlowSection.Tank && !tank.IsStopped && (tankEntrance == null || !tankEntrance.Playing))
            {
                // 2026-11-29 (사용자 지시 "손짓 애니메이션도 만들어서 넣어" · "글이나 대사 없어도 이해가 되는 부분으로 구성해"):
                // 전차가 나타나고 조작이 돌아오면(등장 연출 뒤) 곁의 아군이 "엎드려"(DOWN) 수신호를 한 번 한다.
                if (!tankDownDone && CutsceneRig.Running == 0 && !flow.Paused && player.Gate.CanAct)
                {
                    if (tankDownAt < 0f) tankDownAt = Time.time + TankDownAfter;
                    else if (Time.time >= tankDownAt)
                    {
                        tankDownDone = true;
                        AllySignals.SignalNearest(player.transform.position, SignalNearPlayer, ArmSignalKind.Down, tank.transform.position,
                            player.CameraPivot, player.CameraPivot);
                    }
                }
                float d = Vector3.Distance(player.transform.position, points.moundTop.position);
                tankObjective.Observe(d <= moundRadius,
                    weapons != null && weapons.Current == WeaponSlot.Bazooka && !weapons.Switching);
                switch (tankObjective.Step)
                {
                    case TankObjectiveStep.MoveToMound:
                        // which way and how far, like the hill guide: the step only ends within moundRadius (1.5 m in the
                        // scene) of the trench end, and stopped a few metres short the line stayed "go to the trench end"
                        // with nothing to say how close he was (played through by hand, 2026-11-17 night)
                        string guide = TankMoveGuide();
                        mark = points.moundTop.position; // 2026-11-28 (사용자 지시 "객관적으로 바위에 위치 안내 해주는 것"): 참호 끝을 화면에도 표시
                        if (lastTankGuide != null && objective.Current == lastTankGuide) objective.UpdateText(guide);
                        else objective.Show(guide);
                        lastTankGuide = guide;
                        break;
                    case TankObjectiveStep.EquipBazooka: lastTankGuide = null; objective.Show(text.objectiveTankEquip); break;
                    case TankObjectiveStep.FireAtSide:
                        lastTankGuide = null;
                        // 2026-11-29 (감독 전달, 전차 판정 조사): a side hit is decided by where the shooter stands - 50 degrees
                        // or more off the tank's front (TankHitJudge) - not by where the rocket lands. From the front he is told so.
                        // (as before: waiting while it comes on, until the first hit)
                        bool waiting = tank.IsMoving && tank.SideHits == 0;
                        bool front = !waiting && FacingTankFront();
                        if (front && !tankFrontLineSaid && !subtitles.Speaking)
                        {
                            tankFrontLineSaid = true;
                            subtitles.Say(text.tankFrontWarn);
                        }
                        objective.Show(waiting ? text.objectiveTankWait : front ? text.objectiveTankFront
                            : tank.SideHits > 0 ? text.objectiveTankFinish : text.objectiveTankFire);
                        break;
                }
            }
            else lastTankGuide = null;
            SetMarker(mark);
        }

        string lastTankGuide;
        public static float RegroupHurryAt = 15f;
        // 전차 구간에서 조작이 돌아온 뒤 "엎드려" 수신호까지(초). 시도마다 한 번.
        public static float TankDownAfter = 1.2f;
        bool tankDownDone;
        float tankDownAt = -1f;

        // Where the rocket is fired from: the player's view, as the hit judge is given the shooter's position.
        // Once told he is in front, he is told otherwise only 3 degrees into the side zone (no flicker on the line).
        bool tankFrontShown;
        bool FacingTankFront()
        {
            var body = tank.BodyTransform != null ? tank.BodyTransform : tank.transform;
            var from = player.CameraPivot != null ? player.CameraPivot.position : player.transform.position;
            float angle = TankHitJudge.AngleFromFront(body.position, body.forward, from);
            tankFrontShown = angle < tank.SideAngle + (tankFrontShown ? 3f : 0f);
            return tankFrontShown;
        }

        // The marker is shared with the hill (HillAssaultDirector): this director clears only a marker it set itself.
        bool markerOwned;
        void SetMarker(Vector3? point)
        {
            if (point.HasValue) { ObjectiveMarker.Set(point.Value); markerOwned = true; }
            else if (markerOwned) { ObjectiveMarker.Clear(); markerOwned = false; }
        }

        // Nearest ammunition crate to the player. More crates may be placed later, so they are found at run time and
        // gathered again every second, as Resupplier does. null when there is none.
        AmmoCrate[] crates = System.Array.Empty<AmmoCrate>();
        float cratesScannedAt = float.NegativeInfinity;
        Vector3? NearestCrate()
        {
            if (Time.unscaledTime - cratesScannedAt >= 1f)
            {
                crates = FindObjectsByType<AmmoCrate>(FindObjectsSortMode.None);
                cratesScannedAt = Time.unscaledTime;
            }
            Vector3? best = null;
            float bestDistance = float.PositiveInfinity;
            var from = player.transform.position;
            foreach (var crate in crates)
            {
                if (crate == null || !crate.isActiveAndEnabled) continue;
                float d = (crate.transform.position - from).sqrMagnitude;
                if (d < bestDistance) { bestDistance = d; best = crate.transform.position; }
            }
            return best;
        }

        string TankMoveGuide()
        {
            var delta = points.moundTop.position - player.transform.position;
            delta.y = 0f;
            float angle = Vector3.SignedAngle(player.transform.forward, delta, Vector3.up);
            string heading = Mathf.Abs(angle) < 25f ? text.hillAhead : Mathf.Abs(angle) > 150f ? text.hillBehind : angle > 0 ? text.hillRight : text.hillLeft;
            // metres one by one close in (the step ends 1.5 m from the end), in fives further off
            float distance = delta.magnitude;
            int metres = distance < 7.5f ? Mathf.Max(1, Mathf.RoundToInt(distance)) : Mathf.RoundToInt(distance / 5f) * 5;
            return string.Format(text.hillNavigation, text.objectiveTankMove, heading, metres);
        }
    }
}
