using System;
using S.Core;
using S.UI;
using UnityEngine;
using UnityEngine.UI;

namespace S.Battle.UI
{
    public sealed class ShopView : MonoBehaviour
    {
        static readonly Color Cream = PartVisualLibrary.IvoryInk;
        static readonly Color Plum = PartVisualLibrary.PlumInk;
        static readonly Color Mint = new Color32(185, 230, 201, 255);

        sealed class Offer
        {
            public PartSlotTarget target;
            public Button purchase;
            public Image frame, art;
            public Text price;
            public ChainItem item;
        }

        BattleSession game;
        IPartVisualProvider library;
        Font font;
        Sprite pill;
        RectTransform layout;
        PartDetailView detail;
        Button refresh;
        Offer[] offers;
        UiPressAnimator pressAnimator;

        internal static ShopView Create(Transform parent, BattleSession game, IPartVisualProvider library,
            Font font, Sprite platform, Sprite refreshArt, Sprite pill, PartDetailView detailPrefab)
        {
            var root = new GameObject("Water shop", typeof(RectTransform), typeof(Image), typeof(ShopView));
            var rect = (RectTransform)root.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            root.GetComponent<Image>().color = new Color32(96, 72, 90, 155);
            var view = root.GetComponent<ShopView>();
            view.game = game;
            view.library = library;
            view.font = font;
            view.pill = pill;
            view.Build(platform, refreshArt, detailPrefab);
            return view;
        }

        void Build(Sprite platform, Sprite refreshArt, PartDetailView detailPrefab)
        {
            layout = Node(transform, "Shop layout", 0f, 0f, 1600f, 900f);
            storefront = Node(layout, "Storefront", 0, 0, 1600, 900);
            Label(storefront, "水源商店", -132f, 264f, 750f, 82f, 54, Cream);
            var stone = Artwork(storefront, "Floating stone", platform, -132f, -35f, 1110f, 181f);
            var row = Node(stone.transform, "Merchandise", 0f, 95f, stone.rectTransform.rect.width, 212f);
            var arrangement = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            arrangement.childAlignment = TextAnchor.MiddleCenter;
            arrangement.spacing = 24f;
            arrangement.childControlWidth = arrangement.childControlHeight = false;
            arrangement.childForceExpandWidth = arrangement.childForceExpandHeight = false;
            detail = Instantiate(detailPrefab, layout, false);
            detail.gameObject.SetActive(false);
            offers = new Offer[game.ActiveShop.Count];
            for (int i = 0; i < offers.Length; i++)
                offers[i] = CreateOffer(row, i);
            refresh = Action(storefront, "Restock", 571f, 100f, 124f, 124f, refreshArt, Color.white);
            BindPress(refresh, Restock);
            Label(storefront, "刷新商品", 571f, 8f, 240f, 50f, 31, Cream);
            var cost = Artwork(storefront, "Refresh cost", pill, 571f, -41f, 108f, 48f);
            StylePill(cost);
            Artwork(cost.transform, "Currency", game.Hud.WaterIcon, -18f, 0f, 47f, 47f);
            Label(cost.transform, RunState.ShopStock.RefreshCost.ToString(), 20f, 0f, 46f, 46f, 29, Plum);
            var leave = Action(storefront, "离开商店", 571f, -162f, 205f, 60f, pill, Cream);
            Label(leave.targetGraphic.transform, "离开商店", 0f, 0f, 190f, 58f, 28, Plum);
            BindPress(leave, game.Resume);
            ProgressionPanel.CloseButton(storefront, game.Resume);
            BuildMergePanel();
            detail.transform.SetAsLastSibling();
        }

        RectTransform storefront, mergePanel;
        readonly BagReplacement[] selected = new BagReplacement[3];
        int selectedCount;
        BattlePauseView.Slot[] bagSlots;
        readonly BattlePauseView.Slot[] ingredients = new BattlePauseView.Slot[3];
        Button[] bagButtons;
        Button mergeButton;
        Text mergeOdds, mergeHint, mergeRefund, mergeResult;

