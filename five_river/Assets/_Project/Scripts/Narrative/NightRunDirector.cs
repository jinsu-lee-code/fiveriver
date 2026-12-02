using System.Linq;
using System.Collections;
using FiveRivers.Combat;
using FiveRivers.Core;
using FiveRivers.Data;
using FiveRivers.UI;
using UnityEngine;

namespace FiveRivers.Narrative
{
    // 2026-11-30 전체판 밤 이동 (기획 검토 결정 8 ⓐ "자리를 옮기는 밤 이동 구간", 사용자: "일단 밤 이동으로 해두고 코드도 줄여서"):
    // 정적이 끝나면 침투 전에 박용팔이 석구를 참호 앞 청음초(모래주머니 반원, 약 20 m 앞)로 보낸다. 참호 동쪽 끝으로 나가 탄 상자를
    // F 길게로 챙겨 돌아온다. 밖에 있는 동안 조명탄이 뜨고, 빛 속에서 서 있거나 움직이면 한 번은 경고, 그다음은 맞는다.
    // 쓰러지면 둔덕에서 처음부터(상자도 청음초로). 그동안 회차 시계는 멈춘다. 돌아오면 침투(InfiltrationDirector)가 고요를 깬다.
    public sealed class NightRunDirector : MonoBehaviour
    {
        public static bool Enabled = true;
        public static Vector3 Post = new Vector3(8f, 0f, 19.6f);  // 청음초 모래주머니(PF_MS_SandbagRound, z 20.9) 바로 뒤
        // 둔덕(x 20)에서 참호 동쪽 끝 비탈(x 24.5)로 — 앞 모래주머니(x 21.6까지) 모서리에 걸리지 않는 출구
        public static Vector3 ExitOffset = new Vector3(4.5f, 0f, 1f);
        // 조명탄은 약 15초 밝다(FlareConfig 14 + 꺼짐 3) — 24초 간격이면 9초씩 어둠이 와서, 어둠에 기고 빛에 멈추는 리듬이 된다
        public static float OutsideZ = 1.5f, FirstFlare = 3f, FlareEvery = 24f, FlareZ = 46f;
        public static float LitAbove = 0.4f, Grace = 0.9f, Damage = 60f, Reach = 1.8f;

        FlowDirector director; PlayerController player; LevelPoints points; FlareDirector flares;
        SubtitleDisplay subtitles; ObjectiveDisplay objective; GameText text; PlayerHealth health;
        readonly HoldTask hold = new HoldTask { Seconds = 2.0f };
        GameObject crate;
        public bool Active { get; private set; }

        public void Configure(FlowDirector flow, PlayerController controller, LevelPoints levelPoints, FlareDirector flareDirector,
            SubtitleDisplay subtitleDisplay, ObjectiveDisplay objectiveDisplay, GameText copy)
        {
            director = flow; player = controller; points = levelPoints; flares = flareDirector;
            subtitles = subtitleDisplay; objective = objectiveDisplay; text = copy;
            health = player.GetComponent<PlayerHealth>();
        }

        void Start() => director.Flow.SectionChanged += OnSectionChanged;
        void OnDestroy() { director.Flow.SectionChanged -= OnSectionChanged; if (Active) Cleanup(); }
        // NarrativeDirector stops the silence (and this Run inside it) on every section change, even silence → silence
        void OnSectionChanged(FlowTransition t) { if (Active) Cleanup(); }

        public bool Wanted => Enabled && director.Flow.IsExpanded && director.Flow.Section == FlowSection.Silence && points.moundTop != null;

        Vector3 Exit => points.moundTop.position + ExitOffset;
        bool Outside => player.transform.position.z > OutsideZ;

