using System;
using System.Collections.Generic;
using FiveRivers.Core;
using FiveRivers.Data;
using UnityEngine;

namespace FiveRivers.Combat
{
    // 조명탄 리듬 (GDD 2번 핵심 경험 1). S2에 한 발, S3에는 일정 간격으로 쏜다.
    // Illumination(0~1)을 적 명중률 · 안내 문구가 읽는다.
    public sealed class FlareDirector : MonoBehaviour
    {
        [SerializeField] FlowDirector director;
        [SerializeField] FlareConfig config;
        public FlareConfig Config => config;
        [SerializeField] Flare flarePrefab;
        [SerializeField] Effects effects;
        [SerializeField] Vector2 areaX = new Vector2(-15f, 15f);
        [SerializeField] Vector2 areaZ = new Vector2(35f, 60f);

        readonly List<Flare> flares = new List<Flare>();
        float nextLaunch = float.PositiveInfinity;
        // 2026-11-29 (사용자 지시 "매 프레임 박싱 할당 제거"): HoldTimerDisplay 가 리플렉션 없이 다음 발사 시각(Time.time 기준)을 읽는다.
        public float NextLaunchAt => nextLaunch;
        bool repeat;
        bool wasBright;
        System.Random rng = new System.Random(1950);

        public float Illumination { get; private set; }

        public event Action Launched;
        public event Action<Vector3> Burst; // where the flare pops open in the sky (its only sound)
        public event Action Darkening; // 마지막으로 타던 조명탄이 꺼지기 시작할 때

        void Start()
        {
            director.Flow.SectionChanged += OnSectionChanged;
            director.Flow.RetryRequested += OnRetry;
        }

        void OnSectionChanged(FlowTransition t)
        {
            switch (t.To)
            {
                case FlowSection.Scout:
                    // 2026-11-29 (5분 시연판, 처음 하는 사람 시선 평가 "첫 45초에 아무 사건이 없다"): 시연판은 정찰 조명탄을 바로 올린다
                    Schedule(config.scoutFlareDelay, false);
                    break;
                case FlowSection.Assault:
                    Schedule(config.assaultFirstDelay, true);
                    KpaSignalFlare.Fire(SignalFrom(new Vector3(0f, 0f, 112f)));   // from behind their line on the far slope
                    StartCoroutine(EnemyCall(SignalFrom(new Vector3(0f, 0f, 104f)), "SFX_KPA_Whistle_Distant", "SFX_KPA_Shout_Distant"));
                    break;
                case FlowSection.WestAssault:
                    LaunchWest();
                    KpaSignalFlare.Fire(SignalFrom(new Vector3(-52f, 0f, 62f)));  // and from the western ridge
                    StartCoroutine(EnemyCall(SignalFrom(new Vector3(-48f, 0f, 56f)), "SFX_KPA_Whistle_Distant", "SFX_KPA_Shout_Distant"));
                    break;
                case FlowSection.Title:
                case FlowSection.Tutorial:
                    ClearAll();
                    nextLaunch = float.PositiveInfinity;
                    // 시연판: 조작 학습 중에도 골짜기 위로 조명탄 한 발 — 어디를 봐야 하는지, 어떤 밤인지 글 없이 보여 준다
                    break;
                default:
                    nextLaunch = float.PositiveInfinity; // 이미 뜬 조명탄은 다 타고 꺼진다
                    break;
            }
        }

        // 2026-11-29 (사용자 지시 "재정비 때 그 당시에 어떻게 했는지 확인하고 호루라기가 필요한지 생각해서", 이어 "둘 다 만들어 봐"):
        // 고증 조사 결과 국군은 밤 재정비에 호루라기를 쓰지 않았고(FM 7-10 1949: 호루라기는 주의 · 사격 중지 · 공습/전차 경보뿐,
        // 야간 소음 통제), 인민군이 초록 신호탄과 호루라기로 돌격을 알렸다(Appleman, South to the Naktong 13 · 19 · 23장).
        // 초록 신호탄이 오른 뒤 적 집결지에서 먼 호루라기(길게 · 길게 · 짧게 셋), 이어 함성 "만세!" — 글 없이 "이제 온다"를 들려준다.
        public static float EnemyWhistleDelay = 0.9f, EnemyShoutDelay = 3.4f;
        FiveRivers.Audio.AudioDirector audioDirector;

        System.Collections.IEnumerator EnemyCall(Vector3 at, string whistle, string shout)
        {
            if (audioDirector == null) audioDirector = FindFirstObjectByType<FiveRivers.Audio.AudioDirector>();
            if (audioDirector == null) yield break;
            yield return new WaitForSeconds(EnemyWhistleDelay);
            audioDirector.PlaySpatial(whistle, at + Vector3.up * 2f);
            yield return new WaitForSeconds(EnemyShoutDelay - EnemyWhistleDelay);
            audioDirector.PlaySpatial(shout, at + Vector3.up * 1.6f);
        }

