using System.Collections.Generic;
using FiveRivers.Combat;
using FiveRivers.Core;
using FiveRivers.Data;
using FiveRivers.UI;
using UnityEngine;

namespace FiveRivers.Audio
{
    // 소리 연결 (SOUND_LIST 1-6): 게임 사건 → SoundLibrary의 소리. 버스 볼륨, 대사 중 SFX · AMB 덕킹,
    // 변형 무작위(같은 변형 연속 금지) · 음높이 ±5%, 적 · 전차 · 조명탄은 3D, 플레이어 소리는 2D.
    // 정적 구간(S4)은 음악 없이 환경음 + 대사만. 처치 보상음은 없다.
    public sealed class AudioDirector : MonoBehaviour
    {
        [SerializeField] SoundLibrary library;
        [SerializeField] AudioConfig config;
        [SerializeField] FlowDirector director;
        [SerializeField] PlayerController player;
        [SerializeField] PlayerHealth health;
        [SerializeField] WeaponHolder weapons;
        [SerializeField] Resupplier resupplier;
        [SerializeField] Effects effects;
        [SerializeField] EnemyDirector enemies;
        [SerializeField] TankController tank;
        [SerializeField] FlareDirector flares;
        [SerializeField] SubtitleDisplay subtitles;
        [SerializeField] ObjectiveDisplay objective;
        [SerializeField] int poolSize = 24;

        readonly List<AudioSource> pool = new List<AudioSource>();
        readonly Dictionary<AudioSource, SoundLibrary.Entry> poolEntries = new Dictionary<AudioSource, SoundLibrary.Entry>();
        readonly Dictionary<string, int> lastVariant = new Dictionary<string, int>();
        readonly Dictionary<string, float> lastPlayed = new Dictionary<string, float>();
        AudioSource ambience, music, voice, breath;
        // 2026-11-29 (사용자 지시 "최만수가 죽었을때 … 슬픈감정이 느껴지게"): 회상 음악 — 전투 음악과 따로, 그 아래로 천천히 올라온다
        AudioSource mourning;
        float mournUntil, mournLevel;
        float sprintTime, breathLevel;
        bool clipRemovePending;
        AudioSource tankEngine, tankDamage, tankTurret;
        // Distant shelling: a few muffled voices so salvos can overlap. Each shell gets its own distance
        // (level + low-pass), side (pan) and pitch so the front sounds wide and far, never in your face.
        readonly AudioSource[] artillery = new AudioSource[3];
        readonly AudioLowPassFilter[] artilleryMuffle = new AudioLowPassFilter[3];
        readonly float[] artilleryLevel = new float[3];
        int artilleryVoice;
        // Fighting on the neighbouring positions (2026-11-18): the existing rifle and machine-gun clips, played far
        // off to one side through a low-pass, so the battle is heard to be wider than this trench.
        readonly AudioSource[] farGuns = new AudioSource[3];
        readonly AudioLowPassFilter[] farGunMuffle = new AudioLowPassFilter[3];
        readonly float[] farGunLevel = new float[3];
        // A shell bursting close by leaves the ears dull for a moment: a low-pass on the listener that opens again.
        AudioLowPassFilter earMuffle;
        // The ringing is heard inside the head: it does not pass through the muffling on the listener.
        AudioSource earRing;
        float deafUntil, deafFor, ringLevel;
        bool deafDead;
        // DeadCutoff: a round right in front of the trench. Almost nothing is left but the ringing.
        const float DeafCutoff = 700f, DeadCutoff = 260f, OpenCutoff = 22000f;
        // After the barrage: his own breath, whether he ran or not.
        float breathHoldUntil, breathHold;
        float duck = 1f;
        bool wasPaused;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // 점검용: 무엇이 언제 얼마나 크게 났는지 (정적 구간이 실제로 조용한지 재생 기록으로 확인)
        public struct Played { public float time; public string id; public float volume; public FlowSection section; }
        public static readonly List<Played> PlayLog = new List<Played>();
        public static bool LogPlays;
#endif

