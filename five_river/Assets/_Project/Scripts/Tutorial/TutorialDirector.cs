using System;
using System.Collections;
using System.Linq;
using FiveRivers.Combat;
using FiveRivers.Core;
using FiveRivers.Data;
using FiveRivers.UI;
using TMPro;
using UnityEngine;

namespace FiveRivers.Tutorial
{
    // S1 조작 학습: 행동을 판정하고 안내를 한 번에 하나씩 보인다 (GDD 7번 · BALANCE 4번).
    // 105초 상한으로 넘어가면 못 한 행동은 화면 구석 힌트로 남는다 (GDD 14번 1 결정).
    public sealed class TutorialDirector : MonoBehaviour
    {
        [SerializeField] FlowDirector director;
        [SerializeField] TutorialConfig config;
        [SerializeField] GameText text;
        [SerializeField] PlayerController player;
        [SerializeField] WeaponHolder weapons;
        [SerializeField] TutorialTarget target;

        [Header("화면")]
        [SerializeField] CanvasGroup promptGroup;
        [SerializeField] RectTransform promptBox;
        [SerializeField] TMP_Text promptText;
        [SerializeField] TMP_Text hintText;
        [SerializeField] CanvasGroup remainingGroup;
        [SerializeField] TMP_Text remainingText;
        [SerializeField] float pulseScale = 0.06f;

        TutorialTracker tracker;
        bool active; // 추적 중 (S1 또는 시간 초과 뒤 남은 힌트)
        bool manualReloadPending;
        bool targetMarked; // 2026-11-29: 표적 자리 마커를 이 감독이 켰다
        int runToken;          // 늦게 끝난 대기가 다음 회차의 학습을 끝내지 않게
        Coroutine pendingGoal;
        // 2026-11-26 가시성: 배치 · 진행 표시 (TutorialPromptView)
        TutorialPromptView view;
        int lastDone;
        // 2026-12-03: 시점 · 이동은 첫 안내가 뜬 뒤부터 센다. 전체판 오프닝(참호로 걸어 올라오기)에서 이미 채워져
        // "둘러본다 · 이동한다" 안내가 한 번도 보이지 않았다.
        bool countersArmed;

        public TutorialTracker Tracker => tracker;
        // 다섯 조작을 다 익혔다. 정찰 구간은 TutorialConfig.holdBridge 뒤에 시작한다 (2026-11-26, TrenchIntroDirector가 안내).
        public event Action Completed;
        // 화면에 보이던 안내를 해냈다 (해낸 수, 전체). 분대장의 짧은 대답은 TrenchIntroDirector가 한다.
        // 2026-11-26: "완료" 표시와 클릭 소리는 1950년 참호 분위기와 어긋나 뺐다(진행 점이 채워지는 것으로 충분).
        public event Action<int, int> StepDone;

        void Start()
        {
            director.Flow.SectionChanged += OnSectionChanged;
            player.StanceChanged += () => { if (player.Crouched) Report(TutorialStep.Stance); };
            target.Hit += () =>
            {
                if (weapons.M1.AimBlend > 0.5f) Report(TutorialStep.ShootTarget);
            };
            weapons.M1.ReloadStarted += _ => manualReloadPending = active && player.Controls.Reload.WasPressedThisFrame();
            weapons.M1.Reloaded += () =>
            {
                if (manualReloadPending) Report(TutorialStep.Reload);
                manualReloadPending = false;
            };
            weapons.LoadoutReset += () => manualReloadPending = false;
            view = new TutorialPromptView(promptGroup, promptBox, promptText, hintText);
            promptGroup.alpha = 0f;
            remainingGroup.alpha = 0f;
        }

        void OnSectionChanged(FlowTransition t)
        {
            if (t.To != FlowSection.Tutorial) CancelPendingGoal();
            if (t.To == FlowSection.Tutorial)
            {
                CancelPendingGoal();
                runToken++;
                manualReloadPending = false;
                tracker = new TutorialTracker(config.highlightAfter, config.hintAfter);
                tracker.Completed += OnCompleted;
                lastDone = 0;
                player.ResetTutorialCounters();
                countersArmed = false;
                active = true;
            }
            else if (t.To >= FlowSection.Silence || t.To == FlowSection.Title || t.Reason == TransitionReason.DebugJump)
            {
                active = false; // 남은 힌트는 주 공세까지만 (디버그 구간 이동은 학습을 건너뛴 것으로 본다)
            }
        }

        void OnCompleted()
        {
            active = false;
            Completed?.Invoke();
            if (config.holdBridge <= 0f) director.Flow.ReportGoalMet(FlowSection.Tutorial);
            else pendingGoal = StartCoroutine(ReportGoalLater(runToken, config.holdBridge));
        }

        // 게임 시간으로 기다린다 (일시정지 중에는 멈춘다).
        IEnumerator ReportGoalLater(int token, float delay)
        {
            yield return new WaitForSeconds(delay);
            pendingGoal = null;
            if (token == runToken) director.Flow.ReportGoalMet(FlowSection.Tutorial);
        }

        void CancelPendingGoal()
        {
            if (pendingGoal == null) return;
            StopCoroutine(pendingGoal);
            pendingGoal = null;
        }

