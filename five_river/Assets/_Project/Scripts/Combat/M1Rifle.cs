using System;
using FiveRivers.Data;
using UnityEngine;

namespace FiveRivers.Combat
{
    // M1 개런드 (반자동). 한 번 누르면 한 발: 총구 화염 · 발사음 · 탄약 감소 각 1회 (GDD 7번).
    // 마지막 발에 클립이 튀어나가고(핑), 예비탄이 있으면 바로 장전을 시작한다. R은 잔탄 장전.
    public sealed class M1Rifle : MonoBehaviour
    {
        [SerializeField] WeaponConfig config;
        [SerializeField] PlayerController player;
        [SerializeField] Camera view;
        [SerializeField] Effects effects;
        [SerializeField] Transform muzzle;
        [SerializeField] Transform clipEject; // Socket_ClipEject (ART_SPEC 4)
        [SerializeField] Transform model;
        [SerializeField] Vector3 hipPosition;
        [SerializeField] Vector3 aimPosition;
        [SerializeField] Vector3 hipEuler;
        [SerializeField] Vector3 aimEuler;
        [SerializeField] LayerMask hitMask = ~0;

        public static float AimEyePull = 0f; // 0.035 with WeaponHolder.PeepRing; 0 = original eye position
        // 2026-11-23 (사용자 지시 "조준할 때 총몸이 표적을 가리는 문제를 고쳐"): 뒤 가늠자 판을 뺀 뒤(11-22)로는 눈이
        // 조준선 높이에 있어, 눈앞 3~9 cm를 지나는 총몸 뒤끝이 화면 가운데 바로 아래부터 바닥까지를 덮었다(70 m 밖의 적이
        // 그 윗선에 걸려 거의 보이지 않았다). 가늠쇠 끝은 화면 가운데(탄이 가는 곳)에 둔 채, 그 점을 축으로 총 뒤쪽을
        // 이 각도(도)만큼 내린다: 눈이 조준선 조금 위에서 가늠쇠를 넘겨다보는 구도. 0 = 예전 그대로.
        // 총을 앞으로 미는 것(방아쇠 손이 화면을 덮는다)과 눈앞을 잘라 내는 것(총 속이 보인다)은 해 보고 버렸다.
        public static float AimButtDrop = 1.3f;
        // 조준 자세에서 카메라부터 가늠쇠 끝까지 (M1SightHandlingSetup: 뒤 가늠자 자리 0.095 + 가늠자 사이 0.708)
        const float FrontTipAhead = 0.803f;

        float nextFire;
        float reloadEnd;
        float aimBlend;
        float reloadStart;
        float reloadDuration;
        bool insertionCueSent;

        public M1Magazine Magazine { get; private set; }
        public bool Reloading { get; private set; }
        public ReloadKind ReloadKind { get; private set; }
        public float AimBlend => aimBlend;
        public Transform Model => model;
        public float ReloadDuration => reloadDuration;
        public float ReloadProgress => Reloading ? Mathf.Clamp01((Time.time - reloadStart) / Mathf.Max(0.01f, reloadDuration)) : 0f;

        public event Action Fired;
        public event Action ClipEjected;
        public event Action DryFired;
        public event Action<ReloadKind> ReloadStarted;
        public event Action Reloaded;
        public event Action ClipInserted;
        public event Action<Collider> HitSomething;

        // 2026-11-29 (사용자 지시 "달리는 중에 조준 안 하고 쏠 수 있는 문제"): WeaponHolder가 달리는 중 · 달리기를 끊은 직후에 건다
        public bool TriggerLocked { get; set; }

        void Awake()
        {
            Magazine = new M1Magazine(config.m1ClipSize, config.m1StartReserve, config.m1MaxReserve);
        }

        public void Tick(bool canAct, bool aim)
        {
            float blendSpeed = config.aimBlendTime > 0f ? Time.deltaTime / config.aimBlendTime : 1f;
            aimBlend = Mathf.MoveTowards(aimBlend, aim && !Reloading ? 1f : 0f, blendSpeed);
            // Bring the rear aperture to ~3.5 cm from the eye (it sat 9.5 cm away and read as a small plate).
            var aimAt = aimPosition + Vector3.back * AimEyePull;
            var aimTurn = Quaternion.Euler(aimEuler);
            if (AimButtDrop != 0f)
            {
                // the front post's tip stays where it is (the middle of the screen); the rifle hinges down about it
                var tip = new Vector3(0f, 0f, FrontTipAhead - AimEyePull);
                var hinge = Quaternion.AngleAxis(-AimButtDrop, Vector3.right);
                aimAt = tip + hinge * (aimAt - tip);
                aimTurn = hinge * aimTurn;
            }
            model.localPosition = Vector3.Lerp(hipPosition, aimAt, aimBlend);
            model.localRotation = Quaternion.Slerp(Quaternion.Euler(hipEuler), aimTurn, aimBlend);

            if (Reloading)
            {
                AdvanceReload(Time.time);
                return;
            }
            if (!canAct) return;

            var controls = player.Controls;
            if (controls.Reload.WasPressedThisFrame()) TryReload();
            else if ((controls.Fire.WasPressedThisFrame() || (Time.time < queuedFireUntil && !TriggerLocked && controls.Fire.IsPressed())) && Time.time >= nextFire)
            {
                // 2026-11-29 (최종 검수): 달리기를 멈춘 직후 총이 올라오는 동안 누른 사격은 버리지 않고, 누르고 있으면 총이 올라오는 순간 나간다
                if (TriggerLocked) { queuedFireUntil = Time.time + FireDiscipline.SprintRaiseDelay + 0.05f; return; }
                queuedFireUntil = 0f;
                // 달리는 중 · 아군을 겨눔 · 아군과 대화 중에는 쏘지 않는다 (탄도 소모 없음)
                if (FireDiscipline.HoldFire(view.transform, config.m1Range, hitMask & FiveRivers.Core.WorldQuery.All, player.transform)) return;
                if (Magazine.CanFire) Shoot(aimBlend > 0.5f);
                else
                {
                    DryFired?.Invoke();
                    TryReload();
                }
            }
        }

