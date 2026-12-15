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
        [SerializeField] Sprite aimSprite;
        [SerializeField] Material aimMaterial;
        [SerializeField] BattlePauseView pausePrefab;

        LandscapeWalkTest walker;
        Canvas overlay;
        Image aim;
        BattlePauseView pause;
        bool paused;
        float previousTimeScale;

        void Awake()
        {
            walker = GetComponent<LandscapeWalkTest>();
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

            aim = new GameObject("Reticle", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            aim.rectTransform.SetParent(root.transform, false);
            aim.rectTransform.sizeDelta = new Vector2(71f, 48f);
            aim.sprite = aimSprite;
            aim.material = aimMaterial;
            aim.color = new Color32(255, 245, 232, 255);
            aim.type = Image.Type.Sliced;
            aim.pixelsPerUnitMultiplier = 2.03636f;
            aim.raycastTarget = false;
            var shadow = aim.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color32(66, 39, 62, 225);
            shadow.effectDistance = new Vector2(1.3f, -1.5f);
        }

        void Start()
        {
            if (!EventSystem.current)
                new GameObject("Room menu input", typeof(EventSystem), typeof(StandaloneInputModule))
                    .transform.SetParent(transform, false);
        }

        void Update()
        {
            if (!Input.GetKeyDown(KeyCode.Escape)) return;
            if (paused) pause.Escape();
            else if (walker.isActiveAndEnabled) OpenPause();
        }

        void LateUpdate() => aim.enabled = walker.isActiveAndEnabled && !GameSettings.Current.immersive;

        internal void OpenPause()
        {
            if (paused || !walker.isActiveAndEnabled) return;
            if (!pause) pause = Instantiate(pausePrefab, overlay.transform, false);
            previousTimeScale = Time.timeScale;
            paused = true;
            walker.enabled = false;
            aim.enabled = false;
            Time.timeScale = 0f;
            pause.OpenRoom(Resume);
        }

        void Resume()
        {
            Time.timeScale = previousTimeScale;
            paused = false;
            walker.enabled = true;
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

        void OnEnable()
        {
            if (overlay) overlay.enabled = true;
        }
    }
}
