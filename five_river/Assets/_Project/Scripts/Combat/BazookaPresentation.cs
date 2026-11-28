using UnityEngine;
using UnityEngine.Rendering;

namespace FiveRivers.Combat
{
    /// <summary>Visual feedback only. Ammo, projectile origin and reload timing remain in Bazooka.</summary>
    [DefaultExecutionOrder(80)]
    public sealed class BazookaPresentation : MonoBehaviour
    {
        [SerializeField] Bazooka bazooka;
        [SerializeField] WeaponHolder weapons;
        [SerializeField] Transform visualFrame;
        [SerializeField] Transform muzzle;
        [SerializeField] Material smokeMaterial;
        [SerializeField] Animator animator;
        [SerializeField] Transform reloadFrame;
        [SerializeField] Transform rearMouth;
        [SerializeField] Transform rocketInHand;
        [SerializeField] Transform leftUpper, leftForearm, leftWrist, leftGrip;
        [SerializeField] Transform rightUpper, rightForearm, rightWrist, rightGrip;
        [SerializeField] Vector3 leftGripShift, rightGripShift;   // added to the grips' own local positions once, on Awake
        [SerializeField] Vector3 hipViewPosition = new Vector3(.20f, -.09f, .36f);
        // Hip carry attitude (pitch, yaw, cant). A level tube pointing straight down the view line sits on the
        // crosshair and fills the stretched right edge of the 70 degree view; a slight dip, inward yaw and cant reads
        // as a heavy launcher resting on the shoulder.
        [SerializeField] Vector3 hipViewEuler;
        [SerializeField] Vector3 aimViewPosition;
        [SerializeField] Quaternion aimViewRotation = Quaternion.identity;
        [SerializeField] Vector3 reloadPosition;
        [SerializeField] Vector3 reloadEuler = new Vector3(-9f, 54f, -12f);
        [SerializeField] float rocketLength = .45f;
        // 2026-11-29 (사용자 지시 "탄 장전할 때 손이 바주카 뚫고 들어가는 부분도 고친 다음에"): 로켓을 든 왼손이 로켓과 함께 뒤 구멍
        // 안 17 cm 까지 따라 들어가 나팔(뒤 보호 고리)과 관 벽을 뚫었다(실측: 장전 p 0.52~0.70, 새끼 62 mm · 엄지 48 mm, 관 속에
        // 엄지가 보임). 손목은 뒤 구멍 면에서 이만큼 뒤에 멈추고 로켓만 손 안에서 미끄러져 들어간다.
        [SerializeField, Min(0f)] float reloadHandStop = .11f;
        // 밀어 넣은 뒤 손을 빼는 자리(뒤 구멍 기준). 전에는 구멍 면 7.7 cm 안쪽 · 나팔 바로 옆(축에서 17 cm)이라 나팔을 지나갔다.
        [SerializeField] Vector3 reloadHandClear = new Vector3(-.25f, -.27f, -.16f);
        // 손이 앞 손잡이로 돌아가기 시작하는 때(장전 진행 p). 전 .62 — 손을 다 빼기 전(.72)에 앞으로 당겨져 손가락 끝이 나팔을 스쳤다(32 mm).
        [SerializeField, Range(.62f, .9f)] float reloadHandReturn = .74f;
        // 앞 손잡이 ↔ 뒤 구멍을 오갈 때 손이 바깥(왼쪽 아래)으로 도는 폭(가운데에서 최대). 직선으로 오가면 방아쇠 뭉치 옆을 스쳤다(27~31 mm).
        [SerializeField] Vector3 reloadHandSwing = new Vector3(-.10f, -.10f, 0f);
        [Header("A restrained shoulder impulse for a recoilless launcher")]
        [SerializeField, Min(.01f)] float attackSeconds = .025f;
        [SerializeField, Min(.05f)] float settleSeconds = .42f;
        [SerializeField] Vector3 kickPosition = new Vector3(0f, .004f, -.035f);
        [SerializeField] Vector3 kickEuler = new Vector3(-1.4f, .25f, -.6f);
        [SerializeField, Range(0f, 1f)] float aimedKickScale = .6f;
        // 2026-11-16 "손이 너무 가늘어": the delivered arms read thin at the launcher's distance from the eye. The
        // animator writes the arms' root every frame, so the size is put back on here, before the arms are fitted.
        [SerializeField, Range(1f, 2.2f)] float armScale = 1.38f;   // (2026-11-24 pass 2: 1.9 in the scene, the launcher's scale)
        Transform armsRoot;
        const float ArmReference = 1.25f;   // the arm scale FitArm's shoulder and elbow offsets were set at
        [Header("Sprint carry: the tube swings across the body instead of staying at low ready")]
        [SerializeField] Vector3 sprintOffset = new Vector3(-.06f, -.04f, -.05f);
        [SerializeField] Vector3 sprintEuler = new Vector3(14f, -28f, 18f);
        [SerializeField, Min(.01f)] float sprintBlendSeconds = .22f;
        [Header("Short muzzle exhaust; existing rear backblast is retained")]
        [SerializeField, Range(0, 32)] int smokeCount = 12;
        [SerializeField, Min(0f)] float flashIntensity = .65f;
        [SerializeField, Min(.01f)] float flashSeconds = .055f;
        Vector3 restPosition;
        Quaternion restRotation;
        ParticleSystem smoke;
        Light flash;
        float firedAt = float.NegativeInfinity;
        float shotScale = 1f;
        bool initialized;
        bool rocketInserted;
        Vector3 leftGripPosition;
        Quaternion leftGripRotation;
        Quaternion rocketGripRotation;
        AnimationEventSink animationEvents;
        PlayerController player;
        float sprintBlend;
        static readonly int Reload = Animator.StringToHash("Reload");
        static readonly int Idle = Animator.StringToHash("Idle");
        static readonly int Fire = Animator.StringToHash("Fire");

