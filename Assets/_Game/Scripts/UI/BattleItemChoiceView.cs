using System;
using System.Collections.Generic;
using S.Core;
using UnityEngine;
using UnityEngine.UI;

namespace S.Battle.UI
{
    public enum PartScope { Self, RightOne, LeftOne, RightTwo, BothSides, WholeGun }

    public sealed class BattleItemChoiceView : MonoBehaviour, IPartVisualProvider
    {
        [Serializable]
        public sealed class CardSlot
        {
            public GameObject root;
            public Button button;
            public Image cardBase;
            public Image[] rarityMarks;
            public Image iconFrame;
            public Image iconImage;
            public Text levelText;
            public Text nameText;
            public Image[] scopeDots;
            public Text tagText;
            public Text descText;
            [NonSerialized] internal int descriptionSize;
        }

        [Serializable]
        public struct PartIconBinding
        {
            public Part part;
            public Sprite icon;
        }

        public static readonly Color32 CardBaseColor = PartVisualLibrary.CardBaseColor;
        public static readonly Color32 PlumInk = PartVisualLibrary.PlumInk;
        public static readonly Color32 RoseInk = PartVisualLibrary.RoseInk;
        public static readonly Color32 IvoryInk = PartVisualLibrary.IvoryInk;
        public static readonly Color32 DotActiveColor = PartVisualLibrary.DotActiveColor;

        [SerializeField] CardSlot[] cards;
        [SerializeField] Sprite[] rarityFrames;
        [SerializeField] Sprite starMark, ammoMark, weaponMark;
        [SerializeField] Text bagFullText;
        [SerializeField] Button skipButton;
        [SerializeField] PartIconBinding[] iconBindings;

        [Header("Card Motion")]
        [SerializeField, Min(0.1f)] float enterDuration = 0.7f;
        [SerializeField, Min(0f)] float enterStagger = 0.09f;
        [SerializeField, Min(0f)] float floatHeight = 7f;
        [SerializeField, Min(0.1f)] float floatPeriod = 3.6f;
        [SerializeField, Min(0.1f)] float selectDuration = 0.68f;
        [SerializeField, Min(0.1f)] float exitDuration = 0.55f;

        enum MotionPhase { Hidden, Entering, Floating, Choosing, Complete }

        sealed class CardMotion
        {
            public RectTransform Rect;
            public CanvasGroup Group;
            public Vector3 Position, Scale;
            public Quaternion Rotation;
            public float Alpha;
            public bool BlocksRaycasts;
            public Vector3 FromPosition, FromScale;
            public Quaternion FromRotation;
            public float FromAlpha;
        }

        readonly Dictionary<string, Sprite> iconMap = new Dictionary<string, Sprite>(StringComparer.Ordinal);
        bool mapBuilt;
        bool awakeCompleted;
        Action<int> onChoose;
        Part[] shownOffers;
        bool shownRoom;
        CardMotion[] motions;
        MotionPhase phase;
        float motionTime;
        int selectedIndex = -1;
        int visibleCount;

        const float ExitDelay = 0.12f;
        const float ExitStagger = 0.045f;

        public bool Showing => gameObject.activeSelf;

        Canvas parentCanvas;
        Button closeButton;
        Text closeCaption;
        Button briefButton, detailButton;
        static bool detailed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetDescriptionMode() => detailed = false;

        Button ModeButton(string id, string label, int x, bool value)
        {
            // The chest is a clone of the level-up panel and may already have the two nodes.
            Transform copy = transform.Find(id);
            if (copy)
            {
                var existing = copy.GetComponent<Button>();
                existing.onClick = new Button.ButtonClickedEvent();
                existing.onClick.AddListener(() => ShowDetails(value));
                return existing;
            }
            var panel = new S.UI.ProgressionPanel(bagFullText.font);
            var button = panel.ActionButton(transform, id, x, -60, 112, 54, PlumInk, () => ShowDetails(value));
            var rect = (RectTransform)button.transform;
            rect.anchorMin = rect.anchorMax = Vector2.one;
            rect.anchoredPosition = new Vector2(x, -60f);
            var caption = panel.Label(rect, label, 0f, 0f, 192f, 96f, 52, IvoryInk);
            caption.rectTransform.localScale = Vector3.one * .5f;
            var shadow = button.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color32(54, 24, 47, 140);
            shadow.effectDistance = new Vector2(0, -3);
            return button;
        }

