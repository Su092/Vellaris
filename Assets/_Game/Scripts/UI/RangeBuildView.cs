using System;
using S.Battle;
using S.Battle.UI;
using UnityEngine;
using UnityEngine.UI;
using static S.UI.RangeBoardUI;

namespace S.UI
{
    internal sealed class RangeBuildView
    {
        readonly BattleSession range;
        readonly RectTransform root;
        readonly Text name, status;
        readonly Button[] choices;
        readonly Image[] badges;
        readonly RangeWeaponView weapons;
        RangeBuild selected;

        internal RangeBuildView(RectTransform content, Button template, BattleSession game, Art art, Action close)
        {
            range = game;
            var ink = PartVisualLibrary.PlumInk;
            var accent = PartVisualLibrary.RoseInk;
            root = Box(content, "Loadouts", 0, 0, 1420, 800);
            root.gameObject.SetActive(false);
            Label(root, "Title", -452, 289, 304, 65, 40, ink, key: "board.builds");
            choices = new Button[RangeBuild.All.Length];
            badges = new Image[choices.Length];
            for (int i = 0; i < choices.Length; i++)
            {
                var item = RangeBuild.All[i];
                var button = choices[i] = Action(root, template, item.Id, "board." + item.Id, -452, 196 - i * 89);
                var face = (RectTransform)button.transform.Find("Face");
                ((RectTransform)button.transform).sizeDelta = face.sizeDelta = new Vector2(268, 77);
                var text = button.GetComponentInChildren<Text>(true);
                text.rectTransform.anchoredPosition = new Vector2(25, 1);
                text.rectTransform.sizeDelta = new Vector2(183, 50);
                badges[i] = Picture(face, "Core", -90, 0, 58, null);
                button.onClick.AddListener(() => Select(item));
            }
            name = Label(root, "Selected build", -63, 287, 410, 70, 43, ink, TextAnchor.MiddleLeft);
            status = Label(root, "Equipped", 394, 283, 221, 50, 25, accent, TextAnchor.MiddleRight, "board.equipped");
            weapons = new RangeWeaponView(root, game, art, 166, 125, -73);
            var apply = Action(root, template, "Equip", "board.apply", 468, -253, 1.2f);
            apply.onClick.AddListener(() =>
            {
                if (!root.gameObject.activeInHierarchy) return;
                range.ApplyRoomBuild(selected);
                close();
            });
        }

        internal void Open()
        {
            root.gameObject.SetActive(true);
            var current = RangeBuild.Equipped(range);
            for (int i = 0; i < badges.Length; i++)
                PartVisualLibrary.BindIcon(badges[i], range.Menus.PartVisuals, RangeBuild.All[i].Primary.Cores[0]);
            var initial = current ?? RangeBuild.All[0];
            Select(initial);
            MenuNavigation.Open(choices[Array.IndexOf(RangeBuild.All, initial)]);
        }

        void Select(RangeBuild item)
        {
            selected = item;
            name.text = item.Name;
            status.gameObject.SetActive(item == RangeBuild.Equipped(range));
            for (int i = 0; i < choices.Length; i++)
            {
                bool active = RangeBuild.All[i] == item;
                choices[i].targetGraphic.color = active ? Color.white : new Color32(213, 202, 221, 255);
                choices[i].transform.localScale = Vector3.one * (active ? 1.05f : .96f);
            }
            RangeWeaponView.Rack Copy(RangeBuild.Weapon spec) =>
                new(spec.Frame, spec.CreateRack(spec.Slots.Length, item.Level));
            weapons.Show(Copy(item.Primary), Copy(item.Secondary));
        }

        internal void Hide() => root.gameObject.SetActive(false);
    }
}
