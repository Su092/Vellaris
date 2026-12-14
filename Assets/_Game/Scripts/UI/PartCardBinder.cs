using S.Core;
using UnityEngine;
using UnityEngine.UI;
using static S.Battle.UI.PartVisualLibrary;

namespace S.Battle.UI
{
    internal static class PartCardBinder
    {
        internal static void Bind(BattleItemChoiceView.CardSlot slot, Part part, bool interactable,
            IPartVisualProvider visuals, Sprite[] rarityFrames, Sprite ammoMark, Sprite starMark)
        {
            var info = PartVisualLibrary.GetInfo(part);
            Color rarityColor = PartVisualLibrary.RarityColor(info.Rarity);

            if (slot.button) slot.button.interactable = interactable;
            int rank = (int)info.Rarity;
            if (slot.iconFrame && rarityFrames != null && rank < rarityFrames.Length)
            {
                slot.iconFrame.enabled = true;
                slot.iconFrame.sprite = rarityFrames[rank];
                slot.iconFrame.color = PartVisualLibrary.FrameTint(info.Rarity);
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
                var sprite = visuals.IconFor(part);
                slot.iconImage.sprite = sprite;
                slot.iconImage.enabled = sprite != null;
            }

            if (slot.levelText)
            {
                slot.levelText.enabled = true;
                slot.levelText.text = "I";
            }
            if (slot.nameText) slot.nameText.text = Parts.Name(part);
            if (slot.tagText) slot.tagText.text = info.Tag;
            if (slot.descText)
            {
                slot.descText.alignment = TextAnchor.UpperLeft;
                slot.descText.text = PartVisualLibrary.GetHighlightedDescription(part, 1);
            }

            BindScopeDots(slot.scopeDots, info.Scope);
        }

        static void BindScopeDots(Image[] dots, PartScope scope)
        {
            if (dots == null) return;
            int[] pattern = PartVisualLibrary.ScopePattern(scope);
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
    }
}