        Button LabeledButton(RectTransform parent, string caption, float x, float y, float width, Action action)
        {
            var button = Action(parent, caption, x, y, width, 66f, pill, Cream);
            Label(button.targetGraphic.transform, caption, 0, 0, width - 12, 60, 29, Plum);
            BindPress(button, action);
            return button;
        }

        void BuildMergePanel()
        {
            LabeledButton(storefront, "随机三合一", -132, -215, 258, () => ShowMerge(true));
            mergePanel = Node(layout, "Shop merge", 0, 0, 1460, 770);
            var panel = mergePanel.gameObject.AddComponent<Image>();
            panel.color = new Color32(65, 33, 54, 242);
            Label(mergePanel, "随机三合一", 0, 320, 700, 76, 50, Cream);
            Label(mergePanel, "从背包选择 3 件同等级的子弹或 3 件同等级的配件，随机获得同类高一级物品",
                0, 249, 1400, 52, 27, Cream);
            Artwork(mergePanel, "Divider", null, 30, -12, 2, 426).color = new Color(1, 1, 1, .2f);

            int size = game.Run.Bag.Length;
            int columns = Mathf.Max(5, Mathf.CeilToInt(Mathf.Sqrt(size * 1.6f)));
            int rows = Mathf.CeilToInt((float)size / columns);
            float step = Mathf.Min(136f, 680f / columns, 432f / rows);
            bagSlots = new BattlePauseView.Slot[size];
            bagButtons = new Button[size];
            for (int i = 0; i < size; i++)
            {
                int index = i;
                float x = -345 + (i % columns - (columns - 1) * .5f) * step;
                float y = -12 + ((rows - 1) * .5f - i / columns) * step;
                bagSlots[i] = MergeSlot("Bag " + i, x, y, () => ToggleMaterial(index), out bagButtons[i]);
                bagSlots[i].root.localScale = Vector3.one * (step / 136f);
            }
            Label(mergePanel, "点击选取或取消  ·  满级和已融合物品不可用", -345, -292, 710, 55, 25, Mint);

            mergeOdds = Label(mergePanel, "", 370, 160, 620, 60, 33, Mint);
            for (int i = 0; i < ingredients.Length; i++)
            {
                int index = i;
                ingredients[i] = MergeSlot("Ingredient " + i, 370 + (i - 1) * 162, 48,
                    () => RemoveMaterial(index), out _);
            }
            mergeHint = Label(mergePanel, "", 370, -67, 640, 56, 29, Cream);
            mergeRefund = Label(mergePanel, "", 370, -127, 644, 54, 25, Cream);
            mergeResult = Label(mergePanel, "", 370, -196, 650, 66, 28, Mint);
            LabeledButton(mergePanel, "返回商店", 217, -292, 228, () => ShowMerge(false));
            mergeButton = LabeledButton(mergePanel, "确认合成", 519, -292, 228, CommitMerge);
            ProgressionPanel.CloseButton(mergePanel, () =>
            {
                pressAnimator.Reset();
                ShowMerge(false);
            });
            mergePanel.gameObject.SetActive(false);
        }

        BattlePauseView.Slot MergeSlot(string name, float x, float y, Action click, out Button button)
        {
            var root = Node(mergePanel, name, x, y, 122, 122);
            var background = root.gameObject.AddComponent<Image>();
            background.color = new Color(1, 1, 1, .12f);
            var target = root.gameObject.AddComponent<PartSlotTarget>();
            var slot = new BattlePauseView.Slot
            {
                root = root, target = target,
                frame = Artwork(root, "Quality", null, 0, 6, 96, 96),
                icon = Artwork(root, "Part", null, 0, 6, 78, 78),
                levelText = Label(root, "", 0, -45, 100, 32, 23, Cream)
            };
            button = root.gameObject.AddComponent<Button>();
            button.targetGraphic = background;
            button.onClick.AddListener(() => { if (!pressAnimator.IsAnimating) click(); });
            return slot;
        }

        void ShowMerge(bool open)
        {
            detail.gameObject.SetActive(false);
            selectedCount = 0;
            Array.Clear(selected, 0, selected.Length);
            storefront.gameObject.SetActive(!open);
            mergePanel.gameObject.SetActive(open);
            if (open) SyncMerge();
            else SyncOffers();
        }