        // the enemy's own green signal flare goes up from the ground where they form up (see KpaSignalFlare)
        static Vector3 SignalFrom(Vector3 at)
        {
            var terrain = Terrain.activeTerrain;
            if (terrain != null) at.y = terrain.SampleHeight(at) + terrain.transform.position.y;
            return at;
        }

        void OnRetry(FlowCheckpoint checkpoint)
        {
            ClearAll();
            if (checkpoint == FlowCheckpoint.FirstContact) Schedule(config.scoutFlareDelay, false);
            else if (checkpoint == FlowCheckpoint.MainAssault) Schedule(config.assaultFirstDelay, true);
            else if (checkpoint == FlowCheckpoint.WestAssault) LaunchWest();
        }

        void Schedule(float delay, bool repeating)
        {
            nextLaunch = Time.time + delay;
            repeat = repeating;
        }

        // 2026-11-29 (사용자 지시 "빌드 실행했을 때의 화면이 눈에 안 띄고 어떤 게임인지 감이 안 와서 플레이하려는 느낌이 약하다"):
        // 시작 화면 뒤 들판에도 조명탄이 주기적으로 올라 이 게임의 핵심 장면(어둠 속 들판이 조명탄에 드러나는 순간)을 보여 준다.
        // 회차가 시작되면(조작 학습) ClearAll 로 지워지고, 그 순간은 날짜 화면(검은 화면)이 가린다.
        public static bool TitleFlares = true;
        public static float TitleFirstDelay = 1.2f, TitleInterval = 13f;
        float nextTitleFlare = -1f;

        void TitleFlareTick()
        {
            if (!TitleFlares || director == null || director.Flow == null || director.Flow.Section != FlowSection.Title)
            {
                nextTitleFlare = -1f;
                return;
            }
            if (nextTitleFlare < 0f) nextTitleFlare = Time.time + TitleFirstDelay;
            if (Time.time < nextTitleFlare) return;
            nextTitleFlare = Time.time + TitleInterval;
            // 시작 화면 시선(참호를 따라 오른쪽 앞, TitleScreen.TitleLook) 안, 들판 위
            LaunchAt(Mathf.Lerp(6f, 16f, (float)rng.NextDouble()), Mathf.Lerp(30f, 42f, (float)rng.NextDouble()));
        }

        void Update()
        {
            TitleFlareTick();
            if (Time.time >= nextLaunch)
            {
                Launch();
                nextLaunch = repeat ? Time.time + config.assaultInterval : float.PositiveInfinity;
            }

            float illum = 0f;
            bool anyBurning = false;
            for (int i = flares.Count - 1; i >= 0; i--)
            {
                var f = flares[i];
                if (f == null)
                {
                    flares.RemoveAt(i);
                    continue;
                }
                illum = Mathf.Max(illum, f.Brightness);
                if (!f.Fading) anyBurning = true;
            }
            Illumination = illum;
            if (wasBright && !anyBurning && illum > 0f) Darkening?.Invoke();
            wasBright = anyBurning;
        }

        public void Launch()
        {
            float x = Mathf.Lerp(areaX.x, areaX.y, (float)rng.NextDouble());
            float z = Mathf.Lerp(areaZ.x, areaZ.y, (float)rng.NextDouble());
            LaunchAt(x, z);
        }

        void LaunchWest()
        {
            nextLaunch = float.PositiveInfinity;
            LaunchAt(-20f, 38f);
        }

        // 2026-11-30 (사용자 지시 "긴장감을 끝까지 유지할수있게", 기획 검토 문제 2 "첫 적까지 너무 멀다"): 오프닝 걷기 중 먼 골짜기 위로
        // 조명탄 한 발 — 인솔 병장이 "숙여라"(ApproachDirector). 적은 나오지 않는다. 걷는 길(참호 뒤)에서 능선 너머로 보이는 자리.
        public static Vector2 ApproachFlareAt = new Vector2(10f, 62f);
        public void LaunchApproach() => LaunchAt(ApproachFlareAt.x, ApproachFlareAt.y);

        public void LaunchAt(float x, float z) // 2026-11-30: 밤 이동(NightRunDirector)도 쓴다
        {
            var pos = new Vector3(x, config.launchHeight, z);
            var flare = effects.SpawnTracked(flarePrefab, pos, Quaternion.identity);
            flare.Ignite(config);
            flares.Add(flare);
            Burst?.Invoke(pos);
            Launched?.Invoke();
        }

        public void ClearAll()
        {
            StopAllCoroutines();   // 2026-12-05: 적 호루라기 · 함성(EnemyCall)이 재시도 · 시작 화면 뒤에 울리지 않게
            foreach (var f in flares)
                if (f != null) Destroy(f.gameObject);
            flares.Clear();
            Illumination = 0f;
            wasBright = false;
        }
    }
}