        public bool IsReacting => initialized && Time.time - firedAt < settleSeconds;

        void Awake()
        {
            if (bazooka == null || visualFrame == null || muzzle == null)
            {
                Debug.LogError("Bazooka presentation requires owner, visual frame and muzzle.", this);
                enabled = false;
                return;
            }
            restPosition = visualFrame.localPosition;
            restRotation = visualFrame.localRotation;
            ViewmodelFill.Confine(visualFrame, "Bazooka_MoonFill"); // it lit the sandbags in front white
            if (animator != null) animationEvents = animator.GetComponent<AnimationEventSink>();
            if (weapons != null) player = weapons.GetComponent<PlayerController>();
            // the wrist targets moved so that the closed fingers come round the grips (BazookaArmSetup, 2026-11-23)
            if (rightGrip != null) rightGrip.localPosition += rightGripShift;
            if (leftGrip != null) leftGrip.localPosition += leftGripShift;
            if (leftGrip != null)
            {
                leftGripPosition = leftGrip.localPosition;
                leftGripRotation = leftGrip.localRotation;
                var acrossRocket = new Vector3(.94f, .33f, .10f);
                rocketGripRotation = Quaternion.LookRotation(acrossRocket, Vector3.Cross(acrossRocket, Vector3.forward))
                    * Quaternion.Inverse(Quaternion.LookRotation(Vector3.forward, Vector3.left)) * leftGripRotation;
            }
            if (smokeMaterial != null) CreateSmoke();
            var lightObject = new GameObject("Bazooka_ShotLight");
            lightObject.transform.SetParent(transform, false);
            flash = lightObject.AddComponent<Light>();
            flash.type = LightType.Point;
            flash.color = new Color(1f, .74f, .4f);
            flash.range = 2f;
            flash.shadows = LightShadows.None;
            flash.cullingMask = 1 << 31; // Existing first-person renderer layer.
            flash.enabled = false;
            initialized = true;
        }

        void OnEnable()
        {
            if (bazooka != null) bazooka.Fired += OnFired;
            if (weapons != null) weapons.LoadoutReset += ResetPresentation;
            if (animationEvents != null) animationEvents.Raised += OnAnimationEvent;
        }

        void OnDisable()
        {
            if (bazooka != null) bazooka.Fired -= OnFired;
            if (weapons != null) weapons.LoadoutReset -= ResetPresentation;
            if (animationEvents != null) animationEvents.Raised -= OnAnimationEvent;
            ResetPresentation();
        }

        void OnAnimationEvent(string cue)
        {
            if (cue == "RocketInsert") rocketInserted = true;
        }

        void OnFired()
        {
            if (!initialized) return;
            firedAt = Time.time;
            shotScale = Mathf.Lerp(1f, aimedKickScale, bazooka.AimBlend);
            flash.transform.position = muzzle.position;
            flash.enabled = true;
            flash.intensity = flashIntensity;
            if (smoke == null) return;
            smoke.transform.SetPositionAndRotation(muzzle.position, muzzle.rotation);
            smoke.Emit(smokeCount);
        }

