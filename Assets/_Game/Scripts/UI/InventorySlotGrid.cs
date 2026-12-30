using System;
using UnityEngine;
using UnityEngine.UI;
using Slot = S.Battle.UI.BattlePauseView.Slot;

namespace S.Battle.UI
{
    internal static class InventorySlotGrid
    {
        internal static void EnsureCapacity(ref Slot[] slots, int capacity)
        {
            if (slots.Length >= capacity) return;
            var template = slots[0];
            int originalCount = slots.Length;
            Array.Resize(ref slots, capacity);
            for (int i = originalCount; i < capacity; i++)
            {
                var root = UnityEngine.Object.Instantiate(template.root, template.root.parent);
                root.SetSiblingIndex(slots[i - 1].root.GetSiblingIndex() + 1);
                root.name = "Slot " + (i + 1);
                slots[i] = new Slot
                {
                    root = root,
                    target = root.GetComponent<PartSlotTarget>(),
                    frame = root.Find("Quality").GetComponent<Image>(),
                    icon = root.Find("Part").GetComponent<Image>(),
                    levelText = root.GetComponentInChildren<Text>(true)
                };
            }
        }

        internal static void FitBagSlots(ref Slot[] slots, int capacity)
        {
            if (slots.Length >= capacity) return;
            var template = slots[0];
            var min = template.root.anchoredPosition;
            var max = min;
            foreach (var slot in slots)
            {
                min = Vector2.Min(min, slot.root.anchoredPosition);
                max = Vector2.Max(max, slot.root.anchoredPosition);
            }
            var topLeft = new Vector2(min.x, max.y);
            var size = template.root.rect.size;
            float width = max.x - min.x + size.x;
            float height = max.y - min.y + size.y;
            int rows = Mathf.Max(2, Mathf.RoundToInt(Mathf.Sqrt(capacity * height / width)));
            int columns = Mathf.CeilToInt((float)capacity / rows);
            var cell = new Vector2(width / columns, height / rows);
            float scale = Mathf.Min(1f, cell.x / size.x, cell.y / size.y) * .90f;
            var origin = topLeft + new Vector2(-size.x + cell.x, size.y - cell.y) * .5f;
            EnsureCapacity(ref slots, capacity);
            for (int i = 0; i < capacity; i++)
            {
                slots[i].root.localScale = Vector3.one * scale;
                int row = i / columns;
                slots[i].root.anchoredPosition = origin + new Vector2(i % columns * cell.x, -row * cell.y);
            }
        }
    }
}
