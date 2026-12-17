using System;
using S.AppServices;
using S.Player;
using UnityEngine;
using UnityEngine.UI;

namespace S.UI
{
    internal sealed class SaveMenu : MenuCards
    {
        readonly RectTransform overlay;
        readonly Button[] cards = new Button[SaveSlots.Count], deletes = new Button[SaveSlots.Count];
        readonly Text[] titles = new Text[SaveSlots.Count], details = new Text[SaveSlots.Count];
        readonly Text message, backLabel;
        readonly Button back;
        readonly Action close;
        int pending = -1;
        internal bool IsOpen => overlay.gameObject.activeSelf;

        internal SaveMenu(Button source, Action<int> load, Action close) : base(source)
        {
            this.close = close;
            var parent = source.GetComponentInParent<Canvas>().rootCanvas.transform;
            overlay = MenuSettingsPanel.Place(parent, "选择存档", 0, 0, 0, 0);
            MenuSettingsPanel.Fill(overlay);
            overlay.gameObject.AddComponent<Image>().color = new Color32(28, 14, 28, 226);
            Label(overlay, "选择存档", 0, 298, 840, 72, 48, TextAnchor.MiddleCenter);
            message = Label(overlay, "", 0, 226, 960, 54, 26, TextAnchor.MiddleCenter);
            message.color = new Color32(179, 237, 211, 255);
            for (int i = 0; i < cards.Length; i++)
            {
                int index = i, y = 124 - i * 142;
                var card = cards[i] = MakeButton(overlay, $"读取存档 {i + 1}", -96, y, 706, 120,
                    () => load(index));
                titles[i] = Label(card.transform, "", 0, 22, 632, 48, 31);
                details[i] = Label(card.transform, "", 0, -23, 632, 42, 24);
                details[i].color = new Color32(179, 237, 211, 255);
                var remove = deletes[i] = MakeButton(overlay, $"删除存档 {i + 1}", 363, y, 172, 88,
                    () => Delete(index));
                Label(remove.transform, "删除", 0, 0, 160, 60, 26, TextAnchor.MiddleCenter);
            }
            back = MakeButton(overlay, "返回", 0, -296, 220, 76, Back);
            backLabel = Label(back.transform, "返回", 0, 0, 200, 60, 28, TextAnchor.MiddleCenter);
            ProgressionPanel.CloseButton(overlay, Back);
            Hide();
        }

        internal void Hide() => overlay.gameObject.SetActive(false);

        internal void Open(string notice = null)
        {
            overlay.gameObject.SetActive(true);
            overlay.SetAsLastSibling();
            pending = -1;
            backLabel.text = "返回";
            message.text = notice ?? (SaveSlots.Full ? "存档已满，请删除一份旧存档后再新建游戏" :
                "选择已有存档继续游戏，新游戏将使用第一个空位");
            for (int i = 0; i < cards.Length; i++)
            {
                var data = SaveSlots.At(i);
                cards[i].interactable = data != null;
                deletes[i].gameObject.SetActive(SaveSlots.Occupied(i));
                deletes[i].interactable = true;
                deletes[i].GetComponentInChildren<Text>(true).text = "删除";
                string title = $"存档 {i + 1}    ";
                details[i].text = "";
                if (data == null)
                {
                    titles[i].text = title + (SaveSlots.Occupied(i) ? "无法读取" : "空存档");
                    continue;
                }
                string status = data.inBattle ? $"第 {data.battle.index + 1} 关   Lv. {data.battle.level}" :
                    (string.IsNullOrEmpty(data.result) ? "准备房" : $"准备房   上次{data.result}");
                var character = Array.Find(PlayerRoster.Load().Characters, c => c.id == data.character);
                titles[i].text = title + status + (SaveSlots.Latest == i ? "    ·    最近游玩" : "");
                string date = new DateTime(data.utc, DateTimeKind.Utc).ToLocalTime().ToString("yyyy-MM-dd  HH:mm");
                details[i].text = $"{date}     {character?.displayName}     {data.trial}";
            }
            MenuNavigation.Open(SaveSlots.Latest < 0 ? back : cards[SaveSlots.Latest]);
        }

        internal void Back()
        {
            if (pending >= 0) Open();
            else { Hide(); close(); }
        }

        void Delete(int index)
        {
            if (pending != index)
            {
                pending = index;
                message.text = $"确定删除存档 {index + 1}？删除后无法恢复";
                backLabel.text = "取消";
                for (int i = 0; i < cards.Length; i++)
                {
                    cards[i].interactable = false;
                    deletes[i].interactable = i == index;
                }
                deletes[index].GetComponentInChildren<Text>().text = "确认删除";
                MenuNavigation.Open(back);
                return;
            }
            try
            {
                SaveSlots.Delete(index);
                Open($"存档 {index + 1} 已删除，返回主页即可新建游戏");
            }
            catch (Exception ex)
            {
                Debug.LogWarning(ex.Message);
                Open("删除失败，请检查存档文件是否被占用");
            }
        }
    }
}