        // 보이던 안내를 해냈으면 알린다. 안내가 뜨기 전에 미리 해낸 것은 조용히 넘긴다.
        // 판정이 어디서 보고되든 게임 루프 안에서 알리도록 Update에서 해낸 수가 늘었는지 본다.
        void CheckStepDone()
        {
            if (tracker == null) return;
            int done = tracker.Cleared;   // 2026-12-05: 앞질러 한 행동으로 대답 · 진행 점이 먼저 나가지 않게
            if (done <= lastDone) return;
            lastDone = done;
            if (promptGroup.alpha < 0.5f || director.Flow.Section != FlowSection.Tutorial) return;
            StepDone?.Invoke(done, tracker.StepCount);
        }

        void Report(TutorialStep step)
        {
            if (active && tracker != null) tracker.Report(step);
        }

        void Update()
        {
            var flow = director.Flow;
            // 첫 안내는 분대장의 첫 대사를 들은 뒤에 띄운다 (TutorialConfig.promptDelay). 그동안 정체 시간도 세지 않는다.
            // 2026-11-30 전체판 오프닝(보충병과 참호로 올라오기) 동안은 안내를 띄우지 않고, 끝난 뒤 promptDelay를 센다.
            bool promptReady = !FiveRivers.Narrative.ApproachDirector.Active && (FiveRivers.Narrative.ApproachDirector.EndedAt < 0f
                ? flow.SectionTime >= config.promptDelay : Time.time - FiveRivers.Narrative.ApproachDirector.EndedAt >= config.promptDelay);
            bool inTutorial = active && flow.Section == FlowSection.Tutorial && promptReady;
            bool leftover = active && flow.Section != FlowSection.Tutorial && tracker != null && !tracker.Complete;
            // The practice board stands 18 m in front of the trench. It stayed there for the whole night, a black
            // man-shaped board in the middle of the fighting (2026-11-15). It is kept only while it is needed: on the
            // title and in the tutorial, and afterwards while the shot at it is still owed.
            bool showTarget = flow.Section == FlowSection.Title || flow.Section == FlowSection.Tutorial
                || (leftover && tracker.Remaining.Contains(TutorialStep.ShootTarget));
            if (target != null && target.gameObject.activeSelf != showTarget) target.gameObject.SetActive(showTarget);

            if (inTutorial && !countersArmed) { countersArmed = true; player.ResetTutorialCounters(); }
            if (active && tracker != null && (countersArmed || leftover))
            {
                if (player.LookedDegrees >= config.lookDegrees) tracker.Report(TutorialStep.Look);
                if (player.MovedDistance >= config.moveMeters) tracker.Report(TutorialStep.Move);
                if (inTutorial) tracker.Tick(Time.deltaTime);
            }

            CheckStepDone();
            // 2026-11-29 (사용자 지시 "지점 위치 표시 해주고"): "표적을 맞힌다" 차례에는 참호 앞 표적 자리를 화면에 표시한다
            // (마커는 다른 감독들과 함께 쓰므로 이 감독이 켠 것만 끈다)
            bool markTarget = inTutorial && !tracker.Complete && tracker.Current == TutorialStep.ShootTarget
                && target != null && target.gameObject.activeInHierarchy;
            if (markTarget) { ObjectiveMarker.Set(target.transform.position); targetMarked = true; }
            else if (targetMarked) { ObjectiveMarker.Clear(); targetMarked = false; }
            promptGroup.alpha = Mathf.MoveTowards(promptGroup.alpha, inTutorial && !tracker.Complete ? 1f : 0f, Time.unscaledDeltaTime * 4f);
            remainingGroup.alpha = Mathf.MoveTowards(remainingGroup.alpha, leftover ? 1f : 0f, Time.unscaledDeltaTime * 4f);

            if (inTutorial && !tracker.Complete)
            {
                var step = tracker.Current;
                view.ShowStep($"{Keys(step)}  {text.tutorialSteps[(int)step].prompt}",
                    tracker.ShowHint ? text.tutorialSteps[(int)step].hint : "");
                view.SetProgress(tracker.Cleared, tracker.StepCount);
                float pulse = tracker.Highlight ? 1f + pulseScale * Mathf.Sin(Time.unscaledTime * 6f) : 1f;
                promptBox.localScale = Vector3.one * pulse;
            }
            if (leftover)
            {
                remainingText.text = text.tutorialRemainingHeader + "\n" +
                                     string.Join("\n", tracker.Remaining.Select(s => $"{Keys(s)} {text.tutorialSteps[(int)s].prompt}"));
            }
        }

        string Keys(TutorialStep step)
        {
            var c = player.Controls;
            switch (step)
            {
                case TutorialStep.Look: return UiStyle.Key(text.mouseKeyLabel);
                case TutorialStep.Move: return UiStyle.Key(GameControls.KeyLabel(c.Move).Replace("/", " "));
                case TutorialStep.Stance: return UiStyle.Key(c.Stance);
                case TutorialStep.ShootTarget: return $"{UiStyle.Key(c.Aim)} {UiStyle.Key(c.Fire)}";
                default: return UiStyle.Key(c.Reload);
            }
        }
    }
}
