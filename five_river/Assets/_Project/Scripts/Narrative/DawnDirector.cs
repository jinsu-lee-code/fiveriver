using System.Collections.Generic;
using FiveRivers.Core;
using UnityEngine;

namespace FiveRivers.Narrative
{
    // S6 새벽: 20초 동안 밤 → 새벽빛으로 바뀌고, 뒤쪽에서 보충병 실루엣이 지친 걸음으로 들어온다 (GDD 4번 S6).
    // 새 회차가 시작되면 밤으로 되돌린다.
    public sealed class DawnDirector : MonoBehaviour
    {
        [SerializeField] FlowDirector director;
        [SerializeField] LevelPoints points;
        [SerializeField] Light moon;
        [SerializeField] Camera view;
        [SerializeField] GameObject reinforcementPrefab;
        // 2026-11-30 (사용자 지시 "처음에는 정규군이랑 같이 가는 식으로"): 전체판 오프닝 · 박격포 부상병은 정규군 분대원(학도병 아님)
        [SerializeField] GameObject regularPrefab;
        [SerializeField] int reinforcements = 4;
        [SerializeField] float walkSpeed = 0.8f;
        // 2026-12-01 (AA 검수: 학도병과 정규군 걸음이 같은 사람으로 읽힘): 학도병 지친 걷기를 보폭 짧게 · 발 끌며 다시 만들었다 —
        // 디딘 발 0.68 m/s(1배). 걷는 속도도 1.1 → 0.8 m/s 로 낮춰 재생 1.2배 남짓(빨리 돌린 종종걸음 아니게)
        public static float StudentWalkClipSpeed = 0.68f;

        [Header("새벽 보충병 수송")]
        [SerializeField] DawnTruckSequence truckPrefab;
        [SerializeField] Transform truckArrivalStart;
        [SerializeField] Transform truckArrivalStop;
        DawnTruckSequence truckSequence;
        // 확장 흐름: 윤태석은 고지 정상 아래 비탈에서 따로 올라온다 (SpawnClimber). 트럭 인원은 참호에 남는다.
        Transform climber;
        public float DawnRate { get; set; } = 1f; // SummitDawnDirector hurries the daybreak while its view is on the sky
        public DawnTruckSequence TruckSequence => truckSequence;
        public Transform Truck => truckSequence != null ? truckSequence.transform : null;
        public Transform TruckStop => truckArrivalStop;
        public GameObject ReinforcementPrefab => reinforcementPrefab;
        public GameObject RegularPrefab => regularPrefab != null ? regularPrefab : reinforcementPrefab;
        public Vector3 DawnLightEuler => dawnLightEuler;
        public Transform TaeSeok => director.Flow.IsExpanded ? climber : truckSequence != null ? truckSequence.JoinedLead : walkers.Count > 0 ? walkers[0] : null;
        [SerializeField] FiveRivers.Data.GameText.Line arrivalNarration = new FiveRivers.Data.GameText.Line
        {
            text = "동이 틀 무렵, 학도병들이 보충 인원으로 참호에 합류했다.",
            duration = 7f, voice = ""
        };

        [Header("새벽 색")]
        [SerializeField] Color dawnLight = new Color(1f, 0.78f, 0.6f);
        [SerializeField] float dawnIntensity = 1.1f;
        [Tooltip("새벽 색보정 볼륨. 새벽 진행도만큼 가중치를 올린다 (2026-11-16 아트 패스).")]
        [SerializeField] UnityEngine.Rendering.Volume dawnGrade;
        [SerializeField] Vector3 dawnLightEuler = new Vector3(8f, 120f, 0f); // 오른쪽 뒤에서 낮게 (실루엣)
        [SerializeField] Color dawnSky = new Color(0.55f, 0.55f, 0.62f);
        [SerializeField] Color dawnEquator = new Color(0.45f, 0.40f, 0.38f);
        [SerializeField] Color dawnFog = new Color(0.52f, 0.50f, 0.55f);
        // the night haze thins as the day breaks, so the valley and the truck below read from the crest
        [SerializeField] float dawnFogDensity = .0075f;

