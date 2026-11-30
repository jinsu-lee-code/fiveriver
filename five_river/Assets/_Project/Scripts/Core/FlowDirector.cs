using FiveRivers.Data;
using UnityEngine;

namespace FiveRivers.Core
{
    // DemoFlow를 씬에서 돌리는 얇은 어댑터. 회차 시계는 timeScale과 무관한 unscaled 시간으로 진행한다.
    [DefaultExecutionOrder(-100)]
    public sealed class FlowDirector : MonoBehaviour
    {
        [SerializeField] FlowConfig config;
        [SerializeField] TankConfig tankConfig;
        [SerializeField] AssistConfig assistConfig;
        [SerializeField] InputGate inputGate;

        public DemoFlow Flow { get; private set; }
        public FlowConfig Config => config;
        public AssistConfig Assist => assistConfig;
        public InputGate InputGate => inputGate;

        // 실패 보조 배율 (GDD 5-4). 원본 데이터는 그대로 두고 쓰는 쪽이 곱한다.
        public float EnemyAccuracyScale => Flow.Checkpoints.AssistApplied ? assistConfig.enemyAccuracy : 1f;
        public float EnemyDamageScale => Flow.Checkpoints.AssistApplied ? assistConfig.enemyDamage : 1f;

        void Awake()
        {
            Flow = new DemoFlow(config, tankConfig, assistConfig);
            DemoFlow.ListenerFailed = Debug.LogException; // keep the run going, but never hide the error
            Flow.PauseReleased += ResumeTime;
            Flow.SectionChanged += OnSectionChanged;
            inputGate.Mode = InputGate.ModeFor(Flow.Section, Flow.IsExpanded);
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // 점검용: -fiverivers-autostart 는 타이틀에서 3초 뒤 회차를 시작한다 (무입력 완주 시간 측정).
        void Start()
        {
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-fiverivers-autostart") >= 0)
            {
                Application.runInBackground = true;
                Invoke(nameof(AutoStart), 3f);
            }
        }
        void AutoStart() { if (!Flow.IsRunning) Flow.StartRun(); }
#endif

        // 평소 게임 시간 배율. 점검 모드(SmokeRunner)만 바꾼다.
        public float BaseTimeScale { get; set; } = 1f;
        // 회차 시계 배율. 점검 모드만 바꾼다 (실제 회차는 항상 1).
        public float ClockScale { get; set; } = 1f;

        // 2026-11-30: 여러 연출이 겹쳐 시계를 멈출 때(구간 끝 컷 안에서 박격포 장면이 시작됨) "멈추기 전 값"을 저장했다 되돌리는
        // 방식은 0 을 저장해 시계가 영영 멈췄다. 새 코드는 누가 붙들고 있는지 세는 이 방식을 쓴다 — 하나라도 붙들면 멈춘다.
        readonly System.Collections.Generic.HashSet<object> clockHolds = new System.Collections.Generic.HashSet<object>();
        public bool ClockHeld => clockHolds.Count > 0;
        public void HoldClock(object who, bool hold)
        {
            if (who == null) return;
            if (hold) clockHolds.Add(who); else clockHolds.Remove(who);
        }

        void Update()
        {
            Flow.Tick(clockHolds.Count > 0 ? 0f : Time.unscaledDeltaTime * ClockScale);
        }

        void OnDestroy()
        {
            Time.timeScale = 1f;
        }

        // 일시정지 중 회차 시계의 동작은 DemoFlow가 모드별로 처리한다.
        public void SetPaused(bool paused)
        {
            Flow.SetPaused(paused);
            Time.timeScale = Flow.Paused ? 0f : BaseTimeScale;
        }

        void ResumeTime() => Time.timeScale = BaseTimeScale;

        void OnSectionChanged(FlowTransition t)
        {
            if (!Flow.Paused) Time.timeScale = BaseTimeScale;
            inputGate.Mode = InputGate.ModeFor(t.To, Flow.IsExpanded);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            Debug.Log($"[Flow] {t.From} -> {t.To} ({t.Reason}) run {t.Time:0.0}s real {Time.realtimeSinceStartup:0.0}s");
#endif
        }
    }
}
