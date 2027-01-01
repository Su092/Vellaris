using S.Battle.UI;
using UnityEngine;
using UnityEngine.UI;

namespace S.UI
{
    // Both the wall summaries and the dialogue use the game's embedded fonts and art.
    internal static class RangeBoardUI
    {
        [System.Serializable]
        internal sealed class Art
        {
            public Sprite boss, portrait, backing, tray, star;
            internal Font digits;
            internal Sprite glass;

            // The HUD uses a bitmap font. Only give it numbers and the timer's punctuation.
            internal Text Counter(Transform parent, string name, float x, float y, float w, float h,
                int size, Color ink, TextAnchor align = TextAnchor.MiddleCenter)
            {
                var label = Field(parent, name, x, y, w, h, size, ink, align);
                label.font = digits;
                label.horizontalOverflow = HorizontalWrapMode.Overflow;
                label.verticalOverflow = VerticalWrapMode.Overflow;
                return label;
            }

            internal void Tide(Transform parent, float y, float size)
            {
                var mask = Picture(parent, "Portrait Mask", 0, y, size, portrait);
                mask.gameObject.AddComponent<Mask>().showMaskGraphic = false;
                Picture(mask.transform, "Tide", 0, 0, size, boss);
                Picture(parent, "Frame", 0, y, size * 1.05f, portrait);
            }

            internal void Tray(Transform parent, float x, float w, float h, float opacity)
            {
                var image = Box(parent, "Tray", x, 0, w, h).gameObject.AddComponent<Image>();
                image.raycastTarget = false;
                image.sprite = tray;
                image.color = new Color(1, 1, 1, opacity);
            }
        }

        internal static RectTransform Box(Transform parent, string name, float x, float y, float w, float h)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(w, h);
            return rect;
        }

        static Text Field(Transform parent, string name, float x, float y, float w, float h,
            int size, Color ink, TextAnchor align)
        {
            var label = Box(parent, name, x, y, w, h).gameObject.AddComponent<Text>();
            label.alignment = align;
            label.raycastTarget = label.supportRichText = false;
            label.fontSize = label.resizeTextMaxSize = size;
            label.color = ink;
            return label;
        }

        internal static Text Label(Transform parent, string name, float x, float y, float w, float h,
            int size, Color ink, TextAnchor align = TextAnchor.MiddleCenter, string key = null)
        {
            var label = Field(parent, name, x, y, w, h, size, ink, align);
            label.resizeTextMinSize = Mathf.Max(12, size / 2);
            label.resizeTextForBestFit = true;
            if (key != null) LocalizedText.Bind(label, key, buttonFont: true);
            else LanguageFonts.ApplyButton(label);
            return label;
        }

        // Bitmap fonts cannot use Best Fit. Long records must still stay in their own column.
        internal static void SetCounter(Text label, string value)
        {
            label.text = value;
            label.fontSize = label.resizeTextMaxSize;
            float width = label.preferredWidth;
            float available = label.rectTransform.rect.width;
            if (width > available) label.fontSize = Mathf.FloorToInt(label.fontSize * available / width);
        }

        internal static Image Picture(Transform parent, string name, float x, float y, float size, Sprite sprite)
        {
            var image = Box(parent, name, x, y, size, size).gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.preserveAspect = true;
            image.raycastTarget = false;
            return image;
        }

        internal static Button Action(Transform parent, Button template, string name, string key,
            float x, float y, float scale = 1f)
        {
            var button = Object.Instantiate(template, parent, false);
            button.name = name;
            button.gameObject.SetActive(true);
            ((RectTransform)button.transform).anchoredPosition = new Vector2(x, y);
            button.transform.localScale = Vector3.one * scale;
            var label = button.GetComponentInChildren<Text>(true);
            label.color = PartVisualLibrary.PlumInk;
            label.resizeTextMaxSize = label.fontSize;
            label.resizeTextMinSize = 15;
            label.resizeTextForBestFit = true;
            LocalizedText.Button(button, key);
            return button;
        }
    }
}
