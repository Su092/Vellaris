using System.Collections.Generic;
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
            if (slot.descriptionSize == 0) slot.descriptionSize = text.fontSize;
            FitDescription(text, GameText.PartText(part)?.Description(1, detailed) ?? text.text,
                slot.descriptionSize / TextSampling, TextSampling);
        }

        // Legacy Text favours the last ASCII space, even between a number and its unit.
        // Wrap Chinese with the actual font metrics before inserting breaks into the rich copy.
        internal static void FitDescription(Text text, string plain, int maximum, int sampling = 1, int minimum = 10)
        {
            bool chinese = Loc.Current != GameLanguage.English;
            text.resizeTextForBestFit = false;
            text.horizontalOverflow = chinese ? HorizontalWrapMode.Overflow : HorizontalWrapMode.Wrap;
            // The measured lines fit. Allow for canvas-scale rounding on the final baseline.
            text.verticalOverflow = VerticalWrapMode.Overflow;
            var box = text.rectTransform.rect.size;
            var settings = text.GetGenerationSettings(box);
            settings.verticalOverflow = VerticalWrapMode.Overflow;
            settings.richText = false;
            var generator = text.cachedTextGeneratorForLayout;
            var breaks = new List<int>();
            int size = maximum * sampling;
            for (; size >= minimum * sampling; size--)
            {
                settings.fontSize = size;
                string measured = plain;
                if (chinese && generator.Populate(plain, settings))
                {
                    breaks.Clear();
                    Wrap(plain, generator.characters, box.x * text.pixelsPerUnit * .96f, breaks);
                    measured = InsertBreaks(plain, breaks);
                }
                if (generator.GetPreferredHeight(measured, settings) <= box.y * text.pixelsPerUnit * .96f) break;
            }
            text.fontSize = Mathf.Max(size, minimum * sampling);
            if (breaks.Count > 0) text.text = InsertBreaks(text.text, breaks);
        }

        static void Wrap(string value, IList<UICharInfo> glyphs, float width,
            List<int> breaks)
        {
            int start = 0;
            while (start < value.Length && start < glyphs.Count)
            {
                float used = 0f;
                int end = start, phrase = -1;
                for (; end < value.Length && end < glyphs.Count && value[end] != '\n'; end++)
                {
                    used += glyphs[end].charWidth;
                    if (used > width) break;
                    if (used >= width * .68f && "，。；！？".IndexOf(value[end]) >= 0) phrase = end + 1;
                }
                if (end >= value.Length || end >= glyphs.Count) return;
                if (value[end] == '\n') { start = end + 1; continue; }
                int cut = phrase > start ? phrase : end;
                while (cut > start && !CanBreak(value[cut - 1], value[cut])) cut--;
                start = cut > start ? cut : Mathf.Max(end, start + 1);
                if (start < value.Length) breaks.Add(start);
            }
        }

        static bool CanBreak(char left, char right)
        {
            if (" （[+−".IndexOf(left) >= 0 || " ，。；、！？）]%°".IndexOf(right) >= 0) return false;
            return !((left <= 127 && char.IsLetterOrDigit(left) || left == '.' || left == '/') &&
                (right <= 127 && char.IsLetterOrDigit(right) || right == '.' || right == '/'));
        }

        static string InsertBreaks(string value, List<int> breaks)
        {
            if (breaks.Count == 0) return value;
            var result = new System.Text.StringBuilder(value.Length + breaks.Count);
            int index = 0, visible = 0;
            for (int i = 0; i < value.Length; i++)
            {
                if (index < breaks.Count && breaks[index] == visible)
                {
                    result.Append('\n');
                    index++;
                }
                int close = value[i] == '<' ? value.IndexOf('>', i) : -1;
                if (close >= 0)
                {
                    result.Append(value, i, close - i + 1);
                    i = close;
                }
                else { result.Append(value[i]); visible++; }
            }
            return result.ToString();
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
