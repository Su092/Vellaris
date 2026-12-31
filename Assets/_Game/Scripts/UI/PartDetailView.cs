using S.Core;
using S.Core.Balance;
using UnityEngine;
using UnityEngine.UI;

namespace S.Battle.UI
{
    public sealed class PartDetailView : MonoBehaviour
    {

        internal const float AmmoIconSize = 32f;
        public Text title, tier, tag, ammoCost, description, weaponEffect;
        public Image[] marks;
        public Sprite star, crystal;
        Component owner;
        CanvasGroup ink;
        float revealAt, baseHeight;
        RectTransform quality;
        Vector2 qualityHome, bodyHome, bodySize, tagMax;
        GunRuntime gun, primaryGun, secondaryGun;
        BattlePauseView.Slot[] equipment, primary, secondary;
        int descriptionSize, effectSize;

        internal void BindEquipment(GunRuntime current, BattlePauseView.Slot[] slots,
            GunRuntime other = null, BattlePauseView.Slot[] otherSlots = null)
        {
            primaryGun = current;
            primary = slots;
            secondaryGun = other;
            secondary = otherSlots;
        }

        void HighlightTargets(int source)
        {
            if (equipment == null) return;
            int copy = gun?.CopySource(source) ?? -1;
            for (int i = 0; i < equipment.Length; i++)
            {
                bool affected = source >= 0 && gun != null && (copy >= 0 ? copy == i : gun.AffectsSlot(source, i));
                equipment[i].target.SetAffected(affected);
            }
        }

        void OnEnable()
        {
            S.UI.BattleLiquidPreview.BeforeOpen(this);
            ApplyFont(title);
            ApplyFont(tag);
            ApplyFont(description);
            ammoCost.font = description.font;
            ammoCost.fontStyle = description.fontStyle;
            ammoCost.fontSize = descriptionSize + 2;
            ammoCost.color = description.color;
            // The Latin font has a taller line box at the same point size.
            description.lineSpacing = Loc.Current == GameLanguage.English ? .86f : 1.08f;
            ApplyFont(weaponEffect);
            Fit(title, 17);
            Fit(tag, 15);
        }

        static void ApplyFont(Text label)
        {
            if (Loc.Current == GameLanguage.Simplified) LanguageFonts.ApplyButton(label);
            else LanguageFonts.Apply(label);
        }

        // Treat the name and Roman numeral as a single centered heading.
        void SetHeading(string name, string level)
        {
            title.text = name;
            tier.text = level;
            float gap = level.Length == 0 ? 0f : 8f;
            float suffix = gap + Mathf.Ceil(tier.preferredWidth);
            float width = Mathf.Min(Mathf.Ceil(title.preferredWidth) + 2f, bodySize.x - suffix);
            float center = bodyHome.x - suffix * .5f;
            var heading = title.rectTransform;
            heading.sizeDelta = new Vector2(width, heading.sizeDelta.y);
            heading.anchoredPosition = new Vector2(center, heading.anchoredPosition.y);
            var number = tier.rectTransform;
            number.anchoredPosition = new Vector2(center + (width + number.sizeDelta.x) * .5f + gap,
                number.anchoredPosition.y);
        }

        static void Fit(Text text, int minimum)
        {
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = Mathf.Min(text.fontSize, minimum);
            text.resizeTextMaxSize = text.fontSize;
        }

        void Awake()
        {
            if (!TryGetComponent(out ink)) ink = gameObject.AddComponent<CanvasGroup>();
            ink.blocksRaycasts = false;
            baseHeight = Rect.sizeDelta.y;
            tagMax = tag.rectTransform.offsetMax;
            bodyHome = description.rectTransform.anchoredPosition;
            bodySize = description.rectTransform.sizeDelta;
            descriptionSize = description.fontSize;
            effectSize = weaponEffect.fontSize;
            quality = Rect.Find("Quality") as RectTransform;
            if (quality) qualityHome = quality.anchoredPosition;

            // Register only the glass and painted fill once, leaving rarity marks untouched.
            if (GetComponentInParent<S.UI.BattleLiquidPreview>(true) is { } palette)
            {
                palette.RegisterFill(GetComponent<Image>());
                if (Rect.Find("Gradient") is { } gradient)
                    palette.RegisterFill(gradient.GetComponent<Image>());
            }
        }

