using System;
using S.AppServices;
using S.Battle.UI;
using S.Core;
using S.Core.Progression;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static S.UI.ProgressionPanel;

namespace S.UI
{
    public sealed class OrbGrowthPage : MonoBehaviour
    {
        const int PageSize = 16;
        readonly Button[] magic = new Button[Preparation.Items.Count];
        readonly Text[] status = new Text[Preparation.Items.Count];
        readonly Button[] parts = new Button[PageSize];
        readonly Text[] names = new Text[PageSize];
        readonly Image[] marks = new Image[PageSize];
        Preparation setup;
        Button magicTab, partTab, previous, next;
        Text hint, page;
        RectTransform artifacts, filter;
        int offset;
        bool filtering;

        public void Build(Sprite card, Sprite accent, Font font, Action close)
        {
            setup = PreparationStore.Load();
            CanvasRoot(gameObject, 50, new Color32(64, 36, 59, 86));
            if (!EventSystem.current)
            {
                var events = new GameObject("Room menu input", typeof(EventSystem), typeof(StandaloneInputModule));
                events.transform.SetParent(transform, false);
            }

            var ui = new ProgressionPanel(font, card);
            var sheet = Node(transform, "Growth", 0, 0, 920, 910);
            sheet.anchorMin = sheet.anchorMax = new Vector2(.72f, .5f);
            var header = Node(sheet, "Paper", 0, 354, 920, 194).gameObject.AddComponent<Image>();
            header.sprite = card;
            header.type = Image.Type.Sliced;
            header.pixelsPerUnitMultiplier = 2.2f;
            header.color = Card;
            ui.Label(header.transform, "局外养成", -284, 43, 276, 76, 46, Ink, TextAnchor.MiddleLeft);
            hint = ui.Label(header.transform, "", 0, -42, 842, 70, 26, Ink, TextAnchor.MiddleLeft);

            Button Tab(Transform parent, string caption, float x, float y, float w, Action click)
            {
                var button = ui.ActionButton(parent, caption, x, y, w, 76, Lilac, click);
                ui.Label(button.transform, caption, 0, 0, w - 22, 67, 29, Ink);
                return button;
            }

            magicTab = Tab(header.transform, "魔法物品", 5, 42, 210, () => ShowTab(false));
            partTab = Tab(header.transform, "配件屏蔽", 232, 42, 210, () => ShowTab(true));
            CloseButton(header.transform, close, 56, 55);
            artifacts = Node(sheet, "Magic items", 0, 0, 920, 620);
            filter = Node(sheet, "Blocked parts", 0, 0, 920, 620);
            for (int i = 0; i < magic.Length; i++)
            {
                var item = Preparation.Items[i];
                var button = magic[i] = ui.ActionButton(artifacts, item.ToString(), 0, 168 - i * 151,
                    920, 136, Card, () => Toggle(item));
                ui.Label(button.transform, Preparation.Name(item), -225, 29, 376, 63, 36, Ink, TextAnchor.MiddleLeft);
                status[i] = ui.Label(button.transform, "", 200, 29, 422, 58, 26, Ink, TextAnchor.MiddleRight);
                ui.Label(button.transform, Preparation.Effect(item), 0, -29, 822, 54, 26, Ink, TextAnchor.MiddleLeft);
            }

            for (int i = 0; i < PageSize; i++)
            {
                int slot = i;
                var cell = parts[i] = ui.ActionButton(filter, "Part " + i, (i % 4 - 1.5f) * 232, 169 - i / 4 * 151,
                    222, 136, Card, () => TogglePart(slot));
                names[i] = ui.Label(cell.transform, "", 0, 8, 196, 92, 28, Ink);
                var stripe = marks[i] = Node(cell.transform, "Rarity", 0, -48, 84, 6).gameObject.AddComponent<Image>();
                stripe.sprite = accent;
                stripe.raycastTarget = false;
            }
            previous = Tab(filter, "上一页", -370, -412, 180, () => Flip(-PageSize));
            next = Tab(filter, "下一页", 20, -412, 180, () => Flip(PageSize));
            page = ui.Label(filter, "", -175, -412, 180, 67, 31, Card);
            Tab(sheet, "返回  Esc", 339, -412, 242, close);
            ShowTab(false);
        }

        void OnEnable()
        {
            if (magicTab) MenuNavigation.Open(filtering ? partTab : magicTab);
        }

        void ShowTab(bool showFilter)
        {
            filtering = showFilter;
            artifacts.gameObject.SetActive(!filtering);
            filter.gameObject.SetActive(filtering);
            magicTab.targetGraphic.color = filtering ? Lilac : Mint;
            partTab.targetGraphic.color = filtering ? Mint : Lilac;
            Refresh();
        }

        void Toggle(MagicItem item)
        {
            if (!setup.TryToggle(item))
            {
                hint.text = setup.Full ? "已携带 2 件，请先卸下一件" : "至少携带 1 件，请先选择另一件";
                return;
            }
            PreparationStore.Save(setup);
            Refresh();
        }

        void TogglePart(int slot)
        {
            var part = Parts.Available[offset + slot];
            if (!setup.TryBlock(part, !setup.IsBlocked(part)))
            {
                hint.text = $"至少保留 {Preparation.MinimumPool} 种配件，其中须有 1 种弹芯";
                return;
            }
            PreparationStore.Save(setup);
            Refresh();
        }

        void Flip(int delta)
        {
            offset = Mathf.Clamp(offset + delta, 0, (Parts.Count - 1) / PageSize * PageSize);
            Refresh();
            MenuNavigation.Open(parts[0]);
        }

        void Refresh()
        {
            if (!filtering)
            {
                hint.text = $"已携带  {(setup.Full ? 2 : 1)} / 2     点击切换携带状态，下一局生效";
                for (int i = 0; i < magic.Length; i++)
                {
                    var item = Preparation.Items[i];
                    magic[i].interactable = setup.Has(item);
                    magic[i].targetGraphic.color = setup.Carries(item) ? Mint : Card;
                    status[i].text = !setup.Has(item) ? "解锁条件  ·  " + Preparation.Condition(item)
                        : setup.Carries(item) ? "已携带" : "点击携带";
                }
                return;
            }
            hint.text = $"已屏蔽  {setup.BlockedCount} / {Parts.Count}    点击切换，开局装备与局内奖励均生效";
            previous.interactable = offset > 0;
            next.interactable = offset + PageSize < Parts.Count;
            page.text = $"{offset / PageSize + 1} / {(Parts.Count + PageSize - 1) / PageSize}";
            for (int i = 0; i < PageSize; i++)
            {
                bool visible = offset + i < Parts.Count;
                parts[i].gameObject.SetActive(visible);
                if (!visible) continue;
                var part = Parts.Available[offset + i];
                bool blocked = setup.IsBlocked(part);
                parts[i].targetGraphic.color = blocked ? Coral : Card;
                names[i].text = Parts.Name(part) + (blocked ? "\n已屏蔽" : "");
                marks[i].color = PartVisualLibrary.RarityColor(Parts.Rarity(part));
            }
        }
    }
}