        void ShowDetails(bool value)
        {
            bool changed = detailed != value;
            detailed = value;
            void Paint(Button button, bool active)
            {
                button.targetGraphic.color = active ? (Color)PlumInk : S.UI.ProgressionPanel.Card;
                button.GetComponentInChildren<Text>(true).color = active ? (Color)IvoryInk : PlumInk;
            }
            Paint(briefButton, !value);
            Paint(detailButton, value);
            if (!changed) return;
            var offers = chestSession ? chestSession.Offers : shownOffers;
            if (offers == null) return;
            // Do not rebind buttons, restart entrance motion, or touch a weapon card.
            for (int i = 0; i < offers.Length && i < cards.Length; i++)
                if (cards[i]?.root && cards[i].root.activeSelf)
                    PartCardBinder.SetDescription(cards[i], offers[i], value);
        }

        void Awake()
        {
            awakeCompleted = true;
            parentCanvas = GetComponentInParent<Canvas>();
            EnsureIconMap();
            briefButton = ModeButton("BriefDescription", "简略", -455, false);
            detailButton = ModeButton("DetailedDescription", "详细", -335, true);
            if (cards != null)
            {
                for (int i = 0; i < cards.Length; i++)
                {
                    int idx = i;
                    if (cards[i]?.button)
                        cards[i].button.onClick.AddListener(() => BeginChoice(idx));
                }
            }
            if (skipButton)
                skipButton.onClick.AddListener(() => BeginChoice(-1));

            // A chest can be cloned from an already initialized level-up view.
            var existing = transform.Find("CloseButton");
            if (existing)
            {
                closeButton = existing.GetComponent<Button>();
                closeButton.onClick.AddListener(CloseReward);
                closeCaption = existing.GetComponentInChildren<Text>(true);
            }
            else
            {
                closeButton = S.UI.ProgressionPanel.CloseButton(transform, CloseReward);
                closeCaption = new S.UI.ProgressionPanel(bagFullText.font).Label(closeButton.transform,
                    "", -128, 0, 160, 48, 28, IvoryInk, TextAnchor.MiddleRight);
                closeCaption.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(1, -2);
            }
        }

        void CloseReward()
        {
            if (chestSession && chestSession.Reward == RewardSource.MapBoss)
                GetComponentInParent<EliteChestView>().CollapseBossReward(chestSession);
            else
                BeginChoice(-1);
        }

#if UNITY_EDITOR
        void OnValidate() => mapBuilt = false;
#endif

        void EnsureIconMap()
        {
            if (mapBuilt) return;
            mapBuilt = true;
            iconMap.Clear();
            if (iconBindings == null) return;
            for (int i = 0; i < iconBindings.Length; i++)
            {
                if (iconBindings[i].icon)
                    iconMap[iconBindings[i].icon.name] = iconBindings[i].icon;
            }
        }

        internal CardSlot CloneCard(Transform parent)
        {
            var source = cards[0];
            if (!source.root.TryGetComponent(out ChoiceCardUnit unit))
                unit = source.root.AddComponent<ChoiceCardUnit>();
            unit.slot = source;
            var copy = Instantiate(unit, parent, false).slot;
            copy.root.SetActive(true);
            if (copy.root.TryGetComponent(out CanvasGroup group))
            {
                group.alpha = 1f;
                group.blocksRaycasts = true;
            }
            return copy;
        }

        BattleSession chestSession;
        Button confirmChest;
        Text confirmCaption;
        Material cardMaterial, selectedCardMaterial;

        void OnDestroy()
        {
            if (selectedCardMaterial) Destroy(selectedCardMaterial);
        }

