using S.Player;
using S.World;
using UnityEngine;
using UnityEngine.UI;

namespace S.UI
{
    [RequireComponent(typeof(LandscapeWalkTest))]
    public sealed class StartRoomKeyPrompt : MonoBehaviour
    {
        [SerializeField] Font font;
        [SerializeField] Sprite keycap;
        LandscapeWalkTest walker;
        StartRoomCrystalOrb orb;
        StartRoomPortal portal;
        Canvas canvas;
        CanvasGroup appearance;

        void Start()
        {
            walker = GetComponent<LandscapeWalkTest>();
            orb = FindAnyObjectByType<StartRoomCrystalOrb>();
            portal = FindAnyObjectByType<StartRoomPortal>();

            var overlay = new GameObject("Room interaction prompt", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            overlay.transform.SetParent(transform, false);
            canvas = overlay.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 40;
            canvas.enabled = false;
            var scaler = overlay.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = .5f;

            var key = new GameObject("Keycap", typeof(RectTransform), typeof(Image));
            var rect = (RectTransform)key.transform;
            rect.SetParent(overlay.transform, false);
            rect.anchorMin = rect.anchorMax = new Vector2(.5f, .38f);
            rect.sizeDelta = new Vector2(62, 62);
            var background = key.GetComponent<Image>();
            background.sprite = keycap;
            background.preserveAspect = true;
            background.raycastTarget = false;
            appearance = key.AddComponent<CanvasGroup>();
            appearance.alpha = 0f;

            var label = new GameObject("F", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            label.rectTransform.SetParent(rect, false);
            label.rectTransform.anchorMin = Vector2.zero;
            label.rectTransform.anchorMax = Vector2.one;
            label.rectTransform.offsetMin = label.rectTransform.offsetMax = Vector2.zero;
            label.font = font;
            label.fontSize = 32;
            label.alignment = TextAnchor.MiddleCenter;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            label.alignByGeometry = true;
            label.rectTransform.anchoredPosition = new Vector2(0f, 2f);
            label.color = new Color32(83, 45, 64, 255);
            label.text = "F";
            label.raycastTarget = false;
        }

        void LateUpdate()
        {
            bool nearOrb = walker.isActiveAndEnabled && orb && orb.isActiveAndEnabled && orb.CanInteract(out _);
            bool nearPortal = walker.isActiveAndEnabled && portal && portal.isActiveAndEnabled && portal.CanInteract();
            bool available = nearOrb || nearPortal;
            if (!canvas.enabled) appearance.alpha = 0f;
            canvas.enabled = available;
            if (available) appearance.alpha = Mathf.MoveTowards(appearance.alpha, 1f, Time.unscaledDeltaTime / .14f);
            if (!canvas.enabled || !Input.GetKeyDown(KeyCode.F)) return;
            bool used = nearOrb ? orb.TryInteract() : portal.TryInteract();
            if (used) canvas.enabled = false;
            else if (nearPortal && !string.IsNullOrEmpty(portal.LoadError))
            {
                var notice = appearance.GetComponentInChildren<Text>();
                notice.text = portal.LoadError;
                notice.color = Color.white;
                if (!notice.GetComponent<Shadow>()) notice.gameObject.AddComponent<Shadow>();
                notice.rectTransform.anchoredPosition = Vector2.down * 72f;
            }
        }

        void OnDisable()
        {
            if (canvas) canvas.enabled = false;
        }
    }
}