        void LateUpdate()
        {
            if (!initialized) return;
            float age = Time.time - firedAt;
            float impulse = age >= 0f && age < settleSeconds
                ? Mathf.SmoothStep(0f, 1f, age / attackSeconds)
                    * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(attackSeconds, settleSeconds, age)))
                : 0f;
            if (animator == null)
                visualFrame.SetLocalPositionAndRotation(restPosition + kickPosition * (impulse * shotScale),
                    restRotation * Quaternion.Euler(kickEuler * (impulse * shotScale)));
            else
                PoseLauncher();
            flash.enabled = age >= 0f && age < flashSeconds;
            if (flash.enabled) flash.intensity = flashIntensity * (1f - age / flashSeconds);
        }

        void PoseLauncher()
        {
            var state = animator.GetCurrentAnimatorStateInfo(0);
            bool reloading = bazooka.Reloading && state.shortNameHash == Reload;
            float p = reloading ? Mathf.Clamp01(state.normalizedTime) : 0f;
            float reveal = Ease(.04f, .24f, p) * (1f - Ease(.69f, .98f, p));
            var position = Vector3.Lerp(hipViewPosition, aimViewPosition, bazooka.AimBlend) - transform.localPosition;
            var rotation = Quaternion.Slerp(Quaternion.Euler(hipViewEuler), aimViewRotation, bazooka.AimBlend);
            if (reloading)
            {
                position += reloadPosition * reveal;
                rotation *= Quaternion.Euler(reloadEuler * reveal);
            }
            else if (state.shortNameHash == Idle || state.shortNameHash == Fire)
            {
                // 대기의 미세한 흔들림은 견착하면서 줄어들어 실제 가늠쇠가 다시 시선 중앙에 온다.
                // The fire clip's shove (6 cm back, 4 degrees up) is authored for the hip; shouldered, only
                // aimedKickScale of it remains, so the rear ring does not jump into the eye.
                float settle = bazooka.AimBlend * (state.shortNameHash == Fire ? 1f - aimedKickScale : 1f);
                rotation *= Quaternion.Slerp(Quaternion.identity, Quaternion.Inverse(animator.transform.localRotation), settle);
                position -= rotation * (animator.transform.localPosition * settle);
            }
            bool sprinting = player != null && player.Sprinting && !reloading && (weapons == null || !weapons.Switching);
            sprintBlend = Mathf.MoveTowards(sprintBlend, sprinting ? 1f : 0f, Time.deltaTime / sprintBlendSeconds);
            if (sprintBlend > 0f)
            {
                float s = Mathf.SmoothStep(0f, 1f, sprintBlend);
                // on the player's step cycle (2026-11-26, GAPS 8): dips as each foot lands, swings once over two steps
                float step = player.Steps.Phase * Mathf.PI * 2f;
                var bob = new Vector3(Mathf.Sin(step) * .012f, -Mathf.Abs(Mathf.Cos(step)) * .018f, 0f) * player.Steps.Moving;
                position += (sprintOffset + bob) * s;
                rotation = Quaternion.Euler(sprintEuler * s) * rotation;
            }
            reloadFrame.SetLocalPositionAndRotation(position, rotation);

            if (!reloading) rocketInserted = false;
            if (leftGrip == null || rightGrip == null || rearMouth == null || rocketInHand == null) return;

            float approach = Ease(.23f, .43f, p);
            float insertion = Ease(.43f, .60f, p);
            var mouth = rearMouth.localPosition;
            var approachStart = mouth + new Vector3(-.04f, -.20f, -rocketLength - .065f);
            var atMouth = mouth + Vector3.back * (rocketLength + .018f);
            var seated = mouth + Vector3.forward * .012f;
            var rocketPosition = Vector3.Lerp(Vector3.Lerp(approachStart, atMouth, approach), seated, insertion);
            rocketInHand.SetLocalPositionAndRotation(rocketPosition, Quaternion.Euler(13f * (1f - approach), 0f, 0f));
            rocketInHand.gameObject.SetActive(reloading && p >= .19f && !rocketInserted && p < .62f);

            float reach = Ease(.06f, .22f, p) * (1f - Ease(reloadHandReturn, .94f, p));   // 2026-11-29 (사용자 지시 "탄 장전할 때 손이 바주카 뚫고 들어가는 부분"): 전 .62
            var carrying = rocketPosition + new Vector3(-.099f, -.064f, rocketLength * .35f);
            carrying.z = Mathf.Min(carrying.z, mouth.z - reloadHandStop);   // 2026-11-29 (사용자 지시 "탄 장전할 때 손이 바주카 뚫고 들어가는 부분"): 손은 뒤 구멍 밖에 선다
            var clear = mouth + reloadHandClear;                            // 2026-11-29 (같은 지시): 전 seated + (-.10, -.135, .065) — 나팔을 지나갔다
            var hand = Vector3.Lerp(carrying, clear, Ease(.59f, .72f, p));
            leftGrip.localPosition = Vector3.Lerp(leftGripPosition, hand, reach) + reloadHandSwing * (4f * reach * (1f - reach));   // 2026-11-29 (같은 지시): 바깥으로 돌아서 오간다
            leftGrip.localRotation = Quaternion.Slerp(leftGripRotation, rocketGripRotation, reach);
            if (armsRoot == null && leftUpper != null)
                for (var t = leftUpper; t != null && t != transform; t = t.parent) if (t.name == "Arms") armsRoot = t;
            if (armsRoot != null) armsRoot.localScale = Vector3.one * armScale;
            FitArm(leftUpper, leftForearm, leftWrist, leftGrip, -.20f);
            FitArm(rightUpper, rightForearm, rightWrist, rightGrip, .20f);
        }

        void FitArm(Transform upper, Transform forearm, Transform wrist, Transform grip, float side)
        {
            var cameraFrame = transform.parent;
            var target = cameraFrame.InverseTransformPoint(grip.position);
            // (2026-11-24, pass 3) The shoulder and elbow offsets below were set for arms at the scene's 1.25. At 1.9 (pass 2) the
            // same shoulder spot left the half again longer arm folded hard, its elbow out toward the view: shouldered, the left
            // sleeve filled the lower left of the screen, and the shot's shove (the hands 2 cm back) pushed it to the near plane
            // for the 0.42 s the kick settles (seen in the rocket-team check, Docs/Review/rocketteamH*_20261124.png). The offsets
            // grow with the arms, so the arm keeps the shape it had at 1.25.
            float s = armScale / ArmReference;
            float depth = Mathf.Max(.03f, target.z - .34f * s);
            float height = Mathf.Min(-.25f * s, -.82f * depth - .085f * s);
            // 팔 시작점은 시야 아래에 두고, 손목은 납품 자세에서 손잡이와 장전 소품에 맞춘다.
            var shoulder = new Vector3(Mathf.Lerp(target.x, side, .25f), height, depth);   // (not wider: pushed out by s, the elbows turned in)
            upper.position = cameraFrame.TransformPoint(shoulder);
            var elbow = shoulder + new Vector3(side * .36f, -.07f, .18f) * s;
            M1ArmRig.Solve(upper, forearm, wrist, grip, elbowPosition: cameraFrame.TransformPoint(elbow));
        }

        static float Ease(float from, float to, float p) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, p));

        void ResetPresentation()
        {
            if (!initialized) return;
            firedAt = float.NegativeInfinity;
            rocketInserted = false;
            sprintBlend = 0f;
            visualFrame.SetLocalPositionAndRotation(restPosition, restRotation);
            if (reloadFrame != null) reloadFrame.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            if (rocketInHand != null) rocketInHand.gameObject.SetActive(false);
            flash.enabled = false;
            if (smoke != null) smoke.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        void CreateSmoke()
        {
            var go = new GameObject("Bazooka_MuzzleExhaust");
            go.transform.SetParent(transform, false);
            smoke = go.AddComponent<ParticleSystem>();
            smoke.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            smoke.useAutoRandomSeed = false;
            smoke.randomSeed = 23871;
            var main = smoke.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = .6f;
            main.maxParticles = 48;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(.22f, .48f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(.25f, .9f);
            main.startSize = new ParticleSystem.MinMaxCurve(.09f, .18f);
            main.startColor = new Color(.62f, .62f, .59f, .2f);
            var emission = smoke.emission;
            emission.rateOverTime = 0;
            var shape = smoke.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 17f;
            shape.radius = .035f;
            var size = smoke.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, .2f, 1f, 1.8f));
            var color = smoke.colorOverLifetime;
            color.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(.8f, 0f), new GradientAlphaKey(.35f, .35f), new GradientAlphaKey(0f, 1f) });
            color.color = gradient;
            var renderer = smoke.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = smokeMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
        }
    }
}