        internal void ShowChest(BattleSession session)
        {
            chestSession = session;
            if (!confirmChest)
            {
                int oldCount = cards.Length;
                Array.Resize(ref cards, session.ChestSelected.Length);
                for (int i = oldCount; i < cards.Length; i++)
                {
                    cards[i] = CloneCard(transform);
                    cards[i].root.name = $"Card_{i}";
                    if (awakeCompleted && cards[i].button)
                    {
                        int idx = i;
                        cards[i].button.onClick = new Button.ButtonClickedEvent();
                        cards[i].button.onClick.AddListener(() => BeginChoice(idx));
                    }
                }
                var backdrop = transform.Find("Backdrop").GetComponent<Image>();
                backdrop.color = Color.clear;
                var confirm = Instantiate(skipButton, skipButton.transform.parent, false);
                confirm.name = "ConfirmChest";
                confirmChest = confirm;
                confirmCaption = confirm.GetComponentInChildren<Text>(true);
                var confirmRect = (RectTransform)confirm.transform;
                confirmRect.sizeDelta = new Vector2(290f, confirmRect.sizeDelta.y);
                confirmCaption.rectTransform.sizeDelta = new Vector2(550f, confirmCaption.rectTransform.sizeDelta.y);
                var skipRect = (RectTransform)skipButton.transform;
                confirmRect.anchoredPosition = new Vector2(113f, skipRect.anchoredPosition.y);
                skipRect.anchoredPosition = new Vector2(-153f, skipRect.anchoredPosition.y);

                var face = cards[0].cardBase;
                cardMaterial = face.material;
                selectedCardMaterial = new Material(cardMaterial);
                selectedCardMaterial.EnableKeyword("CHEST_CARD_EDGE");
                var sprite = face.sprite;
                selectedCardMaterial.SetVector("_CardUV", UnityEngine.Sprites.DataUtility.GetOuterUV(sprite));
                const float edgePixels = 12f;
                selectedCardMaterial.SetVector("_CardInset", new Vector4(edgePixels / sprite.texture.width,
                    edgePixels / sprite.texture.height, 0f, 0f));
            }

            if (session.Reward == RewardSource.MapBoss)
            {
                skipButton.gameObject.SetActive(false);
                var rectConfirm = (RectTransform)confirmChest.transform;
                rectConfirm.anchoredPosition = new Vector2(0, rectConfirm.anchoredPosition.y);
            }
            confirmChest.onClick = new Button.ButtonClickedEvent();
            confirmChest.onClick.AddListener(session.ConfirmChest);
            transform.Find("Title").GetComponent<Text>().text = session.Reward == RewardSource.MapBoss ? "首领奖励 · 五选二" : session.ChestQuota == 2
                ? "选择两项奖励" : "背包空间有限，选择一项奖励";

            for (int i = 0; i < cards.Length; i++)
            {
                var card = cards[i];
                card.root.SetActive(true);
                var rect = (RectTransform)card.root.transform;
                rect.localScale = Vector3.one;
                rect.localRotation = Quaternion.identity;
                rect.anchoredPosition = new Vector2((i - 2) * 366f, 54f);
                if (i < session.Offers.Length)
                {
                    BindCard(card, session.Offers[i], true);
                }
                else
                {
                    EliteChestView.BindWeapon(card, session.ChestGun, "武器");
                    var mark = card.rarityMarks[0];
                    mark.sprite = weaponMark;
                    mark.material = null;
                    mark.color = Color.white;
                    mark.rectTransform.anchoredPosition = Vector2.zero;
                    mark.rectTransform.sizeDelta = new Vector2(46f, 25f);
                    mark.gameObject.SetActive(true);
                }
                var colors = card.button.colors;
                colors.disabledColor = colors.normalColor;
                card.button.colors = colors;
            }
            visibleCount = cards.Length;
            shownRoom = true;
            gameObject.SetActive(true);
            EnsureMotions();
            RefreshChestSelection();
            BeginEntrance();
        }

        void RefreshChestSelection()
        {
            for (int i = 0; i < cards.Length; i++)
            {
                bool selected = chestSession.ChestSelected[i];
                cards[i].cardBase.material = selected ? selectedCardMaterial : cardMaterial;
                cards[i].button.interactable = chestSession.CanSelectChest(i);
            }
            confirmCaption.text = $"确定奖励  {chestSession.ChestPicks}/{chestSession.ChestQuota}";
            bool ready = chestSession.ChestPicks == chestSession.ChestQuota;
            confirmChest.interactable = ready;
            confirmChest.targetGraphic.color = ready ? (Color)PlumInk : IvoryInk;
            confirmCaption.color = ready ? IvoryInk : PlumInk;
            bool noRoom = chestSession.ChestPicks == 0 && !Array.Exists(cards, card => card.button.interactable);
            bagFullText.gameObject.SetActive(noRoom);
            if (noRoom) bagFullText.text = "背包空间不足";
        }

