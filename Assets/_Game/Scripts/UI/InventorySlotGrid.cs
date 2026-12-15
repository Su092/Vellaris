using System;
using UnityEngine;
using UnityEngine.UI;
using Slot = S.Battle.UI.BattlePauseView.Slot;

namespace S.Battle.UI
{
    internal static class InventorySlotGrid
    {
        internal static void FitBagSlots(ref Slot[] slots, int capacity, bool practice = false)
        {
            if (slots.Length >= capacity) return;
            var template = slots[0];
            var topLeft = template.root.anchoredPosition;
            var lastColumn = slots[7].root.anchoredPosition;
            var bottomLeft = slots[8].root.anchoredPosition;
            var size = template.root.rect.size;
            float width = lastColumn.x - topLeft.x + size.x;
            float height = topLeft.y - bottomLeft.y + size.y;
            if (practice)
            {
                // Use the broad centre of the station tray for the complete catalogue.
                width += 150;
                height += 32;
                topLeft += new Vector2(-75, 29);
            }
            int rows = Mathf.Max(2, Mathf.RoundToInt(Mathf.Sqrt(capacity * height / width)));
            int columns = Mathf.CeilToInt((float)capacity / rows);
            var cell = new Vector2(width / columns, height / rows);
            float scale = Mathf.Min(1f, cell.x / size.x, cell.y / size.y) * .90f;
            var origin = topLeft + new Vector2(-size.x + cell.x, size.y - cell.y) * .5f;
            int originalCount = slots.Length;
            Array.Resize(ref slots, capacity);
            for (int i = 0; i < capacity; i++)
            {
                if (i >= originalCount)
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
                slots[i].root.localScale = Vector3.one * scale;
                int row = i / columns;
                int used = Mathf.Min(columns, capacity - row * columns);
                float inset = practice ? (columns - used) * .5f : 0f;
                slots[i].root.anchoredPosition = origin + new Vector2((i % columns + inset) * cell.x, -row * cell.y);
            }
        }
    }
}
