using System;
using S.Core;
using S.UI;
using UnityEngine;
using UnityEngine.UI;

namespace S.Battle.UI
{
    public sealed class ShopView : MonoBehaviour
    {
        static readonly Color Cream = BattleItemChoiceView.IvoryInk;
        static readonly Color Plum = BattleItemChoiceView.PlumInk;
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
        BattleItemChoiceView library;
        Font font;
        Sprite pill;
        RectTransform layout;
        PartDetailView detail;
        Button refresh;
        Offer[] offers;
        RectTransform pressedFace;
        Action commit;
        float pressedTime;

        internal static ShopView Create(Transform parent, BattleSession game, BattleItemChoiceView library,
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
            layout = Node(transform, "Shop layout", 0, 0, 1600, 900);
            Label(layout, "水源商店", -132, 264, 750, 82, 54, Cream);
            var stone = Artwork(layout, "Floating stone", platform, -132, -35, 1110, 181);
            var row = Node(stone.transform, "Merchandise", 0, 95, stone.rectTransform.rect.width, 212);
            var arrangement = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            arrangement.childAlignment = TextAnchor.MiddleCenter;
            arrangement.spacing = 24;
            arrangement.childControlWidth = arrangement.childControlHeight = false;
            arrangement.childForceExpandWidth = arrangement.childForceExpandHeight = false;
            detail = Instantiate(detailPrefab, layout, false);
            detail.gameObject.SetActive(false);
            offers = new Offer[game.ActiveShop.Count];
            for (int i = 0; i < offers.Length; i++)
                offers[i] = CreateOffer(row, i);
            refresh = Action(layout, "Restock", 571, 100, 124, 124, refreshArt, Color.white);
            BindPress(refresh, Restock);
            Label(layout, "刷新商品", 571, 8, 240, 50, 31, Cream);
            var cost = Artwork(layout, "Refresh cost", pill, 571, -41, 108, 48);
            StylePill(cost);
            Artwork(cost.transform, "Currency", game.Hud.WaterIcon, -18, 0, 47, 47);
            Label(cost.transform, RunState.ShopStock.RefreshCost.ToString(), 20, 0, 46, 46, 29, Plum);
            var leave = Action(layout, "离开商店", 571, -162, 205, 60, pill, Cream);
            Label(leave.targetGraphic.transform, "离开商店", 0, 0, 190, 58, 28, Plum);
            BindPress(leave, game.Resume);
            detail.transform.SetAsLastSibling();
        }

        Offer CreateOffer(RectTransform row, int slot)
        {
            var root = Node(row, "Offer " + (slot + 1), 0, 0, 178, 212);
            root.gameObject.SetActive(false);
            var hit = root.gameObject.AddComponent<Image>();
            hit.color = Color.clear;
            var offer = new Offer();
            offer.target = root.gameObject.AddComponent<PartSlotTarget>();
            offer.target.ring = Artwork(root, "Focus", null, 0, 42, 151, 151);
            offer.target.ring.color = Mint;
            var inspect = Action(root, "Rarity", 0, 42, 140, 140, null, Color.white);
            offer.frame = (Image)inspect.targetGraphic;
            offer.art = Artwork(root, "Part", null, 0, 42, 108, 108);
            inspect.onClick.AddListener(() => detail.Show(offer.target, offer.item));

            offer.purchase = Action(root, "Buy", 0, -82, 132, 50, pill, Cream);
            Artwork(offer.purchase.targetGraphic.transform, "Currency", game.Hud.WaterIcon, -23, 0, 45, 45);
            offer.price = Label(offer.purchase.targetGraphic.transform, "", 21, 0, 60, 50, 30, Plum);
            BindPress(offer.purchase, () => Buy(slot));
            return offer;
        }

        internal void Open()
        {
            gameObject.SetActive(true);
            detail.gameObject.SetActive(false);
            SyncOffers();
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
                offer.art.sprite = library.IconFor(part);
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
            if (!game.ActiveShop.Refresh()) return;
            detail.gameObject.SetActive(false);
            SyncOffers();
        }

        void BindPress(Button button, Action action)
        {
            button.onClick.AddListener(() =>
            {
                if (pressedFace || !button.IsInteractable()) return;
                pressedFace = button.targetGraphic.rectTransform;
                pressedTime = Time.unscaledTime;
                commit = action;
            });
        }

        void LateUpdate()
        {
            Fit();
            if (!pressedFace) return;
            float t = Mathf.Clamp01((Time.unscaledTime - pressedTime) / library.SelectionDuration);
            pressedFace.localScale = BattleItemChoiceView.SelectionStretch(t, out float spring);
            pressedFace.anchoredPosition = Vector2.up * (spring * pressedFace.rect.height * .06f);
            if (t < 1f) return;
            var action = commit;
            ResetPress();
            action();
        }

        void OnDisable() => ResetPress();

        void ResetPress()
        {
            if (pressedFace)
            {
                pressedFace.localScale = Vector3.one;
                pressedFace.anchoredPosition = Vector2.zero;
            }
            pressedFace = null;
            commit = null;
        }

        void Fit()
        {
            var area = ((RectTransform)transform).rect.size;
            layout.localScale = Vector3.one * Mathf.Min(area.x / 1600, area.y / 900);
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
            face.color = BattleItemChoiceView.CardBaseColor;
        }

        WaveButton Action(Transform parent, string name, float x, float y, float w, float h, Sprite art, Color tint)
        {
            var hit = Node(parent, name, x, y, w, h);
            hit.gameObject.AddComponent<Image>().color = Color.clear;
            var face = Node(hit, "Face", 0, 0, w, h).gameObject.AddComponent<StartMenuButtonSurface>();
            face.raycastTarget = false;
            face.sprite = art;
            if (art == pill)
            {
                StylePill(face);
            }
            else
            {
                face.preserveAspect = true;
                tint.a = BattleItemChoiceView.CardBaseColor.a / 255f;
                face.color = tint;
            }
            var button = hit.gameObject.AddComponent<WaveButton>();
            button.targetGraphic = face;
            button.colors = library.CardButtonColors;
            return button;
        }
    }
}
