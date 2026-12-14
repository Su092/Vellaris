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
            Label(layout, "水源商店", -132f, 264f, 750f, 82f, 54, Cream);
            var stone = Artwork(layout, "Floating stone", platform, -132f, -35f, 1110f, 181f);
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
            refresh = Action(layout, "Restock", 571f, 100f, 124f, 124f, refreshArt, Color.white);
            BindPress(refresh, Restock);
            Label(layout, "刷新商品", 571f, 8f, 240f, 50f, 31, Cream);
            var cost = Artwork(layout, "Refresh cost", pill, 571f, -41f, 108f, 48f);
            StylePill(cost);
            Artwork(cost.transform, "Currency", game.Hud.WaterIcon, -18f, 0f, 47f, 47f);
            Label(cost.transform, RunState.ShopStock.RefreshCost.ToString(), 20f, 0f, 46f, 46f, 29, Plum);
            var leave = Action(layout, "离开商店", 571f, -162f, 205f, 60f, pill, Cream);
            Label(leave.targetGraphic.transform, "离开商店", 0f, 0f, 190f, 58f, 28, Plum);
            BindPress(leave, game.Resume);
            detail.transform.SetAsLastSibling();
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