        // NarrativeDirector runs this inside the silence, before the infiltration.
        public IEnumerator Run()
        {
            Active = true;
            director.HoldClock(this, true);
            player.SetHillExit(Exit.x);
            crate = MakeCrate();
            PostSentries();
            subtitles.Say(text.nightRunOrder);
            // 2026-12-02 (완주 기록: 지시 대사 5초 동안 목표 · 표시가 비어 어디로 갈지 몰랐다): 대사와 함께 첫 목표와 출구 표시를 띄운다
            objective.Show(text.nightRunGo);
            ObjectiveMarker.Set(Ground(Exit) + Vector3.up * 0.6f);
            yield return new WaitForSeconds(text.nightRunOrder.duration);
            subtitles.Say(text.nightRunHow);
            // 0 나가기 → 1 상자 챙기기 → 2 돌아오기. 쓰러지면 0 부터.
            for (int step = 0; step < 3; step++)
            {
                if (step == 1) hold.Reset();
                var leg = step == 0 ? Leg(text.nightRunGo, () => Near(Post), false, Exit, Post)
                        : step == 1 ? Leg(null, () => hold.Done, false, Post)
                        : Leg(text.nightRunBack, () => player.transform.position.z < 0f || Near(Exit, 2f), true, Exit); // 출구 표시에 닿아도 귀환(표시 자리는 참호 끝 비탈 위라 z < 0 이 안 될 수 있다)
                while (health.Current > 0f && leg.MoveNext()) yield return leg.Current;
                if (health.Current <= 0f) { yield return Retry(); step = -1; continue; }
                if (step == 1 && crate != null) crate.SetActive(false);
            }
            subtitles.Say(text.nightRunHome);
            Cleanup();
            yield return new WaitForSeconds(text.nightRunHome.duration);
        }

        // One stretch: show the objective and the next marker until done(). Flares go up while he is outside the trench.
        // alerted (돌아오는 길, 2026-12-01 사용자 지시 "탄가지고 참호로 돌아올때도 z안누르면 총을 맞게끔"): 상자를 챙긴 순간 적이 눈치채
        // 곧바로 조명탄을 올리고, 돌아가는 동안은 일어서 있으면 어둠 속에서도 들킨다 — Z 로 숙여 가야 한다(빛 속에선 숙여도 움직이면 들킴).
        public static float AlertedFirstFlare = 0.6f, AlertedFlareEvery = 24f; // 16 이면 조명탄(약 17초)이 꺼지기 전에 다음이 떠 어둠이 오지 않아 돌아올 수 없었다(12-01 완주 봇에서 7분 멈춤)
        IEnumerator Leg(string goal, System.Func<bool> done, bool alerted, params Vector3[] marks)
        {
            float exposed = 0f, nextFlare = -1f;
            if (alerted && Outside) { nextFlare = Time.time + AlertedFirstFlare; subtitles.Say(text.nightRunAlert); }
            int strikes = 0;
            bool pastFirst = marks.Length <= 1;
            while (!done())
            {
                if (director.Flow.Paused) { yield return null; continue; }
                // 출구 표시에 다다르면(2.5 m) 바로 다음 표시로 — 참호 안(z < 1.5)에 서 있는 출구 자리에서 표시가 발밑에 멈춰 있었다(사람처럼 완주 확인)
                // 2026-12-01 (사람처럼 완주: 출구에서 2.5 m · 참호 위 z 1.0 에 서면 표시가 청음초 ↔ 출구로 1초마다 오가 봇이 제자리에서 빙빙 돎):
                // 한 번 출구에 닿았거나 참호 밖으로 나갔으면 이 구간이 끝날 때까지 다음 표시로 고정한다.
                if (!pastFirst && (Outside || Near(marks[0], 2.5f))) pastFirst = true;
                var mark = pastFirst ? marks[marks.Length - 1] : marks[0];
                ObjectiveMarker.Set(Ground(mark) + Vector3.up * 0.6f);
                if (goal != null) objective.Show(goal); // 같은 글이면 다시 띄우지 않는다
                else
                {
                    bool near = Near(Post);
                    hold.Tick(near, player.Gate.CanAct && player.Controls.Resupply.IsPressed(), Time.deltaTime);
                    objective.UpdateText(text.nightRunTake + (near ? "  " + hold.Bar() : "")); // 진행 칸만 바꾼다(등장 효과 · 소리 없이)
                }
                if (Outside)
                {
                    if (nextFlare < 0f) nextFlare = Time.time + FirstFlare;
                    if (Time.time >= nextFlare) { flares.LaunchAt(player.transform.position.x + Random.Range(-6f, 6f), FlareZ); nextFlare = Time.time + (alerted ? AlertedFlareEvery : FlareEvery); }
                    bool lit = flares.Illumination > LitAbove;
                    bool seen = lit ? (!player.Crouched || player.MoveInput.sqrMagnitude > 0.01f) : alerted && !player.Crouched;
                    exposed = seen ? exposed + Time.deltaTime : Mathf.Max(0f, exposed - Time.deltaTime);
                    // 2026-12-01 (사용자 지시 "청음초 가지러갈때 안멈추면 뭐 위험한 상황이 전혀 안나오니까"): 들키면 적 기관단총이
                    // 실제로 쏜다 — 앞 흙에 총알이 튀며 다가오고(찾는 연사), 경고 때는 바로 곁에, 그다음은 몸에. 멈추면 그친다.
                    if (seen && exposed > SearchAfter && strikes == 0 && Time.time >= nextBurst)
                    {
                        nextBurst = Time.time + BurstEvery;
                        StartCoroutine(Burst(SearchFar, SearchNear));
                    }
                    if (exposed > Grace)
                    {
                        // 경고를 듣고 Z 를 누를 틈(1.5초), 맞은 뒤에도 1초를 더 준다 — 경고 뒤 바로 쓰러지면 규칙을 배울 수 없다
                        exposed = strikes == 0 ? -1.5f : -1f;
                        nextBurst = Time.time + BurstEvery;
                        if (strikes++ == 0) { subtitles.Say(text.nightRunFreeze); StartCoroutine(Burst(CloseFar, CloseNear)); }
                        else { StartCoroutine(Burst(CloseNear, 0f)); health.TakeDamage(Damage, player.transform.position + new Vector3(0f, 3f, 60f)); }
                    }
                }
                yield return null;
            }
        }

