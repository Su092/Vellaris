using S.Battle.UI;
using S.Player;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace S.UI
{
    // Handle Escape before movement and before the settings page handles its own back navigation.
    [DefaultExecutionOrder(-200)]
    [RequireComponent(typeof(LandscapeWalkTest))]
    public sealed class StartRoomHud : MonoBehaviour
    {
        [SerializeField] BattlePauseView pausePrefab;

        LandscapeWalkTest walker;
        Canvas overlay;
        BattlePauseView pause;
        bool paused;
        float previousTimeScale;

        void Awake() => walker = GetComponent<LandscapeWalkTest>();

        void CreatePauseCanvas()
        {
            var root = new GameObject("Room HUD", typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster));
            root.transform.SetParent(transform, false);
            overlay = root.GetComponent<Canvas>();
            overlay.renderMode = RenderMode.ScreenSpaceOverlay;
            overlay.sortingOrder = 45;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        }

        void Start()
        {
            if (!EventSystem.current)
                new GameObject("Room menu input", typeof(EventSystem), typeof(StandaloneInputModule))
                    .transform.SetParent(transform, false);
        }

        void Update()
        {
            if (!SceneLoadingView.IsLoading && Input.GetKeyDown(KeyCode.Escape)) HandleEscape();
        }

        void HandleEscape()
        {
            if (walker.ActiveBattle && !walker.ActiveBattle.Playing) return;
            if (!paused && walker.ActiveBattle && walker.ActiveBattle.TryDismissRack())
            {
                LandscapeWalkTest.SetCursor(true);
                return;
            }
            if (paused) pause.Escape();
            else if (walker.isActiveAndEnabled) OpenPause();
        }

        internal void OpenPause()
        {
            if (paused || !walker.isActiveAndEnabled) return;
            if (!overlay) CreatePauseCanvas();
            overlay.enabled = true;
            if (!pause) pause = Instantiate(pausePrefab, overlay.transform, false);
            previousTimeScale = Time.timeScale;
            paused = true;
            if (walker.ActiveBattle) walker.ActiveBattle.Hud.gameObject.SetActive(false);
            walker.enabled = false;
            Time.timeScale = 0f;
            pause.OpenRoom(Resume);
        }

        void Resume()
        {
            Time.timeScale = previousTimeScale;
            paused = false;
            overlay.enabled = false;
            walker.enabled = true;
            if (walker.ActiveBattle) walker.ActiveBattle.Hud.gameObject.SetActive(true);
            LandscapeWalkTest.SetCursor(true);
        }

        void OnDisable()
        {
            if (paused)
            {
                pause.gameObject.SetActive(false);
                paused = false;
                Time.timeScale = previousTimeScale;
                walker.enabled = true;
                LandscapeWalkTest.SetCursor(gameObject.activeInHierarchy);
            }
            if (overlay) overlay.enabled = false;
        }

#if UNITY_EDITOR
        // A script reload can leave the old runtime Image alive without its sprite.
        void OnEnable()
        {
            var reticle = transform.Find("Room HUD/Reticle");
            if (!reticle) return;
            reticle.gameObject.SetActive(false);
            Destroy(reticle.gameObject);
        }
#endif
    }
}
