using S.UI;
using UnityEngine;
using UnityEngine.UI;
using static S.UI.ProgressionPanel;

namespace S.Battle.UI
{
    internal static class ExchangeView
    {
        internal static GameObject Open(BattleSession game)
        {
            var root = new GameObject("Equivalent exchange", typeof(RectTransform));
            CanvasRoot(root, 110, new Color32(46, 26, 52, 219));
            var ui = new ProgressionPanel(game.Menus.LocalizedFont);
            ui.Label(root.transform, "等价交换", 0, 393, 900, 100, 68, Card);
            ui.Label(root.transform, "签订一份合约  ·  限制立即生效，达成目标后解除  ·  离开本图合约失效",
                0, 308, 1570, 62, 30, Lilac);
            Button first = null;
            for (int i = 0; i < game.ContractOffers.Length; i++)
            {
                int index = i;
                var offer = game.ContractOffers[i];
                var card = ui.ActionButton(root.transform, "Contract " + i, (i - 1) * 490, -14,
                    456, 500, Card, () => game.SelectContract(index));
                if (!first) first = card;
                var body = card.transform;
                Node(body, "Ribbon", 0, 240, 456, 20).gameObject.AddComponent<Image>().color =
                    i == 0 ? Coral : i == 1 ? Lilac : Mint;
                ui.Label(body, offer.Name, 0, 167, 412, 80, 49, Ink);
                ui.Label(body, offer.Restriction, 0, 80, 420, 64, 31, new Color32(163, 56, 56, 255));
                ui.Label(body, $"{offer.Goal}    {offer.Target}", 0, 13, 420, 62, 32, Ink);
                Node(body, "Rule", 0, -39, 360, 2).gameObject.AddComponent<Image>().color = Lilac;
                ui.Label(body, offer.Prize, 0, -93, 416, 64, 28, new Color32(30, 104, 89, 255));
                Node(body, "Sign", 0, -183, 332, 72).gameObject.AddComponent<Image>().color = Mint;
                ui.Label(body, "签  订", 0, -183, 310, 70, 31, Ink);
            }
            var skip = ui.ActionButton(root.transform, "Skip contract", 0, -379, 340, 82, Lilac,
                () => game.SelectContract(-1));
            ui.Label(skip.transform, "跳过    Esc", 0, 0, 320, 76, 30, Ink);
            CloseButton(root.transform, () => game.SelectContract(-1));
            MenuNavigation.Open(first);
            return root;
        }
    }
}