        Color nightLight, nightSky, nightEquator, nightFog, nightBackground;
        float nightIntensity, nightFogDensity;
        Quaternion nightRotation;
        readonly List<Transform> walkers = new List<Transform>();
        readonly List<Vector3> walkerDestinations = new List<Vector3>();
        readonly List<Animator> walkerAnimators = new List<Animator>();
        static readonly int SpeedId = Animator.StringToHash("Speed");
        Terrain ground;
        float blend;
        Material originalSky, runtimeSky;
        HillAssaultDirector hill;
        // the ridge is retaken "before the day breaks": the sky only greys while climbing and breaks at the summit
        [SerializeField, Range(0f, 1f)] float preDawnAtSummit = .35f;
        float lastEnvironmentBlend=-1f;

        void Awake()
        {
            ground = Terrain.activeTerrain;
            if (director.Flow.IsExpanded)
            {
                (hill = gameObject.AddComponent<HillAssaultDirector>()).Configure(director, this, points, view);
                // 2026-11-30 전체판 오프닝: 정규군 분대원들과 참호로 올라오기 (ApproachDirector, 시연판은 스스로 건너뜀)
                gameObject.AddComponent<ApproachDirector>().Configure(director, points, RegularPrefab, view);
                gameObject.AddComponent<SummitDawnDirector>().Configure(director, FindFirstObjectByType<FiveRivers.Combat.PlayerController>(), this, FindFirstObjectByType<FiveRivers.UI.ObjectiveDisplay>());
            }
            DarkenNight();
            nightLight = moon.color;
            nightIntensity = moon.intensity;
            nightRotation = moon.transform.rotation;
            nightSky = RenderSettings.ambientSkyColor;
            nightEquator = RenderSettings.ambientEquatorColor;
            nightFog = RenderSettings.fogColor;
            nightFogDensity = RenderSettings.fogDensity;
            nightBackground = view.backgroundColor;
            originalSky=RenderSettings.skybox;
            if(originalSky!=null && originalSky.HasProperty("_DawnBlend"))
            {
                runtimeSky=new Material(originalSky){name="NightDawnSky_Runtime"};
                runtimeSky.SetFloat("_DawnBlend",0f);
                RenderSettings.skybox=runtimeSky;
            }
        }

        // 2026-11-30 (사용자 지시 "밤의 밝기를 아예 어둡게 만들어서 조명탄이 터졌을때 적이 보여서 공포와 어둠에서 오는 처절함을
        // 느낄수있게"): 밤의 달빛 · 주변광 · 안개빛을 줄이고, 노출을 NightExposureDrop 단 내리는 전용 볼륨을 위에 얹는다. 조명탄 빛은
        // FlareConfig 에서 같은 만큼(2^단) 올려, 조명탄 아래는 전과 같은 밝기이고 그 밖은 어둠 — 적은 조명탄이 터져야 보인다.
        // 새벽이 오는 만큼(blend) 이 어둠은 걷힌다(새벽 장면은 전과 같다). 씬 값은 바꾸지 않는다(실행 중에만).
        public static float NightMoonScale = .35f, NightAmbientScale = .35f, NightFogScale = .45f, NightExposureDrop = 1.3f;
        public static bool DarkNight = true;
        UnityEngine.Rendering.Volume nightDark;