        void Awake()
        {
            for (int i = 0; i < poolSize; i++) pool.Add(NewSource("OneShot_" + i, transform));
            ambience = NewSource("Ambience", transform);
            music = NewSource("Music", transform);
            mourning = NewSource("Mourning", transform);
            mourning.loop = true;
            mourning.spatialBlend = 0f;
            voice = NewSource("Voice", transform);
            breath = NewSource("Breath", transform);
            earRing = NewSource("EarRing", transform);
            earRing.bypassListenerEffects = true;
            earRing.bypassEffects = true;
            for (int i = 0; i < artillery.Length; i++)
            {
                artillery[i] = NewSource("DistantArtillery_" + i, transform);
                artilleryMuffle[i] = artillery[i].gameObject.AddComponent<AudioLowPassFilter>();
            }
            for (int i = 0; i < farGuns.Length; i++)
            {
                farGuns[i] = NewSource("DistantGunfire_" + i, transform);
                farGunMuffle[i] = farGuns[i].gameObject.AddComponent<AudioLowPassFilter>();
            }
        }

        void Start()
        {
            var flow = director.Flow;
            flow.SectionChanged += OnSectionChanged;
            flow.RetryRequested += _ => ClearTransientAudio();

            weapons.M1.Fired += () => Play2D("SFX_M1_Fire");
            weapons.M1.ClipEjected += () => Play2D("SFX_M1_Ping");
            weapons.M1.DryFired += () => Play2D("SFX_M1_DryFire");
            // the part-used clip is pulled out about a third of the way in (reference reload video), not at the key press
            weapons.M1.ReloadStarted += kind => clipRemovePending = kind == ReloadKind.Partial;
            weapons.M1.ClipInserted += () => Play2D("SFX_M1_ClipInsert");
            weapons.Bazooka.Fired += () => Play2D("SFX_Bazooka_Fire");
            weapons.Bazooka.Reloaded += () => Play2D("SFX_Bazooka_Load");
            weapons.Switched += _ => Play2D("SFX_Weapon_Switch");
            resupplier.Resupplied += () => Play2D("SFX_Ammo_Pickup");
            player.StanceChanged += () => Play2D("SFX_Stance_Change");
            // footsteps on the player's step cycle (2026-11-26, GAPS 8): the same beat the rifle and the head move to
            player.Steps.WalkStride = config.walkStride;
            player.Steps.RunStride = config.runStride;
            player.Steps.Landed += _ => Footfall();
            health.Damaged += (_, __) =>
            {
                Play2D("SFX_Player_Hit");
                Play2D("VO_OSG_Hurt");
            };

            effects.Spawned += OnEffect;
            enemies.ShotMissedNearPlayer += p => PlayAt("SFX_Bullet_Whiz", p);
            // The flare is heard once, where it pops open in the sky; no hiss while it burns.
            flares.Burst += p => PlaySpatial("SFX_Flare_Launch", p);
            tank.Stopped += () =>
            {
                PlayAt("SFX_Tank_EngineStall", tank.transform.GetChild(0).position);
                SetTankLoops();
            };
            tank.SideHit += _ => SetTankLoops();

            subtitles.LineStarted += line => PlayVoice(line.voice);
            subtitles.LineEnded += StopVoice;
            objective.Shown += () => Play2D("UI_Objective_Show");

            var body = tank.transform.GetChild(0);
            tankEngine = NewSource("TankEngine", body);
            tankDamage = NewSource("TankDamage", body);
            tankTurret = NewSource("TankTurretWarning", body);
            OnSectionChanged(new FlowTransition(FlowSection.Title, flow.Section, TransitionReason.RunStart, 0));
        }

        static AudioSource NewSource(string name, Transform parent)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var s = go.AddComponent<AudioSource>();
            s.playOnAwake = false;
            return s;
        }

