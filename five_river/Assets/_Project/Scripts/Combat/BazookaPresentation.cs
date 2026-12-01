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
        // 2026-11-29 (사용자 지시 "바주카 쥘때 모습만 고쳐봐 그게 제일 잘보여지는거니까"): 대기 자세의 왼손이 손잡이 왼쪽 옆에
        // 주먹처럼 붙어 손잡이가 통째로 보였다(손등만 보이고, 손목이 아래팔에서 꺾여 손잡이를 감싼 손으로 읽히지 않음). 손을 제 길이
        // 축(손목 → 가운데손가락) 둘레로 leftHoldRoll 도 굴리고 손목 자리를 leftHoldShift(발사기 기준, m)만큼 옮겨 손이 손잡이 앞을
        // 덮고 손목이 아래팔과 곧게 이어지게 했다. 후보 18개를 플레이 화면 · 관통 · 엄지 각도로 견줘 골랐다(엄지 끝마디가 뒤로
        // 젖혀지지 않는 쪽). 굴리기만 하면(−20°) 엄지가 손잡이에 눌려 끝마디가 −39~−63° 젖혀지고, 바깥으로만 옮기면(2.4 cm) 다시 옆 주먹.
        // (같은 날 저녁, 사용자 지시 "바주카를 손으로 잡는다가 아니라 대고만있다 느낌이라 그거 고쳐놔" · "동그라미 친 부분만 고쳐놔"):
        // 손잡이 거리장(GripField_Left)으로 기둥 중심을 재 보니 기둥은 손바닥 뒤꿈치(손목 쪽)에 닿고 손가락 뿌리는 기둥보다 10 cm 앞이라,
        // 손가락이 기둥이 아니라 그 앞 허공을 쥐고 있었다(카메라는 기둥의 왼쪽 뒤에서 보므로 손등만 보여 "대고 있는" 손). 손을 뒤로 · 기둥
        // 쪽으로 옮겨 기둥이 손가락 뿌리에 오게 하니 손가락이 기둥을 감아 오른쪽으로 끝이 나오고 엄지가 기둥 뒷면(카메라 쪽)을 가로지른다.
        // 후보 9개 중 관통이 가장 적은 쪽(굴림 0°: −12° 는 손바닥이 더 파묻힘).
        // (이어서, 사용자 지시 "신체해부학적인 부분과 물리적으로 불가능한부분 생각해서 고쳐"): 그 자리에서도 손바닥이 쇠 손잡이 속으로
        // 14 mm(검지 뿌리 8 · 엄지 뿌리 10 mm) 들어가 있었다 — 살이 눌려 들어갈 수 있는 것은 3~4 mm 까지. 손바닥은 앞(기둥 쪽)을 보고
        // 있어 손목 쪽으로 1.8 cm 더 물려 3 mm(손바닥만)로.
        [SerializeField] Vector3 leftHoldShift = new Vector3(.010f, 0f, -.047f);
        [SerializeField, Range(-40f, 40f)] float leftHoldRoll = 0f;
        // (이어서, 사용자 지적 "이게 고친거면 이상한거 안보이니?"): 손은 손잡이를 감았지만 손이 왼쪽 앞을, 아래팔은 오른쪽 위를 보고 있어
        // 손목이 53° 갈고리처럼 꺾였고(IK 가 바란 손목은 뒤로 88° · 옆으로 76° — 관절 제한이 억지로 접음), 손등 · 손가락은 손잡이 뒤로 숨고
        // 엄지만 손목에서 굵은 막대처럼 뻗어 나와 벙어리장갑으로 보였다. 손을 손잡이 기둥 축(발사기 기준 x, z = leftHoldPivot, 손잡이
        // 거리장으로 잰 기둥 중심) 둘레로 leftHoldOrbit 도 돌려 손이 아래팔 방향을 따르게 했다: 손목 꺾임 33°, 손등 힘줄과 감은 손가락
        // 끝(검지가 손잡이 오른쪽 위로)이 보이고 엄지는 손톱이 보이는 채로 손잡이 뒷면을 가로지른다. 손바닥 관통 3 mm. (45° 는 엄지가
        // 옆으로 곧게 뻗고, −15° 는 아래팔이 손잡이를 뚫음)
        [SerializeField, Range(-60f, 60f)] float leftHoldOrbit = 30f;
        [SerializeField] Vector2 leftHoldPivot = new Vector2(0f, .548f);
        // (이어서, 사용자 지적 "동그라미친곳 어디에 손가락이 있고손등이 있고 엄지가 정상적인사람손으로 안보이는데" · 파워 그립 설명):
        // 관절 화면 위치를 찍어 보니 엄지가 가운데 · 약지 사이 높이에서 손가락들과 나란히 뻗고, 손가락 뿌리 마디가 검지 52 → 새끼 −12°
        // 로 거꾸로였다(파워 그립은 새끼 쪽이 더 굽는다 — 원통이 검지 뿌리에서 새끼 쪽 손바닥 뒤꿈치로 손바닥을 대각선으로 가로지른다).
        // 손을 기둥 중심을 지나는 좌우 축으로 leftHoldTilt 도 기울여 원통이 손바닥을 대각선으로 지나게 하고, 손 길이 축으로 leftHoldTwist
        // 도 돌려 엄지가 검지 쪽에서 내려와 손가락 위를 비스듬히 가로지르게 했다. 손가락 뿌리 마디 검지 28 · 가운데 44 · 약지 36 · 새끼 36°,
        // 손목 꺾임 12°, 관통 0 mm. (−15° 는 마디 순서가 평평, −45° 는 검지가 위로 뻗고 6 mm 관통, +15 · +30° 는 새끼가 젖혀짐)
        [SerializeField, Range(-60f, 60f)] float leftHoldTilt = -30f;
        [SerializeField, Range(-40f, 40f)] float leftHoldTwist = 15f;
        // 2026-11-29 (사용자 지시 "이거 두개보고 바주카 다시 만들고 손도 다시 파지하는걸로 fable5.2한테 블랜더에서 만지라고 시켜"):
        // 새 M20 모델(SM_WP_Bazooka_M20_20261129)은 앞 손이 방아쇠울 앞 기둥을 쥔다. 그 손목 자리 · 방향은 Blender 에서 잡은 값
        // (source/weapons/bazooka_m20_20261129/grip_pose.py)을 그대로 쓴다 — 켜면 위의 Shift · Roll · Orbit · Tilt · Twist 는 쓰지 않는다.
        [SerializeField] bool leftHoldDirect;
        [SerializeField] Vector3 leftHoldDirectPosition;
        [SerializeField] Quaternion leftHoldDirectRotation = Quaternion.identity;
        // 2026-11-30 (검수 "왼손이 기둥을 감아 쥔 주먹으로 읽히지 않는다" 반영): 왼팔 팔꿈치가 화면 왼쪽 밖 · 앞에 놓여 아래팔이 옆에서
        // 들어오면, 손목을 곧게 두려면 손바닥이 기둥 앞면에서 카메라를 보게 되어 손가락 끝이 기둥 너머로 나와 보였다. 켜면 쥔 동안
        // 팔꿈치를 손 길이 축의 뒤(= 손목이 곧은 자리)에 두고, 화면에 들어오면 아래로 내린다 — 아래팔이 몸 쪽 아래에서 올라와
        // 손등이 카메라를 보고 손가락은 기둥을 감아 숨는다. 장전으로 손이 떠나면(reach) 옛 자리로 돌아간다.
        [SerializeField] bool leftElbowBehindHand;
        Vector3 leftHandLong;   // 손목 뼈 기준 손 길이 축(손목 → 가운데손가락 뿌리), Awake 에서 한 번
        // 2026-11-30 (2차 검수 "오른손이 권총 손잡이 아래쪽을 쥐어 위쪽 절반이 비었다" 반영): 오른팔도 같은 방식. 아래팔이 화면 밖 아래에서
        // 가파르게 올라와 손목을 곧게 두려면 손이 세로 손잡이를 38° 비스듬히 · 낮게 쥘 수밖에 없었다. 켜면 팔꿈치가 손 뒤로 가서
        // 손이 손잡이를 높이(갈퀴가 방아쇠집 밑에) 수평에 가깝게 쥐어도 손목이 곧다.
        [SerializeField] bool rightElbowBehindHand;
        Vector3 rightHandLong;
        // 2026-11-29 (사용자 지시 "보이는 것 다 고쳐"): 씬 값 (0.24, −0.14, 0.34) 에서는 방아쇠 손이 화면 아래 밖이라 방아쇠울 밑에 손가락
        // 끝만 떠 보였다 → 앞으로 10 · 위로 3 · 가운데로 5 cm: 권총 손잡이 뒤로 방아쇠 손의 손등 · 손목이 보인다(씬에도 같은 값)
        [SerializeField] Vector3 hipViewPosition = new Vector3(.19f, -.11f, .44f);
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
        // 2026-11-30 (검수 4차 "조준 화면의 관이 가장 밝은 회색 파이프, 조준기 받침이 새까만 덩어리"): 허리 자세용 보조광(Bazooka_MoonFill,
        // 화면 왼쪽 위 앞 26 cm 의 푸른 점광원)은 조준하면 눈 앞 관에 바짝 붙어 관만 밝혔고(화소 91, 땅 33), 카메라를 보는 받침 뒷면은 빛이 스쳐 검었다(5).
        // 조준할수록 빛을 카메라 뒤 왼쪽 위로 물리고, 약하고 따뜻하게(달빛 아래 올리브색이 보이게): 관 53 · 받침 23.
        [SerializeField] Vector3 aimFillPosition = new Vector3(-.30f, .10f, -.40f);   // 카메라 기준
        [SerializeField, Min(0f)] float aimFillIntensity = .28f;
        [SerializeField] Color aimFillColor = new Color(1f, .93f, .75f);
        // 2026-11-16 "손이 너무 가늘어": the delivered arms read thin at the launcher's distance from the eye. The
        // animator writes the arms' root every frame, so the size is put back on here, before the arms are fitted.
        // 2026-11-29 (사용자 지시 "손도 너무크고 사람손이라고 느껴지는 요소가 적은거 같으니까 고치고"): 씬 값 1.9 → 1.55.
        // 실측(플레이): 발사관 길이 1.52 m 는 실물(M20 1.52 m)과 같고 굵기만 12.5 cm 로 실물(약 9.6 cm)의 1.3배, 손잡이는
        // 앞 7.4 cm · 뒤 5.9 x 9.6 cm, 로켓 지름 9.4 cm(실물 8.9 cm). 팔 메시는 배율 1 에서 사람 치수(손바닥 폭 8.8 cm)라 1.9 에서는
        // 손 길이 33 cm — 장전 때 눈앞 25 cm 에 와서 화면 너비의 28 % 를 덮었다(M1 받침손은 8 %). 1.55 = 발사관 굵기 배율(1.3)과
        // 옛 1.9 의 사이: 손가락이 7.4 cm 손잡이를 감을 수 있는 가장 작은 쪽. 1.25~1.45 는 11-16 · 11-18 지적("너무 가늘어")대로
        // 손이 손잡이에 비해 작아 다시 가늘게 읽힌다(대기 캡처로 확인).
        [SerializeField, Range(1f, 2.2f)] float armScale = 1.38f;   // (2026-11-24 pass 2: 1.9 in the scene, the launcher's scale)
        Transform armsRoot;
        const float ArmReference = 1.25f;   // the arm scale FitArm's shoulder and elbow offsets were set at
        // 2026-11-29 (같은 지시): 장전 때 로켓을 쥔 손목 자리(로켓 축에서 왼쪽 아래)는 팔 배율 1.9 에서 맞춘 값이다. 손이 작아지면
        // 손목도 그만큼 로켓에 다가가야 손바닥이 로켓에 닿는다(안 줄이면 1.55 에서 손이 로켓에서 2 cm 떠 있다).
        const float ReloadHoldReference = 1.9f;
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
        Light fill; Vector3 fillRest; float fillRestIntensity; Color fillRestColor;
        FirstPersonFingerCurl fingers;   // 2026-11-30: 조준할 때만 검지를 방아쇠에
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
        // 2026-12-01: 탄약수가 로켓을 실제 발사관 뒤 입구로 밀어 넣도록 (LoaderTeamDirector.UpdateProps)
        public Transform RearMouth => rearMouth;
        public Transform Muzzle => muzzle;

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
            for (var root = visualFrame; root != null && fill == null; root = root.parent)
                if (root.parent == null || root.parent.GetComponent<Camera>() != null)
                    foreach (var light in root.GetComponentsInChildren<Light>(true)) if (light.name == "Bazooka_MoonFill") { fill = light; break; }
            fingers = GetComponentInChildren<FirstPersonFingerCurl>(true);
            if (fill != null && transform.parent != null)
            {
                fillRest = fill.transform.localPosition;   // 허리에서는 원래대로 무기를 따라 움직인다
                fillRestIntensity = fill.intensity; fillRestColor = fill.color;
            }
            if (animator != null) animationEvents = animator.GetComponent<AnimationEventSink>();
            if (weapons != null) player = weapons.GetComponent<PlayerController>();
            // the wrist targets moved so that the closed fingers come round the grips (BazookaArmSetup, 2026-11-23)
            if (rightGrip != null) rightGrip.localPosition += rightGripShift;
            if (leftGrip != null) leftGrip.localPosition += leftGripShift;
            if (leftGrip != null)
            {
                var gripRotation = leftGrip.localRotation;
                // 2026-11-29 (사용자 지시 "바주카 쥘때 모습만 고쳐봐"): 쥐는 자세에만 — 장전 때 로켓을 쥐는 손(rocketGripRotation)은 그대로
                leftGripPosition = leftGrip.localPosition + leftHoldShift;
                leftGripRotation = Quaternion.AngleAxis(leftHoldRoll, gripRotation * Vector3.up) * gripRotation;
                // 손잡이 기둥(세로) 둘레로 손을 통째로 돌린다 — 손바닥은 기둥에 붙은 채
                var orbit = Quaternion.AngleAxis(leftHoldOrbit, Vector3.up);
                var pivot = new Vector3(leftHoldPivot.x, leftGripPosition.y, leftHoldPivot.y);
                leftGripPosition = pivot + orbit * (leftGripPosition - pivot);
                leftGripRotation = orbit * leftGripRotation;
                // 원통이 손바닥을 대각선으로 가로지르게 기울이고(기둥 중심을 지나는 좌우 축), 손 길이 축으로 돌린다
                var tilt = Quaternion.AngleAxis(leftHoldTilt, Vector3.right);
                leftGripPosition = pivot + tilt * (leftGripPosition - pivot);
                leftGripRotation = tilt * leftGripRotation;
                leftGripRotation = Quaternion.AngleAxis(leftHoldTwist, leftGripRotation * Vector3.up) * leftGripRotation;
                if (leftHoldDirect) { leftGripPosition = leftHoldDirectPosition; leftGripRotation = leftHoldDirectRotation; }   // 2026-11-29 (같은 지시): Blender 에서 잡은 손목
                if (leftElbowBehindHand && leftWrist != null)
                    foreach (var t in leftWrist.GetComponentsInChildren<Transform>(true))
                        if (t.name.EndsWith("HandMiddle1")) { leftHandLong = leftWrist.InverseTransformPoint(t.position).normalized; break; }
                if (rightElbowBehindHand && rightWrist != null)
                    foreach (var t in rightWrist.GetComponentsInChildren<Transform>(true))
                        if (t.name.EndsWith("HandMiddle1")) { rightHandLong = rightWrist.InverseTransformPoint(t.position).normalized; break; }
                var acrossRocket = new Vector3(.94f, .33f, .10f);
                rocketGripRotation = Quaternion.LookRotation(acrossRocket, Vector3.Cross(acrossRocket, Vector3.forward))
                    * Quaternion.Inverse(Quaternion.LookRotation(Vector3.forward, Vector3.left)) * gripRotation;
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
            // 조준할 때(쏜 직후 조준을 유지하는 동안 포함)만 검지가 방아쇠로 들어간다 — 대기 · 달리기 · 장전에서는 방아쇠울 밖에 곧게
            // (허리에서 바로 쏘면 쏜 뒤 0.6 초 동안 방아쇠에 둔다)
            if (fingers != null) fingers.triggerReady = Mathf.Max(Mathf.SmoothStep(0f, 1f, bazooka.AimBlend), age >= 0f ? 1f - Ease(.35f, .6f, age) : 0f);
            if (fill != null && transform.parent != null)
            {
                float a = Mathf.SmoothStep(0f, 1f, bazooka.AimBlend);
                fill.transform.localPosition = fillRest;
                if (a > 0f) fill.transform.position = Vector3.Lerp(fill.transform.position, transform.parent.TransformPoint(aimFillPosition), a);
                fill.intensity = Mathf.Lerp(fillRestIntensity, aimFillIntensity, a);
                fill.color = Color.Lerp(fillRestColor, aimFillColor, a);
            }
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
            float hold = armScale / ReloadHoldReference;   // 2026-11-29 (사용자 지시 "손도 너무크고"): 손 크기만큼 손목을 로켓 쪽으로
            var carrying = rocketPosition + new Vector3(-.099f * hold, -.064f * hold, rocketLength * .35f);
            carrying.z = Mathf.Min(carrying.z, mouth.z - reloadHandStop);   // 2026-11-29 (사용자 지시 "탄 장전할 때 손이 바주카 뚫고 들어가는 부분"): 손은 뒤 구멍 밖에 선다
            var clear = mouth + reloadHandClear;                            // 2026-11-29 (같은 지시): 전 seated + (-.10, -.135, .065) — 나팔을 지나갔다
            var hand = Vector3.Lerp(carrying, clear, Ease(.59f, .72f, p));
            leftGrip.localPosition = Vector3.Lerp(leftGripPosition, hand, reach) + reloadHandSwing * (4f * reach * (1f - reach));   // 2026-11-29 (같은 지시): 바깥으로 돌아서 오간다
            leftGrip.localRotation = Quaternion.Slerp(leftGripRotation, rocketGripRotation, reach);
            if (armsRoot == null && leftUpper != null)
                for (var t = leftUpper; t != null && t != transform; t = t.parent) if (t.name == "Arms") armsRoot = t;
            if (armsRoot != null) armsRoot.localScale = Vector3.one * armScale;
            FitArm(leftUpper, leftForearm, leftWrist, leftGrip, -.20f, leftElbowBehindHand && leftHandLong != Vector3.zero ? 1f - reach : 0f, leftHandLong);
            FitArm(rightUpper, rightForearm, rightWrist, rightGrip, .20f, rightElbowBehindHand && rightHandLong != Vector3.zero ? 1f : 0f, rightHandLong);
        }

        void FitArm(Transform upper, Transform forearm, Transform wrist, Transform grip, float side, float behindHand = 0f, Vector3 handLong = default)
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
            var elbow = shoulder + new Vector3(side * .36f, -.07f, .18f) * s;
            if (behindHand > 0f)
            {
                // 2026-11-30 (검수 반영, 위 leftElbowBehindHand 주석): 손목이 곧은 팔꿈치 자리 = 손목에서 손 길이 축 반대쪽으로 아래팔 길이만큼.
                // 화면(70° · 16:9) 아래 경계보다 8 cm 밑으로 내리고, 어깨는 그 팔꿈치에서 위팔 길이만큼 옛 어깨 쪽 · 시야 밑(-0.2)에 둔다.
                var along = cameraFrame.InverseTransformDirection(grip.rotation * handLong);
                float fore = Vector3.Distance(forearm.position, wrist.position), up = Vector3.Distance(upper.position, forearm.position);
                var e = target - along * fore;
                // 2026-11-30 (검수 반영): 달리기는 관을 내려 들어 이 제한이 팔꿈치를 눌러 오른 손목이 34° 꺾였다 — 달리는 동안은 푼다.
                float under = -(.7002f * Mathf.Max(e.z, .01f) + .08f);
                if (e.y > under) e.y = Mathf.Lerp(under, e.y, Mathf.SmoothStep(0f, 1f, sprintBlend));
                var sh = e + (shoulder - e).normalized * up;
                sh.y = Mathf.Min(sh.y, -.2f);
                shoulder = Vector3.Lerp(shoulder, sh, behindHand); elbow = Vector3.Lerp(elbow, e, behindHand);
            }
            upper.position = cameraFrame.TransformPoint(shoulder);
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
