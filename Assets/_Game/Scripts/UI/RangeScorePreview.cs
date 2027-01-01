using S.Battle;
using S.Battle.UI;
using UnityEngine;
using UnityEngine.UI;
using Rack = S.UI.RangeWeaponView.Rack;
using Slot = S.Battle.UI.BattlePauseView.Slot;
using static S.UI.RangeBoardUI;

namespace S.UI
{
    // One shared, non-interactive hover card for the whole table.
    internal sealed class RangeScorePreview
    {
        const float Width = 1220f;
        readonly RectTransform root;
        readonly BattleMenus menus;
        readonly Text missing;
        readonly Line first, second;

        sealed class Line
        {
            internal readonly RectTransform Row;
            readonly Text name;
            readonly Slot[] slots;

            internal Line(Transform parent, BattleSession game, int number)
            {
                Row = Box(parent, "Weapon " + number, 0, 0, 978, 76);
                name = Label(Row, "Weapon", -366, 0, 254, 53, 29, PartVisualLibrary.PlumInk);
                slots = new Slot[game.Run.Equipment.Length];
                for (int i = 0; i < slots.Length; i++)
                    slots[i] = RangeWeaponView.MakeSlot(game.Menus.StationTemplate, Row, i, -181 + i * 55, 2);
            }

            internal void Bind(Rack weapon, BattleMenus menus, float y)
            {
                Row.gameObject.SetActive(weapon.Items != null);
                if (weapon.Items == null) return;
                Row.anchoredPosition = new Vector2(0, y);
                name.text = GameText.Weapon(weapon.Frame);
                for (int i = 0; i < slots.Length; i++)
                {
                    bool active = i < weapon.Items.Length;
                    slots[i].root.gameObject.SetActive(active);
                    if (active) slots[i].Bind(weapon.Items[i], menus.PartVisuals);
                }
            }
        }

        internal RangeScorePreview(Transform parent, BattleSession game, Art art)
        {
            menus = game.Menus;
            root = Box(parent, "Gear preview", 0, 0, Width, 190);
            root.gameObject.SetActive(false);
            var group = root.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = group.interactable = false;
            var panel = root.gameObject.AddComponent<Image>();
            panel.sprite = art.backing;
            panel.raycastTarget = false;
            var shade = root.gameObject.AddComponent<Shadow>();
            shade.effectDistance = new Vector2(1, -6);
            shade.effectColor = new Color32(104, 37, 73, 89);
            var glass = Box(root, "Glass", 0, 0, 0, 0);
            glass.anchorMin = Vector2.zero;
            glass.anchorMax = Vector2.one;
            var overlay = glass.gameObject.AddComponent<Image>();
            overlay.sprite = art.glass;
            overlay.raycastTarget = false;
            missing = Label(root, "Empty", 0, 0, 900, 56, 28, PartVisualLibrary.RoseInk, key: "board.noGear");
            first = new Line(root, game, 1);
            second = new Line(root, game, 2);
        }

        internal void Show(float y, Rack primary, Rack secondary)
        {
            bool pair = secondary.Items != null;
            float height = pair ? 190 : 115;
            root.sizeDelta = new Vector2(Width, height);
            root.anchoredPosition = new Vector2(0, y + (y < -25 ? 1 : -1) * (height * .5f + 36));
            missing.gameObject.SetActive(primary.Items == null);
            first.Bind(primary, menus, pair ? 37 : 0);
            second.Bind(secondary, menus, -37);
            root.gameObject.SetActive(true);
        }

        internal bool Covers(float y) => Mathf.Abs(root.anchoredPosition.y - y) < root.sizeDelta.y * .5f;

        internal void Hide() => root.gameObject.SetActive(false);
    }
}
