using System;
using FiveRivers.Data;

namespace FiveRivers.Core
{
    // 회차 진행 규칙 (FLOW.md 3번). 씬을 직접 건드리지 않고 Tick과 보고만 받아 이벤트를 낸다.
    // 전환 시각은 프레임 시각이 아니라 규칙이 정한 시각이며, 한 Tick 안에서 여러 전환이 차례로 일어날 수 있다.
    public sealed class DemoFlow
    {
        // 같은 시각에 걸리면 위쪽이 먼저 (FLOW.md 3-2)
        enum Boundary { None, ForcedEnding, ForcedTank, SectionEnd, TankAttempt, TankDeadline, HardCap }

        readonly FlowConfig config;
        readonly TankConfig tank;
        readonly RunClock clock = new RunClock();

        bool goalWhilePaused;
        double sectionStart;
        double silenceGoalAt = -1; // S4 완료 보고 시각, 미보고면 음수
        bool forcedSilence;        // 7:00 강제 전환으로 들어온 정적
        double tankAttemptStart;

        public DemoFlow(FlowConfig config, TankConfig tank, AssistConfig assist)
        {
            this.config = config ? config : throw new ArgumentNullException(nameof(config));
            this.tank = tank ? tank : throw new ArgumentNullException(nameof(tank));
            if (!assist) throw new ArgumentNullException(nameof(assist));
            Checkpoints = new CheckpointState(assist.failThreshold);
        }

        public CheckpointState Checkpoints { get; }
        public int TankFailures { get; private set; }
        public double TankAttemptTime => clock.Elapsed - tankAttemptStart;
        public double TankAttemptLimit => TankFailures == 0 ? tank.attempt1 : tank.attempt2;
        public int TankHitsToStop => tank.hitsToStop;

        // 2026-11-28 (사용자 지시 "얼마나 버텨야 하는지를 보여주고"): 다음 규칙 시각(구간 상한 · 전차 시도 제한 · 강제 전환 중
        // 가장 이른 것)까지 남은 회차 시계 초. 연출 · 일시정지 중에는 시계와 함께 멈춘다. 화면의 남은 시간은 이 값만 쓴다
        // (진행 규칙과 다른 타이머를 따로 두지 않는다). 걸릴 규칙이 없으면 무한대.
        public double TimeToNextBoundary
        {
            get
            {
                if (!IsRunning) return double.PositiveInfinity;
                NextBoundary(out double at);
                return Math.Max(0d, at - clock.Elapsed);
            }
        }

        // 2026-11-29 (사용자 지시 "방어구간 줄이고 … 스토리 몰입 위해 방어전 길이 줄이기"): 정찰 · 주 공세 상한. 일반판은
        // 전용 값(FlowConfig.expandedScoutCap · expandedAssaultCap), 전시판은 종전 s2Cap · s3Cap (BALANCE 1-2 검산 그대로).
        // 화면의 남은 시간 막대(HoldTimerDisplay)도 이 값을 쓴다.
        public float ScoutCap => IsExpanded && config.expandedScoutCap > 0f ? config.expandedScoutCap : config.s2Cap;
        public float AssaultCap => IsExpanded && config.expandedAssaultCap > 0f ? config.expandedAssaultCap : config.s3Cap;
        public float TutorialCap => IsExpanded && config.expandedTutorialCap > 0f ? config.expandedTutorialCap : config.s1Cap;
        public float RegroupCap => config.regroupCap;
        public float WestAssaultCap => config.westAssaultCap;
        // 시연판은 서쪽 공세 뒤 정적 구간을 건너뛰고 바로 전차로 간다
        FlowSection AfterWestAssault => FlowSection.Silence;

        public FlowSection Section { get; private set; } = FlowSection.Title;
        public bool IsExpanded => !config.legacyExhibitMode;
        FlowSection AfterAssault => IsExpanded ? FlowSection.Regroup : FlowSection.Silence;
        // 확장 흐름은 전차 뒤 능선 탈환 → 새벽 보충병 합류 → 결말 (결정 2026-11-09, GDD 머리말)
        FlowSection AfterTank => IsExpanded ? FlowSection.HillAssault : FlowSection.Dawn;
        // 임무 2 는 차례대로, 결말 다음은 시작 화면.
        // 2026-12-05 기획안 2.1판: 캠페인 차례(CampaignOrder)를 따르고 만들지 않은 구간은 건너뛴다 — 지금은 Mission2Next 와 같다
        static FlowSection NextAfter(FlowSection s) => s.CampaignNext();
        public bool IsRunning => Section != FlowSection.Title;
        public double RunTime => clock.Elapsed;
        public double SectionTime => clock.Elapsed - sectionStart;
        public bool Paused { get; private set; }
        public bool TutorialTimedOut { get; private set; }
        public bool ForcedTankTriggered { get; private set; }
        public bool ForcedEndingTriggered { get; private set; }
        public bool EndingStarted { get; private set; }