        public Sprite IconFor(Part part)
        {
            EnsureIconMap();
            string key = S.Core.Balance.GameDataCatalog.Current.GetPart(part).IconKey;
            return iconMap.TryGetValue(key, out var icon) ? icon : null;
        }

        public Sprite FrameFor(Part part) => rarityFrames[(int)GetInfo(part).Rarity];

        public void Show(Part[] offers, bool hasBagRoom, Action<int> choose)
        {
            bool newOffers = phase == MotionPhase.Hidden || !ReferenceEquals(shownOffers, offers);
            if (!gameObject.activeSelf)
                gameObject.SetActive(true);
            onChoose = choose;
            if (!newOffers && shownRoom == hasBagRoom)
                return;

            shownOffers = offers;
            shownRoom = hasBagRoom;
            EnsureIconMap();
            EnsureMotions();

            int offerCount = offers != null ? offers.Length : 0;
            visibleCount = cards != null ? Mathf.Min(cards.Length, offerCount) : 0;
            if (cards != null)
            {
                for (int i = 0; i < cards.Length; i++)
                {
                    var slot = cards[i];
                    if (slot == null || !slot.root) continue;
                    bool active = i < offerCount;
                    slot.root.SetActive(active);
                    if (!active) continue;
                    BindCard(slot, offers[i], hasBagRoom);
                }
            }

            if (bagFullText)
            {
                bagFullText.gameObject.SetActive(!hasBagRoom);
                if (!hasBagRoom) bagFullText.text = "背包已满（15/15）";
            }
            if (skipButton)
                skipButton.gameObject.SetActive(true);
            if (newOffers)
                BeginEntrance();
            else
                RefreshInput();
        }

        public void Hide()
        {
            if (gameObject.activeSelf)
                gameObject.SetActive(false);
            else if (phase != MotionPhase.Hidden)
                ResetMotion();
        }

        void OnDisable() => ResetMotion();

        void EnsureMotions()
        {
            if (motions != null && motions.Length == cards.Length || cards == null) return;
            Canvas.ForceUpdateCanvases();
            motions = new CardMotion[cards.Length];
            for (int i = 0; i < cards.Length; i++)
            {
                if (cards[i] == null || !cards[i].root) continue;
                var rect = cards[i].root.transform as RectTransform;
                if (!rect) continue;
                var group = rect.GetComponent<CanvasGroup>();
                if (!group) group = rect.gameObject.AddComponent<CanvasGroup>();
                motions[i] = new CardMotion
                {
                    Rect = rect,
                    Group = group,
                    Position = rect.anchoredPosition3D,
                    Scale = rect.localScale,
                    Rotation = rect.localRotation,
                    Alpha = group.alpha,
                    BlocksRaycasts = group.blocksRaycasts,
                };
            }
        }

        void ResetMotion()
        {
            phase = MotionPhase.Hidden;
            motionTime = 0f;
            selectedIndex = -1;
            shownOffers = null;
            onChoose = null;
            if (motions == null) return;
            for (int i = 0; i < motions.Length; i++)
            {
                var motion = motions[i];
                if (motion == null || !motion.Rect) continue;
                motion.Rect.anchoredPosition3D = motion.Position;
                motion.Rect.localScale = motion.Scale;
                motion.Rect.localRotation = motion.Rotation;
                motion.Group.alpha = motion.Alpha;
                motion.Group.blocksRaycasts = motion.BlocksRaycasts;
            }
        }

        void BeginEntrance()
        {
            var first = Array.Find(cards, card => card != null && card.button && card.root.activeSelf && card.button.interactable);
            ShowDetails(detailed);
            S.UI.MenuNavigation.Open(first?.button ?? skipButton);
            closeCaption.text = chestSession && chestSession.Reward == RewardSource.MapBoss ? "收起奖励" : "跳过奖励";
            phase = MotionPhase.Entering;
            motionTime = 0f;
            selectedIndex = -1;
            Canvas.ForceUpdateCanvases();
            RefreshInput();
            DrawEntranceAndFloat();
        }

