using FiveRivers.Audio;
using FiveRivers.Combat;
using FiveRivers.Core;
using FiveRivers.DebugTools;
using FiveRivers.UI;
using UnityEngine;

namespace FiveRivers.Narrative
{
    // Staged moment of the western assault (2026-11-12): Choi Man-su is hit. Until now he fell at the far end of
    // the trench while the player was busy shooting the other way, and the loss the silence is built on went unseen.
    //   shot 1  along the trench beside him: he is still firing, then he is hit and goes down
    //   shot 2  low on the ground beyond him, the trench and the men still fighting behind, then back into the player's eyes — turned to his place
    // NarrativeDirector.West starts it and plays the fall when HitAt has passed. Once per run. Space or Enter skips.
    //
    // 2026-11-29 (사용자 지시 "최만수가 죽었을때 지금 별감정이 안느껴지니까 슬픈감정이 느껴지게 설계해놔"): 전에는 7.6초 동안 싸움 소리가
    // 그대로 이어지는 가운데 그가 넘어가고 바로 싸움으로 돌아왔다 — 사건으로는 읽혀도 상실로는 느껴지지 않았다. 글 없이 슬픔을 주는 네 가지:
    //  1) 시간: 맞는 순간부터 1.6초 느려진다(0.4배) — 플레이어가 그를 "보는" 시간.
    //  2) 소리: 귀가 먹먹해지고(Deafen) 전투 음악이 빠지며, 그 아래로 회상 음악이 천천히 올라온다(AudioDirector.Mourn).
    //  3) 편지: 가슴 주머니의 편지(재정비 때 그가 이야기한 그 편지)가 빠져 팔랑이며 그의 손 옆에 떨어진다 — 두 번째 컷의 앞에 걸린다.
    //  4) 얼굴: 두 번째 컷에서 그의 눈이 천천히 감긴다.
    // 두 번째 컷을 1초 길게(편지와 손을 볼 시간) — 전체 7.6 → 8.6초(느린 시간 제외).
    public sealed class MansuFallDirector : MonoBehaviour, IDebugPanel
    {
        public static bool Enabled = true;
        public const float HitAt = 0.9f;
        public static float Shot1 = 3.4f, Duration = 8.6f, HandBack = 1.3f;
        // camera offsets in his own frame (x = along the trench, toward the player's side; y = up; z = toward the enemy)
        public static Vector3 SideCamera = new Vector3(2.3f, 1.25f, -0.25f), SideLook = new Vector3(0f, 1.15f, 0.1f);
        // 2026-11-16: the trench floor is 1.8 m wide since the FM 5-15 rebuild; 1.7 m back put the lens inside the rear wall
        // 2026-11-29: 0.5 → 0.38 m, 편지가 바닥에서 화면 아래 앞쪽에 걸리도록 조금 더 낮게
        public static Vector3 LowCamera = new Vector3(-2.2f, 0.32f, -0.9f), LowLook = new Vector3(0.2f, 0.3f, -0.5f);
        // 2026-11-29: 느린 시간 · 편지 · 눈
        public static float SlowScale = 0.4f, SlowSeconds = 1.6f, LetterAfterHit = 0.3f, LetterNear = 1.15f, EyesCloseAt = 1.1f, EyesCloseSeconds = 0.9f;
        public static float DeafSeconds = 4.5f, DeafAmount = 0.8f, MournSeconds = 32f;

        FlowDirector director;
        PlayerController player;
        ObjectiveDisplay objective;
        FiveRivers.Data.GameText copy;
        CutsceneRig rig;
        Transform subject;
        Animator subjectAnimator;
        Vector3 origin, look;
        Quaternion frame;
        float sideSign = 1f, litSign = 1f;
        bool playedThisRun;
        // 2026-11-29
        AudioDirector sound;
        FaceRig face;
        bool hitDone, letterDone, slowOwned;

        public bool Playing => rig != null && rig.Playing;
        public float Elapsed => rig != null ? rig.Time : 0f;
        // NarrativeDirector.West 가 재정비 때 그의 가슴에 꽂아 둔 편지
        public MansuLetter Letter { get; set; }

        public void Configure(FlowDirector flow, PlayerController playerController, ObjectiveDisplay objectiveDisplay, FiveRivers.Data.GameText text)
        {
            director = flow;
            player = playerController;
            objective = objectiveDisplay;
            copy = text;
            rig = new CutsceneRig(this, flow, playerController, "MansuFall") { CutBack = true };
        }