        // ---- 2026-12-01 적 기관단총 연사 (들켰을 때만) ----
        // 찾는 연사: 4~8 m 앞에서 1.6 m 까지 다가오는 흙 튐 · 경고: 2.5 m → 0.8 m(머리 옆을 스치는 소리) · 맞음: 0.8 m → 몸
        public static float SearchAfter = 0.3f, BurstEvery = 1.7f, SearchFar = 7.5f, SearchNear = 1.6f, CloseFar = 2.5f, CloseNear = 0.8f;
        public static float GunLineZ = 70f;
        float nextBurst;
        Effects effects;
        FiveRivers.Audio.AudioDirector sound;

        IEnumerator Burst(float from, float to)
        {
            if (effects == null) effects = FindFirstObjectByType<Effects>();
            if (sound == null) sound = FindFirstObjectByType<FiveRivers.Audio.AudioDirector>();
            var at = player.transform.position;
            // 2026-12-01: 살아 있는 감시병이 있으면 그가 일어나 쏜다(총구 섬광 · 연사 소리), 없으면 보이지 않는 적 진지 선에서
            var shooter = sentries.Where(e => e != null && e.Alive).OrderBy(_ => Random.value).FirstOrDefault();
            Vector3 gun;
            if (shooter != null) { gun = shooter.MuzzlePosition; if (enemies != null) enemies.SentryFlash(shooter); }
            else
            {
                gun = Ground(new Vector3(at.x + Random.Range(-18f, 18f), 0f, GunLineZ)) + Vector3.up * 0.6f;
                if (sound != null) sound.PlaySpatial("SFX_Enemy_SMG", gun);
            }
            int rounds = Random.Range(6, 10);
            var toGun = gun - at; toGun.y = 0f; toGun.Normalize();
            var across = Vector3.Cross(Vector3.up, toGun);
            // 총알은 소리보다 먼저 닿는다 — 연사 소리와 거의 같이 흙이 튄다(70 m, 0.2초)
            for (int i = 0; i < rounds; i++)
            {
                if (!Active || health.Current <= 0f) yield break;
                float k = rounds > 1 ? i / (float)(rounds - 1) : 1f;
                float d = Mathf.Lerp(from, to, k);
                var me = player.transform.position;
                var hit = Ground(me + toGun * d + across * Random.Range(-0.9f, 0.9f) * Mathf.Max(0.35f, d / from));
                if (effects != null && d > 0.3f) effects.Spawn(EffectKind.ImpactDirt, hit, Quaternion.LookRotation(Vector3.up));
                if (sound != null && d < 3f) sound.PlayAt("SFX_Bullet_Whiz", me + Vector3.up * 1.2f + across * Random.Range(-1.2f, 1.2f));
                yield return new WaitForSeconds(Random.Range(0.07f, 0.1f));
            }
        }

