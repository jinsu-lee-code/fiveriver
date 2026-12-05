using System;
using FiveRivers.Core;
using FiveRivers.Data;
using UnityEngine;

namespace FiveRivers.Combat
{
    // 1인칭 이동 · 시점 · 자세. 몸(이 오브젝트)이 좌우, 카메라 축이 상하를 돈다.
    [RequireComponent(typeof(CharacterController))]
    [DefaultExecutionOrder(-50)]
    public sealed class PlayerController : MonoBehaviour
    {
        [SerializeField] PlayerConfig config;
        [SerializeField] Transform cameraPivot;
        [SerializeField] InputGate gate;

        [Header("정면 참호 통과 제한 (측면 통로는 유지)")]
        [SerializeField] bool restrictFrontLine;
        [SerializeField] bool allowSidePassage = true;
        [SerializeField] Vector2 frontLineX = new Vector2(-20f, 20f);
        [SerializeField] float frontLineZ = 0.57f;

        // The dawn counterattack opens a single crossing at the east end of the trench.
        float? hillExitX;
        public void SetHillExit(float? x) => hillExitX = x;
        public const float HillExitWest = 10f; // 출구 x 에서 서쪽(전차 자리 쪽)으로 열리는 폭
        CharacterController body;
        float pitch;
        float recoil;
        float recoilVelocity;
        float verticalSpeed;
        float eye;

        public GameControls Controls { get; private set; }
        public InputGate Gate => gate;
        public Transform CameraPivot => cameraPivot;
        public bool Crouched { get; private set; }
        public bool Sprinting { get; private set; }
        public static bool DebugForceSprint; // capture/review tools only
        public static float SpeedCap; // 0 = 제한 없음 (ApproachDirector 가 행렬과 걷는 동안만 건다)
        public bool Aiming { get; set; }
        // 크게 맞은 뒤의 손 떨림 (2026-11-24, WoundAftermathDirector): 시선에 더하는 좌우(x) · 위아래(y) 도. 실제 탄도에도 실린다.
        public Vector2 AimTremor { get; set; }
        public Vector2 MoveInput { get; private set; }
        // 2026-12-01: 확대 조준(바주카 망원 조준경) 동안 시점 감도를 확대 비율만큼 줄인다 (WeaponHolder 가 매 프레임 정한다)
        public float LookZoomScale { get; set; } = 1f;

        // 튜토리얼 행동 판정용 누적 값 (회차 시작 · 복구 때 0)
        public float LookedDegrees { get; private set; }
        public float MovedDistance { get; private set; }

        public event Action StanceChanged;

        // walking rhythm by the ground covered (2026-11-26, GAPS 8): footsteps, rifle sway, head bob and the sprint clip all follow it
        public StepCycle Steps { get; } = new StepCycle();

        void Awake()
        {
            body = GetComponent<CharacterController>();
            Controls = new GameControls();
            Controls.Enable();
            eye = config.standEyeHeight;
            ApplyEye();
        }

