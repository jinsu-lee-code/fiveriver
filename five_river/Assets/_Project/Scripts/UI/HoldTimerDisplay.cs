using System;
using FiveRivers.Combat;
using FiveRivers.Core;
using FiveRivers.Data;
using FiveRivers.Narrative;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace FiveRivers.UI
{
    // 2026-11-28 (사용자 지시 "지금은 조금 스토리에 몰입감이 없이 루즈한 경향이 있어서 좀 더 급박한 설계로 바꿈과 동시에
    // 얼마나 버텨야 하는지를 보여주고"): 왼쪽 위 목표 바로 아래에 지금 구간이 어떻게 끝나는지를 한 줄 + 얇은 막대로 보여 준다.
    // 숫자는 모두 진행 규칙의 실제 값이다 (거짓 타이머 금지):
    //  - 시간: DemoFlow.TimeToNextBoundary — 구간 상한 · 전차 시도 제한이 실제로 걸리는 시각. 회차 시계라 연출 · 일시정지 중에는 멈춘다.
    //  - 공세: EnemyDirector 의 출현 계획 — 남은 출현 + 들판의 적(구간 완료 판정 plan.Done 과 같은 기준), 물결 번호, 다음 물결까지.
    // 적의 수는 숫자로 쓰지 않고 막대로만 보인다 (핵심 설계 규칙 6: 처치 수 · 점수 금지).
    //   정찰      "늦어도 0:48 뒤 적 주 공세"            막대 = 남은 시간   (정찰병이 다 쓰러진 뒤 큰 탄막 · 숨 고르기 동안은 숨김)
    //   주 공세    "적 공세 2/3 · 격퇴하거나 1:32 버텨라"   막대 = 남은 공세   (물결 사이에는 "· 다음 물결 0:08")
    //   재정비    "늦어도 0:52 뒤 적 재공세"              막대 = 남은 시간
    //   서쪽 공세  "서쪽 공세 · 격퇴하거나 1:40 버텨라"     막대 = 남은 공세   (다 쓰러진 뒤 최만수 장면 동안은 숨김)
    //   전차      "전차 옆면 명중 1/2 · 남은 시간 0:53"    막대 = 이번 시도의 남은 시간
    // 위협이 다가오는 쪽(정찰 · 다음 물결 · 재정비 · 전차)은 10초 아래에서 경고색. 버티기 상한은 끝이 가까운 것이라 그대로.
    // 씬 · 프리팹을 고치지 않고 실행 중에 만든다. 전투 화면(Hud 의 Combat 묶음) 안에 두어 연출 · 결말 중에는 함께 사라진다.
    // 2026-11-29 (사용자 지시 "조명탄 터지는 시간도 알려주고 … 얼마나 버텨야 하는지 설명해주기"):
    //  - 정찰 · 주 공세 줄 끝에 "· 조명탄 0:06" — FlareDirector 가 실제로 다음 조명탄을 쏠 시각까지 (FlareClock). 예정이 없으면 붙이지 않는다.
    //  - 막대 아래 흐린 한 줄로 왜 버티는지 (GameText.holdWhy*: 날이 밝으면 보충병, 왼쪽이 뚫리면 능선을 잃는다 등).
    //  - 정찰 · 주 공세 막대는 일반판 상한(DemoFlow.ScoutCap · AssaultCap)으로 나눈다.
    public sealed class HoldTimerDisplay : MonoBehaviour
    {
        // 화면 배치 (1920×1080 기준). UiBuilder 의 목표: 왼쪽 위 (64, -64), 강조선 옆 16px, 목표 글자 28px 가 -28~-68.
        const float Below = 100f, Indent = 16f, Width = 640f, TextHeight = 30f, FontSize = 22f;
        const float BarWidth = 300f, BarHeight = 3f, BarGap = 4f, FadeSpeed = 4f;
        const int WarnSeconds = 10;
        const float WhyGap = 6f, WhyHeight = 26f, WhySize = 19f, WhyAlpha = 0.72f;

        enum Mode { None, Scout, Fight, NextWave, Regroup, Tank }

        FlowDirector director;
        EnemyDirector enemies;
        TankController tank;
        GameText text;
        FlareDirector flares;
        CanvasGroup group;
        TMP_Text line, why;
        Image barFill;
        RectTransform fillRect;

        Mode shownMode = Mode.None;
        int shownSeconds = -1, shownA = int.MinValue, shownB = int.MinValue, shownFlare = int.MinValue;
        FlowSection shownWhy = FlowSection.Title;
        bool shownUrgent;
        float shownFill = -1f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            Attach();
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => Attach();

        // Idempotent: one display under the objective of the loaded scene, none in scenes without it.
        static void Attach()
        {
            var objective = FindFirstObjectByType<ObjectiveDisplay>(FindObjectsInactive.Include);
            var flow = FindFirstObjectByType<FlowDirector>();
            if (objective == null || flow == null || objective.Body == null) return;
            if (objective.GetComponentInChildren<HoldTimerDisplay>(true) != null) return;
            if (!(objective.transform is RectTransform panel)) return;

            var root = new GameObject("HoldTimer", typeof(RectTransform)).GetComponent<RectTransform>();
            root.SetParent(panel, false);
            root.anchorMin = root.anchorMax = root.pivot = new Vector2(0f, 1f);
            root.anchoredPosition = Place(objective, panel);
            root.sizeDelta = new Vector2(Width, TextHeight + BarGap + BarHeight + WhyGap + WhyHeight);
            root.gameObject.AddComponent<HoldTimerDisplay>().Build(objective, flow);
        }

        // Just below the objective's text, lined up with it (right of the accent bar).
        static Vector2 Place(ObjectiveDisplay objective, RectTransform panel)
        {
            var top = objective.Body.parent as RectTransform;
            var topLeft = new Vector2(0f, 1f);
            if (top != null && top.parent == panel && top.anchorMin == topLeft && top.anchorMax == topLeft)
            {
                var corner = top.anchoredPosition + new Vector2(-top.pivot.x * top.rect.width, (1f - top.pivot.y) * top.rect.height);
                return corner + new Vector2(Indent, -Below);
            }
            return new Vector2(64f + Indent, -64f - Below);
        }

        void Build(ObjectiveDisplay objective, FlowDirector flowDirector)
        {
            director = flowDirector;
            enemies = FindFirstObjectByType<EnemyDirector>();
            tank = FindFirstObjectByType<TankController>();
            flares = FindFirstObjectByType<FlareDirector>();
            var narrative = FindFirstObjectByType<NarrativeDirector>();
            text = narrative != null && narrative.Text != null ? narrative.Text : ScriptableObject.CreateInstance<GameText>();

            group = gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.interactable = false;
            group.blocksRaycasts = false;

            var self = (RectTransform)transform;
            line = Child("Text", self, Vector2.zero, new Vector2(Width, TextHeight)).gameObject.AddComponent<TextMeshProUGUI>();
            var fonts = FindFirstObjectByType<UiFonts>();
            var font = fonts != null && fonts.Ui != null ? fonts.Ui : objective.LabelText != null ? objective.LabelText.font : null;
            if (font != null) line.font = font;
            line.fontSize = FontSize;
            line.color = UiStyle.Text;
            line.alignment = TextAlignmentOptions.TopLeft;
            line.textWrappingMode = TextWrappingModes.NoWrap;
            line.overflowMode = TextOverflowModes.Overflow;
            line.richText = false;
            line.raycastTarget = false;
            line.characterSpacing = 2f;
            line.text = "";

            var back = Child("Bar", self, new Vector2(0f, -(TextHeight + BarGap)), new Vector2(BarWidth, BarHeight));
            var backImage = back.gameObject.AddComponent<Image>();
            backImage.color = new Color(UiStyle.Text.r, UiStyle.Text.g, UiStyle.Text.b, 0.22f);
            backImage.raycastTarget = false;
            fillRect = Child("Fill", back, Vector2.zero, new Vector2(BarWidth, BarHeight));
            barFill = fillRect.gameObject.AddComponent<Image>();
            barFill.color = UiStyle.Accent;
            barFill.raycastTarget = false;

            // why this has to be held, dimmer and smaller, under the bar
            why = Child("Why", self, new Vector2(0f, -(TextHeight + BarGap + BarHeight + WhyGap)), new Vector2(Width, WhyHeight))
                .gameObject.AddComponent<TextMeshProUGUI>();
            if (font != null) why.font = font;
            why.fontSize = WhySize;
            why.color = new Color(UiStyle.Text.r, UiStyle.Text.g, UiStyle.Text.b, WhyAlpha);
            why.alignment = TextAlignmentOptions.TopLeft;
            why.textWrappingMode = TextWrappingModes.NoWrap;
            why.overflowMode = TextOverflowModes.Overflow;
            why.richText = false;
            why.raycastTarget = false;
            why.characterSpacing = 1f;
            why.text = "";
        }

        static RectTransform Child(string name, RectTransform parent, Vector2 at, Vector2 size)
        {
            var rt = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = at;
            rt.sizeDelta = size;
            return rt;
        }

        void Update()
        {
            if (director == null || director.Flow == null || line == null) return;
            bool show = Read(director.Flow, out var mode, out int seconds, out int a, out int b, out float fill);
            group.alpha = Mathf.MoveTowards(group.alpha, show ? 1f : 0f, Time.unscaledDeltaTime * FadeSpeed);
            if (!show) return;

            bool urgent = mode != Mode.Fight && seconds <= WarnSeconds;
            // the next flare, only where flares are fired on a schedule (scouts, main assault)
            int flare = -1;
            var section = director.Flow.Section;
            if (section == FlowSection.Scout || section == FlowSection.Assault)
            {
                float flareIn = FlareClock.SecondsToNext(flares);
                if (!float.IsInfinity(flareIn)) flare = Mathf.Max(0, Mathf.CeilToInt(flareIn));
            }
            if (mode != shownMode || seconds != shownSeconds || a != shownA || b != shownB || flare != shownFlare)
            {
                shownMode = mode; shownSeconds = seconds; shownA = a; shownB = b; shownFlare = flare;
                string main = Format(mode, seconds, a, b);
                line.text = flare >= 0 ? main + " · " + Fill(text.holdFlare, Clock(flare)) : main;
            }
            if (section != shownWhy)
            {
                shownWhy = section;
                why.text = Why(section);
            }
            if (urgent != shownUrgent || shownFill < 0f)
            {
                shownUrgent = urgent;
                line.color = urgent ? UiStyle.Warning : UiStyle.Text;
                barFill.color = urgent ? UiStyle.Warning : UiStyle.Accent;
            }
            if (Mathf.Abs(fill - shownFill) > 0.002f)
            {
                shownFill = fill;
                fillRect.sizeDelta = new Vector2(BarWidth * fill, BarHeight);
            }
        }

        // What ends the current section, from the same values the flow and the enemy plan use. false = nothing to show.
        bool Read(DemoFlow flow, out Mode mode, out int seconds, out int a, out int b, out float fill)
        {
            mode = Mode.None; seconds = 0; a = 0; b = 0; fill = 0f;
            if (!flow.IsRunning) return false;
            double left = flow.TimeToNextBoundary;
            if (double.IsInfinity(left)) return false;
            var config = director.Config;
            switch (flow.Section)
            {
                case FlowSection.Scout:
                    // the scouts are down: the big barrage and the breather follow, with no new words on screen (BALANCE 2-7)
                    if (enemies == null || enemies.ScoutsLeft == 0) return false;
                    mode = Mode.Scout;
                    seconds = Seconds(left);
                    fill = Share(left, flow.ScoutCap);
                    return true;
                case FlowSection.Assault:
                case FlowSection.WestAssault:
                {
                    // the west wave is down and Choi Man-su's scene is playing out: nothing more to hold
                    if (enemies == null || !enemies.AssaultUnderway) return false;
                    bool west = flow.Section == FlowSection.WestAssault;
                    // 2026-11-28 final review: the bar shrank by one man each kill - a kill counter in all but digits (core rule 6).
                    // It now shows the time left to the section's real cap, as the line's own clock does.
                    fill = Share(left, west ? flow.WestAssaultCap : flow.AssaultCap);
                    a = west ? -1 : enemies.AssaultWave;
                    b = west ? 0 : enemies.AssaultWaves;
                    float next = west ? -1f : enemies.NextWaveIn;
                    if (next > 0f)
                    {
                        mode = Mode.NextWave;
                        seconds = Mathf.Max(0, Mathf.CeilToInt(next));
                    }
                    else
                    {
                        mode = Mode.Fight;
                        seconds = Seconds(left);
                    }
                    return true;
                }
                case FlowSection.Regroup:
                    mode = Mode.Regroup;
                    seconds = Seconds(left);
                    fill = Share(left, flow.RegroupCap);
                    return true;
                case FlowSection.Tank:
                    if (tank == null || tank.IsStopped) return false;
                    mode = Mode.Tank;
                    seconds = Seconds(left);
                    a = tank.SideHits;
                    b = flow.TankHitsToStop;
                    fill = Share(left, flow.TankAttemptLimit);
                    return true;
                default:
                    return false;
            }
        }

        static int Seconds(double left) => Math.Max(0, (int)Math.Ceiling(left));
        static float Share(double left, double span) => span > 0d ? Mathf.Clamp01((float)(left / span)) : 0f;
        public static string Clock(int seconds) => $"{seconds / 60}:{seconds % 60:00}";

        string Format(Mode mode, int seconds, int a, int b)
        {
            string clock = Clock(seconds);
            switch (mode)
            {
                case Mode.Scout: return Fill(text.holdScout, clock);
                case Mode.Regroup: return Fill(text.holdRegroup, clock);
                case Mode.Tank: return Fill(text.holdTank, a, b, clock);
                case Mode.Fight: return Fill(text.holdFight, Name(a, b), clock);
                case Mode.NextWave: return Fill(text.holdNextWave, Name(a, b), clock);
                default: return "";
            }
        }

        // why the section has to be held (who comes, what is lost); empty where there is nothing to add
        string Why(FlowSection section)
        {
            switch (section)
            {
                case FlowSection.Scout: return text.holdWhyScout ?? "";
                case FlowSection.Assault: return text.holdWhyAssault ?? "";
                case FlowSection.Regroup: return text.holdWhyRegroup ?? "";
                case FlowSection.WestAssault: return text.holdWhyWest ?? "";
                case FlowSection.Tank: return text.holdWhyTank ?? "";
                default: return "";
            }
        }

        string Name(int wave, int waves)
        {
            if (wave < 0) return text.holdWestName;
            return waves > 1 ? Fill(text.holdMainWaves, wave, waves) : text.holdMainName;
        }

        // a wording edited in the asset with a broken {n} must not take the HUD down
        static string Fill(string pattern, params object[] args)
        {
            if (string.IsNullOrEmpty(pattern)) return "";
            try { return string.Format(pattern, args); }
            catch (FormatException) { return pattern; }
        }
    }

    // 2026-11-29 (사용자 지시 "조명탄 터지는 시간도 알려주고"): 다음 조명탄까지 남은 게임 시간(초). FlareDirector 가 실제로 쓰는
    // 발사 예정 시각(FlareDirector.NextLaunchAt, Time.time 기준)을 그대로 읽는다 — 다른 일정을 따로 계산하지 않는다(거짓 숫자 금지).
    // 2026-11-29 (사용자 지시 "매 프레임 박싱 할당 제거"): 리플렉션 대신 공개 읽기 속성을 쓴다. 예정이 없으면 무한대.
    public static class FlareClock
    {
        public static bool Available => true;

        public static float SecondsToNext(FlareDirector flares) => SecondsToNext(flares, Time.time);

        public static float SecondsToNext(FlareDirector flares, float now)
        {
            if (flares == null) return float.PositiveInfinity;
            float at = flares.NextLaunchAt;
            if (float.IsInfinity(at) || float.IsNaN(at)) return float.PositiveInfinity;
            return Mathf.Max(0f, at - now);
        }
    }
}
