using FiveRivers.Combat;
using FiveRivers.Core;
using UnityEngine;

namespace FiveRivers.Narrative
{
    // 2026-11-29 (사용자 지시 "노무자들이 탄짊어지고 오는 것도 컷신으로 하나 만들고"): 재정비가 시작되면 지게부대 노무자 둘이
    // 탄약 상자를 지고 참호 뒤 비탈을 올라오는 모습을 두 컷으로 보인다. 글 없이 "탄이 사람 등으로 올라온다"를 보이는 장면.
    //   컷 1  참호 뒷둑 낮은 자리에서 비탈 아래를 본다: 어둠 속에서 허리를 굽힌 두 사람이 지게를 지고 올라온다 (천천히 다가간다)
    //   컷 2  앞사람 옆, 허리 높이: 굽은 등, 새끼줄 멜빵, 상자 무게에 눌린 걸음을 따라간다
    // 그다음 플레이어 눈으로 끊어 돌아온다(참호 벽이 사이에 있어 움직여 돌아오지 않는다). 회차에 한 번, Space · Enter 로 넘긴다.
    // 컷신 동안 회차 시계는 멈춘다(CutsceneRig) — 시연판 재정비 상한(35초)을 깎지 않는다.
    public sealed class PorterArrivalDirector : MonoBehaviour
    {
        public static bool Enabled = true;
        public static float StartAfter = 1.0f, Shot1 = 3.6f, Duration = 7.0f, HandBack = 1.2f;
        // 컷 1: 앞사람이 내려놓을 자리 기준 — 참호 쪽(+z)으로 0.5 m, 옆으로 1.1 m, 땅에서 0.6 m
        public static Vector3 RimCamera = new Vector3(1.1f, 0.6f, 0.5f);
        // 컷 2: 앞사람 기준 — 왼쪽 2.0 m, 가슴 높이 1.1 m, 앞쪽 1.5 m 에서 그를 돌아본다(굽은 몸 · 얼굴 · 등의 지게가 함께 보인다)
        // (첫 판 2.4 · 0.95 · 0.5 는 옆 뒤쪽이 되어 흰 옷 등판만 보였다 — 2026-11-29 화면 확인)
        public static Vector3 SideCamera = new Vector3(-2.0f, 1.1f, 1.5f);

        FlowDirector director;
        PlayerController player;
        PorterTrain train;
        CutsceneRig rig;
        float regroupAt = -1f;
        bool playedThisRun;
        Vector3 rimPosition, look;

        public bool Playing => rig != null && rig.Playing;

        public void Configure(FlowDirector flow, PorterTrain porters)
        {
            director = flow;
            train = porters;
        }

        void Start()
        {
            if (director == null) director = FindFirstObjectByType<FlowDirector>();
            player = FindFirstObjectByType<PlayerController>();
            if (director == null || player == null) { enabled = false; return; }
            rig = new CutsceneRig(this, director, player, "PorterArrival") { CutBack = true };
            director.Flow.SectionChanged += OnSection;
        }

        void OnDestroy()
        {
            if (rig != null) rig.End();
            if (director != null && director.Flow != null) director.Flow.SectionChanged -= OnSection;
        }

        void OnSection(FlowTransition t)
        {
            if (t.To == FlowSection.Title || t.To == FlowSection.Tutorial) playedThisRun = false;
            regroupAt = t.To == FlowSection.Regroup && t.From != FlowSection.Regroup ? Time.time : -1f;
            if (t.To != FlowSection.Regroup && rig != null) rig.End();
        }

        void Update()
        {
            if (Playing) { Play(); return; }
            if (!Enabled || playedThisRun || regroupAt < 0f || Time.time - regroupAt < StartAfter) return;
            if (director.Flow.Paused || CutsceneRig.Running > 0 || !director.Flow.IsRunning) return;
            var lead = train != null ? train.Lead : null;
            if (lead == null) return;
            // 앞사람이 이미 거의 다 왔으면(늦게 시작됨) 보이지 않는다 — 다가오는 모습이 이 장면의 전부다
            if ((lead.position - train.LeadDrop).sqrMagnitude < 9f) { playedThisRun = true; return; }
            var toTrench = Flat(train.LeadDrop - lead.position);
            var right = Vector3.Cross(Vector3.up, toTrench);
            rimPosition = train.LeadDrop + right * RimCamera.x + Vector3.up * RimCamera.y + toTrench * RimCamera.z;
            look = lead.position + Vector3.up * 1.1f;
            if (!rig.Begin(Duration, HandBack)) return;
            playedThisRun = true;
        }

        void Play()
        {
            if (!rig.Advance()) return;
            var lead = train != null ? train.Lead : null;
            if (lead == null) { rig.End(); return; }
            float time = rig.Time;
            Vector3 position, target; float fov;
            if (time < Shot1)
            {
                float u = Mathf.InverseLerp(0f, Shot1, time);
                position = rimPosition;
                // 앞사람만 본다. 두 사람은 상자 자리만큼(약 12 m) 떨어져 올라와, 가운데를 보면 둘 다 화면 끝으로 빠졌다(2026-11-29 화면 확인).
                // 뒷사람은 가까이 있을 때만 화면 안으로 조금 끌어들인다.
                var second = train.Second;
                var center = second != null && (second.position - lead.position).sqrMagnitude < 16f ? Vector3.Lerp(lead.position, second.position, 0.25f) : lead.position;
                target = center + Vector3.up * 1.0f;
                fov = Mathf.Lerp(42f, 32f, u * u * (3f - 2f * u));
            }
            else
            {
                float u = Mathf.InverseLerp(Shot1, Duration - HandBack, time);
                var fwd = Flat(lead.forward);
                var right = Vector3.Cross(Vector3.up, fwd);
                position = lead.position + right * SideCamera.x + Vector3.up * SideCamera.y + fwd * (SideCamera.z - 0.25f * u);
                target = lead.position + Vector3.up * 0.9f - fwd * 0.1f;
                fov = Mathf.Lerp(40f, 36f, u);
            }
            position = Unblocked(target, position, lead);
            bool cut = time - Time.deltaTime < Shot1 && time >= Shot1;
            look = cut ? target : Vector3.Lerp(look, target, 1f - Mathf.Exp(-Time.deltaTime * 5f));
            if (rig.Frame(position, Quaternion.LookRotation(look - position), fov)) rig.End();
        }

        // 나무 줄기 · 둔덕이 사이를 가리면 카메라를 그쪽으로 당긴다(뒷자리에서 줄기가 화면 가운데를 막았다 — 2026-11-29 화면 확인)
        static Vector3 Unblocked(Vector3 target, Vector3 camera, Transform subject)
        {
            var to = camera - target;
            if (!Physics.Raycast(target, to.normalized, out var hit, to.magnitude, WorldQuery.Solid, QueryTriggerInteraction.Ignore)) return camera;
            if (subject != null && hit.collider.transform.IsChildOf(subject)) return camera;
            return hit.point - to.normalized * 0.3f;
        }

        static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.forward;
        }
    }
}