        float queuedFireUntil;

        void Shoot(bool aimed)
        {
            Magazine.Fire(out bool ejected);
            nextFire = Time.time + config.m1FireInterval;

            float spread = aimed ? config.m1AimSpread : config.m1HipSpread;
            var dir = Quaternion.Euler(UnityEngine.Random.Range(-spread, spread) * 0.5f, UnityEngine.Random.Range(-spread, spread) * 0.5f, 0f) * Vector3.forward;
            var ray = new Ray(view.transform.position, view.transform.rotation * dir);
            int mask = hitMask & FiveRivers.Core.WorldQuery.All;
            bool struck = TryGetShotHit(ray, config.m1Range, mask, player.transform, out var hit);
            // a shot that struck no one counts for the man the sights were nearly on (ShotForgiveness)
            if (!struck || hit.collider.GetComponentInParent<IDamageable>() == null)
            {
                var laid = new Ray(view.transform.position, view.transform.forward);
                float forgive = aimed ? config.m1AimForgive : config.m1HipForgive;
                if (ShotForgiveness.TryFind(laid, config.m1Range, forgive, config.m1ForgiveLeast, config.m1ForgiveMost, mask, player.transform, out var nearly))
                {
                    hit = nearly;
                    struck = true;
                }
            }
            if (struck)
            {
                var target = hit.collider.GetComponentInParent<IDamageable>();
                if (target is EnemyAgent enemy) enemy.NoteHitPoint(hit.point); // the part he is struck in (2026-11-26)
                target?.TakeDamage(config.m1Damage, view.transform.position);
                if (hit.collider.GetComponentInParent<TutorialTarget>() != null)
                    M1SurfaceImpact.Wood(hit);
                else if (target is EnemyAgent) { }   // 사람 몸: 흙먼지가 아니라 피 (EnemyAgent.Die → BloodHits, 2026-12-01)
                else
                    effects.Spawn(EffectKind.ImpactDirt, hit.point, Quaternion.LookRotation(hit.normal));
                HitSomething?.Invoke(hit.collider);
            }

            effects.Spawn(EffectKind.MuzzleFlashM1, muzzle.position, muzzle.rotation);
            player.AddRecoil(config.m1RecoilPitch);
            Fired?.Invoke();
            if (ejected)
            {
                var clip = effects.Spawn(EffectKind.ClipEject, clipEject.position, clipEject.rotation);
                var body = clip != null ? clip.GetComponent<Rigidbody>() : null;
                if (body != null)
                {
                    // 핑: 위로 튀어 오르며 오른쪽 뒤로
                    body.linearVelocity = view.transform.rotation * new Vector3(0.6f, 3.2f, -0.6f);
                    body.angularVelocity = UnityEngine.Random.insideUnitSphere * 12f;
                    var col = clip.GetComponent<Collider>();
                    var self = player.GetComponent<CharacterController>();
                    if (col != null && self != null) Physics.IgnoreCollision(col, self);
                }
                ClipEjected?.Invoke();
                TryReload();
            }
        }

        static bool TryGetShotHit(Ray ray, float range, int mask, Transform shooter, out RaycastHit hit)
        {
            if (!Physics.Raycast(ray, out hit, range, mask, QueryTriggerInteraction.Ignore)) return false;
            if (!hit.collider.transform.IsChildOf(shooter)) return true;

            // Only a self-hit needs another query. RaycastAll does not guarantee distance order.
            float nearest = float.PositiveInfinity;
            hit = default;
            foreach (var candidate in Physics.RaycastAll(ray, range, mask, QueryTriggerInteraction.Ignore))
            {
                if (candidate.distance >= nearest || candidate.collider.transform.IsChildOf(shooter)) continue;
                nearest = candidate.distance;
                hit = candidate;
            }
            return hit.collider != null;
        }

        public bool TryReload()
        {
            var kind = Magazine.PlanReload();
            if (kind == ReloadKind.None || Reloading) return false;
            Reloading = true;
            ReloadKind = kind;
            reloadStart = Time.time;
            insertionCueSent = false;
            reloadDuration = kind == ReloadKind.Empty ? config.m1ReloadEmptyTime : config.m1ReloadPartialTime;
            reloadEnd = reloadStart + reloadDuration;
            ReloadStarted?.Invoke(kind);
            return true;
        }

        void AdvanceReload(float now)
        {
            if (!Reloading) return;
            if (!insertionCueSent && now >= reloadStart + reloadDuration * 0.66f)
            {
                insertionCueSent = true;
                ClipInserted?.Invoke();
            }
            if (now >= reloadEnd) FinishReload();
        }

        void FinishReload()
        {
            Magazine.CompleteReload();
            Reloading = false;
            Reloaded?.Invoke();
        }

        public void CancelReload()
        {
            Reloading = false;
            insertionCueSent = false;
        }

        public void ResetAmmo()
        {
            Magazine.Reset(config.m1StartReserve);
            Reloading = false;
            insertionCueSent = false;
            aimBlend = 0f;
        }
    }
}
