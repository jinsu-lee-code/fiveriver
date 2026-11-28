using FiveRivers.Combat;
using FiveRivers.Core;
using FiveRivers.Data;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FiveRivers.UI
{
    // 전투 HUD: 오른쪽 아래 무기 · 탄약(클립 8칸), 가운데 조준선 · 상호작용 안내, 피격 테두리, 화면 어둡게.
    // 히트마커 · 점수는 없다. 피격은 붉은 테두리로만 알린다.
    public sealed class Hud : MonoBehaviour
    {
        [SerializeField] FlowDirector director;
        [SerializeField] PlayerController player;
        [SerializeField] PlayerHealth health;
        [SerializeField] WeaponHolder weapons;
        [SerializeField] Resupplier resupplier;
        [SerializeField] RunCoordinator run;
        [SerializeField] GameText text;

        [Header("화면 요소")]
        [SerializeField] CanvasGroup combatGroup;
        [SerializeField] TMP_Text weaponName;
        [SerializeField] TMP_Text ammoMain;
        [SerializeField] TMP_Text ammoReserve;
        [SerializeField] Image[] clipPips;
        [SerializeField] RectTransform[] crosshairLines; // 위 · 아래 · 왼쪽 · 오른쪽
        [SerializeField] CanvasGroup crosshairGroup;
        [SerializeField] TMP_Text interactPrompt;
        [SerializeField] Image damageVignette;
        [SerializeField] Image fade;

        [Header("모양")]
        [SerializeField] float crosshairGap = 10f;
        [SerializeField] float crosshairMoveGap = 22f;
        [SerializeField] float damagePulse = 0.55f;
        [SerializeField] float damageFadeDuration = 0.8f;
        [SerializeField] float runStartFade = 1.2f;

        // A staged sequence has the screen (TankEntranceDirector): weapon, ammo and crosshair are put away.
        public bool Cinematic { get; set; }

        float damageFlash;
        float lowHealthPulseBlend;
        float lowHealthPulsePhase;
        float transitionFade;
        float gap;

        // 2026-11-28 (사용자 지시 "내가 어디를 조준하고 있는지는 확실히 보여주는 걸 집어넣어"): 조준선 외곽선 · 가운데 점 · ADS 점.
        // (적 위에서 붉어지게도 했으나 최종 검수에서 뺐다: 조명탄 없는 어둠에서도 숨은 적 자리를 알려 주고, 핵심 규칙 6 의 히트마커 성격)
        static readonly Color OutlineColor = new Color(0f, 0f, 0f, 0.75f);
        Image[] lineOutlines, lineImages;
        Image dotOutline;
        Image dot;
        float dotAlpha;

        void Start()
        {
            health.Damaged += (_, __) => damageFlash = damagePulse;
            director.Flow.SectionChanged += t =>
            {
                if (t.Reason == TransitionReason.RunStart) transitionFade = 1f;
                if (t.Reason == TransitionReason.RunStart || t.To == FlowSection.Title || t.To == FlowSection.AllySupport || t.To == FlowSection.Dawn || t.To == FlowSection.Result)
                    ClearDamageFeedback();
            };
            gap = crosshairGap;
            BuildReticleExtras();
        }

        // 기존 4선 뒤에 어두운 외곽선, 화면 중앙에 점(허리 3 px / 조준 2 px)을 코드로 만든다 (씬 수정 없음).
        void BuildReticleExtras()
        {
            var groupRect = crosshairGroup.transform as RectTransform;
            var parent = groupRect.parent;
            lineOutlines = new Image[crosshairLines.Length];
            lineImages = new Image[crosshairLines.Length];
            for (int i = 0; i < crosshairLines.Length; i++)
            {
                lineImages[i] = crosshairLines[i].GetComponent<Image>();
                lineOutlines[i] = MakeImage("CrosshairOutline" + i, crosshairLines[i].parent, OutlineColor);
                lineOutlines[i].transform.SetSiblingIndex(0);
            }
            dotOutline = MakeImage("AimDotOutline", parent, OutlineColor);
            dot = MakeImage("AimDot", parent, UiStyle.Text);
            foreach (var d in new[] { dotOutline, dot })
            {
                var r = d.rectTransform;
                r.anchorMin = groupRect.anchorMin;
                r.anchorMax = groupRect.anchorMax;
                r.pivot = new Vector2(0.5f, 0.5f);
                r.anchoredPosition = groupRect.anchoredPosition;
            }
            SetAlpha(dotOutline, 0f);
            SetAlpha(dot, 0f);
        }

        static Image MakeImage(string name, Transform parent, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        void Update()
        {
            var flow = director.Flow;
            var mode = player.Gate.Mode;
            bool combat = flow.IsRunning && flow.Section != FlowSection.Dawn && flow.Section != FlowSection.Result && !Cinematic;
            combatGroup.alpha = Mathf.MoveTowards(combatGroup.alpha, combat ? 1f : 0f, Time.unscaledDeltaTime * 3f);

            UpdateWeapon();
            UpdateCrosshair(mode);
            UpdatePrompt();

            UpdateDamageFeedback(flow, combat);

            transitionFade = Mathf.MoveTowards(transitionFade, 0f, Time.unscaledDeltaTime / runStartFade);
            SetAlpha(fade, Mathf.Max(run.Fade, transitionFade));
        }

        void UpdateDamageFeedback(DemoFlow flow, bool combat)
        {
            if (!combat || flow.Paused || flow.CombatLocked)
            {
                ClearDamageFeedback();
                return;
            }

            damageFlash = Mathf.MoveTowards(damageFlash, 0f,
                Time.deltaTime * damagePulse / Mathf.Max(0.01f, damageFadeDuration));
            float lowHealth = (1f - health.Fraction) * 0.45f;
            // Keep the existing transparent-centre sprite; gently strengthen only its edge.
            float pulseTarget = health.Fraction <= 0.35f ? 1f : 0f;
            lowHealthPulseBlend = Mathf.MoveTowards(lowHealthPulseBlend, pulseTarget, Time.deltaTime * 2f);
            lowHealthPulsePhase = Mathf.Repeat(lowHealthPulsePhase + Time.deltaTime * (2f * Mathf.PI / 1.8f), 2f * Mathf.PI);
            float pulse = (0.5f - 0.5f * Mathf.Cos(lowHealthPulsePhase)) * 0.12f * lowHealthPulseBlend;
            SetAlpha(damageVignette, Mathf.Max(damageFlash, lowHealth + pulse));
        }

        void ClearDamageFeedback()
        {
            damageFlash = 0f;
            lowHealthPulseBlend = 0f;
            lowHealthPulsePhase = 0f;
            SetAlpha(damageVignette, 0f);
        }

        void UpdateWeapon()
        {
            if (weapons.Current == WeaponSlot.M1)
            {
                var mag = weapons.M1.Magazine;
                weaponName.text = text.m1Name;
                ammoMain.text = mag.InClip.ToString();
                ammoReserve.text = mag.Reserve.ToString();
                ammoMain.color = mag.Total == 0 ? UiStyle.Warning : UiStyle.Text;
                for (int i = 0; i < clipPips.Length; i++)
                {
                    clipPips[i].enabled = i < mag.ClipSize;
                    clipPips[i].color = i < mag.InClip ? UiStyle.Text : UiStyle.Dim * new Color(1, 1, 1, 0.35f);
                }
            }
            else
            {
                var bz = weapons.Bazooka;
                weaponName.text = text.bazookaName;
                ammoMain.text = bz.Loaded.ToString();
                ammoReserve.text = bz.Reserve.ToString();
                ammoMain.color = bz.Loaded + bz.Reserve == 0 ? UiStyle.Warning : UiStyle.Text;
                for (int i = 0; i < clipPips.Length; i++) clipPips[i].enabled = false;
            }
        }

        void UpdateCrosshair(ControlMode mode)
        {
            float aim = weapons.Current == WeaponSlot.M1 ? weapons.M1.AimBlend : weapons.Bazooka.AimBlend;
            bool show = mode == ControlMode.Full && aim < 0.5f && !weapons.Switching && !Cinematic;
            crosshairGroup.alpha = Mathf.MoveTowards(crosshairGroup.alpha, show ? 1f : 0f, Time.unscaledDeltaTime * 8f);
            bool moving = player.MoveInput.sqrMagnitude > 0.01f;
            gap = Mathf.MoveTowards(gap, moving ? crosshairMoveGap : crosshairGap, Time.deltaTime * 60f);
            Vector2[] dirs = { Vector2.up, Vector2.down, Vector2.left, Vector2.right };
            for (int i = 0; i < crosshairLines.Length && i < dirs.Length; i++)
                crosshairLines[i].anchoredPosition = dirs[i] * gap;

            // 점 · 외곽선: 허리 사격은 또렷하게, 조준(ADS) 중에는 2 px 반투명 점 하나만 (가늠쇠를 가리지 않게)
            bool visible = mode == ControlMode.Full && !weapons.Switching && !Cinematic;
            bool ads = aim >= 0.5f;
            var tint = UiStyle.Text;
            float targetDot = !visible ? 0f : ads ? 0.45f : 1f;
            dotAlpha = Mathf.MoveTowards(dotAlpha, targetDot, Time.unscaledDeltaTime * 8f);
            float size = ads ? 2f : 3f;
            dot.rectTransform.sizeDelta = new Vector2(size, size);
            dotOutline.rectTransform.sizeDelta = new Vector2(size + 2f, size + 2f);
            tint.a = dotAlpha;
            dot.color = tint;
            dot.enabled = dotAlpha > 0.001f;
            var o = OutlineColor;
            o.a = OutlineColor.a * (ads ? 0f : dotAlpha);
            dotOutline.color = o;
            dotOutline.enabled = o.a > 0.001f;

            tint.a = 1f;
            for (int i = 0; i < crosshairLines.Length && i < lineOutlines.Length; i++)
            {
                var line = crosshairLines[i];
                if (lineImages[i] != null) lineImages[i].color = tint;
                var r = lineOutlines[i].rectTransform;
                r.anchorMin = line.anchorMin;
                r.anchorMax = line.anchorMax;
                r.pivot = line.pivot;
                r.anchoredPosition = line.anchoredPosition;
                r.localRotation = line.localRotation;
                r.sizeDelta = line.sizeDelta + new Vector2(2f, 2f);
            }
        }

        void UpdatePrompt()
        {
            string prompt = "";
            var controls = player.Controls;
            if (player.Gate.CanAct)
            {
                if (resupplier.Nearby != null)
                    prompt = $"{UiStyle.Key(controls.Resupply)} {text.resupplyPrompt}";
                else if (weapons.Current == WeaponSlot.M1 && weapons.M1.Magazine.Total == 0)
                    prompt = $"<color=#EA5C4D>{text.resupplyPrompt}</color>";
            }
            interactPrompt.text = prompt;
        }

        static void SetAlpha(Image image, float a)
        {
            var c = image.color;
            c.a = a;
            image.color = c;
            image.enabled = a > 0.001f;
        }
    }
}