        void OnSectionChanged(FlowTransition t)
        {
            if (t.To == FlowSection.Title || t.Reason == TransitionReason.RunStart)
                ClearTransientAudio();
            if (t.From == FlowSection.Title && t.To == FlowSection.Tutorial)
                Play2D("UI_Menu_Click");
            switch (t.To)
            {
                case FlowSection.Title:
                    SetLoop(ambience, null);
                    SetLoop(music, null); // Title music is disabled; the authored clip remains in the library.
                    StopVoice();
                    break;
                case FlowSection.Tutorial:
                case FlowSection.Scout:
                    SetLoop(music, null);
                    SetLoop(ambience, "AMB_Night_Hills_Loop");
                    break;
                case FlowSection.Assault:
                case FlowSection.WestAssault:
                    SetLoop(ambience, "AMB_Battle_Distant_Loop");
                    SetLoop(music, "BGM_Combat_Bed_Loop");
                    break;
                case FlowSection.Regroup:
                case FlowSection.Silence:
                    SetLoop(music, null); // 정적 구간에는 음악 없음 (SOUND_LIST 1-6)
                    SetLoop(ambience, "AMB_Silence_Loop");
                    break;
                case FlowSection.Tank:
                    SetLoop(ambience, "AMB_Night_Hills_Loop");
                    break;
                case FlowSection.Dawn:
                    SetLoop(ambience, "AMB_Dawn_Loop");
                    if (director.Flow.IsExpanded) SetLoop(music, null);
                    else SetLoop(music, "BGM_Ending", loop: false);
                    break;
                case FlowSection.HillAssault:
                    SetLoop(ambience, "AMB_Battle_Distant_Loop");
                    SetLoop(music, "BGM_Combat_Bed_Loop");
                    break;
                case FlowSection.Result:
                    if (director.Flow.IsExpanded)
                    {
                        SetLoop(ambience, "AMB_Dawn_Loop");
                        SetLoop(music, "BGM_Ending", loop: false);
                    }
                    break;
                // 임무 2 (2026-12-02, 그레이박스): 싸우는 구간은 먼 전투 소리 · 전투 음악, 걷는 구간은 새벽 들판 소리만
                case FlowSection.M2Incheon:
                case FlowSection.M2Gasan:
                case FlowSection.M2Imjin:
                case FlowSection.M2Airfield:
                    SetLoop(ambience, "AMB_Battle_Distant_Loop");
                    SetLoop(music, "BGM_Combat_Bed_Loop");
                    break;
                case FlowSection.M2Road:
                case FlowSection.M2Armor:
                case FlowSection.M2Mines:
                case FlowSection.M2City:
                    SetLoop(music, null);
                    SetLoop(ambience, "AMB_Dawn_Loop");
                    break;
                case FlowSection.M2Result:
                    SetLoop(ambience, null);
                    SetLoop(music, "BGM_Ending", loop: false);
                    break;
            }
            SetTankLoops();
        }

        void SetTankLoops()
        {
            // Tank loops only while the tank is actually on stage (its own section and the ally-support finish).
            // After the fight the wreck can stay active, but Dawn, the hill assault and the result stay tank-silent.
            var section = director.Flow.Section;
            bool visible = tank.Visible && (section == FlowSection.Tank || section == FlowSection.AllySupport);
            if (!visible)
            {
                tankEngine.Stop();
                tankDamage.Stop();
                tankTurret.Stop();
                return;
            }
            SetLoop(tankEngine, tank.IsStopped ? null : tank.IsMoving ? "SFX_Tank_Move_Loop" : "SFX_Tank_EngineIdle_Loop");
            SetLoop(tankDamage, tank.IsStopped ? "SFX_Tank_Fire_Loop" : tank.SideHits > 0 ? "SFX_Tank_Smoke_Loop" : null);
            // 쏘기 전 예고 (2026-11-24): 포탑이 마지막으로 돌아가는 소리. 쏘는 순간(예고 끝)에 멎는다. 3D, 대사 중에는 덕킹을 따른다.
            bool warn = tank.WarningActive && !tank.IsStopped;
            if (warn) tankTurret.transform.position = tank.TurretPosition;
            SetLoop(tankTurret, warn ? "SFX_Tank_Turret_Loop" : null);
        }