        // 8:15 이후 · 아군 지원 · 결말 중에는 피해 · 사망 · 재시도를 받지 않는다.
        public bool CombatLocked => ForcedEndingTriggered || Section == FlowSection.AllySupport
            || Section == FlowSection.Dawn || Section == FlowSection.Result || Section == FlowSection.M2Result || Section == FlowSection.M2City || Section == FlowSection.M2Road;

        public event Action<FlowTransition> SectionChanged;
        public event Action EnemiesRetreatRequested;
        public event Action PauseReleased;
        // 체크포인트에서 다시 시작하라 (FLOW.md 4번). 체력 · 탄약 복구, 적 · 투사체 · 효과 · 대사 정리는 씬이 한다.
        public event Action<FlowCheckpoint> RetryRequested;

        public bool StartRun()
        {
            if (IsRunning) return false;
            clock.Reset();
            Paused = false;
            TutorialTimedOut = false;
            ForcedTankTriggered = false;
            ForcedEndingTriggered = false;
            EndingStarted = false;
            Checkpoints.Reset();
            TankFailures = 0;
            Enter(FlowSection.Tutorial, TransitionReason.RunStart);
            return true;
        }

        // 플레이어 사망. 회차 시간 · 실패 횟수는 유지하고 체크포인트로 돌아간다.
        // S2 · S3는 공세를 처음부터 다시 하므로 구간 시간도 다시 잰다. S5는 140초 상한이 재시도를 포함한다.
        public void ReportPlayerDied()
        {
            if (!IsRunning || CombatLocked) return;
            var checkpoint = CheckpointState.For(Section);
            if (checkpoint == FlowCheckpoint.None) return;
            Checkpoints.RecordFailure(checkpoint);
            if (Section == FlowSection.Tank)
            {
                FailTankAttempt();
                return;
            }
            sectionStart = clock.Elapsed;
            RetryRequested?.Invoke(checkpoint);
        }

        // 2026-12-02 (사용자 지시 "데모 버전으로 … 다시시작 같은 기본 ui"): 일시정지 메뉴의 "체크포인트에서 다시". 죽은 것이 아니므로 실패로 세지 않고
        // (실패 보조가 켜지지 않게) 지금 구간의 체크포인트로만 되돌린다. 체크포인트가 없는 구간 · 연출 중에는 할 수 없다.
        public bool CanRetryFromMenu => IsRunning && !CombatLocked && CheckpointState.For(Section) != FlowCheckpoint.None;

        public bool RetryFromMenu()
        {
            if (!CanRetryFromMenu) return false;
            var checkpoint = CheckpointState.For(Section);
            Paused = false;
            if (Section == FlowSection.Tank) tankAttemptStart = clock.Elapsed;
            else sectionStart = clock.Elapsed;
            RetryRequested?.Invoke(checkpoint);
            return true;
        }

        // 2026-12-02 이어하기 (SaveSlot): 새 회차를 열고 저장한 구간 시작으로 바로 간다. 릴리스에서도 동작해야 해서 구간 바로가기(DebugJumpTo,
        // 개발 전용)와 따로 두되, 같은 이동 이유(DebugJump)를 보내 플레이어 자리 · 조작 학습 끝 · 첫 포격 연출 건너뛰기가 똑같이 일어난다.
        // 일반판은 시간 상한이 없어 회차 시계는 0부터 잰다.
        public void ContinueFrom(FlowSection section)
        {
            if (section == FlowSection.Title || section == FlowSection.Tutorial) return;
            if (!IsRunning) StartRun();
            Paused = false;
            TutorialTimedOut = false;
            ForcedTankTriggered = false;
            ForcedEndingTriggered = false;
            EndingStarted = false;
            Enter(section, TransitionReason.DebugJump);
        }

        public void AbortToTitle()
        {
            if (!IsRunning) return;
            Paused = false;
            Enter(FlowSection.Title, TransitionReason.Abort);
        }

        // 기본 회차는 일시정지 중 시계도 멈춘다.
        public void SetPaused(bool paused)
        {
            if (!IsRunning) return;
            Paused = paused;
            if (!paused && goalWhilePaused)
            {
                goalWhilePaused = false;
                ReportGoalMet(Section);
            }
        }

