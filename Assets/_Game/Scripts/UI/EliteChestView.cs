using System;
using System.Collections.Generic;
using S.Core;
using UnityEngine;
using UnityEngine.UI;

namespace S.Battle.UI
{
    public sealed class EliteChestView : MonoBehaviour
    {
        static readonly Color Ink = PartVisualLibrary.PlumInk;
        static readonly Color Cream = new Color32(255, 245, 220, 255);
        static readonly Color Mint = new Color32(190, 231, 207, 255);
        static readonly Color Muted = new Color32(118, 82, 98, 255);

        Font font;
        BattleItemChoiceView library;
        RectTransform layout;
        RectTransform rewardLayout;
        BattleItemChoiceView rewardChoices;
        Button reopenReward;
        RectTransform replacementLayout;
        Part[] lastOffers;
        bool lastReplacing;

        internal static EliteChestView Create(Transform parent, Font font, BattleItemChoiceView library)
        {
            var root = new GameObject("Elite chest", typeof(RectTransform), typeof(Image), typeof(EliteChestView));
            var rect = (RectTransform)root.transform;
            rect.gameObject.layer = parent.gameObject.layer;
            rect.SetParent(parent, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            root.GetComponent<Image>().color = Color.clear;
            var view = root.GetComponent<EliteChestView>();
            view.font = font;
            view.library = library;
            return view;
        }

        void LateUpdate()
        {
            if (!layout) return;
            var area = ((RectTransform)transform).rect.size;
            layout.localScale = Vector3.one * Mathf.Min(area.x / layout.sizeDelta.x, area.y / layout.sizeDelta.y);
        }

        void OnDisable()
        {
            lastOffers = null;
            if (reopenReward) reopenReward.gameObject.SetActive(false);
        }

        // Boss rewards are mandatory. Keep the current offers and picks until confirmed.
        internal void CollapseBossReward(BattleSession game)
        {
            if (!reopenReward)
                reopenReward = ActionButton(rewardLayout, "继续选择首领奖励", 0, -390, 340, () =>
                {
                    reopenReward.gameObject.SetActive(false);
                    rewardChoices.ShowChest(game);
                });
            rewardChoices.Hide();
            reopenReward.gameObject.SetActive(true);
            S.UI.MenuNavigation.Open(reopenReward);
        }

        internal void Show(BattleSession game, BattleHeldWeapon[] catalog)
        {
            gameObject.SetActive(true);
            bool replacing = game.ReplacingGun || game.ReplacingParts;
            if (lastOffers == game.Offers && lastReplacing == replacing) return;
            lastOffers = game.Offers;
            lastReplacing = replacing;

            if (!replacing)
            {
                if (replacementLayout) replacementLayout.gameObject.SetActive(false);
                if (!rewardLayout)
                {
                    rewardLayout = Node(transform, "Reward layout", 0f, 0f, 1920f, 1080f);
                    rewardChoices = Instantiate(library, rewardLayout, false);
                }
                rewardLayout.gameObject.SetActive(true);
                layout = rewardLayout;
                rewardChoices.ShowChest(game);
            }
            else
            {
                if (rewardLayout) rewardLayout.gameObject.SetActive(false);
                if (replacementLayout)
                {
                    replacementLayout.gameObject.SetActive(false);
                    Destroy(replacementLayout.gameObject);
                }
                S.UI.MenuNavigation.Open();
                replacementLayout = Node(transform, "Replacement layout", 0f, 0f, 1600f, 900f);
                layout = replacementLayout;
                if (game.ReplacingParts)
                {
                    ShowBagReplacement(game);
                    LateUpdate();
                    return;
                }
                Label(layout, "替换武器", -495f, 305f, 470f, 90f, 62, Cream);
                WeaponCard(game, game.ChestGun, -480, true);
                int index = 0;
                foreach (var gun in catalog)
                    if (game.CanSelectWeapon(gun)) WeaponCard(game, gun, 20 + 453 * index++, false);
                ActionButton(layout, "返回宝箱", 0f, -325f, 245f, game.CancelReplacement);
                S.UI.ProgressionPanel.CloseButton(layout, game.CancelReplacement);
            }
            LateUpdate();
        }

        void ShowBagReplacement(BattleSession game)
        {
            Fill(layout, "Paper", 0, 0, 1470, 770, Cream);
            int need = 2 - game.Run.FreeBagSlots;
            Label(layout, $"还需腾出 {need} 格，请选择要替换的配件", 0, 306, 1350, 72, 46, Ink);
            var names = new List<string>();
            for (int i = 0; i < game.Offers.Length; i++)
                if (game.ChestSelected[i]) names.Add(Parts.Name(game.Offers[i]) + " Lv.1");
            Label(layout, "获得  " + string.Join("    ", names), 0, 223, 1320, 56, 31, Ink);
            var selected = new List<BagReplacement>();
            var bag = game.Run.Bag;
            var discard = Node(layout, "Replace preview", 0, -179, 1300, 55).gameObject.AddComponent<Text>();
            discard.font = font;
            discard.color = Ink;
            discard.fontSize = 30;
            discard.alignment = TextAnchor.MiddleCenter;
            var confirm = ActionButton(layout, "确认替换并领取", 380, -293, 320,
                () => game.ConfirmBoss(selected.ToArray()), false);
            ActionButton(layout, "返回选卡", -380, -293, 280, game.CancelPartReplacement);
            S.UI.ProgressionPanel.CloseButton(layout, game.CancelPartReplacement);
            ActionButton(layout, "整理与合成", 0, -293, 280, game.ArrangeBossBag);
            int rows = (bag.Length + 4) / 5;
            float height = 300f / rows;
            for (int i = 0; i < bag.Length; i++)
            {
                int index = i;
                var item = bag[i];
                if (item == null) continue;
                var face = Fill(layout, "Bag " + i, (i % 5 - 2) * 270, 175 - (i / 5 + .5f) * height, 249, height - 10, Mint);
                var button = face.gameObject.AddComponent<Button>();
                button.targetGraphic = face;
                Label(face.transform, $"{Parts.Name(item.Kind)}  Lv.{item.Level}", 0, 0, 244, height - 12, 25, Ink);
                button.onClick.AddListener(() =>
                {
                    int found = selected.FindIndex(slot => slot.Index == index);
                    if (found >= 0) selected.RemoveAt(found);
                    else if (selected.Count < need) selected.Add(new BagReplacement(index, item));
                    else return;
                    face.color = found >= 0 ? Mint : new Color32(249, 168, 151, 255);
                    confirm.interactable = selected.Count == need;
                    discard.text = "将移除  " + string.Join("    ", selected.ConvertAll(slot =>
                        Parts.Name(bag[slot.Index].Kind) + " Lv." + bag[slot.Index].Level));
                });
            }
        }

        void WeaponCard(BattleSession game, BattleHeldWeapon weapon, int x, bool incoming)
        {
            var card = CardAt(x, 1f);
            BindWeapon(card, weapon, "");
            card.descText.rectTransform.anchoredPosition += Vector2.up * 36f;
            card.button.enabled = false;
            if (incoming)
            {
                card.cardBase.color = Mint;
                return;
            }
            int overflow = RunState.Overflow(game.RackFor(weapon), game.ChestGun.Round.CorePart);
            int free = game.Run.FreeBagSlots - game.SelectedParts;
            bool room = overflow <= free;
            ActionButton(card.root.transform, room ? "替换" : $"背包还缺 {overflow - free} 格",
                0f, -196f, 220f, () => game.ReplaceGun(weapon), room);
        }

        BattleItemChoiceView.CardSlot CardAt(float x, float scale)
        {
            var card = library.CloneCard(layout);
            var rect = (RectTransform)card.root.transform;
            rect.anchoredPosition = new Vector2(x, -10f);
            rect.localScale = Vector3.one * scale;
            rect.localRotation = Quaternion.identity;
            return card;
        }

        internal static void BindWeapon(BattleItemChoiceView.CardSlot card, BattleHeldWeapon weapon, string tag)
        {
            card.nameText.text = BattlePauseView.WeaponName(weapon.Round.pattern);
            card.tagText.text = tag;
            card.descText.text = PartDetailView.GunDescription(weapon.Round.CorePart);
            card.descText.alignment = TextAnchor.UpperCenter;
            card.iconFrame.enabled = false;
            card.iconImage.enabled = false;
            card.levelText.enabled = false;
            foreach (var mark in card.rarityMarks) mark.gameObject.SetActive(false);
            foreach (var dot in card.scopeDots) dot.gameObject.SetActive(false);
            Model(card.root.transform, weapon, 0f, 138f, 254f, 143f);
        }

        static void Model(Transform parent, BattleHeldWeapon weapon, float x, float y, float w, float h)
        {
            var existing = parent.Find("Weapon preview");
            if (existing && existing.TryGetComponent<StationWeaponPreview>(out var reused))
            {
                reused.Show(weapon);
                return;
            }
            var mount = Node(parent, "Weapon preview", x, y, w, h);
            var preview = mount.gameObject.AddComponent<StationWeaponPreview>();
            preview.picture = Node(mount, "Model", 0f, 0f, w, h).gameObject.AddComponent<RawImage>();
            preview.picture.raycastTarget = false;
            preview.Show(weapon);
        }

        Button ActionButton(Transform parent, string caption, float x, float y, float width, Action action, bool enabled = true)
        {
            bool footer = parent == layout;
            var face = Fill(parent, caption, x, y, width, 52f, footer ? Cream : enabled ? Ink : Muted);
            var button = face.gameObject.AddComponent<Button>();
            button.targetGraphic = face;
            button.interactable = enabled;
            button.onClick.AddListener(() => action());
            Label(face.transform, caption, 0f, 0f, width - 8f, 48f, 24, footer ? Ink : Cream);
            return button;
        }

        void Label(Transform parent, string caption, float x, float y, float w, float h, int size, Color color)
        {
            var label = Node(parent, "Caption", x, y, w, h).gameObject.AddComponent<Text>();
            label.font = font;
            label.fontSize = size;
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = size - 5;
            label.resizeTextMaxSize = size;
            label.alignment = TextAnchor.MiddleCenter;
            label.raycastTarget = false;
            label.color = color;
            label.text = caption;
        }

        static Image Fill(Transform parent, string name, float x, float y, float w, float h, Color color)
        {
            var image = Node(parent, name, x, y, w, h).gameObject.AddComponent<Image>();
            image.color = color;
            return image;
        }

        static RectTransform Node(Transform parent, string name, float x, float y, float w, float h)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.gameObject.layer = parent.gameObject.layer;
            rect.SetParent(parent, false);
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(w, h);
            return rect;
        }
    }
}