        void OnEffect(EffectKind kind, Vector3 position)
        {
            switch (kind)
            {
                case EffectKind.ImpactDirt: PlayAt("SFX_Impact_Dirt", position); break;
                case EffectKind.CannonBlast:
                case EffectKind.RocketExplosion:
                case EffectKind.TankHitExplosion: PlayAt("SFX_Rocket_HitSide", position); break;
                case EffectKind.TankRicochet: PlayAt("SFX_Tank_Ricochet", position); break;
                case EffectKind.TankMuzzle: PlayAt("SFX_Tank_Cannon", position); break;
                case EffectKind.EnemyMuzzle:
                    if (!EnemyDirector.SmgMuzzle) { PlayAt("SFX_Enemy_RifleFire", position); break; }
                    // 2026-12-01 기관단총수는 연사. 12-02: 이 소리 속 발 위치를 알려 섬광이 발마다 맞춰 나게 한다
                    var smg = Play("SFX_Enemy_SMG", position);
                    if (smg != null) EnemyDirector.SmgBurst = Onsets(smg.clip, smg.pitch);
                    break;
            }
        }

        // 연사 소리 속 각 발의 시각(초): 5 ms 마다 최댓값을 재어, 최고치의 45% 를 넘으며 갑자기 커지는 곳(40 ms 이상 떨어짐). 파일마다 한 번만 잰다.
        readonly Dictionary<AudioClip, float[]> onsetCache = new Dictionary<AudioClip, float[]>();
        float[] Onsets(AudioClip clip, float pitch)
        {
            if (!onsetCache.TryGetValue(clip, out var at))
            {
                var data = new float[clip.samples * clip.channels];
                var list = new List<float>();
                if (clip.GetData(data, 0))
                {
                    int step = clip.frequency / 200, n = clip.samples / step;
                    var env = new float[n];
                    float max = 0f;
                    for (int k = 0; k < n; k++)
                    {
                        for (int j = k * step; j < (k + 1) * step; j++) env[k] = Mathf.Max(env[k], Mathf.Abs(data[j * clip.channels]));
                        max = Mathf.Max(max, env[k]);
                    }
                    for (int k = 1; k < n; k++)
                        if (env[k] > max * 0.45f && env[k] > env[k - 1] * 1.6f && (list.Count == 0 || k * 0.005f - list[list.Count - 1] > 0.04f))
                            list.Add(k * 0.005f);
                }
                at = onsetCache[clip] = list.ToArray();
            }
            if (at.Length == 0) return null;
            // 첫 발은 지금(소리 시작과 함께 낸 섬광), 나머지는 그 뒤 — 재생 빠르기(pitch)만큼 당겨지거나 늦춰진다
            var r = new float[at.Length];
            for (int i = 0; i < at.Length; i++) r[i] = (at[i] - at[0]) / pitch;
            return r;
        }

        void Update()
        {
            if (wasPaused != director.Flow.Paused)
            {
                wasPaused = director.Flow.Paused;
                Play2D("UI_Menu_Click");
                if (wasPaused) StopDistant();
            }
            // Approach -> Holding changes without a section transition.
            SetTankLoops();
            // 대사 중 SFX · AMB를 낮춘다
            float target = voice.isPlaying || subtitles.Speaking ? Mathf.Pow(10f, config.duckDb / 20f) : 1f;
            duck = Mathf.MoveTowards(duck, target, Time.unscaledDeltaTime / Mathf.Max(0.01f, config.duckFade));
            foreach (var source in pool)
            {
                if (!source.isPlaying || !poolEntries.TryGetValue(source, out var entry)) continue;
                float duckable = entry.bus == SoundBus.Sfx || entry.bus == SoundBus.Amb ? duck : 1f;
                poolGain.TryGetValue(source, out float gain);
                source.volume = BusVolume(entry.bus) * entry.volume * duckable * (gain > 0f ? gain : 1f);
            }
            ambience.volume = Volume("amb") * VolumeOf(ambience.clip) * duck;
            UpdateMourning();
            music.volume = Volume("bgm") * VolumeOf(music.clip) * (1f - MournMusicDip * mournLevel);
            tankEngine.volume = Volume("sfx") * VolumeOf(tankEngine.clip) * duck;
            tankDamage.volume = Volume("sfx") * VolumeOf(tankDamage.clip) * duck;
            tankTurret.volume = Volume("sfx") * VolumeOf(tankTurret.clip) * duck;
            for (int i = 0; i < artillery.Length; i++)
                artillery[i].volume = Volume("sfx") * VolumeOf(artillery[i].clip) * artilleryLevel[i] * duck;
            for (int i = 0; i < farGuns.Length; i++)
                farGuns[i].volume = Volume("sfx") * VolumeOf(farGuns[i].clip) * farGunLevel[i] * duck;
            UpdateDeafness();

            if (clipRemovePending && (!weapons.M1.Reloading || weapons.M1.ReloadProgress >= .31f))
            {
                if (weapons.M1.Reloading) Play2D("SFX_M1_ClipRemove");
                clipRemovePending = false;
            }
            UpdateBreath();
        }

