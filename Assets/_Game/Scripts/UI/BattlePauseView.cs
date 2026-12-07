using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using S.Core;
using S.UI;

namespace S.Battle.UI
{
    public sealed class BattlePauseView : MonoBehaviour
    {
        [Serializable]
        public struct Slot
        {
            public RectTransform root;
            public Image icon, frame;
            public Text levelText;
            public PartSlotTarget target;

            public void Bind(ChainItem item, BattleItemChoiceView library)
            {
                icon.sprite = item == null ? null : library.IconFor(item.Kind);
                frame.sprite = item == null ? null : library.FrameFor(item.Kind);
                icon.enabled = icon.sprite != null;
                frame.enabled = frame.sprite != null;
                levelText.text = item == null ? string.Empty : new string('I', item.Level);
                levelText.enabled = item != null;
            }
        }

        // Both inventory prefabs use the same two-row tray and slot hierarchy.
        internal static void FitBagSlots(ref Slot[] slots, int capacity)
        {
            if (slots.Length >= capacity) return;
            var template = slots[0];
            var topLeft = template.root.anchoredPosition;
            var lastColumn = slots[7].root.anchoredPosition;
            var bottomLeft = slots[8].root.anchoredPosition;
            var size = template.root.rect.size;
            float width = lastColumn.x - topLeft.x + size.x;
            float height = topLeft.y - bottomLeft.y + size.y;
            int rows = Mathf.Max(2, Mathf.RoundToInt(Mathf.Sqrt(capacity * height / width)));
            int columns = Mathf.CeilToInt((float)capacity / rows);
            var cell = new Vector2(width / columns, height / rows);
            float scale = Mathf.Min(1f, cell.x / size.x, cell.y / size.y) * .90f;
            var origin = topLeft + new Vector2(-size.x + cell.x, size.y - cell.y) * .5f;
            int originalCount = slots.Length;
            Array.Resize(ref slots, capacity);
            for (int i = 0; i < capacity; i++)
            {
                if (i >= originalCount)
                {
                    var root = Instantiate(template.root, template.root.parent);
                    root.SetSiblingIndex(slots[i - 1].root.GetSiblingIndex() + 1);
                    root.name = "Slot " + (i + 1);
                    slots[i] = new Slot {
                        root = root, target = root.GetComponent<PartSlotTarget>(),
                        frame = root.Find("Quality").GetComponent<Image>(),
                        icon = root.Find("Part").GetComponent<Image>(),
                        levelText = root.GetComponentInChildren<Text>(true)
                    };
                }
                slots[i].root.localScale = Vector3.one * scale;
                slots[i].root.anchoredPosition = origin + new Vector2(i % columns * cell.x, -(i / columns) * cell.y);
            }
        }

        public RectTransform layout, left, right;
        public CanvasGroup actions;
        public Image shade;
        public Button[] buttons;
        public Text heading, level, health, experience, weapon, bagCount, elapsed, kills;
        public RectTransform healthFill, experienceFill;
        public Slot[] equipment, bag;
        public PartDetailView detail;
        public Sprite settingsTrack;
        public Sprite[] settingsIcons;
        public Material settingsArrow;

        BattleSession session;
        MenuSettingsPanel settings;
        Action resume, onClosed;
        float progress;
        bool closing;

        void Awake()
        {
            buttons[0].onClick.AddListener(() => Close(resume));
            buttons[1].onClick.AddListener(() => Close(session.GiveUp));
            buttons[2].onClick.AddListener(OpenSettings);
            buttons[3].onClick.AddListener(() => Close(() => SceneLoadingView.Load("Arena_Scene_StartMenu")));
        }

        internal void Open(BattleSession game, BattleItemChoiceView library)
        {
            session = game;
            BeginOpen(game.Resume);
            BindBattle(game, library);
        }

        internal void OpenRoom(Action continueExploring)
        {
            if (right.gameObject.activeSelf)
            {
                heading.text = "暂停";
                right.gameObject.SetActive(false);
                buttons[1].gameObject.SetActive(false);
                var settingsRect = (RectTransform)buttons[2].transform;
                ((RectTransform)buttons[3].transform).anchoredPosition = settingsRect.anchoredPosition;
                settingsRect.anchoredPosition = ((RectTransform)buttons[1].transform).anchoredPosition;
                var order = new[] { buttons[0], buttons[2], buttons[3] };
                for (int i = 0; i < order.Length; i++)
                    order[i].navigation = new Navigation { mode = Navigation.Mode.Explicit,
                        selectOnUp = order[(i + 2) % 3], selectOnDown = order[(i + 1) % 3] };
            }
            BeginOpen(continueExploring);
        }