        RectTransform Rect => (RectTransform)transform;

        void BeginHover(Component anchor, float delay)
        {
            bool entering = !gameObject.activeSelf || (owner != anchor && ink && ink.alpha == 0f);
            owner = anchor;
            gameObject.SetActive(true);
            // Rebinding the same slot or crossing to another visible slot keeps the current motion.
            if (!entering) return;
            revealAt = Time.unscaledTime + delay;
            ink.alpha = 0f;
        }

        internal void Show(PartSlotTarget slot, ChainItem item)
        {
            BeginHover(slot, .1f);
            int index = slot.Index;
            bool onSecond = secondary != null && index >= 0 && index < secondary.Length &&
                secondary[index].target == slot;
            var slots = onSecond ? secondary : primary;
            if (equipment != slots) HighlightTargets(-1);
            equipment = slots;
            gun = onSecond ? secondaryGun : primaryGun;
            SetItem(item, index);
            Place(Time.unscaledTime - revealAt);
        }

        void SetItem(ChainItem item, int index)
        {
            tag.enabled = true;
            weaponEffect.gameObject.SetActive(false);
            description.rectTransform.sizeDelta = bodySize;
            var info = PartVisualLibrary.GetInfo(item.Kind, item.Level);
            SetHeading(GameText.PartName(item.Kind), PartVisualLibrary.TierLabel(item.Level));
            tag.text = info.Tag;
            HighlightTargets(index);
            description.text = info.Description;
            PartCardBinder.FitDescription(description, description.text, descriptionSize, minimum: 12);
            // Long descriptions need extra room below the tag without moving the heading.
            float extra = Mathf.Max(0f, Mathf.Ceil(description.preferredHeight) - bodySize.y);
            Rect.sizeDelta = new Vector2(Rect.sizeDelta.x, baseHeight + extra);
            description.rectTransform.sizeDelta = bodySize + Vector2.up * extra;
            description.rectTransform.anchoredPosition = bodyHome + Vector2.down * (extra * .5f);
            SetAmmoCost(item);
            if (quality) quality.anchoredPosition = qualityHome + Vector2.down * extra;
            bool ammo = info.Rarity == PartRarity.Ammo;
            int count = ammo ? 1 : (int)info.Rarity + 1;
            Color rarityColor = PartVisualLibrary.RarityColor(info.Rarity);
            for (int i = 0; i < marks.Length; i++)
            {
                var mark = marks[i];
                mark.enabled = i < count;
                mark.sprite = ammo ? crystal : star;
                mark.color = rarityColor;
                mark.rectTransform.sizeDelta = ammo ? new Vector2(35f, 25f) : new Vector2(22f, 22f);
                mark.rectTransform.anchoredPosition = new Vector2((i - (count - 1) * .5f) * 26f, 0f);
            }
        }

        // Measure the rightmost glyph after wrapping, keeping short descriptions clear of the tag.
        float DescriptionRight()
        {
            var layout = description.cachedTextGeneratorForLayout;
            var settings = description.GetGenerationSettings(description.rectTransform.rect.size);
            if (!layout.Populate(description.text, settings)) return tagMax.x;
            float right = 0f;
            var vertices = layout.verts;
            for (int i = 0; i < vertices.Count; i++)
                right = Mathf.Max(right, vertices[i].position.x);
            float minRight = bodyHome.x + bodySize.x * .25f;
            return Mathf.Clamp(bodyHome.x + right / description.pixelsPerUnit, minRight, tagMax.x);
        }

        void SetAmmoCost(ChainItem item)
        {
            bool show = item != null && Parts.IsBullet(item.Kind);
            ammoCost.gameObject.SetActive(show);
            float reserved = 0f;
            if (show)
            {
                float cost = GameDataCatalog.Current.GetAmmo(item.Kind, item.Level).AmmoCost;
                ammoCost.text = GunRuntime.AmmoCost(cost).ToString();
                float width = Mathf.Ceil(ammoCost.preferredWidth) + 2f;
                var number = ammoCost.rectTransform;
                number.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
                float right = DescriptionRight();
                number.anchoredPosition = new Vector2(right, number.anchoredPosition.y);
                // Leave room for the icon and gaps to the left of the number.
                reserved = tagMax.x - right + width + AmmoIconSize + 12f;
            }
            tag.rectTransform.offsetMax = tagMax - Vector2.right * reserved;
        }