        // Footsteps come from the player's step cycle (PlayerController.Steps, by the ground covered, one step per stride),
        // so they land on the same beat as the rifle sway and the head bob (2026-11-26, GAPS 8). Teleports are ignored there.
        void Footfall()
        {
            Play2D(player.Sprinting ? "SFX_Foot_Dirt_Run" : "SFX_Foot_Dirt");
            // Rifle, sling and webbing move with every running step; walking only stirs them now and then.
            if (player.Sprinting || Random.value < 0.3f) Play("SFX_Gear_Run", null, gain: player.Sprinting ? Random.Range(0.8f, 1f) : 0.4f);
        }

        // Heavy breathing builds up after a few seconds of running and dies away after stopping.
        void UpdateBreath()
        {
            sprintTime = player.Sprinting ? sprintTime + Time.deltaTime : Mathf.Max(0f, sprintTime - Time.deltaTime * 0.6f);
            float target = Mathf.Clamp01((sprintTime - 2f) / 3f);
            if (Time.time < breathHoldUntil) target = Mathf.Max(target, breathHold);
            breathLevel = Mathf.MoveTowards(breathLevel, target, Time.deltaTime / (target > breathLevel ? 2f : 3f));
            if (breathLevel > 0f && !breath.isPlaying) SetLoop(breath, "SFX_Player_Breath_Run_Loop");
            if (breathLevel <= 0f && breath.isPlaying) breath.Stop();
            breath.volume = Volume("sfx") * VolumeOf(breath.clip) * breathLevel * duck;
        }

        void StopDistant()
        {
            foreach (var a in artillery) a.Stop();
            foreach (var g in farGuns) g.Stop();
        }

        // The breather after a barrage: the far guns fall silent at once.
        public void HushDistant() => StopDistant();

        // Heavy breathing for a while, as after a run (the moment after the shells stop).
        public void ForceBreath(float seconds, float level)
        {
            breathHoldUntil = Time.time + seconds;
            breathHold = Mathf.Clamp01(level);
        }

        // One distant shell (ShellingDirector decides when: the horizon flashes first, the report follows).
        // far01: 0 = the nearer ridge, 1 = far down the valley. pan: -1 left .. 1 right as the player faces now.
        public void PlayDistantShell(float far01, float pan, float level)
        {
            int i = artilleryVoice;
            artilleryVoice = (artilleryVoice + 1) % artillery.Length;
            var source = artillery[i];
            Play("SFX_Artillery_Distant", null, targetSource: source);
            artilleryLevel[i] = Mathf.Lerp(0.38f, 0.14f, far01) * level;
            artilleryMuffle[i].cutoffFrequency = Mathf.Lerp(1400f, 450f, far01);
            source.panStereo = Mathf.Clamp(pan, -0.85f, 0.85f);
            source.pitch *= Mathf.Lerp(1f, 0.85f, far01);
            source.volume = Volume("sfx") * VolumeOf(source.clip) * artilleryLevel[i] * duck;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            // the entry logged by Play() carries the clip's own level: record what is actually heard
            if (LogPlays && PlayLog.Count > 0 && PlayLog[PlayLog.Count - 1].id == "SFX_Artillery_Distant")
            {
                var last = PlayLog[PlayLog.Count - 1];
                last.volume = source.volume;
                PlayLog[PlayLog.Count - 1] = last;
            }
#endif
        }