        void OnDestroy()
        {
            Controls.Dispose();
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            if (gate.CanLook)
            {
                var d = Controls.Look.ReadValue<Vector2>() * config.lookSensitivity * (Aiming ? config.aimLookScale : 1f) * LookZoomScale * Core.UserGameSettings.Sensitivity;
                if (Core.UserGameSettings.InvertY) d.y = -d.y;   // 2026-12-02 설정: 마우스 감도 · 상하 반전
                transform.Rotate(0f, d.x, 0f);
                pitch = Mathf.Clamp(pitch - d.y, -config.pitchLimit, config.pitchLimit);
                LookedDegrees += d.magnitude;
            }
            // Raycasts in WeaponHolder.Update must see this frame's mouse pitch.
            cameraPivot.localRotation = Quaternion.Euler(pitch - recoil + AimTremor.y, AimTremor.x, 0f);


            MoveInput = gate.CanAct ? Controls.Move.ReadValue<Vector2>() : Vector2.zero;
            if (gate.CanAct && Controls.Stance.WasPressedThisFrame()) SetCrouched(!Crouched);
            Sprinting = gate.CanAct && (Controls.Sprint.IsPressed() && MoveInput.y > 0.1f || DebugForceSprint) && !Aiming;
            if (Sprinting && Crouched) SetCrouched(false);

            float speed = Crouched ? config.crouchSpeed : Sprinting ? config.sprintSpeed : config.walkSpeed;
            if (Aiming) speed *= config.aimSpeedScale;
            if (SpeedCap > 0f) speed = Mathf.Min(speed, SpeedCap); // 2026-11-30 전체판 오프닝: 보충 행렬과 같은 걸음
            var planar = transform.TransformDirection(new Vector3(MoveInput.x, 0f, MoveInput.y)) * speed;

            // 2026-12-05 (API 코드 리뷰): 벽을 따라 미는 두 번째 Move 가 isGrounded 를 꺼서 낙하 속도가 쌓이고, 둔덕에서 내려서면 뚝 떨어졌다
            if ((groundHit || body.isGrounded) && verticalSpeed < 0f) verticalSpeed = -1f;
            verticalSpeed -= config.gravity * dt;
            var before = transform.position;
            var movement = ClampFrontLine(before, (planar + Vector3.up * verticalSpeed) * dt);
            groundHit = (body.Move(movement) & CollisionFlags.Below) != 0;
            // 2026-12-02 (사용자 "참호끝은 확인하고" → 재현: 전차 자리에서 출구 표시로 비스듬히 걸으면 x≈21 참호 앞벽에 박혀 멈춤):
            // 오를 수 없는 가파른 흙벽(약 60°)에 비스듬히 부딪히면 CharacterController 가 벽을 따라 미끄러지지 않고 선다.
            // 그 프레임에 거의 못 움직였으면, 가려던 걸음에서 벽을 따라가는 성분만 다시 민다.
            var want = new Vector3(movement.x, 0f, movement.z);
            var got = transform.position - before; got.y = 0f;
            if (steepFrame == Time.frameCount && got.sqrMagnitude < want.sqrMagnitude * 0.25f)
            {
                var n = new Vector3(steepNormal.x, 0f, steepNormal.z).normalized;
                body.Move(ClampFrontLine(transform.position, want - got - Vector3.Dot(want - got, n) * n));
            }
            var moved = transform.position - before;
            moved.y = 0f;
            MovedDistance += moved.magnitude;
            Steps.Advance(moved.magnitude, Sprinting, dt);

            float targetEye = Crouched ? config.crouchEyeHeight : config.standEyeHeight;
            eye = Mathf.MoveTowards(eye, targetEye, config.stanceChangeSpeed * dt);
            ApplyEye();
        }

        // 플레이어의 정면 통과만 제한한다. 탄환/로켓/적의 물리 충돌은 바꾸지 않는다.
        Vector3 ClampFrontLine(Vector3 from, Vector3 movement)
        {
            if (restrictFrontLine && movement.z > 0f && from.z <= frontLineZ && from.z + movement.z > frontLineZ)
            {
                float crossingX = from.x + movement.x * (frontLineZ - from.z) / movement.z;
                // 2026-11-30 (실제 플레이: 전차 자리에서 출구 표시로 비스듬히 가면 x≈21 에서 약 20초 막힘): 통과 구간을
                // 전차 자리(둔덕, 출구 x-6) 쪽으로 넓힌다. 오른쪽은 그대로 +4.
                bool inHillExit = hillExitX.HasValue && crossingX >= hillExitX.Value - HillExitWest && crossingX <= hillExitX.Value + 4f;
                if (!inHillExit && (!allowSidePassage || (crossingX >= frontLineX.x && crossingX <= frontLineX.y)))
                    movement.z = frontLineZ - from.z;
            }
            return movement;
        }

        // 이번 프레임에 부딪힌 오를 수 없는 벽 (바닥 · 천장 제외)
        Vector3 steepNormal; int steepFrame = -1;
        bool groundHit;   // 첫 Move 가 아래에 닿았는지 (벽 따라 미는 두 번째 Move 가 isGrounded 를 지워도 남는다)
        void OnControllerColliderHit(ControllerColliderHit hit)
        {
            if (hit.normal.y > -0.2f && hit.normal.y < Mathf.Cos(body.slopeLimit * Mathf.Deg2Rad)) { steepNormal = hit.normal; steepFrame = Time.frameCount; }
        }

        void ApplyEye()
        {
            cameraPivot.localPosition = new Vector3(0f, eye, 0f);
            body.height = eye + 0.15f;
            body.center = new Vector3(0f, body.height / 2f, 0f);
        }

        public void SetCrouched(bool crouched)
        {
            if (Crouched == crouched) return;
            Crouched = crouched;
            StanceChanged?.Invoke();
        }

