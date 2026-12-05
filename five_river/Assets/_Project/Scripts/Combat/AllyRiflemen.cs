using System.Collections.Generic;
using FiveRivers.Audio;
using FiveRivers.Core;
using FiveRivers.Data;
using FiveRivers.Narrative;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace FiveRivers.Combat
{
    // 2026-11-29 (사용자 지시 "AI끼리 서로 쏘고 죽이는 거 집어넣어"): 이름 없는 국군 소총수 몇 명이 방어 구간(정찰 · 주 공세 ·
    // 서쪽 공세)에 참호에 선다. 적과 서로 쏘고, 적의 총탄에 맞으면 쓰러져 그 자리에 남는다.
    //  - 이름 있는 인물(박용팔 · 분대장 · 최만수 · 탄약수)은 이야기 때문에 죽지 않는다. 그들은 AllyCombatant 그대로(적탄에 움찔만 한다).
    //  - 소총수는 AllyCombatant 가 아니다: AllyCombatant 를 찾는 다른 장면 코드(고지 전진 · 대사 · 포격)가 끌고 가지 않게,
    //    참호의 국군 한 명(Ally_2)의 모델을 런타임에 복제해 스크립트를 걷어 내고(AlliedRifleFit 자료만 남김) 여기서 직접 움직인다.
    //  - 일반판(IsExpanded)에서만 나온다. 전시용 짧은 흐름은 그대로.
    //  - 처치 수 · 점수 표시 없음(핵심 규칙). 쓰러짐은 최만수의 것과 같은 방식(A_KPA_Death_01 + PoseBlendIn + LyingBodyRest + FallenPose).
    public sealed class AllyRiflemen : MonoBehaviour
    {
        // ---- 값 (BALANCE.md 2-1d) ----
        public static bool Enabled = true;
        public static int ScoutMen = 3, AssaultMen = 4, WestMen = 3;
        // 소총수가 겨눈 한 발이 적을 쓰러뜨릴 확률 (이름 있는 아군은 WaveConfig.allyKillChance 0.2). 같은 "플레이어의 몫" 규칙을 지난 뒤에 굴린다.
        public static float KillChance = 0.12f;
        // 플레이어 쪽이 아닌 참호 쪽으로 간 적의 한 발 가운데 이 몫은 이 소총수들에게 간다(더 가까울 때)
        public static float EnemyRoundShare = 0.8f;
        // 그 한 발이 막히지 않고 닿았을 때 소총수가 쓰러질 확률
        public static float EnemyHitChance = 0.025f;
        // 한 구간에 쓰러질 수 있는 수 · 구간 시작 뒤 처음 쓰러지기까지 · 쓰러짐 사이 간격(초). 항상 한 명은 남는다.
        public static int MaxLosses = 2;
        public static float GraceSeconds = 15f, LossGapSeconds = 12f;
        public static float ScanEvery = 0.45f, MaxRange = 100f;
        // 참호를 따라 서는 자리 (x). z · 높이는 기준 아군의 것을 따른다. 박용팔 -6.5 · 탄약 상자 5 · 최만수 -14 · 분대장 11 · 탄약수 16 · 담요 -9.5 를 피했다.
        // 2026-11-29 (최종 검수): 플레이어 시작 자리(x 0)에서 3 m 넘게, 탄약 상자(-3 · 5 · 17.5)에서 1.5 m 넘게, 최만수 · 담요(-14 · -9.5)에서 5 m 넘게 뗐다.
        static readonly float[] SlotX = { 3.4f, 7.8f, 13.6f, -3.9f };
        public static float KneelYawOffset = -33.6f;   // AllyCombatant.rifleYawOffset 과 같다 (Fire_Crouch)
        public static float TurnSpeed = 160f;
        public static float FallBlend = 0.32f, FallStart = 1.55f;   // MansuFallStart / MansuFallBlend 와 같다 (무릎 자세에서 쓰러짐)

        // ---- 순수 판정 (테스트) ----
        public enum Step { Keep, ClearAll, Fresh, TopUp, ClearLiving }
        public readonly struct Deployment
        {
            public readonly Step step;
            public readonly int count;
            public Deployment(Step step, int count) { this.step = step; this.count = count; }
        }

        // 구간이 바뀔 때 무엇을 하는가
        public static Deployment PlanFor(FlowSection section, bool expanded)
        {
            if (!expanded) return new Deployment(Step.ClearAll, 0);
            switch (section)
            {
                // 2026-11-29 (사용자 지시 "빌드 실행했을 때의 화면이 … 어떤 게임인지 감이 안 와"): 시작 화면 뒤 참호에도 소총수가 들판을 겨누고 있다.
                // 회차가 시작되면(조작 학습) 치운다 — 그 순간은 날짜 화면(검은 화면)이 가린다.
                case FlowSection.Title: return new Deployment(Step.Fresh, ScoutMen);
                case FlowSection.Tutorial: return new Deployment(Step.ClearAll, 0);
                case FlowSection.Scout: return new Deployment(Step.Fresh, ScoutMen);
                case FlowSection.Assault: return new Deployment(Step.TopUp, AssaultMen);   // 살아 있는 사람은 남고, 쓰러진 자리는 새 사람이 선다
                // 2026-11-29 (최종 검수): 재정비 내내 참호에 있던 사람이 서쪽 공세 시작에 깜박이며 바뀌지 않게, 산 사람은 남고 빈 자리만 채운다
                case FlowSection.WestAssault: return new Deployment(Step.TopUp, WestMen);
                // 고지 돌격은 플레이어가 아직 참호 끝에서 보고 있으니 그대로 두고(싸우지는 않는다), 새벽(정상)에 가서 산 사람만 치운다. 쓰러진 몸은 남는다.
                case FlowSection.Dawn: return new Deployment(Step.ClearLiving, 0);
                // 임무 2 (2026-12-02): 다부동 참호의 소총수는 남지 않는다
                default: return new Deployment(section.IsMission2() ? Step.ClearAll : Step.Keep, 0);
            }
        }

        // 지금 한 명이 쓰러져도 되는가: 구간 시작 뒤 잠시 지나야 하고, 구간당 상한 · 쓰러짐 사이 간격이 있고, 항상 한 명은 남는다.
        public static bool MayFall(int losses, int living, float sectionAge, float sinceLastLoss, bool cutsceneOrPaused)
        {
            if (cutsceneOrPaused) return false;
            if (living < 2) return false;
            if (losses >= MaxLosses) return false;
            return sectionAge >= GraceSeconds && sinceLastLoss >= LossGapSeconds;
        }

        public static bool IsFightSection(FlowSection s) => s == FlowSection.Scout || s == FlowSection.Assault || s == FlowSection.WestAssault;

        // ---- 소총수 한 명 ----
        sealed class Man
        {
            public GameObject go;
            public Collider body;   // 몸통 캡슐 (플레이어 몸과는 부딪히지 않게 — IgnorePlayer)
            public Animator anim;
            public Transform weapon, muzzle;
            public AllyRiflePose pose;
            public int slot;
            public Vector3 watch;
            public EnemyAgent target;
            public float nextShot, nextScan, cueAt, recoilAt = -100f, flinchUntil;
            public bool pending, dead, aimSet;
            public Vector3 aimDir;
            public HeadBow bow;
            public PlayableGraph graph;
            public GameObject droppedRifle;
            public float builtAt, floorY;
            public bool grounded, rearRight;
        }

        static readonly int CrouchId = Animator.StringToHash("Crouch");
        static readonly int FireId = Animator.StringToHash("Fire");

        readonly List<Man> men = new List<Man>();
        EnemyDirector owner;
        FlowDirector director;
        WaveConfig config;
        LevelPoints points;
        Effects effects;
        PlayerHealth playerHealth;
        AudioDirector audioDirector;
        Transform root, holder, source;
        AnimationClip fallClip;
        bool fallLooked;
        int losses;
        float lastLoss = -100f, sectionStart;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public static int DebugFallen, DebugKills;
#endif

        // 2026-11-29 (최종 검수): 사격 규율(FireDiscipline)이 소총수에게 총구를 겨누는 것도 막도록, 산 소총수의 몸을 모아 둔다
        public static readonly List<Transform> LivingBodies = new List<Transform>();
        static void Register(Transform t) { if (t != null && !LivingBodies.Contains(t)) LivingBodies.Add(t); }
        static void Unregister(Transform t) { LivingBodies.Remove(t); }
        public static bool IsRiflemanCollider(Collider c)
        {
            if (c == null) return false;
            foreach (var b in LivingBodies) if (b != null && c.transform.IsChildOf(b)) return true;
            return false;
        }

        public int Living
        {
            get { int n = 0; foreach (var m in men) if (!m.dead && m.go != null) n++; return n; }
        }
        public int Fallen
        {
            get { int n = 0; foreach (var m in men) if (m.dead && m.go != null) n++; return n; }
        }

        public void Init(EnemyDirector enemies, FlowDirector flow, WaveConfig waveConfig, LevelPoints levelPoints, Effects fx, PlayerHealth health)
        {
            owner = enemies; director = flow; config = waveConfig; points = levelPoints; effects = fx; playerHealth = health;
            audioDirector = FindFirstObjectByType<AudioDirector>();
            root = new GameObject("AllyRiflemen").transform;
            holder = new GameObject("RiflemanHolder").transform;
            holder.SetParent(root, false);
            holder.gameObject.SetActive(false);   // 복제는 여기서 스크립트를 걷어 낸 뒤에 꺼내 쓴다 (복제본의 Awake 가 돌지 않게)
        }

        void OnDestroy()
        {
            LivingBodies.Clear();
            foreach (var m in men) if (m.graph.IsValid()) m.graph.Destroy();
            men.Clear();
            if (root != null) Destroy(root.gameObject);
        }

        // ---- 구간 ----
        public void OnSection(FlowSection section)
        {
            if (owner == null) return;
            sectionStart = Time.time;
            Apply(Enabled ? PlanFor(section, director.Flow.IsExpanded) : new Deployment(Step.ClearAll, 0));
        }

        // 체크포인트 복구: 그 구간의 싸움을 다시 하므로 새로 세운다
        public void OnRetry(FlowSection section)
        {
            if (owner == null) return;
            sectionStart = Time.time;
            var plan = Enabled ? PlanFor(section, director.Flow.IsExpanded) : new Deployment(Step.ClearAll, 0);
            if (plan.step == Step.TopUp) plan = new Deployment(Step.Fresh, plan.count);
            Apply(plan);
        }

        void Apply(Deployment plan)
        {
            switch (plan.step)
            {
                case Step.ClearAll: ClearMen(false); break;
                case Step.ClearLiving: ClearMen(true); break;
                case Step.Fresh: ClearMen(false); ResetLosses(); Fill(plan.count); break;
                // 2026-11-29 (최종 검수): 쓰러진 몸은 치우지 않는다(눈앞에서 사라지지 않게). 그 자리는 비지 않으므로 남은 자리만 채운다.
                case Step.TopUp: ResetLosses(); Fill(plan.count); break;
            }
        }

        void ResetLosses() { losses = 0; lastLoss = -100f; }

        void ClearMen(bool livingOnly)
        {
            for (int i = men.Count - 1; i >= 0; i--)
            {
                var m = men[i];
                if (livingOnly && m.dead && m.go != null) continue;
                Remove(m);
                men.RemoveAt(i);
            }
        }

        void ClearDead()
        {
            for (int i = men.Count - 1; i >= 0; i--)
                if (men[i].dead) { Remove(men[i]); men.RemoveAt(i); }
        }

        void Remove(Man m)
        {
            if (m.go != null) Unregister(m.go.transform);
            if (m.graph.IsValid()) m.graph.Destroy();
            if (m.droppedRifle != null) Destroy(m.droppedRifle);
            if (m.go != null) Destroy(m.go);
        }

        // 2026-11-29: 시작 화면에서는 가장 가까운 소총수를 렌즈에서 조금 더 떨어진 자리(x 5.8)에 세운다 — x 3.4 에서는
        // 카메라 쪽으로 뻗은 뒷다리가 원근으로 과하게 커 보였다 (시작 화면에서만, 회차가 시작되면 다시 세운다)
        public const float TitleNearX = 5.8f;

        void Fill(int count)
        {
            int living = Living;
            for (int slot = 0; slot < SlotX.Length && living < count; slot++)
            {
                bool taken = false;
                foreach (var m in men) if (m.slot == slot && m.go != null) { taken = true; break; }
                if (taken) continue;
                var man = Build(slot);
                if (man == null) continue;
                men.Add(man);
                living++;
            }
        }

        // ---- 만들기: 참호의 국군 모델을 복제한다 ----
        Transform Source()
        {
            if (source != null) return source;
            AllyCombatant fallback = null;
            foreach (var ally in FindObjectsByType<AllyCombatant>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (ally.name == "Ally_2") { source = ally.transform; return source; }
                if (ally.name != "ParkYongpal" && ally.name != "Ally_1" && fallback == null) fallback = ally;
            }
            if (fallback != null) source = fallback.transform;
            return source;
        }

        Man Build(int slot)
        {
            var src = Source();
            if (src == null || root == null) return null;
            float x = slot == 0 && director != null && director.Flow.Section == FlowSection.Title ? TitleNearX : SlotX[slot];
            var position = new Vector3(x, src.position.y, src.position.z);
            if (!Physics.Raycast(position + Vector3.up * 1.5f, Vector3.down, out var floor, 3f, WorldQuery.Solid, QueryTriggerInteraction.Ignore)) return null;
            position.y = floor.point.y;
            var forward = AllyCombatant.ApproachDirection(position, points, Vector3.forward);

            var go = Instantiate(src.gameObject, holder);   // holder 는 꺼져 있어 복제본의 Awake · OnEnable 이 돌지 않는다
            go.name = "Rifleman_" + (slot + 1);
            foreach (var behaviour in go.GetComponentsInChildren<MonoBehaviour>(true))
                if (behaviour != null && !(behaviour is AlliedRifleFit) && !(behaviour is AnimationEventSink) && !(behaviour is CharacterAnimationEvents)) DestroyImmediate(behaviour);   // 2026-12-05: 사격 클립의 'Fire' 이벤트 받을 곳은 남긴다 (없으면 쏠 때마다 오류)
            // 2026-11-29 (최종 검수): 몸통 캡슐(이름 있는 아군과 같은 레이어 0)은 남긴다 — 플레이어가 몸을 뚫고 지나가거나 탄이 몸을 지나 뒤의 적을 맞히지 않게
            var keep = go.GetComponent<CapsuleCollider>();
            foreach (var collider in go.GetComponentsInChildren<Collider>(true)) if (collider != keep) DestroyImmediate(collider);
            // 2026-11-29 (시연 영상 통플레이): 재정비에 x −3.9 에서 무릎 쏴 하는 소총수가 1.8 m 참호를 막아 최만수에게 가지 못했다(사람이 해도 같다).
            // 캡슐은 탄 · 사격 군기 판정에 그대로 쓰고, 플레이어 몸(CharacterController)과만 부딪히지 않게 한다 — 곁을 비집고 지나간다.
            // (2026-12-05: 무시 설정은 켜진 콜라이더끼리만 걸린다 — 아래 SetActive(true) 뒤에서 건다)
            foreach (var body in go.GetComponentsInChildren<Rigidbody>(true)) DestroyImmediate(body);
            var anim = go.GetComponentInChildren<Animator>(true);
            var weapon = go.transform.Find("AlliedM1");
            var muzzle = weapon != null ? weapon.Find("Socket_Muzzle") : null;
            if (anim == null || !anim.isHuman || weapon == null || muzzle == null) { Destroy(go); return null; }

            go.transform.SetParent(root, false);
            go.transform.SetPositionAndRotation(position, Quaternion.LookRotation(forward, Vector3.up) * Quaternion.Euler(0f, -KneelYawOffset, 0f));
            go.SetActive(true);
            IgnorePlayer(keep);
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            anim.SetBool(CrouchId, true);   // 무릎 쏴 (AllyCombatant 의 Posture(false))

            Register(go.transform);
            var man = new Man
            {
                builtAt = Time.time,
                go = go, body = keep, anim = anim, weapon = weapon, muzzle = muzzle, slot = slot,
                pose = new AllyRiflePose(anim, go.transform, weapon),
                watch = position + forward * 30f + Vector3.up * 1.4f,
                nextShot = Time.time + Random.Range(config.fireIntervalMin, config.fireIntervalMax) * 0.5f + slot * 0.3f,
                nextScan = Time.time + Random.value * ScanEvery,
            };
            return man;
        }

        // 2026-12-05 (API 회귀 검토): 무시 설정은 어느 한쪽 콜라이더가 꺼졌다 켜지면 풀린다 — 순간이동(Teleport)이 CharacterController 를
        // 껐다 켜므로 매 프레임 풀렸는지 보고 다시 건다 (켜진 콜라이더끼리만 걸린다)
        CharacterController playerBody;
        void IgnorePlayer(Collider c)
        {
            if (c == null || playerHealth == null) return;
            if (playerBody == null) playerBody = playerHealth.GetComponent<CharacterController>();
            if (playerBody == null || !playerBody.enabled || !c.enabled || !c.gameObject.activeInHierarchy) return;
            if (!Physics.GetIgnoreCollision(c, playerBody)) Physics.IgnoreCollision(c, playerBody, true);
        }

        // ---- 매 프레임 ----
        bool Active()
        {
            var flow = director.Flow;
            return flow.IsRunning && !flow.Paused && !flow.CombatLocked && Time.timeScale > 0f && playerHealth.Current > 0f
                && (IsFightSection(flow.Section) || AllyCombatant.ExtraFight) && !owner.HoldFire && CutsceneRig.Running == 0;
        }

        void Update()
        {
            if (men.Count == 0 || director == null || director.Flow.Paused) return;
            bool active = Active();
            float now = Time.time;
            for (int i = men.Count - 1; i >= 0; i--)
            {
                var m = men[i];
                if (m.go == null) { men.RemoveAt(i); continue; }
                IgnorePlayer(m.body);
                if (!m.dead) Think(m, active, now);
            }
        }

        void Think(Man m, bool active, float now)
        {
            if (m.bow != null && now >= m.flinchUntil) { m.bow.Release(0.3f); m.bow = null; }
            if (!active) { m.target = null; m.pending = false; }
            else if (m.target == null || !m.target.Alive || m.target.Retreating)
            {
                m.target = null;
                if (now >= m.nextScan) { m.nextScan = now + ScanEvery; m.target = Pick(m); }
            }
            var t = m.go.transform;
            var aimAt = m.target != null ? AimPoint(m.target) : m.watch;
            var look = aimAt - t.position; look.y = 0f;
            var want = t.rotation;
            if (look.sqrMagnitude > 0.01f) want = Quaternion.LookRotation(look) * Quaternion.Euler(0f, -KneelYawOffset, 0f);
            t.rotation = Quaternion.RotateTowards(t.rotation, want, TurnSpeed * Time.deltaTime);
            if (m.target == null || m.pending || now < m.nextShot || Quaternion.Angle(t.rotation, want) > 8f) return;
            if (!CanSee(m, m.target)) { m.target = null; m.nextScan = now + 0.2f; m.nextShot = now + 0.25f; return; }
            m.anim.SetTrigger(FireId);
            m.pending = true;
            m.cueAt = now + 0.1f;
            m.nextShot = now + Random.Range(config.fireIntervalMin, config.fireIntervalMax) * 1.15f;
        }

        static Vector3 AimPoint(EnemyAgent e) => e.transform.position + Vector3.up * (e.Standing ? 1.25f : 0.75f);

        EnemyAgent Pick(Man m)
        {
            EnemyAgent best = null;
            float range = Mathf.Min(config.sightRange, MaxRange);
            float distance = range * range;
            var from = m.go.transform.position;
            var enemies = owner.ActiveEnemies;
            for (int i = 0; i < enemies.Count; i++)
            {
                var e = enemies[i];
                if (e == null || !e.Alive || e.Retreating) continue;
                float d = (e.transform.position - from).sqrMagnitude;
                if (owner.AimsAtPlayer(e)) d *= 6f;   // 플레이어를 겨누는 적은 플레이어의 몫: 다른 적을 먼저
                if (d >= distance || !CanSee(m, e)) continue;
                best = e; distance = d;
            }
            return best;
        }

        bool CanSee(Man m, EnemyAgent e)
        {
            var origin = m.muzzle.position;
            var aim = AimPoint(e);
            if ((aim - origin).sqrMagnitude > config.sightRange * config.sightRange) return false;
            return !Physics.Linecast(origin, aim, out var hit, WorldQuery.All, QueryTriggerInteraction.Ignore)
                || hit.collider.GetComponentInParent<EnemyAgent>() == e;
        }

        // 어깨에 댄 소총: 팔 · 소총은 애니메이터 뒤(LateUpdate)에 놓는다. 쏘는 순간(cueAt)의 불꽃 · 소리 · 흙 튐도 여기서.
        void LateUpdate()
        {
            if (men.Count == 0 || director == null) return;
            float now = Time.time;
            bool active = Active();
            foreach (var m in men)
            {
                if (m.dead || m.go == null) continue;
                FitLegs(m);
                var want = m.target != null ? AimPoint(m.target) : m.watch;
                m.pose.Apply(Steady(m, want), 0.022f * Mathf.Exp(-(now - m.recoilAt) * 24f));
                if (!m.pending || now < m.cueAt) continue;
                m.pending = false;
                if (!active || m.target == null || !m.target.Alive || m.target.Retreating || !CanSee(m, m.target)) continue;
                Cue(m);
            }
        }

        // ---- 무릎 쏴 다리 (2026-11-29 사용자 지적: 시작 화면 소총수 뒷다리가 "인체해부학적이나 물리적으로 나올 수 있는 길이냐") ----
        // 측정: 국군 무릎 쏴 클립을 그대로 쓰면 몸이 바닥에서 약 15 cm 떠(뒷무릎 0.15 m · 양발 끝 0.15 m 위) 뒷발이 정강이와
        // 일직선(16°)으로 뒤로 뻗어, 정강이 + 군화가 하나의 긴 다리(무릎에서 군화 끝 0.55 m, 정강이 뼈의 1.6배)로 보였다.
        //  1) 자세가 잡힌 뒤 한 번, 뒷무릎과 앞발 끝이 땅에 닿도록 몸을 내린다.
        //  2) 매 프레임(애니메이터 뒤) 뒷발을 세워 발가락으로 땅을 딛게 한다(뒤꿈치가 들린 실제 무릎 쏴 자세).
        public static float KneeOnGround = 0.06f, ToeOnGround = 0.03f, SettleSeconds = 0.8f;
        // 발목 높이 = 발 길이(발목 → 발볼) × 이 값: 1 에 가까울수록 발이 수직으로 선다
        public static float AnkleOverToes = 0.92f;
        static readonly RaycastHit[] floorHits = new RaycastHit[8];

        static float FloorBelow(Man m, Vector3 p)
        {
            int n = Physics.RaycastNonAlloc(p + Vector3.up * 0.6f, Vector3.down, floorHits, 2.5f, WorldQuery.Solid, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue, y = p.y;
            for (int i = 0; i < n; i++)
            {
                var h = floorHits[i];
                if (h.collider == null || h.collider.transform.IsChildOf(m.go.transform)) continue;
                if (h.distance < best) { best = h.distance; y = h.point.y; }
            }
            return y;
        }

        // 내려야 할 높이: 뒷무릎과 앞발 끝 가운데 땅에 먼저 닿는 쪽까지 (위로 올리지는 않는다)
        public static float LowerBy(float kneeGap, float toeGap)
            => Mathf.Clamp(Mathf.Min(kneeGap - KneeOnGround, toeGap - ToeOnGround), 0f, 0.3f);

        // 발가락으로 딛는 발 방향: 발목에서 뒤쪽 아래로, 발 길이 len 이 땅(ankleHeight 아래)에 닿게
        public static Vector3 TuckedFoot(Vector3 backward, float ankleHeight, float len)
        {
            float down = Mathf.Clamp(ankleHeight, 0f, len * 0.97f);
            float along = Mathf.Sqrt(Mathf.Max(0f, len * len - down * down));
            return backward * along + Vector3.down * down;
        }

        void FitLegs(Man m)
        {
            var a = m.anim;
            var kneeL = a.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
            var kneeR = a.GetBoneTransform(HumanBodyBones.RightLowerLeg);
            if (kneeL == null || kneeR == null) return;
            if (!m.grounded)
            {
                if (Time.time - m.builtAt < SettleSeconds) return;
                m.grounded = true;
                m.rearRight = kneeR.position.y < kneeL.position.y;
                var rearKnee = m.rearRight ? kneeR : kneeL;
                var frontToes = a.GetBoneTransform(m.rearRight ? HumanBodyBones.LeftToes : HumanBodyBones.RightToes);
                var rearFoot = a.GetBoneTransform(m.rearRight ? HumanBodyBones.RightFoot : HumanBodyBones.LeftFoot);
                if (frontToes == null || rearFoot == null) return;
                m.floorY = FloorBelow(m, rearFoot.position);
                float kneeGap = rearKnee.position.y - FloorBelow(m, rearKnee.position);
                float toeGap = frontToes.position.y - FloorBelow(m, frontToes.position);
                m.go.transform.position += Vector3.down * LowerBy(kneeGap, toeGap);
                return;   // 뼈는 다음 프레임에 새 높이로 계산된다
            }
            var knee = m.rearRight ? kneeR : kneeL;
            var foot = a.GetBoneTransform(m.rearRight ? HumanBodyBones.RightFoot : HumanBodyBones.LeftFoot);
            var toes = a.GetBoneTransform(m.rearRight ? HumanBodyBones.RightToes : HumanBodyBones.LeftToes);
            if (foot == null || toes == null) return;
            // 정강이: 무릎은 땅에 둔 채, 발가락을 세운 만큼 발목을 들어 비스듬히 올린다
            var shin = foot.position - knee.position;
            float shinLen = shin.magnitude;
            var back = new Vector3(shin.x, 0f, shin.z);
            if (shinLen < 0.01f || back.sqrMagnitude < 1e-4f) return;
            back.Normalize();
            float footLen = Vector3.Distance(toes.position, foot.position);
            if (footLen < 0.01f) return;
            float lift = Mathf.Clamp(m.floorY + ToeOnGround + footLen * AnkleOverToes - knee.position.y, -shinLen * 0.9f, shinLen * 0.9f);
            var shinWant = back * Mathf.Sqrt(shinLen * shinLen - lift * lift) + Vector3.up * lift;
            knee.rotation = Quaternion.FromToRotation(shin, shinWant) * knee.rotation;
            // 발: 발목에서 거의 곧장 아래로 (발바닥이 뒤를 보고 뒤꿈치가 들린다)
            var ankle = foot.position;
            var footNow = toes.position - ankle;
            var footWant = TuckedFoot(back, ankle.y - m.floorY - ToeOnGround, footLen);
            foot.rotation = Quaternion.FromToRotation(footNow, footWant) * foot.rotation;
            // 발가락: 앞(무릎 쪽)으로 꺾여 땅에 붙는다
            toes.rotation = Quaternion.FromToRotation(footWant, -back) * toes.rotation;
        }

        // 소총이 새 표적으로 한 프레임에 휙 돌지 않게 (AllyCombatant.SteadyAim 과 같다)
        static Vector3 Steady(Man m, Vector3 want)
        {
            var from = m.go.transform.position + m.go.transform.up * 1.4f;
            var dir = want - from; float far = dir.magnitude;
            if (far < 0.01f) return want;
            dir /= far;
            m.aimDir = m.aimSet && AllyCombatant.AimTurnSpeed > 0f
                ? Vector3.RotateTowards(m.aimDir, dir, AllyCombatant.AimTurnSpeed * Mathf.Deg2Rad * Time.deltaTime, 0f) : dir;
            m.aimSet = true;
            return from + m.aimDir * far;
        }

        void Cue(Man m)
        {
            effects.Spawn(EffectKind.MuzzleFlashM1, m.muzzle.position, m.muzzle.rotation);
            if (audioDirector != null) audioDirector.PlaySpatial("SFX_M1_Fire", m.muzzle.position);
            m.recoilAt = Time.time;
            var target = m.target;
            // 빗나간 탄은 표적 곁 땅에 튄다 (AllyCombatant 와 같다)
            var ground = target.transform.position + target.transform.right * Random.Range(0.7f, 1.4f);
            if (Physics.Raycast(ground + Vector3.up * 2f, Vector3.down, out var hit, 4f, WorldQuery.All, QueryTriggerInteraction.Ignore)
                && hit.collider.GetComponentInParent<EnemyAgent>() == null && hit.collider.GetComponentInParent<PlayerHealth>() == null)
                effects.Spawn(EffectKind.ImpactDirt, hit.point, Quaternion.LookRotation(hit.normal));
            owner.RiflemanShotAt(target, m.go.transform.position + Vector3.up * 1.0f);
        }

        // ---- 적이 쏜다 ----
        // 가장 가까운 산 소총수 (적의 눈길 · 한 발의 목표). 없으면 false.
        public bool NearestPoint(Vector3 from, out Vector3 point, out float sqrDistance)
        {
            point = default; sqrDistance = float.MaxValue;
            Man best = null;
            foreach (var m in men)
            {
                if (m.dead || m.go == null) continue;
                float d = (m.go.transform.position - from).sqrMagnitude;
                if (d < sqrDistance) { sqrDistance = d; best = m; }
            }
            if (best == null) return false;
            point = best.go.transform.position + Vector3.up * 1.0f;
            return true;
        }

        Man Nearest(Vector3 from)
        {
            Man best = null; float distance = float.MaxValue;
            foreach (var m in men)
            {
                if (m.dead || m.go == null) continue;
                float d = (m.go.transform.position - from).sqrMagnitude;
                if (d < distance) { distance = d; best = m; }
            }
            return best;
        }

        // 참호 쪽으로 간 적의 한 발 (EnemyDirector.ShotAtAllies). 소총수가 이름 있는 아군보다 가까우면 이 쪽으로 오고 true.
        public bool EnemyRound(Vector3 shooter, Vector3 muzzle, float namedAllySqrDistance)
        {
            if (men.Count == 0) return false;
            var m = Nearest(shooter);
            if (m == null || (m.go.transform.position - shooter).sqrMagnitude >= namedAllySqrDistance) return false;
            if (Random.value > EnemyRoundShare) return true;
            var chest = m.go.transform.position + Vector3.up * 0.9f;
            // 플레이어 얼굴 바로 옆에 떨어지면 플레이어를 쏜 것처럼 보인다
            if ((chest - owner.PlayerEye).sqrMagnitude < 9f) return true;
            if (Physics.Linecast(muzzle, chest, out var wall, WorldQuery.Solid, QueryTriggerInteraction.Ignore) && !wall.collider.transform.IsChildOf(m.go.transform))
            {
                effects.Spawn(EffectKind.ImpactDirt, wall.point, Quaternion.LookRotation(wall.normal));   // 흙 · 모래주머니에 맞는다
                return true;
            }
            bool paused = director.Flow.Paused || CutsceneRig.Running > 0;
            if (Random.value < EnemyHitChance && MayFall(losses, Living, Time.time - sectionStart, Time.time - lastLoss, paused))
            {
                Fall(m, muzzle);
                return true;
            }
            // 스쳐 간다: 곁 땅에 흙이 튀고 움찔한다
            var miss = chest + new Vector3(Random.Range(-1.4f, 1.4f), Random.Range(-0.7f, -0.2f), Random.Range(-1.4f, 1.4f));
            if (Physics.Linecast(muzzle, miss, out var dirt, WorldQuery.All, QueryTriggerInteraction.Ignore)
                && dirt.collider.GetComponentInParent<PlayerHealth>() == null)
                effects.Spawn(EffectKind.ImpactDirt, dirt.point, Quaternion.LookRotation(dirt.normal));
            Flinch(m);
            return true;
        }

        void Flinch(Man m)
        {
            if (m.bow != null) return;
            m.bow = HeadBow.On(m.go.transform, 18f, 0.15f);
            m.flinchUntil = Time.time + 0.5f;
            m.nextShot = Mathf.Max(m.nextShot, Time.time + 0.7f);
        }

        // ---- 쓰러짐 (최만수와 같은 방식) ----
        AnimationClip FallClip()
        {
            if (fallLooked) return fallClip;
            fallLooked = true;
            var controller = owner.EnemyControllerForClips();
            if (controller == null) return null;
            AnimationClip any = null;
            foreach (var clip in controller.animationClips)
            {
                if (clip == null) continue;
                if (clip.name.Contains("Death_01")) { fallClip = clip; break; }
                if (any == null && clip.name.Contains("Death")) any = clip;
            }
            if (fallClip == null) fallClip = any;
            return fallClip;
        }

        void Fall(Man m, Vector3 from)
        {
            m.dead = true;
            m.target = null; m.pending = false;
            Unregister(m.go.transform);
            var capsule = m.go.GetComponent<CapsuleCollider>();
            if (capsule != null) capsule.enabled = false;   // 누운 몸은 선 사람의 캡슐로 막지 않는다 (다른 시신과 같다)
            losses++; lastLoss = Time.time;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            DebugFallen++;
#endif
            if (m.bow != null) { m.bow.Release(0.05f); m.bow = null; }
            var wound = BloodHits.Chest(m.anim, m.go.transform);
            BloodHits.Wound(wound, wound - from);   // 2026-12-01: 맞은 가슴에서 피가 튄다
            DropRifle(m);
            var clip = FallClip();
            if (clip == null) { m.go.SetActive(false); return; }
            var animator = m.anim;
            PoseBlendIn.Attach(animator, FallBlend);
            m.graph = PlayableGraph.Create("Rifleman fall");
            m.graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
            var output = AnimationPlayableOutput.Create(m.graph, "Body", animator);
            var fall = AnimationClipPlayable.Create(m.graph, clip);
            fall.SetTime(Mathf.Min(FallStart, clip.length * 0.7f));
            output.SetSourcePlayable(fall);
            m.graph.Play();
            LyingBodyRest.Attach(animator);   // 참호 바닥에 눕는다
            FallenPose.Attach(animator);      // 마지막 자세에서 팔이 처지고 고개가 돌아간다
        }

        // 소총은 손에서 떨어져 그 자리에 남는다 (EnemyAgent.DropRifle 과 같다)
        void DropRifle(Man m)
        {
            var rifle = m.weapon;
            if (rifle == null) return;
            rifle.SetParent(root, true);
            rifle.gameObject.layer = 2;   // Ignore Raycast: 시선 · 총탄을 막지 않는다
            var box = rifle.gameObject.AddComponent<BoxCollider>();
            DroppedRifle.FitBox(box, rifle, rifle.GetComponentInChildren<MeshFilter>());
            var rb = rifle.gameObject.AddComponent<Rigidbody>();
            rb.mass = 4f; rb.linearDamping = 0.2f; rb.angularDamping = 0.6f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            var body = m.go.transform;
            rb.linearVelocity = body.right * (Random.value < 0.5f ? -1f : 1f) * Random.Range(1.2f, 1.8f) + body.forward * Random.Range(0.1f, 0.4f) + Vector3.up * 0.3f;
            rb.angularVelocity = Random.insideUnitSphere * 2f;
            DroppedRifle.Attach(rifle.gameObject, rb, box, null);
            m.droppedRifle = rifle.gameObject;
            m.weapon = null;
        }
    }
}
