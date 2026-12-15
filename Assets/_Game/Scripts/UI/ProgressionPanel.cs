using System;
using UnityEngine;
using UnityEngine.UI;

namespace S.UI
{
    internal sealed class ProgressionPanel
    {
        internal static readonly Color Ink = new Color32(81, 35, 62, 255);
        internal static readonly Color Card = new Color32(251, 241, 225, 250);
        internal static readonly Color Lilac = new Color32(224, 210, 230, 255);
        internal static readonly Color Mint = new Color32(169, 225, 206, 255);
        internal static readonly Color Coral = new Color32(255, 185, 160, 255);
        readonly Font font;
        readonly Sprite paper;

        public ProgressionPanel(Font font, Sprite paper = null)
        {
            this.font = font;
            this.paper = paper;
        }

        public static void CanvasRoot(GameObject root, int order, Color shade)
        {
            var canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = order;
            var scaler = root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            root.AddComponent<GraphicRaycaster>();
            root.AddComponent<Image>().color = shade;
        }

        public static RectTransform Node(Transform parent, string name, float x, float y, float w, float h)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(w, h);
            return rect;
        }

        public Text Label(Transform parent, string caption, float x, float y, float width, float height,
            int size, Color color, TextAnchor alignment = TextAnchor.MiddleCenter)
        {
            var label = Node(parent, "Label", x, y, width, height).gameObject.AddComponent<Text>();
            label.font = font;
            label.fontSize = size;
            label.color = color;
            label.alignment = alignment;
            label.text = caption;
            label.raycastTarget = false;
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = size * 3 / 4;
            label.resizeTextMaxSize = size;
            return label;
        }

        public Button ActionButton(Transform parent, string name, float x, float y, float width, float height,
            Color tint, Action click)
        {
            var rect = Node(parent, name, x, y, width, height);
            var image = rect.gameObject.AddComponent<StartMenuButtonSurface>();
            image.color = tint;
            if (paper)
            {
                image.sprite = paper;
                image.type = Image.Type.Sliced;
                image.pixelsPerUnitMultiplier = 2.2f;
            }
            var button = rect.gameObject.AddComponent<WaveButton>();
            button.targetGraphic = image;
            var colors = button.colors;
            colors.highlightedColor = colors.selectedColor = new Color(1f, .88f, .75f);
            colors.disabledColor = new Color(.87f, .87f, .87f, 1f);
            button.colors = colors;
            button.onClick.AddListener(() => click());
            return button;
        }
    }
}