        int SelectionIndex(int index)
        {
            for (int i = 0; i < selectedCount; i++)
                if (selected[i].Index == index) return i;
            return -1;
        }

        void ToggleMaterial(int index)
        {
            int chosen = SelectionIndex(index);
            if (chosen >= 0) { RemoveMaterial(chosen); return; }
            if (selectedCount == selected.Length || !bagButtons[index].interactable) return;
            selected[selectedCount++] = new BagReplacement(index, game.Run.Bag[index]);
            SyncMerge();
        }

        void RemoveMaterial(int pos)
        {
            if (pos >= selectedCount) return;
            selectedCount--;
            for (int i = pos; i < selectedCount; i++) selected[i] = selected[i + 1];
            selected[selectedCount] = default;
            SyncMerge();
        }

        void SyncMerge(string message = "")
        {
            var stock = game.ActiveShop;
            var bag = game.Run.Bag;
            var first = selectedCount == 0 ? null : bag[selected[0].Index];
            for (int i = 0; i < bagSlots.Length; i++)
            {
                var item = bag[i];
                var slot = bagSlots[i];
                slot.Bind(item, library);
                slot.target.Bind(detail, item);
                bool chosen = SelectionIndex(i) >= 0;
                bool canPick = selectedCount < selected.Length && ItemFusion.CanUseInShop(item, first);
                var button = bagButtons[i];
                button.interactable = chosen || canPick;
                button.image.color = chosen ? new Color(.45f, .96f, .74f, .67f) : new Color(1, 1, 1, .12f);
                slot.icon.color = slot.frame.color = slot.levelText.color =
                    button.interactable ? Color.white : new Color(1, 1, 1, .32f);
            }
            for (int i = 0; i < ingredients.Length; i++)
            {
                var item = i < selectedCount ? bag[selected[i].Index] : null;
                ingredients[i].Bind(item, library);
                ingredients[i].target.Bind(detail, item);
            }
            double pct = stock.MergeChance * 100;
            string odds = pct > 0 && pct < .01 ? "不足 0.01%" : $"{pct:0.####}%";
            mergeOdds.text = $"本局第 {stock.MergeAttempts + 1} 次    成功率 {odds}";
            mergeButton.interactable = stock.PreviewMerge(selected, out int refund);
            string category = first == null ? "" : Parts.IsBullet(first.Kind) ? "子弹" : "配件";
            mergeHint.text = first == null ? "请选择材料  0 / 3" :
                $"{selectedCount} / 3    成功获得随机 {first.Level + 1} 级{category}";
            mergeRefund.text = mergeButton.interactable
                ? $"失败消耗全部材料，返还 {refund} 水源点"
                : $"失败返还材料总价的 {stock.RefundPercent}% 水源点";
            mergeResult.text = message.Length > 0 ? message : "本局所有商店共用次数，失败也计次";
        }

        void CommitMerge()
        {
            bool committed = game.TryShopMerge(selected, out var result, out int water);
            selectedCount = 0;
            Array.Clear(selected, 0, selected.Length);
            SyncMerge(!committed ? "材料不可用，请重新选择" : result == null
                ? $"合成失败，获得 {water} 水源点"
                : $"合成成功，获得 {result.Level} 级{Parts.Name(result.Kind)}");
        }

        Offer CreateOffer(RectTransform row, int slot)
        {
            var root = Node(row, "Offer " + (slot + 1), 0f, 0f, 178f, 212f);
            root.gameObject.SetActive(false);
            var hit = root.gameObject.AddComponent<Image>();
            hit.color = Color.clear;
            var offer = new Offer();
            offer.target = root.gameObject.AddComponent<PartSlotTarget>();
            offer.target.ring = Artwork(root, "Focus", null, 0f, 42f, 151f, 151f);
            offer.target.ring.color = Mint;
            var inspect = Action(root, "Rarity", 0f, 42f, 140f, 140f, null, Color.white);
            offer.frame = (Image)inspect.targetGraphic;
            offer.art = Artwork(root, "Part", null, 0f, 42f, 108f, 108f);
            inspect.onClick.AddListener(() => detail.Show(offer.target, offer.item));

            offer.purchase = Action(root, "Buy", 0f, -82f, 132f, 50f, pill, Cream);
            Artwork(offer.purchase.targetGraphic.transform, "Currency", game.Hud.WaterIcon, -23f, 0f, 45f, 45f);
            offer.price = Label(offer.purchase.targetGraphic.transform, "", 21f, 0f, 60f, 50f, 30, Plum);
            BindPress(offer.purchase, () => Buy(slot));
            return offer;
        }

