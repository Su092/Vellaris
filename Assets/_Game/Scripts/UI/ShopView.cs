using System;
using S.Core;
using S.UI;
using UnityEngine;
using UnityEngine.UI;

namespace S.Battle.UI
{
    public sealed class ShopView : MonoBehaviour
    {
        [Serializable]
        public sealed class Offer
        {
            public PartSlotTarget target;
            public Button purchase, inspect;
            public Image frame, art;
            public Text price;
            [NonSerialized] public ChainItem item;
        }

        public RectTransform layout, storefront, mergePanel;
        public PartDetailView detail;
        public Button refresh, leave, mergeEntry, mergeButton, mergeBack;
        public Text refreshPrice, mergeOdds, mergeHint, mergeRefund, mergeResult;
        public Offer[] offers;
        public BattlePauseView.Slot[] bagSlots, ingredients;

        BattleSession game;
        IPartVisualProvider library;
        UiPressAnimator pressAnimator;
        readonly BagReplacement[] selected = new BagReplacement[3];
        int selectedCount;
        Button[] bagButtons;
        Text bagFullNotice;
        const float NoticePulseDuration = .35f;
        float bagFullPulseUntil;

        internal void Bind(BattleSession session, IPartVisualProvider visuals)
        {
            game = session;
            library = visuals;
            var palette = GetComponentInParent<BattleLiquidPreview>(true);
            var jelly = mergePanel.GetComponentInChildren<MergePanelSurface>(true);
            if (palette && jelly) palette.RegisterFill(jelly.GetComponent<Image>());

            LocalizedText.Bind(storefront.Find("Refresh").GetComponent<Text>(), "shop.refresh", buttonFont: true);
            LocalizedText.Button(leave, "shop.leave");
            LocalizedText.Button(mergeEntry, "shop.merge");
            LocalizedText.Bind(mergePanel, "Heading", "shop.merge");
            LocalizedText.Bind(mergePanel, "Rule", "shop.rule");
            LocalizedText.Bind(mergePanel, "Help", "shop.help");
            LocalizedText.Button(mergeBack, "shop.back");
            LocalizedText.Button(mergeButton, "shop.confirm");
            bagFullNotice = Instantiate(mergeResult, storefront, false);
            bagFullNotice.name = "Bag full notice";
            bagFullNotice.rectTransform.anchoredPosition = new Vector2(0f, 290f);
            bagFullNotice.fontSize = bagFullNotice.resizeTextMaxSize = 40;
            LocalizedText.Bind(bagFullNotice, "reward.full");
            refreshPrice.text = RunState.ShopStock.RefreshCost.ToString();
            for (int i = 0; i < offers.Length; i++)
            {
                var offer = offers[i];
                int index = i;
                offer.inspect.onClick.AddListener(() => detail.Show(offer.target, offer.item));
                BindPress(offer.purchase, () => Buy(index));
            }
            BindPress(refresh, Restock);
            BindPress(leave, game.Resume);
            BindPress(mergeEntry, () => ShowMerge(true));
            BindPress(mergeBack, () => ShowMerge(false));
            BindPress(mergeButton, CommitMerge);

            int size = game.Run.Bag.Length;
            InventorySlotGrid.FitBagSlots(ref bagSlots, size);
            bagButtons = new Button[size];
            for (int i = 0; i < bagSlots.Length; i++)
            {
                int index = i;
                bagSlots[i].root.gameObject.SetActive(i < size);
                if (i >= size) continue;
                var button = bagButtons[i] = bagSlots[i].root.GetComponent<Button>();
                button.onClick.AddListener(() => { if (!pressAnimator.IsAnimating) ToggleMaterial(index); });
            }
            for (int i = 0; i < ingredients.Length; i++)
            {
                int index = i;
                ingredients[i].root.GetComponent<Button>().onClick.AddListener(() =>
                {
                    if (!pressAnimator.IsAnimating) RemoveMaterial(index);
                });
            }
        }