        void Start()
        {
            director.Flow.SectionChanged += OnSectionChanged;
            director.Flow.RetryRequested += OnRetry;
            sound = FindFirstObjectByType<AudioDirector>();
        }

        void OnDestroy()
        {
            EndSlow();
            if (rig != null) rig.End();
            if (director == null || director.Flow == null) return;
            director.Flow.SectionChanged -= OnSectionChanged;
            director.Flow.RetryRequested -= OnRetry;
        }

        void OnSectionChanged(FlowTransition t)
        {
            if (t.To == FlowSection.Title || t.To == FlowSection.Tutorial) playedThisRun = false;
            if (t.To != FlowSection.WestAssault) Finish();
        }

        void OnRetry(FlowCheckpoint checkpoint) => Finish();

        // Starts the sequence on him. False when it will not play (switched off, already shown this run).
        public bool Begin(Transform mansu)
        {
            if (!Enabled || playedThisRun || Playing || mansu == null || !director.Flow.IsExpanded) return false;
            subject = mansu;
            subjectAnimator = mansu.GetComponentInChildren<Animator>();
            face = mansu.GetComponentInChildren<FaceRig>(true);
            origin = mansu.position;
            var facing = mansu.forward; facing.y = 0f;
            frame = facing.sqrMagnitude > .01f ? Quaternion.LookRotation(facing) : Quaternion.identity;
            // stay on the side of him the player is on, so the cut does not jump across the line between them
            sideSign = Vector3.Dot(player.transform.position - origin, frame * Vector3.right) >= 0f ? 1f : -1f;
            // the first shot stands on the side the moon lights him from: from the other side he was a black
            // shape against the lit ground and the hit could not be read (2026-11-13)
            litSign = -sideSign;
            Light key = null;
            foreach (var light in FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (light.type == LightType.Directional && light.enabled && (key == null || light.intensity > key.intensity)) key = light;
            if (key != null) litSign = Vector3.Dot(frame * Vector3.right, -key.transform.forward) >= 0f ? 1f : -1f;
            look = Side(SideLook);
            if (!rig.Begin(Duration, HandBack)) return false;
            playedThisRun = true;
            hitDone = letterDone = false;
            objective.Hide();
            // the player comes out of it looking at his place
            var toward = origin - player.transform.position; toward.y = 0f;
            if (toward.sqrMagnitude > 1f) player.transform.rotation = Quaternion.LookRotation(toward);
            return true;
        }

        Vector3 Local(Vector3 offset) => origin + frame * new Vector3(offset.x * sideSign, offset.y, offset.z);
        Vector3 Side(Vector3 offset) => origin + frame * new Vector3(offset.x * litSign, offset.y, offset.z);

        void Update()
        {
            if (!Playing || !rig.Advance()) return;
            float time = rig.Time;
            Moments(time);
            Vector3 position, target; float fov;
            var chest = Chest();
            var along = frame * Vector3.right * sideSign;
            if (time < Shot1)
            {
                float u = Mathf.InverseLerp(0f, Shot1, time);
                position = Side(SideCamera) - frame * Vector3.right * (litSign * 0.35f * u);
                target = Vector3.Lerp(Side(SideLook), chest, 0.8f); // follows him down as he falls
                fov = Mathf.Lerp(40f, 36f, u);
            }
            else
            {
                float u = Mathf.InverseLerp(Shot1, Duration - HandBack, time);
                position = Local(LowCamera) + along * (0.3f * u);
                target = Vector3.Lerp(Local(LowLook), chest, 0.7f);
                // 2026-11-29: 편지가 내려앉았으면 화면이 편지와 그의 가슴 사이를 본다 — 편지가 앞, 그가 뒤
                if (Letter != null && Letter.Now == MansuLetter.State.Lying) target = Vector3.Lerp(Letter.RestPoint, chest, 0.55f);
                fov = Mathf.Lerp(38f, 33f, u);   // 2026-11-29: 40→36 에서, 천천히 그에게 다가간다
            }
            look = time < Shot1 || time - Time.deltaTime >= Shot1 ? Vector3.Lerp(look, target, 1f - Mathf.Exp(-Time.deltaTime * 6f)) : target;
            if (rig.Frame(position, Quaternion.LookRotation(look - position), fov)) Finish();
        }

        // 2026-11-29: 맞는 순간 · 편지 · 느린 시간 · 눈
        void Moments(float time)
        {
            if (!hitDone && time >= HitAt)
            {
                hitDone = true;
                if (sound != null)
                {
                    sound.Deafen(DeafSeconds, DeafAmount, ring: false);
                    sound.Mourn(MournSeconds);
                }
                BeginSlow();
            }
            if (hitDone && slowOwned)
            {
                float s = SlowAt(time - HitAt);
                director.BaseTimeScale = s;
                if (!director.Flow.Paused) Time.timeScale = s;
                if (time - HitAt >= SlowSeconds) EndSlow();
            }
            if (!letterDone && time >= HitAt + LetterAfterHit)
            {
                letterDone = true;
                if (Letter != null && Letter.Now == MansuLetter.State.Pocket)
                {
                    var cam = Local(LowCamera);
                    var spot = MansuLetter.LandingPoint(origin, cam, LetterNear);
                    spot.y = Floor(spot);
                    Letter.Drop(spot, cam);
                }
            }
            if (face != null)
                face.EyesShut = Mathf.Clamp01((time - Shot1 - EyesCloseAt) / Mathf.Max(0.05f, EyesCloseSeconds));
        }

        // ---- 순수 계산 (테스트) ----
        // 맞은 뒤 지난 시간(게임 시간) → 시간 배율: 0.15초 만에 SlowScale 로 들어가고, 끝 0.5초 동안 1로 돌아온다
        public static float SlowAt(float sinceHit)
        {
            if (sinceHit <= 0f) return 1f;
            if (sinceHit >= SlowSeconds) return 1f;
            float into = Mathf.Clamp01(sinceHit / 0.15f);
            float outOf = Mathf.Clamp01((SlowSeconds - sinceHit) / 0.5f);
            return Mathf.Lerp(1f, SlowScale, Mathf.Min(into, outOf));
        }

        // 점검 모드(SmokeRunner)가 시간 배율을 바꿔 둔 때는 손대지 않는다
        void BeginSlow()
        {
            if (director == null || !Mathf.Approximately(director.BaseTimeScale, 1f)) return;
            slowOwned = true;
        }

        void EndSlow()
        {
            if (!slowOwned) return;
            slowOwned = false;
            if (director == null) return;
            director.BaseTimeScale = 1f;
            if (!director.Flow.Paused) Time.timeScale = 1f;
        }

        // 편지가 내려앉을 바닥: 그 자리 위에서 아래로, 그의 몸과 편지는 빼고
        static readonly RaycastHit[] floorHits = new RaycastHit[12];
        float Floor(Vector3 point)
        {
            int n = Physics.RaycastNonAlloc(point + Vector3.up * 1.2f, Vector3.down, floorHits, 3f, WorldQuery.Solid, QueryTriggerInteraction.Ignore);
            float best = float.NegativeInfinity;
            for (int i = 0; i < n; i++)
            {
                if (subject != null && floorHits[i].collider.transform.IsChildOf(subject)) continue;
                best = Mathf.Max(best, floorHits[i].point.y);
            }
            return float.IsNegativeInfinity(best) ? origin.y : best;
        }

        Vector3 Chest()
        {
            if (subject == null) return origin + Vector3.up;
            var chest = subjectAnimator != null && subjectAnimator.isHuman ? subjectAnimator.GetBoneTransform(HumanBodyBones.Chest) : null;
            return chest != null ? chest.position : subject.position + Vector3.up * 1.1f;
        }

        void Finish()
        {
            EndSlow();
            if (!Playing) return;
            rig.End();
            if (director.Flow.Section == FlowSection.WestAssault && copy != null) objective.Show(copy.objectiveWest);
        }

        public string DebugTitle => "최만수 전사 연출";

        public void DrawDebug()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            GUILayout.Label(Playing ? $"재생 중 {rig.Time:0.0}/{Duration:0.0}초 (Space · Enter 건너뛰기)" : playedThisRun ? "이번 회차에 재생함" : "서쪽 공세에서 최만수가 쓰러질 때 재생");
            Enabled = GUILayout.Toggle(Enabled, "최만수 전사 연출 켜기");
#endif
        }
    }
}
