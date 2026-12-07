using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using S.Core;

namespace S.Battle.UI
{
    public enum PartScope { Self, RightOne, LeftOne, RightTwo, BothSides, WholeGun }

    public sealed class BattleItemChoiceView : MonoBehaviour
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
        }

        [Serializable]
        public struct PartIconBinding
        {
            public Part part;
            public Sprite icon;
        }

        public struct PartDisplayInfo
        {
            public PartRarity Rarity;
            public PartScope Scope;
            public string Tag;
            public string Description;
            public PartDisplayInfo(PartRarity rarity, PartScope scope, string tag, string description)
            {
                Rarity = rarity;
                Scope = scope;
                Tag = tag;
                Description = description;
            }
        }

        public static readonly Color32 CardBaseColor = new Color32(251, 241, 225, 208);
        public static readonly Color32 PlumInk = new Color32(81, 35, 62, 255);
        public static readonly Color32 RoseInk = new Color32(118, 61, 89, 255);
        public static readonly Color32 IvoryInk = new Color32(255, 244, 219, 255);
        public static readonly Color32 DotActiveColor = new Color32(92, 186, 114, 255);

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

        readonly Dictionary<Part, Sprite> iconMap = new Dictionary<Part, Sprite>();
        bool mapBuilt;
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

        void Awake()
        {
            parentCanvas = GetComponentInParent<Canvas>();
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
        }

        void EnsureIconMap()
        {
            if (mapBuilt) return;
            mapBuilt = true;
            iconMap.Clear();
            if (iconBindings == null) return;
            for (int i = 0; i < iconBindings.Length; i++)
            {
                if (iconBindings[i].icon)
                    iconMap[iconBindings[i].part] = iconBindings[i].icon;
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
                group.alpha = 1;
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
            Array.Resize(ref cards, session.ChestSelected.Length);
            for (int i = 3; i < cards.Length; i++) cards[i] = CloneCard(transform);
            var backdrop = transform.Find("Backdrop").GetComponent<Image>();
            backdrop.color = Color.clear;
            transform.Find("Title").GetComponent<Text>().text = session.ChestQuota == 2
                ? "选择两项奖励" : "背包空间有限，选择一项奖励";
            var confirm = Instantiate(skipButton, skipButton.transform.parent, false);
            confirm.name = "ConfirmChest";
            confirmChest = confirm;
            confirm.onClick = new Button.ButtonClickedEvent();
            confirm.onClick.AddListener(session.ConfirmChest);
            confirmCaption = confirm.GetComponentInChildren<Text>(true);
            var confirmRect = (RectTransform)confirm.transform;
            confirmRect.sizeDelta = new Vector2(290, confirmRect.sizeDelta.y);
            confirmCaption.rectTransform.sizeDelta = new Vector2(550, confirmCaption.rectTransform.sizeDelta.y);
            var skipRect = (RectTransform)skipButton.transform;
            confirmRect.anchoredPosition = new Vector2(113, skipRect.anchoredPosition.y);
            skipRect.anchoredPosition = new Vector2(-153, skipRect.anchoredPosition.y);

            var face = cards[0].cardBase;
            cardMaterial = face.material;
            selectedCardMaterial = new Material(cardMaterial);
            selectedCardMaterial.EnableKeyword("CHEST_CARD_EDGE");
            var sprite = face.sprite;
            selectedCardMaterial.SetVector("_CardUV", UnityEngine.Sprites.DataUtility.GetOuterUV(sprite));
            const float edgePixels = 12f;
            selectedCardMaterial.SetVector("_CardInset", new Vector4(edgePixels / sprite.texture.width,
                edgePixels / sprite.texture.height, 0f, 0f));
            for (int i = 0; i < cards.Length; i++)
            {
                var card = cards[i];
                card.root.SetActive(true);
                var rect = (RectTransform)card.root.transform;
                rect.localScale = Vector3.one;
                rect.localRotation = Quaternion.identity;
                rect.anchoredPosition = new Vector2((i - 2) * 366, 54);
                if (i < session.Offers.Length) BindCard(card, session.Offers[i], true);
                else
                {
                    EliteChestView.BindWeapon(card, session.ChestGun, "武器");
                    var mark = card.rarityMarks[0];
                    mark.sprite = weaponMark;
                    mark.material = null;
                    mark.color = Color.white;
                    mark.rectTransform.anchoredPosition = Vector2.zero;
                    mark.rectTransform.sizeDelta = new Vector2(46, 25);
                    mark.gameObject.SetActive(true);
                }
                // Reaching the quota disables input on the other cards without tinting their faces.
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

        internal Sprite IconFor(Part part)
        {
            EnsureIconMap();
            return iconMap.TryGetValue(part, out var icon) ? icon : null;
        }

        internal Sprite FrameFor(Part part) => rarityFrames[(int)GetInfo(part).Rarity];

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
            if (motions != null || cards == null) return;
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
            foreach (var motion in motions)
            {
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
            S.UI.MenuNavigation.Open(first?.button ?? skipButton);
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
                    // Keep card colors intact while motion locks mouse input.
                    // BeginChoice also guards keyboard submits and repeated clicks.
                    motions[i].Group.blocksRaycasts = motions[i].BlocksRaycasts
                        && phase == MotionPhase.Floating && shownRoom && i < visibleCount;
                }
            }
            if (skipButton)
                skipButton.interactable = phase == MotionPhase.Entering || phase == MotionPhase.Floating;
        }

        void Update()
        {
            if (phase == MotionPhase.Hidden || phase == MotionPhase.Complete) return;
            // Reward menus pause gameplay with timeScale = 0.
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
                // Commit only once, after the feedback. The callback may hide this
                // view or immediately open another pending level-up reward.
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
                if (index >= 0 && chestSession.ChestGun) RefreshChestSelection();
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
                foreach (var motion in motions)
                {
                    if (motion == null) continue;
                    motion.FromPosition = motion.Rect.anchoredPosition3D;
                    motion.FromScale = motion.Rect.localScale;
                    motion.FromRotation = motion.Rect.localRotation;
                    motion.FromAlpha = motion.Group.alpha;
                }
            }
            RefreshInput();
        }

        internal float SelectionDuration => Mathf.Max(.1f, selectDuration);
        internal ColorBlock CardButtonColors => cards[0].button.colors;
        internal Material CardWash => cards[0].cardBase.material;

        internal static Vector3 SelectionStretch(float t, out float spring)
        {
            float squash = Mathf.Sin(Mathf.Clamp01(t / .18f) * Mathf.PI);
            float release = Mathf.Clamp01((t - .18f) / .82f);
            spring = Mathf.Sin(release * Mathf.PI * 4f) * Mathf.Exp(-release * 4.5f) * (1f - release);
            return new Vector3(1f + squash * .1f - spring * .1f, 1f - squash * .12f + spring * .18f, 1f);
        }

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
                    var stretch = SelectionStretch(t, out float spring);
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
            // Convert the parent's bottom edge to anchored coordinates, so the
            // cards clear the canvas at any aspect ratio or CanvasScaler scale.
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

        internal void BindCard(CardSlot slot, Part part, bool interactable)
        {
            EnsureIconMap();
            var info = GetInfo(part);
            Color rarityColor = RarityColor(info.Rarity);

            if (slot.button) slot.button.interactable = interactable;
            int rank = (int)info.Rarity;
            if (slot.iconFrame && rarityFrames != null && rank < rarityFrames.Length)
            {
                slot.iconFrame.sprite = rarityFrames[rank];
                slot.iconFrame.color = FrameTint(info.Rarity);
            }
            bool ammo = info.Rarity == PartRarity.Ammo;
            int count = ammo ? 1 : rank + 1;
            for (int i = 0; slot.rarityMarks != null && i < slot.rarityMarks.Length; i++)
            {
                Image mark = slot.rarityMarks[i];
                mark.gameObject.SetActive(i < count);
                if (i >= count) continue;
                mark.sprite = ammo ? ammoMark : starMark;
                mark.color = rarityColor;
                mark.rectTransform.anchoredPosition = new Vector2((i - (count - 1) * 0.5f) * 22f, 0f);
                mark.rectTransform.sizeDelta = ammo ? new Vector2(35f, 25f) : new Vector2(20f, 20f);
            }

            if (slot.iconImage)
            {
                iconMap.TryGetValue(part, out var sprite);
                slot.iconImage.sprite = sprite;
                slot.iconImage.enabled = sprite != null;
            }

            if (slot.levelText) slot.levelText.text = "I";
            if (slot.nameText) slot.nameText.text = Parts.Name(part);
            if (slot.tagText) slot.tagText.text = info.Tag;
            if (slot.descText) slot.descText.text = System.Text.RegularExpressions.Regex.Replace(info.Description, @"[+−]?\d+(?:\.\d+)?[%°]?", "<color=#943B59>$0</color>");

            BindScopeDots(slot.scopeDots, info.Scope);
        }

        static void BindScopeDots(Image[] dots, PartScope scope)
        {
            if (dots == null) return;
            // 2 = self (Plum), 1 = affected slot (Green). Empty slots are hidden so HorizontalLayoutGroup centers the rest.
            int[] pattern = ScopePattern(scope);
            for (int i = 0; i < dots.Length; i++)
            {
                var dot = dots[i];
                if (!dot) continue;
                bool visible = i < pattern.Length;
                dot.gameObject.SetActive(visible);
                if (!visible) continue;
                bool isSelf = pattern[i] == 2;
                dot.color = isSelf ? (Color)PlumInk : (Color)DotActiveColor;
                float d = isSelf ? 12f : 11f;
                dot.rectTransform.sizeDelta = new Vector2(d, d);
            }
        }

        public static int[] ScopePattern(PartScope scope)
        {
            switch (scope)
            {
                case PartScope.RightOne: return new[] { 2, 1 };
                case PartScope.LeftOne: return new[] { 1, 2 };
                case PartScope.RightTwo: return new[] { 2, 1, 1 };
                case PartScope.BothSides: return new[] { 1, 2, 1 };
                case PartScope.WholeGun: return new[] { 1, 1, 2, 1, 1 };
                default: return new[] { 2 };
            }
        }

        public static Color FrameTint(PartRarity rarity)
        {
            // The disc is translucent in the source sprite while the crescent is nearly opaque.
            return Color.Lerp(Color.white, RarityColor(rarity), 0.78f);
        }

        public static Color RarityColor(PartRarity rarity)
        {
            switch (rarity)
            {
                case PartRarity.Common: return new Color32(191, 168, 159, 255); // #BFA89F
                case PartRarity.Fine: return new Color32(226, 146, 70, 255);    // #E29246
                case PartRarity.Rare: return new Color32(91, 150, 214, 255);    // #5B96D6
                case PartRarity.Epic: return new Color32(144, 94, 199, 255);    // #905EC7
                case PartRarity.Ammo: return new Color32(75, 179, 123, 255);    // #4BB37B
                default: return new Color32(191, 168, 159, 255);
            }
        }

        static Dictionary<Part, PartTextCatalog.Entry> catalog;

        public static PartDisplayInfo GetInfo(Part part, int level = 1)
        {
            if (catalog == null)
            {
                var asset = Resources.Load<TextAsset>("配件文案清单");
                catalog = PartTextCatalog.Read(asset.text);
            }
            var scope = part switch
            {
                Part.DewCore or
                Part.GrenadeCore or
                Part.FocusCore or
                Part.HornCore or
                Part.SeedCore or
                Part.Gravity or
                Part.Magnet or
                Part.ChargeLaser or
                Part.Palu => PartScope.Self,
                Part.Scatter or
                Part.Charge or
                Part.Lightning or
                Part.Blast or
                Part.Burn or
                Part.Plague or
                Part.Throttle or
                Part.Burst or
                Part.Economy => PartScope.RightOne,
                Part.Echo => PartScope.LeftOne,
                Part.TwinCast or
                Part.Alternation => PartScope.RightTwo,
                Part.Area or
                Part.ImpactRelay or
                Part.KillRelay => PartScope.BothSides,
                _ => PartScope.WholeGun
            };
            if (catalog.TryGetValue(part, out var row))
                return new PartDisplayInfo(Parts.Rarity(part), scope, row.Tag, row.Description(level));
            return new PartDisplayInfo(Parts.Rarity(part), scope, "配件", "强化武器表现。");
        }
    }
}