        // Rifle or machine-gun fire from a neighbouring position, far off to one side.
        // voice: shots of one burst share a voice (and so its side and muffling) and may overlap each other.
        public void PlayDistantGunfire(string id, float pan, float level, float cutoff, int voice, float pitch)
        {
            var e = library.Find(id);
            var clip = e != null ? Pick(e) : null;
            if (clip == null) return;
            int i = Mathf.Abs(voice) % farGuns.Length;
            var source = farGuns[i];
            source.clip = clip; // for the level look-up in Update; the shot itself is a one-shot so that shots overlap
            source.loop = false;
            source.spatialBlend = 0f;
            source.pitch = pitch;
            source.panStereo = Mathf.Clamp(pan, -0.9f, 0.9f);
            farGunLevel[i] = level;
            farGunMuffle[i].cutoffFrequency = cutoff;
            source.volume = Volume("sfx") * e.volume * level * duck;
            source.PlayOneShot(clip);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (LogPlays) PlayLog.Add(new Played { time = Time.unscaledTime, id = id + "(far)", volume = source.volume, section = director.Flow.Section });
#endif
        }

        // A close burst: everything goes dull for a moment, then the hearing opens again.
        // dead: a round right in front. The world goes almost silent, the ringing stays, and it comes back slowly.
        // 2026-12-01 (사용자 지시 "이명소리는 플레이어인 내가 맞았을때만 들리게"): ring=false 면 먹먹함만 (근처 낙탄 · 최만수 쓰러짐).
        // 이명은 플레이어가 맞았을 때(WoundAftermathDirector)만 낸다.
        public void Deafen(float seconds, float amount, bool dead = false, bool ring = true)
        {
            if (seconds <= 0f || amount <= 0f) return;
            // a weaker burst does not cut a deeper deafness short
            if (earMuffle != null && earMuffle.enabled && deafDead && !dead && deafUntil - Time.unscaledTime > seconds) return;
            if (earMuffle == null)
            {
                var listener = FindFirstObjectByType<AudioListener>();
                if (listener == null) return;
                earMuffle = listener.GetComponent<AudioLowPassFilter>();
                if (earMuffle == null) earMuffle = listener.gameObject.AddComponent<AudioLowPassFilter>();
            }
            deafFor = seconds;
            deafDead = dead;
            deafFrom = Mathf.Lerp(OpenCutoff, dead ? DeadCutoff : DeafCutoff, Mathf.Clamp01(amount));
            deafUntil = Time.unscaledTime + seconds;
            earMuffle.enabled = true;
            earMuffle.cutoffFrequency = deafFrom;
            if (!ring) return;
            var ringEntry = library.Find("SFX_Ear_Ring");
            var clip = ringEntry != null ? Pick(ringEntry) : null;
            if (clip == null) return;
            ringLevel = BusVolume(ringEntry.bus) * ringEntry.volume * Mathf.Clamp01(amount) * (dead ? 1.6f : 1f);
            earRing.clip = clip;
            earRing.loop = false;
            earRing.spatialBlend = 0f;
            earRing.pitch = 1f;
            earRing.volume = ringLevel;
            earRing.Play();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (LogPlays) PlayLog.Add(new Played { time = Time.unscaledTime, id = dead ? "SFX_Ear_Ring(dead)" : "SFX_Ear_Ring", volume = ringLevel, section = director.Flow.Section });
#endif
        }

        float deafFrom;

        void UpdateDeafness()
        {
            if (earMuffle == null || !earMuffle.enabled) return;
            float left = deafUntil - Time.unscaledTime;
            if (left <= 0f) { earMuffle.cutoffFrequency = OpenCutoff; earMuffle.enabled = false; return; }
            // stays dull at first, then opens (the cutoff is heard on a log scale). After a round right in front
            // it stays shut for the first third and then comes back slowly.
            float u = 1f - left / Mathf.Max(0.01f, deafFor);
            float open = deafDead ? Mathf.Pow(Mathf.InverseLerp(0.33f, 1f, u), 1.6f) : u * u;
            earMuffle.cutoffFrequency = Mathf.Exp(Mathf.Lerp(Mathf.Log(deafFrom), Mathf.Log(OpenCutoff), open));
            // the ringing dies away as the hearing returns
            if (earRing.isPlaying) earRing.volume = ringLevel * Mathf.Clamp01(1.15f - u);
        }