        public void Tick(double unscaledDelta)
        {
            if (!IsRunning || (Paused && IsExpanded) || unscaledDelta <= 0) return;
            AdvanceTo(clock.Elapsed + unscaledDelta);
        }

        // 현재 구간의 완료 조건이 충족됐다 (S1 행동 완료 · S2 · S3 처치 · S4 보충과 연출 끝 · S5 전차 정지).
        // 다른 구간 이름으로 온 늦은 보고는 무시한다.
        public void ReportGoalMet(FlowSection section)
        {
            if (!IsRunning || section != Section) return;
            if (Paused && IsExpanded)
            {
                // 전투 연출이 같은 프레임에 완료된 경우 재개 시 보고를 한 번 소비한다.
                goalWhilePaused = true;
                return;
            }
            switch (Section)
            {
                case FlowSection.Tutorial: Enter(FlowSection.Scout, TransitionReason.GoalMet); break;
                case FlowSection.Scout: Enter(FlowSection.Assault, TransitionReason.GoalMet); break;
                case FlowSection.Assault: Enter(AfterAssault, TransitionReason.GoalMet); break;
                case FlowSection.Regroup: Enter(FlowSection.WestAssault, TransitionReason.GoalMet); break;
                case FlowSection.WestAssault: Enter(AfterWestAssault, TransitionReason.GoalMet); break;
                case FlowSection.HillAssault: Enter(FlowSection.Dawn, TransitionReason.GoalMet); break;
                case FlowSection.Dawn when IsExpanded: Enter(FlowSection.Result, TransitionReason.GoalMet); break;
                case FlowSection.Result when IsExpanded: Enter(NextAfter(FlowSection.Result), TransitionReason.GoalMet); break;   // 2026-12-02 임무 2 로 이어진다 (12-05 캠페인 차례)
                case FlowSection s when s.IsMission2(): Enter(NextAfter(s), TransitionReason.GoalMet); break;
                case FlowSection.Silence:
                    if (silenceGoalAt < 0) silenceGoalAt = clock.Elapsed;
                    AdvanceTo(clock.Elapsed);
                    break;
                case FlowSection.Tank: Enter(AfterTank, TransitionReason.GoalMet); break;
            }
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // 디버그 창(TASKS 1-1b) · 테스트 전용. 구간 경과 시간은 그대로 두고 회차 시계만 옮긴다.
        public void DebugSetRunTime(double runTime)
        {
            if (!IsRunning) return;
            double delta = Math.Max(0, runTime) - clock.Elapsed;
            clock.DebugSet(runTime);
            sectionStart += delta;
            tankAttemptStart += delta;
            if (silenceGoalAt >= 0) silenceGoalAt += delta;
        }

        // 구간 바로가기. 회차 시계를 기준 흐름의 그 구간 시작 시각으로 옮긴다 (BALANCE 1-1 기준 길이).
        public void DebugJumpTo(FlowSection section)
        {
            if (section == FlowSection.Title)
            {
                AbortToTitle();
                return;
            }
            if (!IsRunning) StartRun();
            double time = BaselineStart(section);
            clock.DebugSet(time);
            Paused = false;
            TutorialTimedOut = false;
            ForcedTankTriggered = !IsExpanded && time >= config.forceTankAt;
            ForcedEndingTriggered = false;
            EndingStarted = false;
            Enter(section, TransitionReason.DebugJump);
            AdvanceTo(time);
        }

        public double BaselineStart(FlowSection section)
        {
            double assaultStart = config.s1Base + config.s2Base;
            double regroupStart = assaultStart + config.s3Base;
            double tankStart = regroupStart + config.s4Base;
            double dawnStart = tankStart + config.s5Base;
            // 행동으로 끝나는 추가 구간에는 가상의 기준 시간을 더하지 않는다.
            switch (section)
            {
                case FlowSection.Scout: return config.s1Base;
                case FlowSection.Assault: return assaultStart;
                case FlowSection.Regroup:
                case FlowSection.WestAssault:
                case FlowSection.Silence: return regroupStart;
                case FlowSection.Tank: return tankStart;
                case FlowSection.AllySupport: return tankStart + config.s5Cap;
                case FlowSection.Dawn:
                case FlowSection.HillAssault: return dawnStart;
                case FlowSection.Result: return dawnStart + config.dawnDuration;
                case FlowSection s when s.IsMission2(): return dawnStart + config.dawnDuration;
                default: return 0;
            }
        }
#endif

        void AdvanceTo(double target)
        {
            while (IsRunning)
            {
                Boundary next = NextBoundary(out double at);
                if (next == Boundary.None || at > target) break;
                clock.AdvanceTo(at);
                Apply(next);
            }
            if (IsRunning) clock.AdvanceTo(target);
        }

        Boundary NextBoundary(out double at)
        {
            Boundary best = Boundary.None;
            at = double.PositiveInfinity;

            if (!IsExpanded && !ForcedEndingTriggered && !EndingStarted && config.forceEndingAt < at)
            {
                best = Boundary.ForcedEnding;
                at = config.forceEndingAt;
            }
            if (!IsExpanded && !ForcedTankTriggered && Section <= FlowSection.Silence && config.forceTankAt < at)
            {
                best = Boundary.ForcedTank;
                at = config.forceTankAt;
            }
            double end = SectionEndTime();
            if (end < at)
            {
                best = Boundary.SectionEnd;
                at = end;
            }
            if (Section == FlowSection.Tank && tankAttemptStart + TankAttemptLimit < at)
            {
                best = Boundary.TankAttempt;
                at = tankAttemptStart + TankAttemptLimit;
            }
            if (Section == FlowSection.Silence && ForcedTankTriggered && config.tankEntryDeadline < at)
            {
                best = Boundary.TankDeadline;
                at = config.tankEntryDeadline;
            }
            if (!IsExpanded && config.hardCap < at)
            {
                best = Boundary.HardCap;
                at = config.hardCap;
            }
            return best;
        }

        double SectionEndTime()
        {
            switch (Section)
            {
                case FlowSection.Tutorial: return sectionStart + TutorialCap;
                case FlowSection.Scout: return sectionStart + ScoutCap;
                case FlowSection.Assault: return sectionStart + AssaultCap;
                case FlowSection.Silence:
                    if (forcedSilence) return sectionStart + config.forcedSilence;
                    double end = sectionStart + (IsExpanded && config.expandedSilenceMax > 0f ? config.expandedSilenceMax : config.s4Max);
                    if (silenceGoalAt >= 0) end = Math.Min(end, Math.Max(silenceGoalAt, sectionStart + config.s4Min));
                    return end;
                case FlowSection.Tank: return sectionStart + config.s5Cap;
                case FlowSection.AllySupport: return sectionStart + config.allySupportDuration;
                case FlowSection.Dawn when !IsExpanded: return sectionStart + config.dawnDuration;
                case FlowSection.Result when !IsExpanded: return sectionStart + config.resultDuration;
                // 확장 흐름의 행동 구간은 장면 사건이 끝내 오지 않을 때만 안전 상한으로 넘어간다.
                case FlowSection.Regroup when IsExpanded: return sectionStart + RegroupCap;
                case FlowSection.WestAssault when IsExpanded: return sectionStart + WestAssaultCap;
                case FlowSection.Dawn: return sectionStart + config.dawnCap;
                case FlowSection.HillAssault when IsExpanded: return sectionStart + config.hillAssaultCap;
                case FlowSection.Result: return sectionStart + config.resultCap;
                // 임무 2: 행동으로 끝나는 구간. 장면이 끝내 오지 않을 때만 안전 상한으로 다음 구간
                case FlowSection s when s.IsMission2(): return sectionStart + (config.mission2SectionCap > 0f ? config.mission2SectionCap : 900f);
                default: return double.PositiveInfinity;
            }
        }

        void Apply(Boundary boundary)
        {
            switch (boundary)
            {
                case Boundary.ForcedEnding:
                    ForcedEndingTriggered = true;
                    ReleasePause();
                    if (Section < FlowSection.AllySupport)
                    {
                        RequestRetreatIfCombat();
                        Enter(FlowSection.AllySupport, TransitionReason.ForcedEnding);
                    }
                    break;
                case Boundary.ForcedTank:
                    ForcedTankTriggered = true;
                    ReleasePause();
                    if (Section != FlowSection.Silence)
                    {
                        RequestRetreatIfCombat();
                        Enter(FlowSection.Silence, TransitionReason.ForcedTank);
                    }
                    break;
                case Boundary.SectionEnd:
                    EndSection();
                    break;
                case Boundary.TankAttempt:
                    Checkpoints.RecordFailure(FlowCheckpoint.Tank);
                    FailTankAttempt();
                    break;
                case Boundary.TankDeadline:
                    Enter(FlowSection.Tank, TransitionReason.TankDeadline);
                    break;
                case Boundary.HardCap:
                    Paused = false;
                    Enter(FlowSection.Title, TransitionReason.HardCap);
                    break;
            }
        }

        void EndSection()
        {
            switch (Section)
            {
                case FlowSection.Tutorial:
                    TutorialTimedOut = true;
                    Enter(FlowSection.Scout, TransitionReason.SectionCap);
                    break;
                case FlowSection.Scout:
                    // 생존 정찰병은 주 공세에 합류한다 (씬 처리)
                    Enter(FlowSection.Assault, TransitionReason.SectionCap);
                    break;
                case FlowSection.Assault:
                    EnemiesRetreatRequested?.Invoke();
                    Enter(AfterAssault, TransitionReason.SectionCap);
                    break;
                case FlowSection.Silence:
                    var reason = forcedSilence ? TransitionReason.Timer
                        : silenceGoalAt >= 0 ? TransitionReason.GoalMet
                        : TransitionReason.SectionCap;
                    Enter(FlowSection.Tank, reason);
                    break;
                case FlowSection.Tank:
                    Enter(FlowSection.AllySupport, TransitionReason.SectionCap);
                    break;
                case FlowSection.Regroup:
                    Enter(FlowSection.WestAssault, TransitionReason.SectionCap);
                    break;
                case FlowSection.WestAssault:
                    EnemiesRetreatRequested?.Invoke();
                    Enter(AfterWestAssault, TransitionReason.SectionCap);
                    break;
                case FlowSection.HillAssault:
                    EnemiesRetreatRequested?.Invoke();
                    Enter(FlowSection.Dawn, TransitionReason.SectionCap);
                    break;
                case FlowSection.Dawn when IsExpanded:
                    Enter(FlowSection.Result, TransitionReason.SectionCap);
                    break;
                case FlowSection.Result when IsExpanded:
                    Enter(NextAfter(FlowSection.Result), TransitionReason.SectionCap);
                    break;
                case FlowSection s when s.IsMission2():
                    Enter(NextAfter(s), TransitionReason.SectionCap);
                    break;
                case FlowSection.AllySupport:
                    Enter(AfterTank, TransitionReason.Timer);
                    break;
                case FlowSection.Dawn:
                    Enter(FlowSection.Result, TransitionReason.Timer);
                    break;
                case FlowSection.Result:
                    Enter(FlowSection.Title, TransitionReason.Timer);
                    break;
            }
        }

        // 전차 시도 실패 (시간 초과 · 사망). 기준 횟수면 아군 지원으로 끝내고, 아니면 CP3에서 다시 시도한다.
        void FailTankAttempt()
        {
            TankFailures++;
            if (TankFailures >= tank.supportAfterFails)
            {
                Enter(FlowSection.AllySupport, TransitionReason.TankFailed);
                return;
            }
            tankAttemptStart = clock.Elapsed;
            RetryRequested?.Invoke(FlowCheckpoint.Tank);
        }

        void Enter(FlowSection to, TransitionReason reason)
        {
            var from = Section;
            goalWhilePaused = false;
            Section = to;
            sectionStart = clock.Elapsed;
            if (to == FlowSection.Tank && from != FlowSection.Tank)
            {
                tankAttemptStart = clock.Elapsed;
                TankFailures = 0;
            }
            if (to == FlowSection.Silence)
            {
                silenceGoalAt = -1;
                forcedSilence = reason == TransitionReason.ForcedTank;
            }
            if (to == (IsExpanded ? FlowSection.Result : FlowSection.Dawn)) EndingStarted = true;
            Raise(new FlowTransition(from, to, reason, clock.Elapsed));
        }

        // One listener throwing must not stop the others from hearing the section change: in the 2026-11-17
        // player build a missing shader in the signal flare threw here and the run stalled in that section.
        public static Action<Exception> ListenerFailed;
        void Raise(FlowTransition transition)
        {
            var handlers = SectionChanged;
            if (handlers == null) return;
            foreach (Action<FlowTransition> handler in handlers.GetInvocationList())
            {
                try { handler(transition); }
                catch (Exception e) { ListenerFailed?.Invoke(e); }
            }
        }

        void RequestRetreatIfCombat()
        {
            if (Section == FlowSection.Scout || Section == FlowSection.Assault)
                EnemiesRetreatRequested?.Invoke();
        }

        void ReleasePause()
        {
            if (!Paused) return;
            Paused = false;
            PauseReleased?.Invoke();
        }
    }
}
