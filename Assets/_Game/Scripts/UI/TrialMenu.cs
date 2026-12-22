using S.Core;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace S.UI
{
    internal abstract class MenuCards
    {
        readonly Font font;
        readonly Sprite rounded;

        protected MenuCards(Button source)
        {
            font = source.GetComponentInChildren<Text>().font;
            rounded = source.GetComponent<Image>().sprite;
        }

        protected Button MakeButton(Transform parent, string name, int x, int y, int w, int h, UnityAction click)
        {
            var rect = MenuSettingsPanel.Place(parent, name, x, y, w, h);
            var surface = rect.gameObject.AddComponent<StartMenuButtonSurface>();
            surface.sprite = rounded;
            surface.type = Image.Type.Sliced;
            var button = rect.gameObject.AddComponent<WaveButton>();
            button.targetGraphic = surface;
            var colors = button.colors;
            colors.normalColor = new Color32(84, 43, 69, 255);
            colors.highlightedColor = colors.selectedColor = new Color32(140, 69, 101, 255);
            colors.pressedColor = new Color32(103, 51, 80, 255);
            button.colors = colors;
            button.onClick.AddListener(click);
            return button;
        }

        protected Text Label(Transform parent, string caption, int x, int y, int w, int h, int size,
            TextAnchor align = TextAnchor.MiddleLeft)
        {
            var text = MenuSettingsPanel.Place(parent, "Label", x, y, w, h).gameObject.AddComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.color = new Color32(255, 244, 219, 255);
            text.text = caption;
            text.alignment = align;
            text.raycastTarget = false;
            return text;
        }
    }

    internal sealed class TrialMenu : MenuCards
    {
        readonly RectTransform overlay;
        const int PageSize = 3;
        readonly Button[] cards = new Button[TrialLoadout.All.Count];
        readonly Button previous, next;
        readonly Text pageNumber;
        int page;
        public readonly Button Entry, RangeEntry;
        public bool IsOpen => overlay.gameObject.activeSelf;

        public TrialMenu(Button source, S.Battle.UI.BattleItemChoiceView library, UnityAction open, UnityAction close,
            System.Action<TrialLoadout> choose, UnityAction enterRange) : base(source)
        {
            var parent = source.GetComponentInParent<Canvas>().rootCanvas.transform;
            Entry = MakeButton(parent, "流派体验", 0, 0, 224, 72, open);
            var corner = (RectTransform)Entry.transform;
            corner.anchorMin = corner.anchorMax = corner.pivot = new Vector2(1, 0);
            corner.anchoredPosition = new Vector2(-40, 32);
            Label(corner, "流派体验", 0, 0, 204, 62, 32, TextAnchor.MiddleCenter);

            RangeEntry = MakeButton(parent, "靶场", 0, 0, 160, 72, enterRange);
            var range = (RectTransform)RangeEntry.transform;
            range.anchorMin = range.anchorMax = range.pivot = Vector2.right;
            range.anchoredPosition = new Vector2(-280, 32);
            Label(range, "靶场", 0, 0, 152, 62, 32, TextAnchor.MiddleCenter);
            overlay = MenuSettingsPanel.Place(parent, "流派选择", 0, 0, 0, 0);
            MenuSettingsPanel.Fill(overlay);
            overlay.gameObject.AddComponent<Image>().color = new Color32(28, 14, 28, 220);
            Label(overlay, "流派体验", 0, 252, 800, 70, 48, TextAnchor.MiddleCenter);
            for (int i = 0; i < TrialLoadout.All.Count; i++)
            {
                var preset = TrialLoadout.All[i];
                var card = MakeButton(overlay, preset.Name, 0, 130 - (i % PageSize) * 141, 860, 126, () => choose(preset));
                cards[i] = card;
                for (int j = 0; j < 2; j++)
                {
                    var icon = MenuSettingsPanel.Place(card.transform, j == 0 ? "配件图标" : "组合弹图标",
                        -384 + j * 55, 14 - j * 28, 68, 68).gameObject.AddComponent<Image>();
                    S.Battle.UI.PartVisualLibrary.BindIcon(icon, library, preset.RepresentativePart(j == 1));
                    icon.preserveAspect = true;
                    icon.raycastTarget = false;
                }
                Label(card.transform, preset.Name + "   /   " + preset.WeaponName, 54, 36, 682, 42, 30);
                var summary = Label(card.transform, preset.Description, 54, -4, 682, 34, 24);
                summary.resizeTextForBestFit = true;
                summary.resizeTextMinSize = 16;
                summary.resizeTextMaxSize = 24;
                var tier = S.Battle.UI.PartVisualLibrary.TierLabel(preset.Level);
                var parts = Label(card.transform, tier + "   " + preset.EquipmentNames, 54, -38, 682, 32, 21);
                parts.resizeTextForBestFit = true;
                parts.resizeTextMinSize = 15;
                parts.resizeTextMaxSize = 21;
                parts.color = new Color32(179, 237, 211, 255);
            }
            previous = MakeButton(overlay, "上一页", -320, -277, 148, 62, () => ShowPage(page - 1));
            Label(previous.transform, "上一页", 0, 0, 140, 56, 24, TextAnchor.MiddleCenter);
            next = MakeButton(overlay, "下一页", 48, -277, 148, 62, () => ShowPage(page + 1));
            Label(next.transform, "下一页", 0, 0, 140, 56, 24, TextAnchor.MiddleCenter);
            pageNumber = Label(overlay, "", -136, -277, 150, 56, 26, TextAnchor.MiddleCenter);
            var back = MakeButton(overlay, "返回", 312, -277, 170, 62, close);
            Label(back.transform, "返回", 0, 0, 180, 56, 28, TextAnchor.MiddleCenter);
            ProgressionPanel.CloseButton(overlay, close.Invoke);
            Close();
        }

        public void Open()
        {
            overlay.gameObject.SetActive(true);
            overlay.SetAsLastSibling();
            ShowPage(0);
        }

        void ShowPage(int index)
        {
            int last = (cards.Length - 1) / PageSize;
            page = Mathf.Clamp(index, 0, last);
            for (int i = 0; i < cards.Length; i++)
                cards[i].gameObject.SetActive(i / PageSize == page);
            pageNumber.text = $"{page + 1} / {last + 1}";
            previous.interactable = page > 0;
            next.interactable = page < last;
            MenuNavigation.Open(cards[page * PageSize]);
        }

        public void Close() => overlay.gameObject.SetActive(false);

    }
}
