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
            public Image selectionGlow;
            public RectTransform droplet;
            public Image[] rarityMarks;
            public Image iconFrame;
            public Image iconImage;
            public Text levelText;
            public Text nameText;
            public Image[] scopeDots;
            public Text tagText;
            public Text descText;
            public Text weaponEffect;
            [NonSerialized] internal int descriptionSize;
        }

        [Serializable]
        public struct PartIconBinding
        {
            public Part part;
            public Sprite icon, crayonIcon;

            internal Sprite Current => PartVisualLibrary.CrayonIcons && crayonIcon ? crayonIcon :
                icon ? icon : crayonIcon;
        }

        public static readonly Color32 CardBaseColor = PartVisualLibrary.CardBaseColor;
        public static readonly Color32 PlumInk = PartVisualLibrary.PlumInk;
        public static readonly Color32 RoseInk = PartVisualLibrary.RoseInk;
        public static readonly Color32 IvoryInk = PartVisualLibrary.IvoryInk;
        public static readonly Color32 DotActiveColor = PartVisualLibrary.DotActiveColor;

        [SerializeField] CardSlot[] cards;
        [SerializeField] Sprite[] rarityFrames;
        [SerializeField] Sprite fallbackIcon;
        [SerializeField] Sprite starMark, ammoMark, weaponMark;
        [SerializeField] Text bagFullText;
        [SerializeField] Button skipButton;
        [SerializeField] PartIconBinding[] iconBindings;

        [Header("Card Motion")]
        [SerializeField, Min(0.1f)] float enterDuration = CardRevealMotion.Duration;
        [SerializeField, Min(0f)] float enterStagger = 0.09f;
        [SerializeField, Min(0f)] float floatHeight = CardRevealMotion.Height;
        [SerializeField, Min(0.1f)] float floatPeriod = CardRevealMotion.Period;
        [SerializeField, Min(0.1f)] float selectDuration = 0.68f;

        enum MotionPhase { Hidden, Entering, Floating, Choosing, Complete }

        sealed class CardMotion
        {
            public RectTransform Rect;
            public CanvasGroup Group;
            public Vector3 Position, Scale;
            public Quaternion Rotation;
            public float Alpha;
            public bool BlocksRaycasts;
            public Vector3 FromPosition;
        }

        readonly Dictionary<string, PartIconBinding> iconMap = new(StringComparer.Ordinal);
        bool mapBuilt;
        bool awakeCompleted;
        Action<int> onChoose, chooseLevel;
        Sfx sounds;
        int nextReveal;
        bool badgeLaunched;
        Part[] shownOffers;
        bool shownRoom;
        CardMotion[] motions;
        MotionPhase phase;
        float motionTime;
        int selectedIndex = -1;
        int visibleCount;

        CardPickupMotion pickup;
        CanvasGroup skipGroup;
        const float SuctionDuration = .6f;
        const float DropDuration = .3f;
        const float FlightDuration = .36f;

        public bool Showing => gameObject.activeSelf;

        Text skipCaption;
        Button closeButton;
        Text closeCaption;
        static bool detailed;
        internal static bool Detailed => detailed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetDescriptionMode() => detailed = false;

        internal void ToggleDescription() => ShowDetails(!detailed);

        void ShowDetails(bool value)
        {
            bool changed = detailed != value;
            detailed = value;
            if (!changed) return;
            var offers = chestSession ? chestSession.Offers : shownOffers;
            if (offers == null) return;
            // Refresh only text, preserving selection and the running card animation.
            if (chestSession && chestSession.ChestGun && offers.Length < cards.Length)
                EliteChestView.SetEffect(cards[offers.Length], chestSession.ChestGun.Frame, value);
            for (int i = 0; i < offers.Length && i < cards.Length; i++)
                if (cards[i]?.root && cards[i].root.activeSelf)
                    PartCardBinder.SetDescription(cards[i], offers[i], value);
        }

        void Awake()
        {
            awakeCompleted = true;
            EnsureIconMap();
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

            closeButton = transform.Find("CloseButton").GetComponent<Button>();
            closeButton.onClick.AddListener(CloseReward);
            closeCaption = closeButton.GetComponentInChildren<Text>(true);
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
            foreach (var binding in iconBindings)
            {
                var sprite = binding.Current;
                if (sprite) iconMap[sprite.name] = binding;
            }
        }

        // Only run on a style switch. Include cached menus and drag copies without
        // reopening the screen or replaying card animations.
        internal void RefreshIcons(Transform hud)
        {
            EnsureIconMap();
            foreach (var image in hud.GetComponentsInChildren<Image>(true))
            {
                var sprite = image.sprite;
                if (sprite && iconMap.TryGetValue(sprite.name, out var binding) &&
                    (sprite == binding.icon || sprite == binding.crayonIcon))
                    image.sprite = binding.Current;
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
                confirmCaption.rectTransform.sizeDelta = new Vector2(276, 66);
                var skipRect = (RectTransform)skipButton.transform;
                skipRect.sizeDelta = new Vector2(260, 86);
                skipRect.anchoredPosition = new Vector2(-172f, skipRect.anchoredPosition.y);
                confirmRect.anchoredPosition = new Vector2(162f, skipRect.anchoredPosition.y);
            }

            if (session.Reward == RewardSource.MapBoss)
            {
                skipButton.gameObject.SetActive(false);
                var rectConfirm = (RectTransform)confirmChest.transform;
                rectConfirm.anchoredPosition = new Vector2(0, rectConfirm.anchoredPosition.y);
            }
            confirmChest.onClick = new Button.ButtonClickedEvent();
            confirmChest.onClick.AddListener(session.ConfirmChest);
            transform.Find("Title").gameObject.SetActive(true);
            LocalizedText.Bind(transform, "Title", session.Reward == RewardSource.MapBoss ? "reward.boss" :
                session.ChestQuota == 2 ? "reward.two" : "reward.one");
            RefreshLabels();
            LanguageFonts.ApplyButton(confirmCaption);

            for (int i = 0; i < cards.Length; i++)
            {
                var card = cards[i];
                card.root.SetActive(true);
                var rect = (RectTransform)card.root.transform;
                rect.localScale = Vector3.one * .84f;
                rect.localRotation = Quaternion.identity;
                rect.anchoredPosition = new Vector2((i - 2) * 366f, 54f);
                if (i < session.Offers.Length)
                {
                    BindCard(card, session.Offers[i], true);
                }
                else
                {
                    EliteChestView.BindWeapon(card, session.ChestGun, detailed);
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
                cards[i].cardBase.color = selected ? new Color32(212, 255, 216, 255) : Color.white;
                // Keep the outline's tinted copies behind the liquid, under the transparent glass.
                cards[i].selectionGlow.enabled = selected;
                cards[i].button.interactable = chestSession.CanSelectChest(i);
            }
            confirmCaption.text = Loc.Format("reward.confirm", chestSession.ChestPicks, chestSession.ChestQuota);
            bool ready = chestSession.ChestPicks == chestSession.ChestQuota;
            confirmChest.interactable = ready;
            confirmChest.targetGraphic.color = ready ? (Color)PlumInk : IvoryInk;
            confirmCaption.color = ready ? IvoryInk : PlumInk;
            bool noRoom = chestSession.ChestPicks == 0 && !Array.Exists(cards, card => card.button.interactable);
            bagFullText.gameObject.SetActive(noRoom);
            if (noRoom) bagFullText.text = Loc.T("reward.noRoom");
        }

        public Sprite IconFor(Part part)
        {
            EnsureIconMap();
            string key = S.Core.Balance.GameDataCatalog.Current.GetPart(part).IconKey;
            return iconMap.TryGetValue(key, out var binding) ? binding.Current : null;
        }

        // Keep the catalog lookup exact so missing art stays visible to import checks.
        Sprite IPartVisualProvider.IconFor(Part part) => IconFor(part) ?? fallbackIcon;

        public Sprite FrameFor(Part part) => rarityFrames[(int)GetInfo(part).Rarity];

        void RefreshLabels()
        {
            if (closeCaption) LanguageFonts.ApplyButton(closeCaption);
            if (bagFullText) LanguageFonts.Apply(bagFullText);
            if (skipButton && !skipCaption)
            {
                // ShowChest clones the confirm button before binding the Skip translation.
                skipCaption = skipButton.GetComponentInChildren<Text>(true);
                LocalizedText.Bind(skipCaption, "common.skip", buttonFont: true);
                if (GetComponentInParent<S.UI.BattleLiquidPreview>(true) is { } preview)
                    preview.RegisterInk(skipCaption);
            }
        }

        internal void ShowLevel(BattleSession session)
        {
            if (sounds != session.Sounds)
            {
                sounds = session.Sounds;
                chooseLevel = session.Choose;
            }
            Show(session.Offers, session.Run.FreeBagSlots > 0, chooseLevel);
        }

        public void Show(Part[] offers, bool hasBagRoom, Action<int> choose)
        {
            bool newOffers = phase == MotionPhase.Hidden || !ReferenceEquals(shownOffers, offers);
            if (!gameObject.activeSelf)
                gameObject.SetActive(true);
            onChoose = choose;
            if (!newOffers && shownRoom == hasBagRoom)
                return;

            LocalizedText.Bind(transform, "Title", "upgrade.choose");
            RefreshLabels();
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
                if (!hasBagRoom) bagFullText.text = Loc.T("reward.full");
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
            RestorePickup();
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

        void RestorePickup()
        {
            pickup?.Restore();
            if (skipGroup) skipGroup.alpha = 1f;
            pickup = null;
        }

        void BeginEntrance()
        {
            RestorePickup();
            var first = Array.Find(cards, card => card != null && card.button && card.root.activeSelf && card.button.interactable);
            ShowDetails(detailed);
            S.UI.MenuNavigation.Open(first?.button ?? skipButton);
            closeButton.gameObject.SetActive(chestSession && chestSession.Reward == RewardSource.MapBoss);
            closeCaption.text = chestSession && chestSession.Reward == RewardSource.MapBoss ? Loc.T("reward.hide") : Loc.T("reward.skip");
            phase = MotionPhase.Entering;
            // Restore, text/icon changes and the separate multi-select chest view stay silent.
            nextReveal = !chestSession && sounds != null && sounds.MarkOffers(shownOffers) ? 0 : visibleCount;
            badgeLaunched = false;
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
        }

        void Update()
        {
            if (phase == MotionPhase.Hidden || phase == MotionPhase.Complete) return;
            if (Input.GetKeyDown(KeyCode.Tab)) ToggleDescription();
            motionTime += Time.unscaledDeltaTime;
            if (phase == MotionPhase.Choosing)
            {
                DrawChoice();
                float end = selectedIndex >= 0
                    ? SuctionDuration + Mathf.Max(DropDuration, FlightDuration)
                    : DropDuration;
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
                if (phase == MotionPhase.Entering && i >= nextReveal && elapsed >= 0f)
                {
                    nextReveal = i + 1;
                    sounds?.Play(SfxId.CardReveal, i);
                }
                float t = Mathf.Clamp01(elapsed / Mathf.Max(0.1f, enterDuration));
                if (t < 1f)
                {
                    float eased = CardRevealMotion.EaseOutBack(t);
                    motion.Rect.anchoredPosition3D = Vector3.LerpUnclamped(
                        OffscreenPosition(motion), motion.Position, eased);
                    motion.Rect.localScale = motion.Scale * CardRevealMotion.Scale(eased);
                    float tilt = (i - (visibleCount - 1) * 0.5f) * -9f;
                    motion.Rect.localRotation = motion.Rotation * Quaternion.Euler(0f, 0f, tilt * (1f - eased));
                    motion.Group.alpha = motion.Alpha * CardRevealMotion.Opacity(t);
                    continue;
                }

                float offset = CardRevealMotion.FloatOffset(elapsed - enterDuration, floatHeight, floatPeriod, i * 1.7f);
                motion.Rect.anchoredPosition3D = motion.Position + Vector3.up * offset;
                if (phase == MotionPhase.Entering)
                {
                    motion.Rect.localScale = motion.Scale;
                    motion.Rect.localRotation = motion.Rotation;
                    motion.Group.alpha = motion.Alpha;
                }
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
            if (index >= 0)
                pickup = new CardPickupMotion(cards[index]);
            if (skipButton && !skipButton.TryGetComponent(out skipGroup))
                skipGroup = skipButton.gameObject.AddComponent<CanvasGroup>();
            selectedIndex = index;
            phase = MotionPhase.Choosing;
            if (index < 0)
            {
                sounds?.EndReveal();
                sounds?.Play(SfxId.CardExit);
            }
            else sounds?.Play(SfxId.CardSelect);
            motionTime = 0f;
            if (motions != null)
            {
                for (int i = 0; i < motions.Length; i++)
                {
                    var motion = motions[i];
                    if (motion == null) continue;
                    motion.FromPosition = motion.Rect.anchoredPosition3D;
                }
            }
            RefreshInput();
        }

        public float SelectionDuration => Mathf.Max(.1f, selectDuration);
        public ColorBlock CardButtonColors => cards[0].button.colors;
        public Material CardWash => cards[0].cardBase.material;

        void DrawChoice()
        {
            if (motions == null) return;
            // On skip no card is selected, so all cards start falling on the same frame.
            // Clear the path of the middle card as soon as the choice is locked.
            if (skipGroup) skipGroup.alpha = 1f - Mathf.SmoothStep(0f, 1f, motionTime / .14f);
            if (pickup != null && !badgeLaunched && motionTime >= SuctionDuration)
            {
                badgeLaunched = true;
                sounds?.Play(SfxId.CardFly);
            }
            float afterSuction = Mathf.Max(0f, motionTime - SuctionDuration);
            float flight = Mathf.Clamp01(afterSuction / FlightDuration);
            for (int i = 0; i < visibleCount; i++)
            {
                var motion = motions[i];
                if (motion == null) continue;
                bool chosen = i == selectedIndex;
                float t = Mathf.Clamp01((chosen ? afterSuction : motionTime) / DropDuration);
                var bottom = motion.FromPosition;
                bottom.y = OffscreenPosition(motion).y;
                motion.Rect.anchoredPosition3D = Vector3.Lerp(motion.FromPosition, bottom, t * (.28f + .72f * t));
                // The flying badge still inherits the selected card's opacity.
                if ((chosen ? flight : t) >= 1f) motion.Group.alpha = 0f;
            }
            pickup?.Draw(Mathf.Clamp01(motionTime / SuctionDuration), flight);
        }

        static Vector3 OffscreenPosition(CardMotion motion)
        {
            var parent = (RectTransform)motion.Rect.parent;
            Vector3 anchorOffset = motion.Rect.localPosition - motion.Rect.anchoredPosition3D;
            return new Vector3(
                parent.rect.center.x - anchorOffset.x,
                parent.rect.yMin - motion.Rect.rect.height * 0.6f - 64f - anchorOffset.y,
                motion.Position.z);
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

    // Shared by the three-choice cards and the hover panel, with different travel distances.
    internal static class CardRevealMotion
    {
        internal const float Duration = .7f, Height = 7f, Period = 3.6f;

        internal static float EaseOutBack(float t)
        {
            float shifted = t - 1f;
            return 1f + 1.85f * shifted * shifted * shifted + 0.85f * shifted * shifted;
        }

        internal static float Scale(float eased) => Mathf.LerpUnclamped(.24f, 1f, eased);

        internal static float Opacity(float t)
        {
            float remaining = 1f - Mathf.Clamp01(t / .3f);
            return 1f - remaining * remaining * remaining;
        }

        internal static float FloatOffset(float idleTime, float height = Height, float period = Period, float phase = 0f)
        {
            float blend = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(idleTime / .4f));
            float wave = idleTime * Mathf.PI * 2f / Mathf.Max(.1f, period) + phase;
            return Mathf.Sin(wave) * height * blend;
        }
    }
}