        void DarkenNight()
        {
            if (!DarkNight) return;
            moon.intensity *= NightMoonScale;
            foreach (var l in FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (l != moon && l.type == LightType.Directional && l.name.StartsWith("Moon")) l.intensity *= NightMoonScale;
            RenderSettings.ambientSkyColor *= NightAmbientScale;
            RenderSettings.ambientEquatorColor *= NightAmbientScale;
            RenderSettings.ambientGroundColor *= NightAmbientScale;
            RenderSettings.fogColor *= NightFogScale;
            // 밤 노출: 밑에 깔린 전역 볼륨의 노출에서 NightExposureDrop 만큼 뺀 값을 우선순위 높은 볼륨으로 덮는다
            float baseExposure = 0f;
            foreach (var v in FindObjectsByType<UnityEngine.Rendering.Volume>(FindObjectsSortMode.None))
                if (v.isGlobal && v.sharedProfile != null && v.weight > .5f && v.sharedProfile.TryGet<UnityEngine.Rendering.Universal.ColorAdjustments>(out var ca) && ca.postExposure.overrideState)
                    baseExposure = Mathf.Max(baseExposure, ca.postExposure.value);
            var go = new GameObject("[NightDark20261130]");
            go.transform.SetParent(transform, false);
            nightDark = go.AddComponent<UnityEngine.Rendering.Volume>();
            nightDark.isGlobal = true;
            nightDark.priority = 40f;
            var profile = ScriptableObject.CreateInstance<UnityEngine.Rendering.VolumeProfile>();
            profile.name = "NightDark_Runtime";
            var grade = profile.Add<UnityEngine.Rendering.Universal.ColorAdjustments>(false);
            grade.postExposure.Override(baseExposure - NightExposureDrop);
            nightDark.sharedProfile = profile;
            nightDark.weight = 1f;
        }

        void OnDestroy()
        {
            if(director!=null && director.Flow!=null)director.Flow.SectionChanged-=OnSectionChanged;
            ClearWalkers();
            if(runtimeSky!=null)
            {
                if(RenderSettings.skybox==runtimeSky)RenderSettings.skybox=originalSky;
                Destroy(runtimeSky);
            }
        }

        void Start()
        {
            director.Flow.SectionChanged += OnSectionChanged;
            ProbeScenarioBlend.Blend(0f);
        }

        void OnSectionChanged(FlowTransition t)
        {
            if (t.To == FlowSection.Dawn) SpawnWalkers();
            // 임무 2 (2026-12-02): 밤이 아니다 — 이어하기 · 바로가기로 들어와도 밤 볼륨이 남지 않게 새벽(1)에 둔다. 시간대는 Mission2Director 가 덮어쓴다
            if (t.To.IsMission2() && blend < 1f)
            {
                ClearWalkers();
                blend = 1f;
                Apply();
            }
            if ((t.To == FlowSection.HillAssault || t.To == FlowSection.Result) && truckSequence != null) truckSequence.StopEngine();
            // 새 회차 · 시작 화면 · (디버그) 새벽 이전 구간으로 돌아가면 밤으로
            if ((t.To < FlowSection.Dawn || t.To == FlowSection.Regroup || t.To == FlowSection.WestAssault) && (blend > 0f || walkers.Count > 0 || truckSequence != null))
            {
                ClearWalkers();
                blend = 0f;
                Apply();
            }
        }

        void Update()
        {
            var flow = director.Flow;
            if (nightDark != null) { float e = blend * blend * (3f - 2f * blend); nightDark.weight = 1f - e; }
            if (flow.Section == FlowSection.Dawn || flow.Section == FlowSection.HillAssault || flow.Section == FlowSection.Result)
            {
                float duration = Mathf.Max(1f, director.Config.dawnDuration);
                if (flow.Section == FlowSection.Result) blend = 1f;
                // 확장 흐름은 능선 탈환 중에 동이 트기 시작해 정상의 새벽까지 이어진다
                else if (flow.Section == FlowSection.HillAssault)
                {
                    float cap = preDawnAtSummit * (hill != null ? hill.ClimbProgress : 0f);
                    blend = Mathf.MoveTowards(blend, cap, Time.deltaTime / duration);
                }
                else if (flow.IsExpanded) blend = Mathf.MoveTowards(blend, 1f, Time.deltaTime / duration * DawnRate);
                else blend = Mathf.Clamp01((float)flow.SectionTime / duration);
                Apply();
            }
            Hail();
            if (truckSequence != null)
            {
                truckSequence.SetPaused(flow.Paused);
                if (!flow.Paused) truckSequence.Tick(Time.deltaTime);
            }
            for (int i=0;i<walkers.Count;i++)
            {
                var w=walkers[i];
                if (w == null) continue;
                var destination=walkerDestinations[i];
                destination.y=w.position.y;
                bool moving=(destination-w.position).sqrMagnitude>.02f;
                var position=Vector3.MoveTowards(w.position,destination,walkSpeed*Time.deltaTime);
                Ground(ref position);
                w.position=position;
                if(walkerAnimators[i]!=null)walkerAnimators[i].SetFloat(SpeedId,moving?walkSpeed:0f);
            }
        }

        void Apply()
        {
            float e = blend * blend * (3f - 2f * blend);
            moon.color = Color.Lerp(nightLight, dawnLight, e);
            moon.intensity = Mathf.Lerp(nightIntensity, dawnIntensity, e);
            moon.transform.rotation = Quaternion.Slerp(nightRotation, Quaternion.Euler(dawnLightEuler), e);
            RenderSettings.ambientSkyColor = Color.Lerp(nightSky, dawnSky, e);
            RenderSettings.ambientEquatorColor = Color.Lerp(nightEquator, dawnEquator, e);
            RenderSettings.fogColor = Color.Lerp(nightFog, dawnFog, e);
            RenderSettings.fogDensity = Mathf.Lerp(nightFogDensity, dawnFogDensity, e);
            view.backgroundColor = Color.Lerp(nightBackground, dawnFog, e);
            if (dawnGrade != null) dawnGrade.weight = e;
            ProbeScenarioBlend.Blend(e); // 구워 둔 간접광(APV)도 같은 비율로 밤 → 새벽 (2026-11-26)
            if(runtimeSky!=null)
            {
                runtimeSky.SetFloat("_DawnBlend",e);
                // Refresh ambient reflection at a few blend milestones, not every frame.
                if(Mathf.Abs(e-lastEnvironmentBlend)>=.24f || (e==0f&&lastEnvironmentBlend!=0f) || (e==1f&&lastEnvironmentBlend!=1f))
                { DynamicGI.UpdateEnvironment();lastEnvironmentBlend=e; }
            }
        }

        void SpawnWalkers()
        {
            ClearWalkers();
            if (truckPrefab != null)
            {
                truckSequence = Instantiate(truckPrefab, transform);
                truckSequence.Arrived += OnReinforcementsArrived;
                if (!truckSequence.Begin(reinforcementPrefab, reinforcements, points.reinforcementsEnd,
                    walkSpeed, ground, truckArrivalStart, truckArrivalStop))
                {
                    Debug.LogError("Dawn truck route or passenger sockets are incomplete.", this);
                    Destroy(truckSequence.gameObject);
                    truckSequence = null;
                }
                return;
            }
            var start = points.reinforcementsStart.position;
            var end = points.reinforcementsEnd.position;
            var dir = (end - start);
            dir.y = 0f;
            if(dir.sqrMagnitude<.001f)return;
            var rotation=Quaternion.LookRotation(dir);
            for (int i = 0; i < reinforcements; i++)
            {
                float lateral=(i-(reinforcements-1)*.5f)*2.2f;
                var pos = start + rotation*new Vector3(lateral,0f,-i*1.6f);
                Ground(ref pos);
                var w = Instantiate(reinforcementPrefab, pos, rotation, transform);
                walkers.Add(w.transform);
                walkerDestinations.Add(end+rotation*new Vector3(lateral,0f,0f));
                var animator=w.GetComponentInChildren<Animator>();
                if(animator!=null)
                {
                    animator.applyRootMotion=false;
                    animator.SetFloat(SpeedId,walkSpeed);
                    animator.speed=walkSpeed/StudentWalkClipSpeed; // 학도병 지친 걷기의 디딘 발 속도(1배 재생)
                    animator.Play("Walk_Tired",0,i*.23f);
                }
                walkerAnimators.Add(animator);
            }
        }

        // 2026-11-29 (사용자 지시 "손짓 애니메이션도 만들어서 넣어" · "글이나 대사 없어도 이해가 되는 부분으로 구성해"):
        // 올라오는 보충병(윤태석)이 HailWithin 안에 들어오면 그와 가장 가까운 아군이 그쪽으로 손을 높이 들어 부른다
        // (ArmSignalKind.Welcome, 교범 JOIN ME 응용). 윤태석은 HailAnswerAfter초 뒤 손을 들어 답한다 — 말이 없어도 한편임이
        // 보인다. 아직 멀면 HailAgainAfter초 뒤 한 번 더(HailsMost번까지). 컷신 중에는 하지 않는다.
        public static float HailWithin = 28f, HailNotWithin = 5f, HailAgainAfter = 6f, HailAnswerAfter = 1.3f;
        public static int HailsMost = 2;
        public static bool StudentAnswers = true;
        int hails;
        float nextHailAt, answerAt = -1f;
        Vector3 hailedFrom;

        void Hail()
        {
            var flow = director.Flow;
            if (flow.Section != FlowSection.Dawn || flow.Paused || CutsceneRig.Running > 0) return;
            if (hails >= HailsMost && answerAt < 0f) return;
            var who = TaeSeok;
            if (who == null) return;
            if (answerAt >= 0f && Time.time >= answerAt)
            {
                answerAt = -1f;
                var answer = ArmSignal.On(who);
                if (answer != null) answer.Play(ArmSignalKind.Hail, hailedFrom);
            }
            if (hails >= HailsMost || Time.time < nextHailAt) return;
            nextHailAt = Time.time + 1f;   // 아직 부를 사람이 없으면 1초 뒤 다시 찾는다
            var ally = AllySignals.Nearest(who.position, HailWithin, view != null ? view.transform : null);
            if (ally == null || Vector3.Distance(ally.transform.position, who.position) < HailNotWithin) return;
            if (!ally.Signal(ArmSignalKind.Welcome, who.position + Vector3.up * 1.4f, who)) return;
            hails++;
            nextHailAt = Time.time + HailAgainAfter;
            if (hails == 1 && StudentAnswers) { answerAt = Time.time + HailAnswerAfter; hailedFrom = ally.transform.position + Vector3.up * 1.4f; }
        }

        // 정상 아래 비탈에서 올라오는 윤태석. 걷기는 HillAssaultDirector가 맡는다.
        public Transform SpawnClimber(Vector3 position, Quaternion rotation)
        {
            if (climber != null) Destroy(climber.gameObject);
            if (reinforcementPrefab == null) return null;
            Ground(ref position);
            climber = Instantiate(reinforcementPrefab, position, rotation, transform).transform;
            climber.name = "학도병 윤태석";
            var animator = climber.GetComponentInChildren<Animator>();
            if (animator != null) animator.applyRootMotion = false;
            return climber;
        }

        void OnReinforcementsArrived()
        {
            var subtitles = FindFirstObjectByType<FiveRivers.UI.SubtitleDisplay>();
            if (subtitles == null) return;
            subtitles.Say(arrivalNarration);
            if (director.Flow.IsExpanded && TaeSeok != null)
            {
                TaeSeok.name = "학도병 윤태석";

            }
        }

        void Ground(ref Vector3 position)
        {
            if(ground==null||ground.terrainData==null)return;
            var local=position-ground.transform.position;var size=ground.terrainData.size;
            if(local.x<0f||local.z<0f||local.x>size.x||local.z>size.z)return;
            position.y=ground.SampleHeight(position)+ground.transform.position.y+.008f;
        }

        void ClearWalkers()
        {
            hails = 0; nextHailAt = 0f; answerAt = -1f;
            if (climber != null) Destroy(climber.gameObject);
            climber = null;
            if (truckSequence != null)
            {
                truckSequence.Arrived -= OnReinforcementsArrived;
                truckSequence.gameObject.SetActive(false);
                Destroy(truckSequence.gameObject);
                truckSequence = null;
            }
            foreach (var w in walkers)
                if (w != null) Destroy(w.gameObject);
            walkers.Clear();
            walkerDestinations.Clear();
            walkerAnimators.Clear();
        }
    }
}



