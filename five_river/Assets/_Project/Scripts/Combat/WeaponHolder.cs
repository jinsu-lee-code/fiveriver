using System;
using FiveRivers.Data;
using UnityEngine;

namespace FiveRivers.Combat
{
    public enum WeaponSlot
    {
        M1 = 0,      // 키 1
        Bazooka = 1, // 키 2 (S5부터)
    }

    // 무기 전환(1 · 2) · 조준(우클릭) · 시야각. 전환 중에는 쏘지 않는다.
    public sealed class WeaponHolder : MonoBehaviour
    {
        [SerializeField] WeaponConfig config;
        [SerializeField] PlayerController player;
        [SerializeField] Camera view;
        [SerializeField] M1Rifle m1;
        [SerializeField] Bazooka bazooka;

        WeaponSlot pending;
        WeaponSlot shown;
        float switchEnd;
        float hideAt;
        float lastSprint = float.NegativeInfinity;

        public WeaponSlot Current { get; private set; } = WeaponSlot.M1;
        public bool Switching { get; private set; }
        // 전차 구간 로켓 보급을 받았는가 (F 보충 · 로켓 전체 수). 2번 키로 드는 것과는 별개다.
        public bool BazookaUnlocked { get; private set; }
        // 2026-11-29 (사용자 지시 "평소에도 2번 눌렀을 때 바주카로 전환은 할 수 있게 하되 ..."): 2번 키는 회차 내내 먹는다
        public bool BazookaAvailable => true;
        public M1Rifle M1 => m1;
        public Bazooka Bazooka => bazooka;
        public bool Reloading => Current == WeaponSlot.M1 ? m1.Reloading : bazooka.Reloading;

        public event Action<WeaponSlot> Switched;   // 플레이어가 1 · 2로 바꿨을 때만
        public event Action<WeaponSlot, float> Lowering;
        public event Action<WeaponSlot, float> Raising;
        public event Action LoadoutReset;          // 체크포인트 · 새 회차 (소리 없음)
        public event Action BazookaGiven;

        // Peep-sight aiming: see PeepSightOverlay. Near clip drops while aiming so the rear sight 3-4 cm from
        // the eye is not cut away.
        public static bool DebugForceAim; // capture/review tools only
        public static float HipNearClip = 0.03f, AimNearClip = 0.01f;
        // Off by request (2026-11-07): aim through the real rear-sight model at its original eye position, no
        // painted ghost ring or focus blur. Set true to bring the ghost-ring presentation back.
        public static bool PeepRing = false;
        // Off by request (2026-11-22): no round rear-sight plate; he aims by the front post alone. Its tip stands at
        // the middle of the screen, where the shot goes. Set true to put the plate back.
        public static bool RearPlate = false;
        PeepSightOverlay peep;
        BazookaScopeOverlay scope;
        bool tubeHidden;
        Transform rearSight;
        Renderer[] rearApertures = Array.Empty<Renderer>();

        // 전차 보급 전에는 로켓이 적다 (config.bazookaPreTankRockets), 받은 뒤에는 전부
        void ApplyRocketLimit()
        {
            bazooka.RocketLimit = BazookaUnlocked ? 0 : config.bazookaPreTankRockets;
        }

        void Start()
        {
            ApplyRocketLimit();
            bazooka.ResetAmmo();
            ShowOnly(Current);
            peep = view.gameObject.AddComponent<PeepSightOverlay>();
            scope = view.gameObject.AddComponent<BazookaScopeOverlay>();
            foreach (var t in m1.GetComponentsInChildren<Transform>(true))
                if (t.name == "Sight_RearCentre") rearSight = t;
            rearApertures = Array.FindAll(m1.GetComponentsInChildren<Renderer>(true), r => r.name == "M1_SingleRearAperture");
            if (rearSight == null) Debug.LogWarning("[WeaponHolder] Sight_RearCentre not found; peep ring stays screen-centred.");
        }

        void LateUpdate()
        {
            float blend = PeepRing && Current == WeaponSlot.M1 && !Switching ? m1.AimBlend : 0f;
            // the ring only appears once the eye is actually at the aperture
            float ring = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.55f, 0.95f, blend));
            var centre = new Vector2(.5f, .5f);
            if (rearSight != null && ring > 0f)
            {
                var sp = view.WorldToViewportPoint(rearSight.position);
                if (sp.z > 0f) centre = sp;
            }
            peep.Show(ring, centre);
            foreach (var r in rearApertures) r.forceRenderingOff = !RearPlate || ring > 0.5f || CutsceneHidden;

