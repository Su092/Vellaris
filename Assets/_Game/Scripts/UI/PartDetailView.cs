using S.Core;
using S.Core.Balance;
using UnityEngine;
using UnityEngine.UI;

namespace S.Battle.UI
{
    public sealed class PartDetailView : MonoBehaviour
    {

        public Text title, tier, tag, description, weaponEffect;
        public Image[] marks;
        public Sprite star, crystal;
        Component owner;
        CanvasGroup ink;
        float revealAt, baseHeight;
        RectTransform quality;
        Vector2 qualityHome;
        GunRuntime gun, primaryGun, secondaryGun;
        BattlePauseView.Slot[] equipment, primary, secondary;
        int descriptionSize;

        internal void BindEquipment(GunRuntime current, BattlePauseView.Slot[] slots,
            GunRuntime other = null, BattlePauseView.Slot[] otherSlots = null)
        {
            primaryGun = current;
            primary = slots;
            secondaryGun = other;
            secondary = otherSlots;
        }

        int HighlightTargets(int source)
        {
            int count = 0;
            if (equipment == null) return count;
            int copy = gun?.CopySource(source) ?? -1;
            for (int i = 0; i < equipment.Length; i++)
            {
                bool affected = source >= 0 && gun != null && (copy >= 0 ? copy == i : gun.AffectsSlot(source, i));
                equipment[i].target.SetAffected(affected);
                if (affected) count++;
            }
            return count;
        }

        string RangeCaption(Part kind, PartScope scope, bool equipped, int count, int sourceSlot)
        {
            if (kind == Part.Echo)
            {
                if (!equipped) return Loc.T("scope.copy");
                int source = gun?.CopySource(sourceSlot) ?? -1;
                return source < 0 ? Loc.T("scope.empty") : Loc.Format("scope.copySlot", source + 1);
            }
            if (kind == Part.Promote) return !equipped ? Loc.T("scope.boost") :
                count == 0 ? Loc.T("scope.none") : Loc.T("scope.boostLeft");
            if (kind == Part.Rest || kind == Part.Pull)
                return !equipped ? Loc.T("scope.adjacent") : count == 0 ? Loc.T("scope.none") : Loc.T("scope.rightCore");
            bool weaponStat = GameDataCatalog.Current.HasPart(kind)
                && GameDataCatalog.Current.GetPart(kind).LogicScope == PartLogicScope.WholeGunWeapon;
            if (!equipped)
            {
                string rule = scope switch
                {
                    PartScope.Self => Loc.T("scope.self"),
                    PartScope.RightOne => Loc.T("scope.rightOne"),
                    PartScope.LeftOne => Loc.T("scope.leftOne"),
                    PartScope.RightTwo => Loc.T("scope.rightTwo"),
                    PartScope.BothSides => Loc.T("scope.both"),
                    _ => weaponStat ? Loc.T("scope.weapon") : Loc.T("scope.cores")
                };
                return Loc.Format("scope.equip", rule);
            }
            if (weaponStat) return Loc.T("scope.all");
            if (scope == PartScope.Self) return Loc.T("scope.itself");
            return count == 0 ? Loc.T("scope.none") : Loc.Format("scope.count", count);
        }

        void OnEnable()
        {
            LanguageFonts.Apply(title);
            LanguageFonts.Apply(tag);
            LanguageFonts.Apply(description);
            // Keep the lower bound independent of the player's text size. Long descriptions
            // must still fit the fixed tooltip when a large accessibility scale is selected.
            Fit(title, 17);
            Fit(tag, 15);
            if (descriptionSize == 0) descriptionSize = description.fontSize;
            description.verticalOverflow = VerticalWrapMode.Truncate;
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
            quality = Rect.Find("Quality") as RectTransform;
            if (quality) qualityHome = quality.anchoredPosition;
        }

        RectTransform Rect => (RectTransform)transform;

        internal void Show(PartSlotTarget slot, ChainItem item)
        {
            bool firstHover = !gameObject.activeSelf || (owner != slot && ink && ink.alpha == 0f);
            owner = slot;
            gameObject.SetActive(true);
            if (firstHover)
            {
                revealAt = Time.unscaledTime + .1f;
                ink.alpha = 0f;
            }
            int index = slot.Index;
            bool onSecond = secondary != null && index >= 0 && index < secondary.Length &&
                secondary[index].target == slot;
            var slots = onSecond ? secondary : primary;
            if (equipment != slots) HighlightTargets(-1);
            equipment = slots;
            gun = onSecond ? secondaryGun : primaryGun;
            SetItem(item, index);
            Place();
        }

