using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace S.UI
{
    public sealed class OrbGrowthPage : MonoBehaviour
    {
        static readonly Color32 Ink = new Color32(81, 35, 62, 255);
        static readonly Color32 Card = new Color32(251, 241, 225, 235);
        static readonly Color32 Lilac = new Color32(224, 210, 230, 239);

        public void Build(Sprite card, Sprite accent, Font font, Action close)
        {
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 50;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            gameObject.AddComponent<GraphicRaycaster>();

            if (!EventSystem.current)
            {
                var events = new GameObject("Room menu input", typeof(EventSystem), typeof(StandaloneInputModule));
                events.transform.SetParent(transform, false);
            }

            var veil = Rect(transform, "Backdrop", Vector2.zero, Vector2.one);
            veil.gameObject.AddComponent<Image>().color = new Color32(64, 36, 59, 64);
            var sheet = Rect(transform, "Upgrade options", new Vector2(.49f, .5f), new Vector2(.94f, .5f));
            sheet.sizeDelta = new Vector2(0, 652);

            RectTransform Panel(string name, float top, float height, Color color, bool buttonSurface = false)
            {
                var panel = Rect(sheet, name, Vector2.up, Vector2.one);
                panel.offsetMin = new Vector2(0, -top - height);
                panel.offsetMax = new Vector2(0, -top);
                Image image = buttonSurface ? panel.gameObject.AddComponent<StartMenuButtonSurface>() : panel.gameObject.AddComponent<Image>();
                image.sprite = card;
                image.type = Image.Type.Sliced;
                image.pixelsPerUnitMultiplier = 2.2f;
                image.color = color;
                return panel;
            }

            Text Label(RectTransform panel, string caption, int size, float x, float y, float height)
            {
                var rect = Rect(panel, caption, Vector2.up, Vector2.one);
                rect.offsetMin = new Vector2(x, -y - height);
                rect.offsetMax = new Vector2(-32, -y);
                var label = rect.gameObject.AddComponent<Text>();
                label.font = font;
                label.fontSize = size;
                label.text = caption;
                label.color = Ink;
                label.alignment = TextAnchor.MiddleLeft;
                label.raycastTarget = false;
                return label;
            }

            var header = Panel("Growth", 0, 142, Lilac);
            Label(header, "局外养成", 54, 46, 12, 76);
            Label(header, "升级选项", 27, 48, 83, 43).color = new Color32(118, 61, 89, 255);
            Color32[] colors = { new Color32(226, 146, 70, 255), new Color32(91, 150, 214, 255),
                new Color32(99, 187, 167, 255) };
            for (int i = 0; i < colors.Length; i++)
            {
                var option = Panel("Option " + (i + 1), 164 + 132 * i, 112, Card);
                Label(option, "功能监修中", 34, 46, 9, 74);
                var line = Rect(option, "Accent", Vector2.up, Vector2.up);
                line.offsetMin = new Vector2(46, -88);
                line.offsetMax = new Vector2(150, -81);
                var strip = line.gameObject.AddComponent<Image>();
                strip.sprite = accent;
                strip.type = Image.Type.Sliced;
                strip.pixelsPerUnitMultiplier = 6;
                strip.color = colors[i];
            }
            var back = Panel("Return", 567, 85, Card, true);
            back.anchorMin = back.anchorMax = Vector2.one;
            back.offsetMin = new Vector2(-250, -652);
            back.offsetMax = new Vector2(0, -567);
            var caption = Label(back, "返回  Esc", 29, 32, 0, 85);
            caption.alignment = TextAnchor.MiddleCenter;
            var button = back.gameObject.AddComponent<WaveButton>();
            button.targetGraphic = back.GetComponent<Image>();
            button.onClick.AddListener(() => close());
        }

        static RectTransform Rect(Transform parent, string name, Vector2 min, Vector2 max)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = min;
            rect.anchorMax = max;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            return rect;
        }
    }
}