        void ClearDeafness()
        {
            deafUntil = 0f;
            deafDead = false;
            breathHoldUntil = 0f;
            if (earRing != null) earRing.Stop();
            if (earMuffle == null) return;
            earMuffle.cutoffFrequency = OpenCutoff;
            earMuffle.enabled = false;
        }

        float Volume(string bus)
        {
            float v;
            switch (bus)
            {
                case "amb": v = config.amb; break;
                case "bgm": v = config.bgm; break;
                case "vo": v = config.vo; break;
                case "ui": v = config.ui; break;
                default: v = config.sfx; break;
            }
            // 2026-11-29 (사용자 지시 "빌드 했을때 게임내에서 게임 종료나 음향조절가능한 기능들을 집어넣고"): 사용자 설정의 음악 · 효과음 배율.
            // 전체 소리는 AudioListener.volume 에서 한 번만 적용된다(UserAudioSettings) — 여기서 곱하지 않는다.
            return v * config.master * UserAudioSettings.BusScale(bus);
        }

        float BusVolume(SoundBus bus)
        {
            switch (bus)
            {
                case SoundBus.Amb: return Volume("amb");
                case SoundBus.Bgm: return Volume("bgm");
                case SoundBus.Vo: return Volume("vo");
                case SoundBus.Ui: return Volume("ui");
                default: return Volume("sfx");
            }
        }

        float VolumeOf(AudioClip clip)
        {
            if (clip == null) return 0f;
            foreach (var e in library.entries)
                if (System.Array.IndexOf(e.clips, clip) >= 0) return e.volume;
            return 1f;
        }

        AudioClip Pick(SoundLibrary.Entry e)
        {
            if (e.clips.Length == 0) return null;
            if (e.clips.Length == 1) return e.clips[0];
            lastVariant.TryGetValue(e.id, out int last);
            int i = Random.Range(0, e.clips.Length - 1);
            if (i >= last) i++; // 같은 변형 연속 금지
            lastVariant[e.id] = i;
            return e.clips[i];
        }

        bool Ready(SoundLibrary.Entry e)
        {
            if (e.cooldown <= 0f) return true;
            if (lastPlayed.TryGetValue(e.id, out float t) && Time.unscaledTime - t < e.cooldown) return false;
            lastPlayed[e.id] = Time.unscaledTime;
            return true;
        }

        public void Play2D(string id) => Play(id, null);

        public void PlayAt(string id, Vector3 position) => Play(id, position);

        // A world-space M1 uses the same non-verbal clip and mixer settings as the player's rifle.
        public void PlaySpatial(string id, Vector3 position) => Play(id, position, true);

        // A one-shot at a level below the entry's own (a shell bursting far across the field).
        public void PlayAt(string id, Vector3 position, float gain) => Play(id, position, false, null, gain);

        readonly Dictionary<AudioSource, float> poolGain = new Dictionary<AudioSource, float>();

        AudioSource Play(string id, Vector3? position, bool forceSpatial = false, AudioSource targetSource = null, float gain = 1f)
        {
            var e = library.Find(id);
            if (e == null || !Ready(e)) return null;
            var clip = Pick(e);
            if (clip == null) return null;
            var source = targetSource != null ? targetSource : FreeSource();
            // 2026-12-01: 씬이 내려갈 때(플레이 종료) 다른 오브젝트의 OnDestroy 가 소리를 부르면 소리 상자가 이미 지워져 있다 → 조용히 넘긴다
            if (source == null) return null;
            if (targetSource == null)
            {
                poolEntries[source] = e;
                poolGain[source] = gain;
            }
            source.clip = clip;
            source.loop = false;
            source.pitch = 1f + Random.Range(-e.pitchVariance, e.pitchVariance);
            bool spatial = (e.spatial || forceSpatial) && position.HasValue;
            source.spatialBlend = spatial ? 1f : 0f;
            source.maxDistance = e.maxDistance;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.transform.position = position ?? Vector3.zero;
            float duckable = e.bus == SoundBus.Sfx || e.bus == SoundBus.Amb ? duck : 1f;
            source.volume = BusVolume(e.bus) * e.volume * duckable * gain;
            source.panStereo = 0f;
            source.Play();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (LogPlays) PlayLog.Add(new Played { time = Time.unscaledTime, id = id, volume = source.volume, section = director.Flow.Section });
#endif
            return source;
        }

