using S.UI;
using UnityEngine;
using UnityEngine.UI;

namespace S.Battle.UI
{
    public sealed class ExchangeView : MonoBehaviour
    {
        [System.Serializable]
        public class Card
        {
            public Button choose;
            public Text title, restriction, target, prize;
        }

        public Card[] cards;
        public Button skip, close;

        internal static GameObject Open(BattleSession game)
        {
            var view = Instantiate(game.Menus.ExchangePrefab);
            view.name = "Equivalent exchange";
            LocalizedText.Bind(view.transform, "Header", "contract.title");
            LocalizedText.Bind(view.transform, "Help", "contract.help");
            LocalizedText.Button(view.skip, "contract.skip");
            for (int i = 0; i < view.cards.Length; i++)
            {
                int index = i;
                var card = view.cards[i];
                bool visible = i < game.ContractOffers.Length;
                card.choose.gameObject.SetActive(visible);
                if (!visible) continue;
                var offer = game.ContractOffers[i];
                LocalizedText.Bind(card.title.transform.parent, "Sign/Caption", "contract.sign");
                LanguageFonts.Apply(card.title);
                LanguageFonts.Apply(card.restriction);
                LanguageFonts.Apply(card.target);
                LanguageFonts.Apply(card.prize);
                card.title.text = GameText.ContractName(offer);
                card.restriction.text = GameText.Penalty(offer);
                card.target.text = $"{GameText.Goal(offer)}    {offer.Target}";
                card.prize.text = GameText.Prize(offer);
                card.choose.onClick.AddListener(() => game.SelectContract(index));
            }
            view.skip.onClick.AddListener(() => game.SelectContract(-1));
            view.close.onClick.AddListener(() => game.SelectContract(-1));
            MenuNavigation.Open(view.cards[0].choose);
            return view.gameObject;
        }
    }
}
