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
        [SerializeField] RectTransform rewardLayout, replacementPrefab;
        [SerializeField] BattleItemChoiceView rewardChoices;
        [SerializeField] Button reopenReward;
        RectTransform replacementLayout;
        Part[] lastOffers;
        bool lastReplacing;

        internal EliteChestView Create(Transform parent, Font font, BattleItemChoiceView library)
        {
            var view = Instantiate(this, parent, false);
            view.name = "Elite chest";
            LocalizedText.Button(view.reopenReward, "reward.reopen");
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
            reopenReward.onClick.RemoveAllListeners();
            reopenReward.onClick.AddListener(() =>
            {
                S.UI.BattleLiquidPreview.BeforeOpen(this);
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
            // Switching between picks and replacements does not change the battle screen.
            if (lastOffers == game.Offers && lastReplacing != replacing)
                S.UI.BattleLiquidPreview.BeforeOpen(this);
            lastOffers = game.Offers;
            lastReplacing = replacing;

            if (!replacing)
            {
                if (replacementLayout) replacementLayout.gameObject.SetActive(false);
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
                replacementLayout = Instantiate(replacementPrefab, transform, false);
                replacementLayout.name = "Replacement layout";
                layout = replacementLayout;
                LocalizedText.Bind(layout, "Weapon title", "reward.replaceWeapon");
                LocalizedText.Bind(layout, "返回宝箱/Face/Label", "reward.back");
                var cancel = layout.Find("CloseButton").GetComponent<Button>();
                layout.Find("Weapon title").gameObject.SetActive(!game.ReplacingParts);
                layout.Find("返回宝箱").gameObject.SetActive(!game.ReplacingParts);
                layout.Find("Paper").gameObject.SetActive(game.ReplacingParts);
                if (game.ReplacingParts)
                {
                    cancel.onClick.AddListener(game.CancelPartReplacement);
                    ShowBagReplacement(game);
                    LateUpdate();
                    return;
                }
                cancel.onClick.AddListener(game.CancelReplacement);
                WeaponCard(game, game.ChestGun, -480, true);
                int index = 0;
                foreach (var gun in catalog)
                    if (game.CanSelectWeapon(gun)) WeaponCard(game, gun, 20 + 453 * index++, false);
                layout.Find("返回宝箱").GetComponent<Button>().onClick.AddListener(game.CancelReplacement);
            }
            LateUpdate();
        }

        void ShowBagReplacement(BattleSession game)
        {
            int need = 2 - game.Run.FreeBagSlots;
            Label(layout, Loc.Format("reward.makeSpace", need), 0, 306, 1350, 72, 46, Ink);
            var names = new List<string>();
            for (int i = 0; i < game.Offers.Length; i++)
                if (game.ChestSelected[i]) names.Add(GameText.PartName(game.Offers[i]) + " Lv.1");
            Label(layout, Loc.Format("reward.get", string.Join("    ", names)), 0, 223, 1320, 56, 31, Ink);
            var selected = new List<BagReplacement>();
            var bag = game.Run.Bag;
            var discard = Node(layout, "Replace preview", 0, -179, 1300, 55).gameObject.AddComponent<Text>();
            LanguageFonts.Apply(discard);
            discard.resizeTextForBestFit = true;
            discard.resizeTextMaxSize = 30;
            discard.resizeTextMinSize = 16;
            discard.color = Ink;
            discard.fontSize = 30;
            discard.alignment = TextAnchor.MiddleCenter;
            var confirm = ActionButton(layout, "reward.replaceClaim", 380, -293, 320,
                () => game.ConfirmBoss(selected.ToArray()), false);
            ActionButton(layout, "reward.cards", -380, -293, 280, game.CancelPartReplacement);
            ActionButton(layout, "reward.arrange", 0, -293, 280, game.ArrangeBossBag);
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
                Label(face.transform, $"{GameText.PartName(item.Kind)}  Lv.{item.Level}", 0, 0, 244, height - 12, 25, Ink);
                button.onClick.AddListener(() =>
                {
                    int found = selected.FindIndex(slot => slot.Index == index);
                    if (found >= 0) selected.RemoveAt(found);
                    else if (selected.Count < need) selected.Add(new BagReplacement(index, item));
                    else return;
                    face.color = found >= 0 ? Mint : new Color32(249, 168, 151, 255);
                    confirm.interactable = selected.Count == need;
                    discard.text = Loc.Format("reward.discard", string.Join("    ", selected.ConvertAll(slot =>
                        GameText.PartName(bag[slot.Index].Kind) + " Lv." + bag[slot.Index].Level)));
                });
            }
        }

        void WeaponCard(BattleSession game, BattleHeldWeapon weapon, int x, bool incoming)
        {
            var card = CardAt(x, .83f);
            BindWeapon(card, weapon, BattleItemChoiceView.Detailed, replacing: true);
            card.button.enabled = false;
            if (incoming)
            {
                card.cardBase.color = Mint;
                return;
            }
            int overflow = RunState.Overflow(game.RackFor(weapon), game.ChestGun.Frame);
            int free = game.Run.FreeBagSlots - game.SelectedParts;
            bool room = overflow <= free;
            ActionButton(card.root.transform, room ? "reward.replace" : "reward.missing",
                0f, -207f, 220f, () => game.ReplaceGun(weapon), room, overflow - free);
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

        internal static void BindWeapon(BattleItemChoiceView.CardSlot card, BattleHeldWeapon weapon, bool detailed, bool replacing = false)
        {
            LanguageFonts.Apply(card.nameText);
            LanguageFonts.Apply(card.descText);
            card.nameText.text = BattlePauseView.WeaponName(weapon.Frame);
            card.tagText.text = string.Empty;
            card.descText.text = PartDetailView.GunDescription(weapon.Frame);
            card.descText.alignment = TextAnchor.MiddleCenter;
            card.descText.horizontalOverflow = HorizontalWrapMode.Wrap;
            card.descText.verticalOverflow = VerticalWrapMode.Truncate;
            // Leave the name and model anchors intact. Reserve the footer for the swap button.
            const int sample = PartCardBinder.TextSampling;
            card.descText.rectTransform.anchoredPosition = new Vector2(0f, replacing ? -45f : -54f);
            card.descText.rectTransform.sizeDelta = new Vector2(324f, replacing ? 104f : 122f) * sample;
            card.weaponEffect.rectTransform.anchoredPosition = new Vector2(0f, replacing ? -138f : -170f);
            card.weaponEffect.rectTransform.sizeDelta = new Vector2(324f, replacing ? 74f : 100f) * sample;
            card.weaponEffect.gameObject.SetActive(true);
            SetEffect(card, weapon.Frame, detailed);
            if (card.descriptionSize > 0) card.descText.fontSize = card.descriptionSize;
            card.descText.resizeTextForBestFit = true;
            card.descText.resizeTextMinSize = 16 * PartCardBinder.TextSampling;
            card.descText.resizeTextMaxSize = card.descText.fontSize;
            card.iconFrame.enabled = false;
            PartVisualLibrary.BindIcon(card.iconImage, null, null);
            card.levelText.enabled = false;
            foreach (var mark in card.rarityMarks) mark.gameObject.SetActive(false);
            foreach (var dot in card.scopeDots) dot.gameObject.SetActive(false);
            Model(card.root.transform, weapon, 0f, 138f, 254f, 143f);
        }

        internal static void SetEffect(BattleItemChoiceView.CardSlot card, Part frame, bool detailed)
        {
            var effect = card.weaponEffect;
            LanguageFonts.Apply(effect);
            effect.text = GameText.WeaponEffect(frame, detailed);
            PartCardBinder.FitDescription(effect, effect.text, 22, PartCardBinder.TextSampling);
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

        Button ActionButton(Transform parent, string key, float x, float y, float width, Action action, bool enabled = true, int missing = 0)
        {
            bool footer = parent == layout;
            string caption = missing > 0 ? Loc.Format(key, missing) : Loc.T(key);
            var face = Fill(parent, Loc.Source(key), x, y, width, 52f, footer ? Cream : enabled ? Ink : Muted);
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
            label.font = Loc.Current == GameLanguage.English ? LanguageFonts.For(Loc.Current) : font;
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
