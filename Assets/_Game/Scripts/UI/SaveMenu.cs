using System;
using S.AppServices;
using UnityEngine;
using UnityEngine.UI;

namespace S.UI
{
    public sealed class SaveMenu : MonoBehaviour
    {
        [Serializable]
        public class Slot
        {
            public Button card, action, remove;
            public GameObject data, empty;
            public Text caption;
            public Text title, date, adventures;
        }

        public Slot[] slots;
        public Button back, trial, range;
        public Text notice;
        int pending = -1;
        Action close;
        internal bool IsOpen => gameObject.activeSelf;

        internal void Bind(Action<int> load, Action<int> create, Action close)
        {
            this.close = close;
            LocalizedText.Button(trial, "menu.trials");
            LocalizedText.Button(range, "menu.range");
            LocalizedText.Bind(transform.Find("Slots/存档界面").GetComponent<Text>(), "save.title", buttonFont: true);
            LocalizedText.Button(back, "menu.main");
            transform.Find("Slots/Glass").gameObject.AddComponent<SaveBubbleMotion>();
            for (int i = 0; i < slots.Length; i++)
            {
                int index = i;
                var slot = slots[i];
                slot.data.AddComponent<SaveBubbleMotion>().Bind(slot, index);
                LocalizedText.Bind(slot.data.transform, "Time label", "save.time");
                LocalizedText.Bind(slot.data.transform, "Count label", "save.runs");
                void Choose()
                {
                    if (pending >= 0 || !slot.action.interactable) return;
                    if (SaveSlots.Occupied(index)) load(index);
                    else create(index);
                }
                slot.action.onClick.AddListener(Choose);
                slot.card.onClick.AddListener(Choose);
                slot.remove.onClick.AddListener(() => Delete(index));
            }
            back.onClick.AddListener(Back);
            Hide();
        }

        internal void Hide() => gameObject.SetActive(false);

        internal void Open(string message = null)
        {
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            pending = -1;
            LanguageFonts.Apply(notice);
            trial.interactable = range.interactable = true;
            notice.text = message ?? (SaveSlots.Full ? Loc.T("save.full") : "");
            for (int i = 0; i < slots.Length; i++)
            {
                var s = slots[i];
                var save = SaveSlots.At(i);
                bool occupied = SaveSlots.Occupied(i);
                s.data.SetActive(occupied);
                s.empty.SetActive(!occupied);
                s.remove.gameObject.SetActive(occupied);
                s.remove.interactable = true;
                s.card.interactable = s.action.interactable = !occupied || save != null;
                LocalizedText.Bind(s.caption, occupied ? "save.select" : "save.new", buttonFont: true);
                LanguageFonts.Apply(s.title);
                LanguageFonts.Apply(s.date);
                if (!occupied) continue;
                s.title.text = save == null ? Loc.T("save.unreadable") : Loc.Format("save.slot", i + 1);
                s.date.text = save == null ? "—" :
                    Loc.Date(new DateTime(save.utc, DateTimeKind.Utc).ToLocalTime());
                s.adventures.text = save == null ? "—" : save.adventures.ToString();
            }
            MenuNavigation.Open(slots[Math.Max(0, SaveSlots.Latest)].action);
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
                notice.text = Loc.Format("save.confirm", index + 1);
                trial.interactable = range.interactable = false;
                for (int i = 0; i < slots.Length; i++)
                {
                    slots[i].action.interactable = slots[i].card.interactable = false;
                    slots[i].remove.interactable = i == index;
                }
                MenuNavigation.Open(back);
                return;
            }
            try
            {
                SaveSlots.Delete(index);
                Open(Loc.Format("save.deleted", index + 1));
            }
            catch (Exception ex)
            {
                Debug.LogWarning(ex.Message);
                Open(Loc.T("save.deleteError"));
            }
        }
    }
}
