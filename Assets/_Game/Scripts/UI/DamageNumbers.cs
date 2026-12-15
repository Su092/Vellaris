using UnityEngine;
using UnityEngine.UI;

namespace S.Battle.UI
{
    // Bounded ring so rapid and area hits can't grow the canvas indefinitely.
    internal sealed class DamageNumbers
    {
        struct Entry
        {
            public Text label;
            public Vector3 point;
            public float start;
        }

        const float Life = .72f;
        readonly Entry[] entries = new Entry[48];
        readonly RectTransform parent;
        readonly Font font;
        int next;

        internal DamageNumbers(RectTransform parent, Font font)
        {
            this.parent = parent;
            this.font = font;
        }

        internal void Show(Vector3 point, float amount, int size)
        {
            ref var item = ref entries[next];
            next = (next + 1) % entries.Length;
            if (!item.label)
            {
                var rect = S.UI.MenuSettingsPanel.Place(parent, "伤害数字", 0, 0, 200, 80);
                var label = item.label = rect.gameObject.AddComponent<Text>();
                label.font = font;
                label.alignment = TextAnchor.MiddleCenter;
                label.horizontalOverflow = HorizontalWrapMode.Overflow;
                label.verticalOverflow = VerticalWrapMode.Overflow;
                label.raycastTarget = false;
                label.color = new Color32(255, 245, 207, 255);
                var outline = rect.gameObject.AddComponent<Outline>();
                outline.effectColor = new Color32(55, 23, 48, 235);
                outline.effectDistance = new Vector2(1.6f, -1.6f);
            }
            item.point = point;
            item.start = Time.time;
            item.label.fontSize = size == 1 ? 26 : 44;
            item.label.text = amount.ToString(amount < 1 ? "0.##" : "0.#");
            item.label.enabled = true;
        }

        internal void Tick(Camera camera)
        {
            for (int i = 0; i < entries.Length; i++)
            {
                ref var item = ref entries[i];
                if (!item.label || !item.label.enabled) continue;
                float t = (Time.time - item.start) / Life;
                Vector3 view = camera.WorldToViewportPoint(item.point);
                if (t >= 1 || view.z <= 0f) { item.label.enabled = false; continue; }
                item.label.rectTransform.anchorMin = item.label.rectTransform.anchorMax = (Vector2)view;
                item.label.rectTransform.anchoredPosition = new Vector2((i % 3 - 1) * 42, 30 + 95 * t);
                item.label.canvasRenderer.SetAlpha(Mathf.Clamp01((1 - t) * 3));
            }
        }

        internal void Clear()
        {
            foreach (var entry in entries) if (entry.label) entry.label.enabled = false;
        }
    }
}