            // 2026-12-01 바주카 망원 조준경: 눈이 닿을 즈음(0.6~0.95) 둥근 시야가 나타나고, 그동안 발사관 모델은 숨긴다.
            // 확대한 만큼 시점 감도도 줄인다(M1 조준과 같은 손맛).
            float zb = Current == WeaponSlot.Bazooka && !Switching ? bazooka.AimBlend : 0f;
            float eye = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.6f, 0.95f, zb));
            scope.Show(CutsceneHidden ? 0f : eye);
            bool hideTube = eye > 0.5f && !CutsceneHidden;
            if (hideTube != tubeHidden && bazooka.Model != null)
            {
                tubeHidden = hideTube;
                foreach (var r in bazooka.Model.GetComponentsInChildren<Renderer>(true)) r.forceRenderingOff = hideTube;
            }
            player.LookZoomScale = Mathf.Lerp(1f, config.bazookaAimFov / Mathf.Max(1f, config.m1AimFov), zb);
        }

        // A staged sequence has hidden the first-person body (CutsceneRig.HidePlayer). Without this the line above
        // switched the rear aperture back on every frame, and it hung alone in the corner of the view as the
        // sequence camera came back to the player's eyes (2026-11-13).
        public bool CutsceneHidden { get; set; }

        void Update()
        {
            var controls = player.Controls;
            bool canAct = player.Gate.CanAct;

            // Title/result end pending actions; temporary Full-mode input blockers do not.
            if (player.Gate.Mode == Core.ControlMode.None)
            {
                m1.CancelReload();
                bazooka.CancelReload();
                Switching = false;
                shown = Current;
            }

            if (canAct && !Switching)
            {
                if (controls.Weapon1.WasPressedThisFrame() && Current != WeaponSlot.M1) BeginSwitch(WeaponSlot.M1);
                else if (controls.Weapon2.WasPressedThisFrame() && BazookaAvailable && Current != WeaponSlot.Bazooka) BeginSwitch(WeaponSlot.Bazooka);
            }
            if (Switching)
            {
                if (shown != pending && (Time.time >= hideAt || Time.time >= switchEnd))
                {
                    if (resetOnSwap)
                    {
                        // (ReturnToRifle) the bazooka is down and out of sight: now the ammunition and the poses go back
                        resetOnSwap = false;
                        m1.ResetAmmo();
                        ApplyRocketLimit();
                        bazooka.ResetAmmo();
                        LoadoutReset?.Invoke();
                    }
                    ShowOnly(pending);
                    Raising?.Invoke(pending, Mathf.Max(0f, switchEnd - hideAt));
                }
                if (Time.time >= switchEnd)
                {
                    Switching = false;
                    Current = pending;
                    Switched?.Invoke(Current);
                }
            }

            ApplyVisibility();
            bool aim = canAct && !Switching && (controls.Aim.IsPressed() || DebugForceAim) && !player.Sprinting;
            player.Aiming = aim;
            bool weaponCanAct = canAct && !Switching;
            // 2026-11-29 (사용자 지시 "달리는 중에 조준 안 하고 쏠 수 있는 문제"): 달리는 동안과 달리기를 끊고 총을 올리는 짧은 사이는 쏘지 못한다
            if (player.Sprinting) lastSprint = Time.time;
            bool locked = FireDiscipline.SprintBlocks(Time.time, lastSprint, player.Sprinting);
            m1.TriggerLocked = locked;
            bazooka.TriggerLocked = locked;
            if (Current == WeaponSlot.M1) m1.Tick(weaponCanAct, aim);
            else bazooka.Tick(weaponCanAct, aim);
            if (Switching && shown != Current)
            {
                if (shown == WeaponSlot.M1) m1.Tick(false, false);
                else bazooka.Tick(false, false);
            }

            float blend = Current == WeaponSlot.M1 ? m1.AimBlend : bazooka.AimBlend;
            float aimFov = Current == WeaponSlot.M1 ? config.m1AimFov : config.bazookaAimFov;
            view.fieldOfView = Mathf.Lerp(config.hipFov, aimFov, blend);
            view.nearClipPlane = Mathf.Lerp(HipNearClip, AimNearClip, PeepRing && Current == WeaponSlot.M1 ? blend : 0f);
        }

        void BeginSwitch(WeaponSlot to)
        {
            m1.CancelReload();
            bazooka.CancelReload();
            // 바주카 내리기 클립은 따로 없다 (ANIM_SPEC) → M1 집어넣기 시간을 함께 쓴다
            float unequip = config.m1UnequipTime;
            float equip = to == WeaponSlot.M1 ? config.m1EquipTime : config.bazookaEquipTime;
            pending = to;
            Switching = true;
            hideAt = Time.time + unequip;
            switchEnd = hideAt + equip;
            Lowering?.Invoke(Current, unequip);
        }

        void ShowOnly(WeaponSlot slot)
        {
            shown = slot;
            ApplyVisibility();
        }

        // 시작 화면 · 결과 화면(조작 없음)에서는 총을 숨긴다
        void ApplyVisibility()
        {
            bool visible = player.Gate.Mode != Core.ControlMode.None;
            m1.Model.gameObject.SetActive(visible && shown == WeaponSlot.M1);
            bazooka.Model.gameObject.SetActive(visible && shown == WeaponSlot.Bazooka);
        }

        // 전차전(S5) 시작 때 바주카를 받는다. 조작 안내는 HUD가 한다.
        public void GiveBazooka()
        {
            if (BazookaUnlocked) return;
            BazookaUnlocked = true;
            ApplyRocketLimit();
            bazooka.ResetAmmo();
            BazookaGiven?.Invoke();
        }

        // 체크포인트 복구 · 새 회차: 탄약을 체크포인트 값으로 되돌린다.
        // 전차를 잡고 고지 공격으로 넘어갈 때 (2026-11-23). ResetLoadout(true, M1)을 그대로 불렀더니 로켓이 터지는 것을
        // 보는 바로 그 프레임에 손의 바주카가 소총으로 바뀌어 있었다(조준 중이면 소총 조준 화면이 그대로 떴다).
        // 바주카를 들고 있으면 내려놓는 동작을 거쳐 소총을 들고, 탄약 · 자세는 바주카가 화면에서 내려간 순간에 되돌린다.
        bool resetOnSwap;
        public void ReturnToRifle()
        {
            if (Switching || Current != WeaponSlot.Bazooka) { ResetLoadout(BazookaUnlocked, WeaponSlot.M1); return; }
            resetOnSwap = true;
            BeginSwitch(WeaponSlot.M1);
        }

        public void ResetLoadout(bool bazookaUnlocked, WeaponSlot slot)
        {
            resetOnSwap = false;
            BazookaUnlocked = bazookaUnlocked;
            m1.ResetAmmo();
            ApplyRocketLimit();
            bazooka.ResetAmmo();
            Switching = false;
            Current = slot;
            ShowOnly(slot);
            LoadoutReset?.Invoke();
        }
    }
}
