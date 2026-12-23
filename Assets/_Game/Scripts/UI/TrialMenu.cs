using System;
using S.Core;
using S.Battle.UI;
using UnityEngine;
using UnityEngine.UI;

namespace S.UI
{
    public sealed class TrialMenu : MonoBehaviour
    {
        [Serializable]
        public class Card
        {
            public Button button;
            public Text title, description, equipment;
            public Image part, ammo;
        }

        public Card[] cards;
        public Button previous, next, back;
        public Text pageNumber;
        int page;
        internal bool IsOpen => gameObject.activeSelf;

        internal void Bind(BattleItemChoiceView library, Action close, Action<TrialLoadout> choose)
        {
            for (int i = 0; i < cards.Length; i++)
            {
                var preset = TrialLoadout.All[i];
                var card = cards[i];
                PartVisualLibrary.BindIcon(card.part, library, preset.RepresentativePart(false));
                PartVisualLibrary.BindIcon(card.ammo, library, preset.RepresentativePart(true));
                card.button.onClick.AddListener(() => choose(preset));
            }
            LocalizedText.Bind(transform, "Layout/Heading", "menu.trials");
            LocalizedText.Button(previous, "common.previous");
            LocalizedText.Button(next, "common.next");
            LocalizedText.Button(back, "common.back");
            previous.onClick.AddListener(() => ShowPage(page - 1));
            next.onClick.AddListener(() => ShowPage(page + 1));
            back.onClick.AddListener(close.Invoke);
            Close();
        }

        public void Open()
        {
            for (int i = 0; i < cards.Length; i++)
            {
                var preset = TrialLoadout.All[i];
                var card = cards[i];
                LanguageFonts.Apply(card.title);
                LanguageFonts.Apply(card.description);
                LanguageFonts.Apply(card.equipment);
                string prefix = "trial." + preset.Id;
                card.title.text = Loc.Content(prefix + ".name", preset.Name) + "   /   " + GameText.Weapon(preset.Frame);
                card.description.text = Loc.Content(prefix + ".detail", preset.Description);
                card.equipment.text = PartVisualLibrary.TierLabel(preset.Level) + "   " + preset.FormatEquipment(GameText.PartName);
            }
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            ShowPage(0);
        }

        void ShowPage(int index)
        {
            const int pageSize = 3;
            int last = (cards.Length - 1) / pageSize;
            page = Mathf.Clamp(index, 0, last);
            for (int i = 0; i < cards.Length; i++)
                cards[i].button.gameObject.SetActive(i / pageSize == page);
            pageNumber.text = $"{page + 1} / {last + 1}";
            previous.interactable = page > 0;
            next.interactable = page < last;
            MenuNavigation.Open(cards[page * pageSize].button);
        }

        public void Close() => gameObject.SetActive(false);
    }
}