        void ShowMerge(bool open)
        {
            if (open) BattleLiquidPreview.BeforeOpen(this);
            detail.gameObject.SetActive(false);
            selectedCount = 0;
            Array.Clear(selected, 0, selected.Length);
            storefront.gameObject.SetActive(!open);
            mergePanel.gameObject.SetActive(open);
            if (open) SyncMerge();
            else SyncOffers();
            MenuNavigation.Open(open ? mergeBack : leave);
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
            for (int i = 0; i < bag.Length; i++)
            {
                var item = bag[i];
                var slot = bagSlots[i];
                slot.Bind(item, library);
                slot.target.Bind(detail, item);
                bool chosen = SelectionIndex(i) >= 0;
                bool canPick = selectedCount < selected.Length && ItemFusion.CanUseInShop(item, first);
                var button = bagButtons[i];
                button.interactable = chosen || canPick;
                button.image.color = chosen ? new Color(.45f, .96f, .74f, .67f) : new Color(1, 1, 1, .31f);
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
            string odds = pct > 0 && pct < .01 ? Loc.T("shop.tiny") : $"{pct:0.####}%";
            mergeOdds.text = Loc.Format("shop.odds", stock.MergeAttempts + 1, odds);
            mergeButton.interactable = stock.PreviewMerge(selected, out int refund);
            string category = first == null ? "" : Parts.IsBullet(first.Kind) ? Loc.T("shop.ammo") : Loc.T("common.part");
            mergeHint.text = first == null ? Loc.T("shop.select") :
                Loc.Format("shop.preview", selectedCount, first.Level + 1, category);
            mergeRefund.text = mergeButton.interactable
                ? Loc.Format("shop.refund", refund)
                : Loc.Format("shop.refundPercent", stock.RefundPercent);
            mergeResult.text = message.Length > 0 ? message : Loc.T("shop.limit");
        }

        void CommitMerge()
        {
            bool committed = game.TryShopMerge(selected, out var result, out int water);
            selectedCount = 0;
            Array.Clear(selected, 0, selected.Length);
            SyncMerge(!committed ? Loc.T("shop.invalid") : result == null
                ? Loc.Format("shop.failed", water)
                : Loc.Format("shop.success", result.Level, GameText.PartName(result.Kind)));
        }

        internal void Open()
        {
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            LanguageFonts.Apply(mergeOdds);
            LanguageFonts.Apply(mergeHint);
            LanguageFonts.Apply(mergeRefund);
            LanguageFonts.Apply(mergeResult);
            ShowMerge(false);
            Fit();
        }

        void SyncOffers()
        {
            var stock = game.ActiveShop;
            bagFullNotice.gameObject.SetActive(game.Run.FreeBagSlots == 0);
            bagFullNotice.rectTransform.localScale = Vector3.one;
            bagFullPulseUntil = 0f;
            for (int i = 0; i < offers.Length; i++)
            {
                var offer = offers[i];
                bool available = i < stock.Count && !stock.Sold(i);
                offer.target.gameObject.SetActive(available);
                if (!available) continue;
                var part = stock.Item(i);
                offer.item = new ChainItem(part);
                offer.frame.sprite = library.FrameFor(part);
                PartVisualLibrary.BindIcon(offer.art, library, part);
                offer.target.Bind(detail, offer.item);
                int price = stock.Price(i);
                offer.price.text = price.ToString();
                offer.purchase.interactable = game.Run.WaterPoints >= price;
            }
            refresh.interactable = game.Run.WaterPoints >= RunState.ShopStock.RefreshCost;
        }

        void Buy(int slot)
        {
            if (game.Run.FreeBagSlots == 0)
            {
                bagFullNotice.gameObject.SetActive(true);
                bagFullPulseUntil = Time.unscaledTime + NoticePulseDuration;
                return;
            }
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
            if (bagFullPulseUntil > 0f)
            {
                float remaining = Mathf.Clamp01((bagFullPulseUntil - Time.unscaledTime) / NoticePulseDuration);
                bagFullNotice.rectTransform.localScale = Vector3.one * (1f + .25f * Mathf.Sin(Mathf.PI * remaining));
                if (remaining == 0f) bagFullPulseUntil = 0f;
            }
        }

        void OnDisable() => pressAnimator.Reset();

        void Fit()
        {
            var area = ((RectTransform)transform).rect.size;
            layout.localScale = Vector3.one * Mathf.Min(area.x / 1920f, area.y / 1080f);
        }

    }
}