        void RefreshInput()
        {
            if (motions != null)
            {
                for (int i = 0; i < motions.Length; i++)
                {
                    if (motions[i] == null) continue;
                    motions[i].Group.blocksRaycasts = motions[i].BlocksRaycasts
                        && phase == MotionPhase.Floating && shownRoom && i < visibleCount;
                }
            }
            bool canClose = phase == MotionPhase.Entering || phase == MotionPhase.Floating;
            if (skipButton) skipButton.interactable = canClose;
            closeButton.interactable = canClose;
            briefButton.interactable = detailButton.interactable = canClose;
        }

        void Update()
        {
            if (phase == MotionPhase.Hidden || phase == MotionPhase.Complete) return;
            motionTime += Time.unscaledDeltaTime;
            if (phase == MotionPhase.Choosing)
            {
                DrawChoice();
                float end = Mathf.Max(selectDuration,
                    ExitDelay + Mathf.Max(0, visibleCount - 1) * ExitStagger + exitDuration);
                if (motionTime < end) return;
                phase = MotionPhase.Complete;
                var callback = onChoose;
                onChoose = null;
                callback?.Invoke(selectedIndex);
                return;
            }

            DrawEntranceAndFloat();
            if (phase == MotionPhase.Entering
                && motionTime >= enterDuration + Mathf.Max(0, visibleCount - 1) * enterStagger)
            {
                phase = MotionPhase.Floating;
                RefreshInput();
            }
        }

        void DrawEntranceAndFloat()
        {
            if (motions == null) return;
            for (int i = 0; i < visibleCount; i++)
            {
                var motion = motions[i];
                if (motion == null) continue;
                float elapsed = motionTime - i * enterStagger;
                float t = Mathf.Clamp01(elapsed / Mathf.Max(0.1f, enterDuration));
                if (t < 1f)
                {
                    float eased = EaseOutBack(t);
                    motion.Rect.anchoredPosition3D = Vector3.LerpUnclamped(
                        OffscreenPosition(motion, 0f), motion.Position, eased);
                    motion.Rect.localScale = motion.Scale * Mathf.LerpUnclamped(0.24f, 1f, eased);
                    float tilt = (i - (visibleCount - 1) * 0.5f) * -9f;
                    motion.Rect.localRotation = motion.Rotation * Quaternion.Euler(0f, 0f, tilt * (1f - eased));
                    motion.Group.alpha = motion.Alpha * EaseOutCubic(Mathf.Clamp01(t / 0.3f));
                    continue;
                }

                float idleTime = elapsed - enterDuration;
                float blend = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(idleTime / 0.4f));
                float wave = idleTime * Mathf.PI * 2f / Mathf.Max(0.1f, floatPeriod) + i * 1.7f;
                float scaleFactor = parentCanvas ? Mathf.Max(0.01f, parentCanvas.scaleFactor) : 1f;
                float offset = Mathf.Round(Mathf.Sin(wave) * floatHeight * blend * scaleFactor) / scaleFactor;
                motion.Rect.anchoredPosition3D = motion.Position + Vector3.up * offset;
                motion.Rect.localScale = motion.Scale;
                motion.Rect.localRotation = motion.Rotation;
                motion.Group.alpha = motion.Alpha;
            }
        }

        void BeginChoice(int index)
        {
            if (chestSession)
            {
                if (phase != MotionPhase.Floating && !(index == -1 && phase == MotionPhase.Entering)) return;
                chestSession.Choose(index);
                if (index >= 0 && chestSession.Offers != null) RefreshChestSelection();
                return;
            }
            bool ready = phase == MotionPhase.Floating;
            bool skipDuringEntrance = index == -1 && phase == MotionPhase.Entering;
            if ((!ready && !skipDuringEntrance) || onChoose == null) return;
            if (index < -1 || index >= visibleCount || (index >= 0 && !shownRoom)) return;
            selectedIndex = index;
            phase = MotionPhase.Choosing;
            motionTime = 0f;
            if (motions != null)
            {
                for (int i = 0; i < motions.Length; i++)
                {
                    var motion = motions[i];
                    if (motion == null) continue;
                    motion.FromPosition = motion.Rect.anchoredPosition3D;
                    motion.FromScale = motion.Rect.localScale;
                    motion.FromRotation = motion.Rect.localRotation;
                    motion.FromAlpha = motion.Group.alpha;
                }
            }
            RefreshInput();
        }

