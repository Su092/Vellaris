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
        [SerializeField] Sprite dialogueCard;
        [SerializeField] Vector3[] guestPositions;
        StartRoomCharacters characters;
        Text talkHint, confirmation, keyName;
        KeyCode shownKey;
        PlayerRoster.Character current;
        float confirmedUntil;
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
            characters = new StartRoomCharacters(walker, guestPositions, font, dialogueCard);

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
            keyName = label;
            UpdateKey();
            label.raycastTarget = false;

            talkHint = new ProgressionPanel(font).Label(rect, "", 0, -60, 510, 56, 32, Color.white);
            var outline = talkHint.gameObject.AddComponent<Outline>();
            outline.effectColor = ProgressionPanel.Ink;
            outline.effectDistance = new Vector2(2f, -2f);

            current = characters.Current;
            confirmation = Instantiate(talkHint, overlay.transform, false);
            confirmation.rectTransform.anchorMin = confirmation.rectTransform.anchorMax = new Vector2(.5f, .88f);
            confirmation.rectTransform.anchoredPosition = Vector2.zero;
        }

        void UpdateKey()
        {
            shownKey = GameSettings.Key(GameAction.Interact);
            keyName.text = GameSettings.Caption(shownKey);
            keyName.fontSize = Mathf.Clamp(54 / keyName.text.Length, 10, 32);
        }

        void LateUpdate()
        {
            if (shownKey != GameSettings.Key(GameAction.Interact)) UpdateKey();
            bool talking = characters.Talking;
            var guest = characters.Update();
            if (talking) return;
            bool nearOrb = walker.isActiveAndEnabled && orb && orb.isActiveAndEnabled && orb.CanInteract(out _);
            bool nearPortal = walker.isActiveAndEnabled && portal && portal.isActiveAndEnabled && portal.CanInteract();
            bool available = guest != null || nearOrb || nearPortal;
            talkHint.text = guest?.Hint ?? "";
            if (current != characters.Current)
            {
                current = characters.Current;
                confirmation.text = "已切换为" + current.displayName;
                confirmedUntil = Time.unscaledTime + 1.6f;
            }
            float remaining = confirmedUntil - Time.unscaledTime;
            confirmation.enabled = walker.isActiveAndEnabled && remaining > 0f;
            if (confirmation.enabled) confirmation.canvasRenderer.SetAlpha(Mathf.Clamp01(remaining / .35f));
            if (!canvas.enabled || !available) appearance.alpha = 0f;
            canvas.enabled = !GameSettings.Current.immersive && (available || confirmation.enabled);
            if (!available) return;
            appearance.alpha = Mathf.MoveTowards(appearance.alpha, 1f, Time.unscaledDeltaTime / .14f);
            if (!GameSettings.Down(GameAction.Interact)) return;
            if (guest != null)
            {
                canvas.enabled = false;
                characters.Open(guest);
                return;
            }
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
            characters?.Close();
            if (canvas) canvas.enabled = false;
        }
    }
}