        void SetItem(ChainItem item, int index)
        {
            tag.enabled = true;
            weaponEffect.gameObject.SetActive(false);
            description.rectTransform.sizeDelta = new Vector2(302f, 156f);
            var info = PartVisualLibrary.GetInfo(item.Kind, item.Level);
            title.text = GameText.PartName(item.Kind);
            tier.text = PartVisualLibrary.TierLabel(item.Level);
            tag.text = info.Tag;
            int countAffected = HighlightTargets(index);
            bool equipped = equipment != null && index >= 0 && index < equipment.Length;
            string scope = RangeCaption(item.Kind, info.Scope, equipped, countAffected, index);
            description.text = scope + "\n" + info.Description;
            PartCardBinder.FitDescription(description, description.text, descriptionSize, minimum: 17);
            // Long descriptions need extra room below the tag without moving the heading.
            float extra = Mathf.Max(0f, Mathf.Ceil(description.preferredHeight) - 148f);
            Rect.sizeDelta = new Vector2(Rect.sizeDelta.x, baseHeight + extra);
            description.rectTransform.sizeDelta = new Vector2(302f, 156f + extra);
            description.rectTransform.anchoredPosition = new Vector2(187f, -225f - extra * .5f);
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

        internal static string GunDescription(Part frame)
        {
            var stats = GunStats.For(frame);
            return Loc.Format("weapon.stats", stats.Damage, 1d / stats.Rate, stats.Magazine, stats.Slots);
        }

        internal void ShowGun(Component anchor, BattleHeldWeapon weapon)
        {
            owner = anchor;
            gameObject.SetActive(true);
            revealAt = Time.unscaledTime;
            title.text = BattlePauseView.WeaponName(weapon.Frame);
            var frame = weapon.Frame;
            tier.text = "";
            tag.enabled = false;
            tag.text = string.Empty;
            description.fontSize = descriptionSize;
            Fit(description, 14);
            Rect.sizeDelta = new Vector2(Rect.sizeDelta.x, baseHeight);
            description.horizontalOverflow = HorizontalWrapMode.Wrap;
            description.verticalOverflow = VerticalWrapMode.Truncate;
            description.text = GunDescription(frame);
            description.rectTransform.anchoredPosition = new Vector2(187f, -163f);
            description.rectTransform.sizeDelta = new Vector2(302f, 118f);
            weaponEffect.gameObject.SetActive(true);
            LanguageFonts.Apply(weaponEffect);
            weaponEffect.rectTransform.anchoredPosition = new Vector2(187f, -281f);
            weaponEffect.rectTransform.sizeDelta = new Vector2(302f, 106f);
            weaponEffect.text = GameText.WeaponEffect(frame, true);
            PartCardBinder.FitDescription(weaponEffect, weaponEffect.text, 22);
            foreach (var mark in marks) mark.enabled = false;
            HighlightTargets(-1);
            Place();
        }

        void LateUpdate()
        {
            if (!owner)
            {
                ink.alpha = Mathf.MoveTowards(ink.alpha, 0f, Time.unscaledDeltaTime / .08f);
                if (ink.alpha == 0f) gameObject.SetActive(false);
                return;
            }
            Place();
            if (Time.unscaledTime >= revealAt)
                ink.alpha = Mathf.MoveTowards(ink.alpha, 1f, Time.unscaledDeltaTime / .1f);
        }

        void OnDisable()
        {
            owner = null;
            HighlightTargets(-1);
            if (ink) ink.alpha = 0f;
        }

        void Place()
        {
            if (!owner) return;
            var anchor = (RectTransform)owner.transform;
            var parent = (RectTransform)transform.parent;
            Vector3 top = parent.InverseTransformPoint(anchor.TransformPoint(new Vector3(0f, anchor.rect.yMax)));
            Vector3 bottom = parent.InverseTransformPoint(anchor.TransformPoint(new Vector3(0f, anchor.rect.yMin)));
            var bounds = parent.rect;
            var half = Rect.rect.size * .5f;
            float y = bottom.y - 18f - half.y;
            if (y - half.y < bounds.yMin + 12f) y = top.y + 18f + half.y;
            Rect.anchoredPosition = new Vector2(Mathf.Clamp(top.x, bounds.xMin + half.x + 12f, bounds.xMax - half.x - 12f),
                Mathf.Clamp(y, bounds.yMin + half.y + 12f, bounds.yMax - half.y - 12f));
        }

        internal void Leave(Component slot)
        {
            if (owner != slot) return;
            owner = null;
            HighlightTargets(-1);
        }
    }
}
