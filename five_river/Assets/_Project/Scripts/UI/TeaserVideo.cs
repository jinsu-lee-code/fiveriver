using System;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.Video;

namespace FiveRivers.UI
{
    // 2026-11-30 (사용자 지시 "처음에 서사를 설명할수있는 티져 느낌의 영상을 하나 만들고", "참호전을 하게되는 이유를 앞서 설명해주는
    // 걸로"): 시작 화면에서 Enter → 티저(약 80초, StreamingAssets/Teaser/teaser.mp4) → 날짜 카드(IntroCard) → 회차 시작.
    // 실행 한 번에 처음 한 번만 보인다(재시작 · 처음으로 때는 바로 날짜 카드). Enter · Space · Esc · 클릭으로 건너뛴다.
    // 대본 · 자막 근거: Docs/티저_대본_20261130.md. 영상이 없으면 아무것도 하지 않는다.
    public sealed class TeaserVideo : MonoBehaviour
    {
        public static bool PlayedThisLaunch;
        public static float SkipAfter = 0.6f, FadeOut = 0.5f;
        public bool Playing { get; private set; }

        static string VideoPath => Path.Combine(Application.streamingAssetsPath, "Teaser", "teaser.mp4");

        VideoPlayer video;
        AudioSource sound;
        RawImage screen;
        CanvasGroup group;
        RenderTexture target;
        Action done;
        float startedAt, endingAt = -1f;
        bool pausedListener;

        public static TeaserVideo Create()
        {
            if (!File.Exists(VideoPath)) return null;
            var go = new GameObject("TeaserVideo");
            DontDestroyOnLoad(go);
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 900;
            go.AddComponent<CanvasScaler>().uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            var t = go.AddComponent<TeaserVideo>();
            t.group = go.AddComponent<CanvasGroup>();
            t.group.alpha = 0f;
            t.group.blocksRaycasts = false;
            var bg = new GameObject("Black", typeof(RectTransform), typeof(Image));
            bg.transform.SetParent(go.transform, false);
            Stretch(bg.GetComponent<RectTransform>());
            bg.GetComponent<Image>().color = Color.black;
            var img = new GameObject("Screen", typeof(RectTransform), typeof(RawImage));
            img.transform.SetParent(go.transform, false);
            var rt = img.GetComponent<RectTransform>();
            Stretch(rt);
            var fit = img.AddComponent<AspectRatioFitter>();
            fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            fit.aspectRatio = 16f / 9f;
            t.screen = img.GetComponent<RawImage>();
            t.screen.color = Color.black;
            go.SetActive(false);
            return t;
        }

        static void Stretch(RectTransform r)
        {
            r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = Vector2.zero; r.offsetMax = Vector2.zero;
        }

        public void Play(Action onDone)
        {
            PlayedThisLaunch = true;
            done = onDone;
            gameObject.SetActive(true);
            target = new RenderTexture(1920, 1080, 0) { name = "TeaserRT" };
            screen.texture = target;
            sound = gameObject.AddComponent<AudioSource>();
            sound.playOnAwake = false;
            sound.spatialBlend = 0f;
            sound.ignoreListenerPause = true; // 다른 소리는 멈추고 티저 소리만 (전체 음량 설정은 그대로 따른다)
            video = gameObject.AddComponent<VideoPlayer>();
            video.playOnAwake = false;
            video.source = VideoSource.Url;
            video.url = VideoPath;
            video.renderMode = VideoRenderMode.RenderTexture;
            video.targetTexture = target;
            video.audioOutputMode = VideoAudioOutputMode.AudioSource;
            video.EnableAudioTrack(0, true);
            video.SetTargetAudioSource(0, sound);
            video.isLooping = false;
            video.loopPointReached += _ => Finish();
            video.errorReceived += (_, msg) => { Debug.LogWarning("Teaser video: " + msg); Finish(); };
            video.prepareCompleted += v => { screen.color = Color.white; v.Play(); };
            video.Prepare();
            AudioListener.pause = true;
            pausedListener = true;
            Playing = true;
            startedAt = Time.unscaledTime;
            group.alpha = 1f;
        }

        void Update()
        {
            if (!Playing) return;
            if (endingAt >= 0f)
            {
                group.alpha = Mathf.Clamp01(1f - (Time.unscaledTime - endingAt) / FadeOut);
                if (group.alpha <= 0f) Close();
                return;
            }
            if (Time.unscaledTime - startedAt < SkipAfter) return;
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            bool skip = (kb != null && (kb.enterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame || kb.escapeKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame))
                        || (mouse != null && mouse.leftButton.wasPressedThisFrame);
            if (skip) Finish();
        }

        void Finish()
        {
            if (!Playing || endingAt >= 0f) return;
            endingAt = Time.unscaledTime;
            if (video != null) video.Stop();
        }

        void Close()
        {
            Playing = false;
            if (pausedListener) { AudioListener.pause = false; pausedListener = false; }
            if (target != null) { target.Release(); target = null; }
            var callback = done;
            done = null;
            Destroy(gameObject);
            callback?.Invoke();
        }

        void OnDestroy()
        {
            if (pausedListener) AudioListener.pause = false;
        }
    }
}