        AudioSource FreeSource()
        {
            AudioSource alive = null;
            foreach (var s in pool)
            {
                if (s == null) continue;   // destroyed while the scene unloads
                if (!s.isPlaying) return s;
                alive = s;
            }
            if (alive == null) return null;
            var pick = pool[Random.Range(0, pool.Count)];
            return pick != null ? pick : alive;
        }

        void SetLoop(AudioSource source, string id, bool loop = true)
        {
            var e = id != null ? library.Find(id) : null;
            var clip = e != null ? Pick(e) : null;
            if (source.clip == clip && (source.isPlaying || clip == null)) return;
            source.Stop();
            source.clip = clip;
            if (clip == null) return;
            source.loop = loop;
            source.spatialBlend = e.spatial ? 1f : 0f;
            source.maxDistance = e.maxDistance;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.volume = BusVolume(e.bus) * e.volume;
            source.Play();
        }

        void PlayVoice(string id)
        {
            StopVoice();
            if (string.IsNullOrEmpty(id)) return;
            var e = library.Find(id);
            if (e == null || e.clips.Length == 0) return;
            voice.Stop();
            voice.clip = Pick(e);
            voice.spatialBlend = 0f;
            voice.volume = BusVolume(SoundBus.Vo) * e.volume;
            voice.Play();
            if (voice.clip != null) subtitles.ExtendCurrent(voice.clip.length + 0.3f);
        }

        // ---- 2026-11-29: 회상 음악 (최만수 전사) ----
        // 그가 쓰러지는 순간부터 seconds 초: 회상 곡(BGM_Remembrance)이 MournRise 초에 걸쳐 올라오고 전투 음악은 그만큼 빠진다.
        // 끝나거나 서쪽 공세 · 정적 밖으로 넘어가면 MournFall 초에 걸쳐 잦아든다. 시작 화면으로 가면 바로 멎는다.
        public static float MournRise = 3f, MournFall = 6f, MournMusicDip = 0.9f, MournGain = 0.85f;
        public bool Mourning => mournLevel > 0f;

        public void Mourn(float seconds)
        {
            mournUntil = Time.unscaledTime + Mathf.Max(0f, seconds);
            if (mourning.isPlaying) return;
            var e = library.Find("BGM_Remembrance");
            var clip = e != null ? Pick(e) : null;
            if (clip == null) return;
            mourning.clip = clip;
            mourning.time = 0f;
            mourning.volume = 0f;
            mourning.Play();
        }

        void UpdateMourning()
        {
            if (mourning == null || !mourning.isPlaying) { mournLevel = 0f; return; }
            var section = director.Flow.Section;
            bool keep = Time.unscaledTime < mournUntil && (section == FlowSection.WestAssault || section == FlowSection.Silence);
            float target = keep ? 1f : 0f;
            mournLevel = Mathf.MoveTowards(mournLevel, target, Time.unscaledDeltaTime / (keep ? MournRise : MournFall));
            mourning.volume = Volume("bgm") * VolumeOf(mourning.clip) * MournGain * mournLevel * mournLevel;
            if (!keep && mournLevel <= 0f) mourning.Stop();
        }

        void ClearTransientAudio()
        {
            if (mourning != null) mourning.Stop();
            mournLevel = 0f;
            mournUntil = 0f;
            foreach (var source in pool) source.Stop();
            poolEntries.Clear();
            StopVoice();
            breath.Stop();
            if (tankTurret != null) tankTurret.Stop();
            sprintTime = breathLevel = 0f;
            StopDistant();
            ClearDeafness();
            lastPlayed.Clear();
            lastVariant.Clear();
            player.Steps.Reset();
            duck = 1f;
        }

        void StopVoice() => voice.Stop();

        // 지금 나오는 대사 음성의 남은 시간(초). 음성이 없으면 0 — 립싱크(FaceRig)가 박자를 맞춘다
        public float VoiceSecondsLeft => voice != null && voice.isPlaying && voice.clip != null ? Mathf.Max(0f, voice.clip.length - voice.time) : 0f;
    }
}
