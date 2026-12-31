using System.Collections;
using S.Infrastructure.Flow;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.Video;

namespace S.UI
{
    internal sealed class StartupVideo : MonoBehaviour
    {
        const float Timeout = 5f;
        const float FadeDuration = .35f;

        EventSystem events;
        bool navigation, cursorVisible, audioPaused, finished;
        VideoPlayer player;
        CanvasGroup overlay;
        RawImage picture;

        // AfterSceneLoad runs once at startup, not on later trips back to the menu.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void OnStartup()
        {
            if (!Application.isBatchMode) Show();
        }

        internal static void Show()
        {
            if (SceneManager.GetActiveScene().name != SceneFlowService.StartMenuName) return;
            new GameObject("Startup video", typeof(RectTransform), typeof(StartupVideo));
        }

        void Awake()
        {
            events = EventSystem.current;
            if (events)
            {
                navigation = events.sendNavigationEvents;
                events.sendNavigationEvents = false;
            }
            cursorVisible = Cursor.visible;
            Cursor.visible = false;
            audioPaused = AudioListener.pause;
            AudioListener.pause = true;

            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = short.MaxValue;
            gameObject.AddComponent<GraphicRaycaster>();
            overlay = gameObject.AddComponent<CanvasGroup>();

            var black = new GameObject("Letterbox", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            black.rectTransform.SetParent(transform, false);
            black.rectTransform.anchorMin = Vector2.zero;
            black.rectTransform.anchorMax = Vector2.one;
            black.rectTransform.offsetMin = black.rectTransform.offsetMax = Vector2.zero;
            black.color = Color.black;

            picture = new GameObject("Skyx", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            picture.rectTransform.SetParent(transform, false);
            picture.enabled = false;
            picture.raycastTarget = false;

            player = gameObject.AddComponent<VideoPlayer>();
            player.playOnAwake = false;
            player.isLooping = false;
            player.renderMode = VideoRenderMode.APIOnly;
            player.audioOutputMode = VideoAudioOutputMode.None;
            player.timeUpdateMode = VideoTimeUpdateMode.UnscaledGameTime;
            player.source = VideoSource.Url;
            player.url = Application.streamingAssetsPath + "/Skyx_Black_v8.mp4";
            player.loopPointReached += End;
            player.errorReceived += Failed;
        }

        IEnumerator Start()
        {
            player.Play();
            long frame = -1;
            float stalled = 0f;
            while (!finished)
            {
                if (player.frame != frame)
                {
                    frame = player.frame;
                    stalled = 0f;
                    if (!picture.enabled && player.texture)
                    {
                        picture.texture = player.texture;
                        var fit = picture.gameObject.AddComponent<AspectRatioFitter>();
                        fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
                        fit.aspectRatio = (float)player.width / player.height;
                        picture.enabled = true;
                    }
                }
                stalled += Time.unscaledDeltaTime;
                if (stalled > Timeout)
                {
                    Debug.LogWarning("Startup video stalled. Continuing to menu.");
                    break;
                }
                yield return null;
            }

            // Keep the menu shielded from input throughout the fade.
            while (overlay.alpha > 0f)
            {
                overlay.alpha = Mathf.MoveTowards(overlay.alpha, 0f, Time.unscaledDeltaTime / FadeDuration);
                yield return null;
            }
            Destroy(gameObject);
        }

        void End(VideoPlayer source) => finished = true;

        void Failed(VideoPlayer source, string message)
        {
            Debug.LogWarning("Startup video unavailable: " + message);
            finished = true;
        }

        void OnDestroy()
        {
            if (events) events.sendNavigationEvents = navigation;
            Cursor.visible = cursorVisible;
            AudioListener.pause = audioPaused;
            if (!player) return;
            player.loopPointReached -= End;
            player.errorReceived -= Failed;
            player.Stop();
        }
    }
}