        public float SelectionDuration => Mathf.Max(.1f, selectDuration);
        public ColorBlock CardButtonColors => cards[0].button.colors;
        public Material CardWash => cards[0].cardBase.material;

        internal static Vector3 SelectionStretch(float t, out float spring) =>
            UiPressAnimator.SelectionStretch(t, out spring);

        void DrawChoice()
        {
            if (motions == null) return;
            for (int i = 0; i < visibleCount; i++)
            {
                var motion = motions[i];
                if (motion == null) continue;
                if (i == selectedIndex)
                {
                    float t = Mathf.Clamp01(motionTime / SelectionDuration);
                    var stretch = UiPressAnimator.SelectionStretch(t, out float spring);
                    float settle = EaseOutCubic(t);
                    motion.Rect.anchoredPosition3D = Vector3.Lerp(motion.FromPosition, motion.Position, settle)
                        + Vector3.up * (spring * 22f);
                    motion.Rect.localScale = Vector3.Scale(
                        Vector3.Lerp(motion.FromScale, motion.Scale * 1.06f, settle),
                        stretch);
                    motion.Rect.localRotation = Quaternion.Slerp(motion.FromRotation, motion.Rotation, settle);
                    continue;
                }

                float exitT = Mathf.Clamp01((motionTime - ExitDelay - i * ExitStagger) / Mathf.Max(0.1f, exitDuration));
                float move = exitT * exitT * exitT;
                float turn = Mathf.SmoothStep(0f, 1f, exitT);
                float direction = i < (visibleCount - 1) * 0.5f ? -1f : 1f;
                motion.Rect.anchoredPosition3D = Vector3.Lerp(motion.FromPosition,
                    OffscreenPosition(motion, direction), move) + Vector3.up * (Mathf.Sin(exitT * Mathf.PI) * 34f);
                motion.Rect.localScale = motion.FromScale * Mathf.Lerp(1f, 0.08f, turn);
                motion.Rect.localRotation = motion.FromRotation * Quaternion.Euler(
                    0f, direction * 180f * turn, direction * 24f * turn);
                motion.Group.alpha = motion.FromAlpha * (1f - Mathf.SmoothStep(0f, 1f,
                    Mathf.Clamp01((exitT - 0.55f) / 0.45f)));
            }
        }

        static Vector3 OffscreenPosition(CardMotion motion, float direction)
        {
            var parent = (RectTransform)motion.Rect.parent;
            Vector3 anchorOffset = motion.Rect.localPosition - motion.Rect.anchoredPosition3D;
            return new Vector3(
                parent.rect.center.x + direction * (parent.rect.width * 0.55f + motion.Rect.rect.width) - anchorOffset.x,
                parent.rect.yMin - motion.Rect.rect.height * 0.6f - 64f - anchorOffset.y,
                motion.Position.z);
        }

        static float EaseOutCubic(float t)
        {
            float remaining = 1f - t;
            return 1f - remaining * remaining * remaining;
        }

        static float EaseOutBack(float t)
        {
            float shifted = t - 1f;
            return 1f + 1.85f * shifted * shifted * shifted + 0.85f * shifted * shifted;
        }

        internal void BindCard(CardSlot slot, Part part, bool interactable) =>
            PartCardBinder.Bind(slot, part, interactable, this, rarityFrames, ammoMark, starMark, detailed);

        public static int[] ScopePattern(PartScope scope) => PartVisualLibrary.ScopePattern(scope);
        public static Color FrameTint(PartRarity rarity) => PartVisualLibrary.FrameTint(rarity);
        public static Color RarityColor(PartRarity rarity) => PartVisualLibrary.RarityColor(rarity);
        // Retain the original public return type for external editor tools.
        public struct PartDisplayInfo
        {
            public PartRarity Rarity;
            public PartScope Scope;
            public string Tag, Description;

            public PartDisplayInfo(PartRarity rarity, PartScope scope, string tag, string description)
            {
                Rarity = rarity;
                Scope = scope;
                Tag = tag;
                Description = description;
            }
        }

        public static PartDisplayInfo GetInfo(Part part, int level = 1)
        {
            var data = PartVisualLibrary.GetInfo(part, level);
            return new PartDisplayInfo(data.Rarity, data.Scope, data.Tag, data.Description);
        }
    }
}