        void BeginOpen(Action continuePlaying)
        {
            MenuNavigation.Open(buttons[0]);
            resume = continuePlaying;
            gameObject.SetActive(true);
            if (settings) settings.gameObject.SetActive(false);
            closing = false;
            onClosed = null;
            progress = 0;
            actions.interactable = false;
            PositionPanels();
        }

        void BindBattle(BattleSession game, BattleItemChoiceView library)
        {
            var run = game.Run;
            detail.BindEquipment(game.Gun, equipment);
            level.text = $"Lv. {run.Level}";
            health.text = $"{Mathf.CeilToInt(game.Hp)} / {(int)PlayerDef.MaxHp}";
            experience.text = $"{run.Xp} / {run.Need}";
            SetFill(healthFill, game.Hp / PlayerDef.MaxHp);
            SetFill(experienceFill, (float)run.Xp / run.Need);
            weapon.text = WeaponName(game.EquippedPattern);
            for (int i = 0; i < equipment.Length; i++)
            {
                equipment[i].root.gameObject.SetActive(i < run.ActiveSlots);
                if (i < run.ActiveSlots) BindSlot(equipment[i],run.Equipment[i],library,i);
            }
            FitBagSlots(ref bag, run.Bag.Length);
            for (int i = 0; i < bag.Length; i++) BindSlot(bag[i],run.Bag[i],library);
            bagCount.text = $"{Array.FindAll(run.Bag, item => item != null).Length} / {run.Bag.Length}";
            int seconds = Mathf.FloorToInt(game.Director.Elapsed);
            elapsed.text = $"{seconds / 60:00}:{seconds % 60:00}";
            kills.text = game.Kills.ToString();
        }

        internal static string WeaponName(InstrumentPattern pattern) => pattern switch
            {
                InstrumentPattern.Focus => "双叉音枪",
                InstrumentPattern.Seed => "荚铃",
                InstrumentPattern.Horn => "花冠喇叭枪",
                InstrumentPattern.Grenade => "青籽短铳",
                InstrumentPattern.WaterDrop => "三孔笛枪",
                _ => "垂舌铃"
            };

        void BindSlot(Slot slot, ChainItem item, BattleItemChoiceView library, int index = -1)
        {
            slot.Bind(item,library);
            slot.target.Bind(detail,item,index: index);
        }

        static void SetFill(RectTransform fill, float fraction)
        {
            fill.anchorMax = new Vector2(Mathf.Clamp01(fraction), 1);
        }

        internal void Escape()
        {
            // The settings panel handles its own Escape, including its resolution dropdown.
            if (!settings || !settings.gameObject.activeSelf) Close(resume);
        }

        void Close(Action completion)
        {
            if (closing) return;
            closing = true;
            onClosed = completion;
            actions.interactable = false;
            EventSystem.current?.SetSelectedGameObject(null);
        }

        void Update()
        {
            progress = Mathf.MoveTowards(progress, closing ? 0 : 1, Time.unscaledDeltaTime / (closing ? .32f : .42f));
            PositionPanels();
            if (closing && progress <= 0)
            {
                var complete = onClosed;
                onClosed = null;
                gameObject.SetActive(false);
                complete?.Invoke();
            }
            else if (!closing && progress >= 1 && !actions.interactable && (!settings || !settings.gameObject.activeSelf))
            {
                actions.interactable = true;
            }
        }

        void PositionPanels()
        {
            var bounds = ((RectTransform)transform).rect.size;
            var safe = Screen.safeArea;
            if (Screen.width <= 0 || Screen.height <= 0 || safe.width <= 0 || safe.height <= 0) return;
            Vector2 units = new Vector2(bounds.x / Screen.width, bounds.y / Screen.height);
            Vector2 available = Vector2.Scale(safe.size, units);
            float fit = Mathf.Max(.001f, Mathf.Min(available.x / 1920f, available.y / 1080f));
            layout.localScale = Vector3.one * fit;
            layout.anchoredPosition = Vector2.Scale(safe.center, units) - bounds * .5f;
            float remaining = Mathf.Pow(1 - progress, 3);
            float edge = bounds.x / fit;
            left.anchoredPosition = Vector2.left * remaining * edge;
            right.anchoredPosition = Vector2.right * remaining * edge;
            shade.color = new Color32(64, 36, 59, (byte)Mathf.RoundToInt(70 * (1 - remaining)));
        }

        void OpenSettings()
        {
            if (closing) return;
            if (!settings)
            {
                var obj = new GameObject("Settings", typeof(RectTransform));
                obj.transform.SetParent(layout, false);
                settings = obj.AddComponent<MenuSettingsPanel>();
                settings.Build(buttons[0], settingsTrack, settingsIcons, settingsArrow, CloseSettings);
            }
            actions.interactable = false;
            settings.Open();
        }

        void CloseSettings()
        {
            settings.gameObject.SetActive(false);
            actions.interactable = true;
            MenuNavigation.Open(buttons[2]);
        }
    }
}