        internal static string GunDescription(Part frame)
        {
            var stats = GunStats.For(frame);
            return Loc.Format("weapon.stats", stats.Damage, 1d / stats.Rate, stats.Magazine, stats.Slots);
        }

        internal void ShowGun(Component anchor, BattleHeldWeapon weapon)
        {
            BeginHover(anchor, 0f);
            SetHeading(BattlePauseView.WeaponName(weapon.Frame), string.Empty);
            var frame = weapon.Frame;
            tag.enabled = false;
            SetAmmoCost(null);
            tag.text = string.Empty;
            description.fontSize = descriptionSize;
            Fit(description, 14);
            Rect.sizeDelta = new Vector2(Rect.sizeDelta.x, baseHeight);
            description.horizontalOverflow = HorizontalWrapMode.Wrap;
            description.verticalOverflow = VerticalWrapMode.Truncate;
            description.text = GunDescription(frame);
            description.rectTransform.anchoredPosition = new Vector2(bodyHome.x, -170f);
            description.rectTransform.sizeDelta = new Vector2(bodySize.x, 98f);
            weaponEffect.gameObject.SetActive(true);
            weaponEffect.text = GameText.WeaponEffect(frame, true);
            PartCardBinder.FitDescription(weaponEffect, weaponEffect.text, effectSize, minimum: 12);
            foreach (var mark in marks) mark.enabled = false;
            HighlightTargets(-1);
            Place(Time.unscaledTime - revealAt);
        }

        void LateUpdate()
        {
            if (!owner)
            {
                ink.alpha = Mathf.MoveTowards(ink.alpha, 0f, Time.unscaledDeltaTime / .08f);
                if (ink.alpha == 0f) gameObject.SetActive(false);
                return;
            }
            Place(Time.unscaledTime - revealAt);
        }

        void OnDisable()
        {
            owner = null;
            HighlightTargets(-1);
            if (ink) ink.alpha = 0f;
        }

        void Place(float elapsed)
        {
            if (!owner) return;
            var anchor = (RectTransform)owner.transform;
            var parent = (RectTransform)transform.parent;
            Vector3 top = parent.InverseTransformPoint(anchor.TransformPoint(new Vector3(0f, anchor.rect.yMax)));
            Vector3 bottom = parent.InverseTransformPoint(anchor.TransformPoint(new Vector3(0f, anchor.rect.yMin)));
            var bounds = parent.rect;
            var size = Rect.rect.size;
            float scale = Mathf.Clamp01(Mathf.Min((bounds.width - 24f) / size.x, (bounds.height - 24f) / size.y));
            var half = size * (scale * .5f);
            float x = top.x;
            float y = bottom.y - 18f - half.y;
            if (y - half.y < bounds.yMin + 12f)
            {
                y = top.y + 18f + half.y;
                if (y + half.y > bounds.yMax - 12f)
                {
                    // A tall card can fit only beside a slot near the middle of the screen.
                    bool right = x < bounds.center.x;
                    float edge = right ? anchor.rect.xMax : anchor.rect.xMin;
                    x = parent.InverseTransformPoint(anchor.TransformPoint(new Vector3(edge, 0f))).x
                        + (right ? 1f : -1f) * (half.x + 18f);
                    y = (top.y + bottom.y) * .5f;
                }
            }
            x = Mathf.Clamp(x, bounds.xMin + half.x + 12f, bounds.xMax - half.x - 12f);
            y = Mathf.Clamp(y, bounds.yMin + half.y + 12f, bounds.yMax - half.y - 12f);

            const float fadeDuration = .1f;
            ink.alpha = Mathf.Clamp01(elapsed / fadeDuration);
            float offset = elapsed > fadeDuration ? CardRevealMotion.FloatOffset(elapsed - fadeDuration) : 0f;
            Rect.localScale = Vector3.one * scale;
            Rect.anchoredPosition = new Vector2(x, y + offset);
        }

        internal void Leave(Component slot)
        {
            if (owner != slot) return;
            owner = null;
            HighlightTargets(-1);
        }
    }
}