        internal void Open()
        {
            gameObject.SetActive(true);
            ShowMerge(false);
            Fit();
        }

        void SyncOffers()
        {
            var stock = game.ActiveShop;
            bool room = game.Run.FreeBagSlots > 0;
            for (int i = 0; i < offers.Length; i++)
            {
                var offer = offers[i];
                bool available = !stock.Sold(i);
                offer.target.gameObject.SetActive(available);
                if (!available) continue;
                var part = stock.Item(i);
                offer.item = new ChainItem(part);
                offer.frame.sprite = offer.target.ring.sprite = library.FrameFor(part);
                PartVisualLibrary.BindIcon(offer.art, library, part);
                offer.target.Bind(detail, offer.item);
                int price = stock.Price(i);
                offer.price.text = price.ToString();
                offer.purchase.interactable = room && game.Run.WaterPoints >= price;
            }
            refresh.interactable = game.Run.WaterPoints >= RunState.ShopStock.RefreshCost;
        }

        void Buy(int slot)
        {
            if (game.BuyMerchandise(slot) && game.ActiveShop != null)
                SyncOffers();
        }

        void Restock()
        {
            if (!game.RefreshShop()) return;
            detail.gameObject.SetActive(false);
            SyncOffers();
        }

        void BindPress(Button button, Action action)
        {
            button.onClick.AddListener(() => pressAnimator.TryBegin(button, action));
        }

        void LateUpdate()
        {
            Fit();
            pressAnimator.Tick(library.SelectionDuration);
        }

        void OnDisable() => pressAnimator.Reset();

        void Fit()
        {
            var area = ((RectTransform)transform).rect.size;
            layout.localScale = Vector3.one * Mathf.Min(area.x / 1600f, area.y / 900f);
        }

        static RectTransform Node(Transform parent, string name, float x, float y, float w, float h)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(w, h);
            return rect;
        }

        static Image Artwork(Transform parent, string name, Sprite sprite, float x, float y, float w, float h)
        {
            var image = Node(parent, name, x, y, w, h).gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.raycastTarget = false;
            image.preserveAspect = true;
            return image;
        }

        Text Label(Transform parent, string caption, float x, float y, float w, float h, int size, Color color)
        {
            var text = Node(parent, "Caption", x, y, w, h).gameObject.AddComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = color;
            text.text = caption;
            text.raycastTarget = false;
            return text;
        }

        void StylePill(Image face)
        {
            face.type = Image.Type.Sliced;
            face.pixelsPerUnitMultiplier = 2f;
            face.material = library.CardWash;
            face.color = PartVisualLibrary.CardBaseColor;
        }

        WaveButton Action(Transform parent, string name, float x, float y, float w, float h, Sprite art, Color tint)
        {
            var hit = Node(parent, name, x, y, w, h);
            hit.gameObject.AddComponent<Image>().color = Color.clear;
            var face = Node(hit, "Face", 0f, 0f, w, h).gameObject.AddComponent<StartMenuButtonSurface>();
            face.raycastTarget = false;
            face.sprite = art;
            if (art == pill)
            {
                StylePill(face);
            }
            else
            {
                face.preserveAspect = true;
                tint.a = PartVisualLibrary.CardBaseColor.a / 255f;
                face.color = tint;
            }
            var button = hit.gameObject.AddComponent<WaveButton>();
            button.targetGraphic = face;
            button.colors = library.CardButtonColors;
            return button;
        }
    }
}
