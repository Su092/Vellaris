using S.Core;
using UnityEngine;
using UnityEngine.UI;
using static S.Battle.UI.PartVisualLibrary;

namespace S.Battle.UI
{
    internal static class PartCardBinder
    {
        // Render card text at twice its display size. Positions stay in card units.
        internal const int TextSampling = 2;

        internal static void Bind(BattleItemChoiceView.CardSlot slot, Part part, bool interactable,
            IPartVisualProvider visuals, Sprite[] rarityFrames, Sprite ammoMark, Sprite starMark, bool detailed)
        {
            if (slot.weaponEffect && slot.weaponEffect.gameObject.activeSelf)
            {
                slot.weaponEffect.gameObject.SetActive(false);
                slot.descText.rectTransform.anchoredPosition = new Vector2(0f, -149f);
                slot.descText.rectTransform.sizeDelta = new Vector2(324f, 145f) * TextSampling;
            }
            var info = PartVisualLibrary.GetInfo(part);
            Color rarityColor = PartVisualLibrary.RarityColor(info.Rarity);

            if (slot.button) slot.button.interactable = interactable;
            int rank = (int)info.Rarity;
            if (slot.iconFrame && rarityFrames != null && rank < rarityFrames.Length)
            {
                slot.iconFrame.enabled = true;
                slot.iconFrame.sprite = rarityFrames[rank];
                slot.iconFrame.color = Color.white;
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
                mark.rectTransform.anchoredPosition = new Vector2((i - (count - 1) * 0.5f) * 26f, 0f);
                mark.rectTransform.sizeDelta = ammo ? new Vector2(35f, 25f) : new Vector2(24f, 24f);
            }

            if (slot.iconImage) BindIcon(slot.iconImage, visuals, part);

            if (slot.levelText)
            {
                slot.levelText.enabled = false;
                slot.levelText.text = "I";
            }
            if (slot.nameText)
            {
                LanguageFonts.Apply(slot.nameText);
                slot.nameText.text = GameText.PartName(part);
            }
            if (slot.tagText)
            {
                LanguageFonts.Apply(slot.tagText);
                slot.tagText.text = info.Tag;
            }
            SetDescription(slot, part, detailed);

            BindScopeDots(slot.scopeDots, info.Scope);
        }

        internal static void SetDescription(BattleItemChoiceView.CardSlot slot, Part part, bool detailed)
        {
            var text = slot.descText;
            if (!text) return;
            LanguageFonts.Apply(text);
            text.alignment = TextAnchor.UpperLeft;
            text.supportRichText = true;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            text.text = PartVisualLibrary.GetHighlightedDescription(part, 1, detailed)
                .Replace("#943B59", "#FFF678");
            // Unity's automatic best fit treats a Chinese sentence as one wide word.
            // Keep the prefab size whenever the wrapped lines fit in the description box.
            if (slot.descriptionSize == 0) slot.descriptionSize = text.fontSize;
            text.resizeTextForBestFit = false;
            var box = text.rectTransform.rect.size;
            var settings = text.GetGenerationSettings(box);
            var generator = text.cachedTextGeneratorForLayout;
            settings.verticalOverflow = VerticalWrapMode.Overflow;
            string plain = GameText.PartText(part)?.Description(1, detailed);
            int size = slot.descriptionSize;
            const int min = 13 * TextSampling;
            while (size > min)
            {
                settings.fontSize = size;
                if (generator.GetPreferredHeight(text.text, settings) <= box.y * text.pixelsPerUnit + .01f)
                {
                    if (plain == null || size <= slot.descriptionSize * .8f || !generator.Populate(plain, settings)) break;
                    bool orphan = false;
                    foreach (var line in generator.lines)
                    {
                        int start = line.startCharIdx;
                        if (start > 0 && start < plain.Length && "，。；、！？）]".IndexOf(plain[start]) >= 0)
                        {
                            orphan = true;
                            break;
                        }
                    }
                    if (!orphan) break;
                }
                // Below 22 display units, fit long details in half-unit steps for readability.
                size -= size > 22 * TextSampling ? 2 * TextSampling : 1;
            }
            text.fontSize = size;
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
                dot.color = isSelf ? Color.white : new Color32(99, 224, 132, 255);
                const float d = 16f;
                dot.rectTransform.sizeDelta = new Vector2(d, d);
            }
        }
    }
}