        public void AddRecoil(float degrees)
        {
            recoil = Mathf.Min(recoil + degrees * 0.18f, 12f);
            recoilVelocity += degrees * 50f;
        }

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt > 0f)
            {
                float omega = Mathf.Max(16f, config.recoilRecovery * 2.5f);
                float impulse = recoilVelocity + omega * recoil;
                float decay = Mathf.Exp(-omega * dt);
                recoil = (recoil + impulse * dt) * decay;
                recoilVelocity = (recoilVelocity - omega * impulse * dt) * decay;
            }
            // A shell bursting near by jolts the view (2026-11-18). Only what is drawn moves: Update sets the true
            // aim again before the weapons cast their rays, so a shot goes where the sights were laid.
            var jolt = Vector3.zero;
            if (shakeLeft > 0f)
            {
                shakeLeft -= Time.unscaledDeltaTime;
                float fade = Mathf.Clamp01(shakeLeft / shakeFor);
                float amount = shakeDegrees * fade * fade, t = Time.unscaledTime * 19f;
                // Perlin noise stays near its middle: scaled so the swing really reaches about the asked angle
                jolt = new Vector3((Mathf.PerlinNoise(t, 3.1f) - 0.5f) * 3.6f, (Mathf.PerlinNoise(7.7f, t) - 0.5f) * 2.6f, (Mathf.PerlinNoise(t, t * 0.5f + 11f) - 0.5f) * 0.9f) * amount;
            }
            // head bob on the footfalls (2026-11-26, GAPS 8), small so it does not sicken: the head dips a little after each
            // foot lands and the view leans a touch over the foot that bears the weight. Drawn only, like the jolt: Update puts
            // the eye back before the weapons cast their rays. Almost none while aiming.
            float bobScale = Steps.Moving * (Aiming ? config.headBobAimScale : 1f);
            float bobHeight = (Sprinting ? config.headBobSprint : config.headBobWalk) * bobScale;
            float bobRoll = (Sprinting ? config.headRollSprint : config.headRollWalk) * bobScale;
            float cycle = Steps.Phase * Mathf.PI * 2f;
            float dip = 0.5f + 0.5f * Mathf.Cos(2f * cycle - config.headBobLag * Mathf.PI * 2f);
            cameraPivot.localPosition = new Vector3(0f, eye - bobHeight * dip, 0f);
            cameraPivot.localRotation = Quaternion.Euler(pitch - recoil + jolt.x + AimTremor.y, jolt.y + AimTremor.x, jolt.z + bobRoll * Mathf.Sin(cycle));
        }

        float shakeDegrees, shakeLeft, shakeFor = 1f;
        // degrees: the most the view is turned; it dies away over the given time. A stronger jolt replaces a weaker one.
        public void AddShake(float degrees, float seconds)
        {
            if (degrees <= 0f || seconds <= 0f) return;
            float now = shakeLeft > 0f ? shakeDegrees * (shakeLeft / shakeFor) * (shakeLeft / shakeFor) : 0f;
            if (degrees < now) return;
            shakeDegrees = Mathf.Min(degrees, 3f);
            shakeFor = shakeLeft = seconds;
        }

        // Turns the view a little toward a point (scripted beats such as greeting someone); the player keeps control.
        public void LookToward(Vector3 point, float degrees)
        {
            var to = point - cameraPivot.position;
            var flat = new Vector3(to.x, 0f, to.z);
            if (flat.sqrMagnitude < .0001f) return;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(flat), degrees);
            float wanted = -Mathf.Atan2(to.y, flat.magnitude) * Mathf.Rad2Deg;
            pitch = Mathf.Clamp(Mathf.MoveTowards(pitch, wanted, degrees), -config.pitchLimit, config.pitchLimit);
        }

        public void Teleport(Transform point) => Teleport(point.position, point.eulerAngles.y);

        // 2026-12-02 인천 상륙정 · 사다리: 시점 · 자세는 그대로 두고 몸만 옮긴다 (Teleport 는 시점 · 자세를 되돌린다)
        public void Carry(Vector3 delta)
        {
            body.enabled = false;
            transform.position += delta;
            body.enabled = true;
            verticalSpeed = 0f;
        }

        // 2026-11-30: 자리 하나로 옮길 때 임시 Transform 을 만들지 않게(침투 · 밤 이동 재시도)
        public void Teleport(Vector3 position, float yaw)
        {
            body.enabled = false;
            transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            body.enabled = true;
            pitch = 0f;
            recoil = 0f;
            recoilVelocity = 0f;
            shakeLeft = 0f;
            verticalSpeed = 0f;
            Crouched = false;
            eye = config.standEyeHeight;
            ApplyEye();
            Steps.Reset();
        }

        public void ResetTutorialCounters()
        {
            LookedDegrees = 0f;
            MovedDistance = 0f;
        }
    }
}
