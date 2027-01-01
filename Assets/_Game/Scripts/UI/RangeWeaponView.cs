using System;
using S.Battle;
using S.Battle.UI;
using S.Core;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using Slot = S.Battle.UI.BattlePauseView.Slot;
using static S.UI.RangeBoardUI;

namespace S.UI
{
    // The loadout picker and the clear report inspect copies using the same slots and models.
    internal sealed class RangeWeaponView
    {
        internal readonly struct Rack
        {
            internal readonly Part Frame;
            internal readonly ChainItem[] Items;

            internal Rack(Part frame, ChainItem[] items)
            {
                Frame = frame;
                Items = items;
            }
        }

        const float DetailScale = 1.3f;
        readonly PartDetailView detail;
        readonly BattleMenus menus;
        readonly WeaponRow first, second;
        readonly Vector2 firstPosition;

        internal RangeWeaponView(RectTransform root, BattleSession game, Art art, float x, float top, float bottom,
            float zoom = 1f)
        {
            menus = game.Menus;
            var station = menus.StationTemplate;
            int capacity = game.Run.Equipment.Length;
            first = new WeaponRow(root, station, art, 1, capacity);
            second = new WeaponRow(root, station, art, 2, capacity);
            firstPosition = new Vector2(x, top);
            second.Root.anchoredPosition = new Vector2(x, bottom);
            first.Root.localScale = second.Root.localScale = Vector3.one * zoom;

            // Place tooltips to either side of the target, clear of the header and action.
            var area = Box(root, "Detail area", x, 22, 860, 410);
            area.localScale = Vector3.one * (DetailScale / root.parent.localScale.x);
            detail = Object.Instantiate(station.detail, area, false);
            detail.gameObject.SetActive(false);
        }

        internal void Show(Rack primary, Rack secondary = default)
        {
            detail.gameObject.SetActive(false);
            first.Root.gameObject.SetActive(primary.Items != null);
            bool pair = secondary.Items != null;
            second.Root.gameObject.SetActive(pair);
            if (primary.Items == null) return;
            first.Root.anchoredPosition = pair ? firstPosition : new Vector2(firstPosition.x, 15);
            var gun1 = first.Show(primary, menus, detail);
            var gun2 = pair ? second.Show(secondary, menus, detail) : null;
            detail.BindEquipment(gun1, first.Slots, gun2, pair ? second.Slots : null);
        }

        internal static Slot MakeSlot(UpgradeStationView station, Transform parent, int index, float x, float y)
        {
            var cell = Object.Instantiate(station.equipment[index].root, parent, false);
            cell.name = "Slot " + (index + 1);
            cell.anchoredPosition = new Vector2(x, y);
            cell.localScale = Vector3.one * .78f;
            var slot = new Slot
            {
                root = cell, target = cell.GetComponent<PartSlotTarget>(),
                icon = cell.Find("Part").GetComponent<Image>(),
                frame = cell.Find("Quality").GetComponent<Image>(),
                levelText = cell.GetComponentInChildren<Text>(true)
            };
            slot.icon.rectTransform.sizeDelta = Vector2.one * 61f;
            LanguageFonts.ApplyButton(slot.levelText);
            slot.levelText.fontSize = 17;
            slot.levelText.rectTransform.anchoredPosition = Vector2.down * 27f;
            return slot;
        }

        // Read-only copies of the workbench model and slots. No drag source or live rack
        // is bound, so hovering and rotating a preview cannot edit the player's weapons.
        sealed class WeaponRow
        {
            internal readonly RectTransform Root;
            readonly StationWeaponPreview preview;
            readonly Text title, cores, count;
            internal readonly Slot[] Slots;

            internal WeaponRow(Transform parent, UpgradeStationView station, Art art, int number, int capacity)
            {
                var row = Root = Box(parent, "Weapon " + number, 0, 0, 938, 158);
                art.Tray(row, 0, 938, 167, .88f);
                preview = Object.Instantiate(station.preview, row, false);
                preview.gameObject.SetActive(true);
                ((RectTransform)preview.transform).anchoredPosition = new Vector2(-329, 0);
                preview.transform.localScale = Vector3.one * .83f;
                // The station texture includes room for the orbit camera. Keep only
                // the original inspection rect interactive, including while dragging.
                preview.picture.raycastTarget = false;
                preview.picture.rectTransform.sizeDelta *= 2.42f;
                var ink = PartVisualLibrary.PlumInk;
                var accent = PartVisualLibrary.RoseInk;
                title = Label(row, "Weapon", -107, 35, 194, 51, 31, ink, TextAnchor.MiddleLeft);
                cores = Label(row, "Cores", 162, 33, 319, 48, 23, accent, TextAnchor.MiddleLeft);
                count = art.Counter(row, "Slots", 379, 33, 92, 45, 21, accent, TextAnchor.MiddleRight);
                Slots = new Slot[capacity];
                for (int i = 0; i < capacity; i++)
                    Slots[i] = MakeSlot(station, row, i, -179 + 52.6f * i, -34);
            }

            internal GunRuntime Show(Rack weapon, BattleMenus menus, PartDetailView detail)
            {
                var rack = weapon.Items;
                var coreNames = new System.Collections.Generic.List<string>();
                int used = 0;
                for (int i = 0; i < Slots.Length; i++)
                {
                    var slot = Slots[i];
                    slot.root.gameObject.SetActive(i < rack.Length);
                    var item = i < rack.Length ? rack[i] : null;
                    slot.Bind(item, menus.PartVisuals);
                    slot.target.Bind(detail, item, index: i);
                    if (item == null) continue;
                    used++;
                    if (Parts.IsBullet(item.Kind)) coreNames.Add(GameText.PartName(item.Kind));
                }
                title.text = GameText.Weapon(weapon.Frame);
                cores.text = string.Join(" · ", coreNames);
                count.text = $"{used}/{rack.Length}";
                bool staff = weapon.Frame is Part.LilyBellStaffFrame or Part.CrescentStaffFrame;
                preview.picture.rectTransform.localRotation = Quaternion.Euler(0, 0, staff ? -50 : 0);
                preview.Detail = detail;
                preview.Show(Array.Find(menus.WeaponChoices, w => w && w.Frame == weapon.Frame));
                return new GunRuntime(rack, weapon.Frame);
            }
        }
    }
}