        // 쓰러졌다: 부활(RunCoordinator)을 기다린 뒤 둔덕에서 처음부터 — 상자도 청음초로 되돌린다(침투와 같은 방식)
        IEnumerator Retry()
        {
            ObjectiveMarker.Clear();
            if (crate != null) crate.SetActive(true);
            while (health.Current <= 0f) yield return null;
            player.Teleport(points.moundTop.position, 0f); // 앞(+z)을 보고
            yield return new WaitForSeconds(1f);
        }

        bool Near(Vector3 p, float reach = -1f) { var d = player.transform.position - p; d.y = 0f; return d.magnitude <= (reach > 0f ? reach : Reach); }

        static Vector3 Ground(Vector3 p)
        {
            var t = Terrain.activeTerrain;
            return t == null ? p : new Vector3(p.x, t.SampleHeight(p) + t.transform.position.y, p.z);
        }

        // 참호 탄약 상자의 겉모습(메시)만 복사해 청음초에 둔다 — 스크립트 · 충돌은 가져오지 않는다(보충이 둘로 늘지 않게)
        GameObject MakeCrate()
        {
            var src = points.ammoCrates is { Length: > 0 } ? points.ammoCrates[0] : null;
            if (src == null) return null;
            var root = new GameObject("청음초_탄상자").transform;
            root.SetParent(transform);
            root.SetPositionAndRotation(Ground(Post + new Vector3(0.7f, 0f, 0.5f)) + Vector3.up * (src.position.y - Ground(src.position).y),
                Quaternion.Euler(0f, 20f, 0f) * src.rotation);
            foreach (var mr in src.GetComponentsInChildren<MeshRenderer>())
            {
                if (!mr.enabled || !mr.TryGetComponent(out MeshFilter mf)) continue;
                var g = new GameObject(mr.name, typeof(MeshFilter), typeof(MeshRenderer)).transform;
                g.SetParent(root, false);
                g.SetLocalPositionAndRotation(src.InverseTransformPoint(mr.transform.position), Quaternion.Inverse(src.rotation) * mr.transform.rotation);
                g.localScale = mr.transform.lossyScale;
                g.GetComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
                g.GetComponent<MeshRenderer>().sharedMaterials = mr.sharedMaterials;
            }
            return root.gameObject;
        }

        void Cleanup()
        {
            Active = false;
            director.HoldClock(this, false);
            player.SetHillExit(null);
            ObjectiveMarker.Clear();
            objective.Hide();
            if (crate != null) Destroy(crate);
            ClearSentries();
        }

        // ---- 2026-12-01 감시병 (사용자 지시 "탄가지러 나갈때도 적이 없어서 … 숙이고 조명탄에서 멈출이유가 없어") ----
        // 청음초 너머 적 엄폐 지점(z 45~90)에 인민군 감시병 셋이 엎드려 이쪽을 지켜본다 — 조명탄 아래 윤곽이 보인다.
        // 스스로 쏘거나 전진하지 않고, 플레이어가 빛 속에서 움직여 들키면 그중 하나가 일어나 연사한다(Burst). 쓰러뜨릴 수도 있다.
        public static int SentryCount = 3;
        public static float SentryMinZ = 45f, SentryMaxZ = 90f;
        EnemyDirector enemies;
        readonly System.Collections.Generic.List<EnemyAgent> sentries = new System.Collections.Generic.List<EnemyAgent>();
        void PostSentries()
        {
            if (enemies == null) enemies = FindFirstObjectByType<EnemyDirector>();
            ClearSentries();
            if (enemies != null) sentries.AddRange(enemies.SpawnSentries(Post, SentryCount, SentryMinZ, SentryMaxZ));
        }
        void ClearSentries()
        {
            if (enemies != null) foreach (var e in sentries) if (e != null && e.Alive) enemies.Despawn(e);
            sentries.Clear();
        }
    }
}
