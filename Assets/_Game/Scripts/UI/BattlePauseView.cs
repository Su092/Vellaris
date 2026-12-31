using System;
using S.Core;
using S.Infrastructure.Flow;
using S.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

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

            public void Bind(ChainItem item, BattleItemChoiceView library) =>
                Bind(item, (IPartVisualProvider)library);

            internal void Bind(ChainItem item, IPartVisualProvider library)
            {
                PartVisualLibrary.BindIcon(icon, library, item?.Kind);
                frame.sprite = item == null ? null : library.FrameFor(item.Kind);
                frame.enabled = frame.sprite != null;
                levelText.text = item == null
                    ? string.Empty
                    : PartVisualLibrary.TierLabel(item.Level);
                levelText.enabled = item != null && item.Level >= 1;
            }
        }

        internal static void FitBagSlots(ref Slot[] slots, int capacity) => InventorySlotGrid.FitBagSlots(ref slots, capacity);

        public RectTransform layout, left, right;
        public CanvasGroup actions;
        public Image shade;
        public Button[] buttons;
        public Text heading, level, health, experience, weapon, bagCount, elapsed, kills;
        public RectTransform healthFill, experienceFill;
        public Slot[] equipment, bag;
        public PartDetailView detail;
        public MenuSettingsPanel settingsPrefab;
        public Text characterName, secondaryName;
        public Slot[] secondary;
        public Sprite settingsTrack;
        public Sprite[] settingsIcons;
        public Material settingsArrow;

        BattleSession session;
        MenuSettingsPanel settings;
        Action resume, onClosed;
        float progress;
        bool closing, returnToLobby;

        void Awake()
        {
            LocalizedText.Button(buttons[0], "pause.resume");
            LocalizedText.Button(buttons[1], "pause.abandon");
            LocalizedText.Button(buttons[2], "menu.settings");
            LocalizedText.Button(buttons[3], "menu.main");
            heading.resizeTextForBestFit = true;
            heading.resizeTextMinSize = 40;
            heading.resizeTextMaxSize = heading.fontSize;
            LocalizedText.Bind(heading, "pause.title", buttonFont: true);
            LocalizedText.Bind(right, "Character/生命", "pause.health");
            LocalizedText.Bind(right, "Character/经验", "pause.xp");
            LocalizedText.Bind(right, "Weapon 1/武器 1", "common.weapon");
            LocalizedText.Bind(right, "Weapon 2/武器 2", "common.weapon");
            LocalizedText.Bind(right, "Bag/背包", "action.Bag");
            LocalizedText.Bind(right, "Statistics/本局统计", "pause.stats");
            LocalizedText.Bind(right, "Statistics/游戏时间", "stats.time");
            LocalizedText.Bind(right, "Statistics/击杀敌人", "stats.kills");
            buttons[0].onClick.AddListener(() => Close(resume));
            buttons[1].onClick.AddListener(() => Close(session.GiveUp));
            buttons[2].onClick.AddListener(OpenSettings);
            buttons[3].onClick.AddListener(() =>
            {
                if (session && !session.SaveProgress()) return;
                if (session && session.IsChallenge) Close(session.ReturnFromChallenge);
                else if (returnToLobby) Close(RoomTestVisit.ReturnToLobby);
                else Close(() => SceneFlowService.Load(SceneId.StartMenu));
            });
        }

        internal void Open(BattleSession game, IPartVisualProvider library)
        {
            if (game.IsPractice) OpenRoom(game.Resume);
            else
            {
                session = game;
                BeginOpen(game.Resume);
                BindBattle(game, library);
            }

            if (returnToLobby) return;
            returnToLobby = game.IsTestBattle || game.IsChallenge || game.IsPractice && game.eyes.TryGetComponent<RoomTestVisit>(out _);
            if (!returnToLobby) return;
            LocalizedText.Button(buttons[3], "room.testReturn");
        }

        internal void OpenRoom(Action continueExploring)
        {
            if (right.gameObject.activeSelf)
            {
                LocalizedText.Bind(heading, "pause.short", buttonFont: true);
                right.gameObject.SetActive(false);
                buttons[1].gameObject.SetActive(false);
                var settingsRect = (RectTransform)buttons[2].transform;
                ((RectTransform)buttons[3].transform).anchoredPosition = settingsRect.anchoredPosition;
                settingsRect.anchoredPosition = ((RectTransform)buttons[1].transform).anchoredPosition;
                var order = new[] { buttons[0], buttons[2], buttons[3] };
                for (int i = 0; i < order.Length; i++)
                    order[i].navigation = new Navigation
                    {
                        mode = Navigation.Mode.Explicit,
                        selectOnUp = order[(i + 2) % 3],
                        selectOnDown = order[(i + 1) % 3]
                    };
            }
            BeginOpen(continueExploring);
        }

        void BeginOpen(Action continuePlaying)
        {
            MenuNavigation.Open(buttons[0]);
            resume = continuePlaying;
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            if (settings) settings.gameObject.SetActive(false);
            closing = false;
            onClosed = null;
            progress = 0f;
            actions.interactable = false;
            PositionPanels();
        }

        void BindBattle(BattleSession game, IPartVisualProvider library)
        {
            var run = game.Run;
            var other = RefreshNames();
            var current = game.GetComponent<BattlePlayerView>().WeaponPrefab;
            BindWeapon("Weapon 1/武器 1", weapon, current);
            BindWeapon("Weapon 2/武器 2", secondaryName, other);
            detail.BindEquipment(game.Gun, equipment, other ? game.GunFor(other) : null, secondary);
            level.text = $"Lv.{run.Level}";
            health.text = $"{Mathf.CeilToInt(game.Hp)}/{(int)PlayerDef.MaxHp}";
            experience.text = $"{run.Xp}/{run.Need}";
            SetFill(healthFill, game.Hp / PlayerDef.MaxHp);
            SetFill(experienceFill, (float)run.Xp / run.Need);
            for (int i = 0; i < equipment.Length; i++)
            {
                equipment[i].root.gameObject.SetActive(i < run.ActiveSlots);
                if (i < run.ActiveSlots) BindSlot(equipment[i], run.At(i), library, i);
            }
            var rack = other ? game.RackFor(other) : null;
            int slots = other ? GunStats.For(other.Frame).Slots : 0;
            for (int i = 0; i < secondary.Length; i++)
            {
                secondary[i].root.gameObject.SetActive(i < slots);
                if (i < slots) BindSlot(secondary[i], rack[i], library, i);
            }
            FitBagSlots(ref bag, run.Bag.Length);
            int bagBase = run.Equipment.Length;
            for (int i = 0; i < bag.Length; i++)
            {
                bag[i].root.gameObject.SetActive(i < run.Bag.Length);
                if (i < run.Bag.Length) BindSlot(bag[i], run.At(bagBase + i), library);
            }
            bagCount.text = $"{run.Bag.Length - run.FreeBagSlots} / {run.Bag.Length}";
            int seconds = Mathf.FloorToInt(game.TotalElapsed);
            elapsed.text = $"{seconds / 60:00}:{seconds % 60:00}";
            kills.text = game.Kills.ToString();
        }

        internal static string WeaponName(Part frame) => GameText.Weapon(frame);

        void BindWeapon(string path, Text name, BattleHeldWeapon source)
        {
            WeaponHoverTarget.Bind(right.Find(path).GetComponent<Text>(), detail, source);
            WeaponHoverTarget.Bind(name, detail, source);
        }

        BattleHeldWeapon RefreshNames()
        {
            if (!session) return null;
            LanguageFonts.Apply(characterName);
            LanguageFonts.Apply(weapon);
            LanguageFonts.Apply(secondaryName);
            characterName.text = GameText.Character(session.GetComponent<BattlePlayerView>().Character);
            weapon.text = WeaponName(session.EquippedFrame);
            var other = Array.Find(session.Menus.WeaponChoices,
                w => w.Frame != session.EquippedFrame && session.OwnsWeapon(w));
            secondaryName.text = other ? WeaponName(other.Frame) : Loc.T("pause.empty");
            return other;
        }

        void BindSlot(Slot slot, ChainItem item, IPartVisualProvider library, int index = -1)
        {
            slot.Bind(item, library);
            slot.target.Bind(detail, item, index: index);
        }

        static void SetFill(RectTransform fill, float fraction) =>
            fill.anchorMax = new Vector2(Mathf.Clamp01(fraction), 1f);

        internal void Escape()
        {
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
            progress = Mathf.MoveTowards(progress, closing ? 0f : 1f, Time.unscaledDeltaTime / (closing ? .32f : .42f));
            PositionPanels();
            if (closing && progress <= 0f)
            {
                var complete = onClosed;
                onClosed = null;
                gameObject.SetActive(false);
                complete?.Invoke();
            }
            else if (!closing && progress >= 1f && !actions.interactable && (!settings || !settings.gameObject.activeSelf))
            {
                actions.interactable = true;
            }
        }

        void PositionPanels()
        {
            var bounds = ((RectTransform)transform).rect.size;
            var safe = Screen.safeArea;
            if (Screen.width <= 0 || Screen.height <= 0 || safe.width <= 0f || safe.height <= 0f) return;
            Vector2 units = new Vector2(bounds.x / Screen.width, bounds.y / Screen.height);
            Vector2 available = Vector2.Scale(safe.size, units);
            float fit = Mathf.Max(.001f, Mathf.Min(available.x / 1920f, available.y / 1080f));
            layout.localScale = Vector3.one * fit;
            layout.anchoredPosition = Vector2.Scale(safe.center, units) - bounds * .5f;
            float remaining = Mathf.Pow(1f - progress, 3f);
            float edge = bounds.x / fit;
            left.anchoredPosition = Vector2.left * remaining * edge;
            right.anchoredPosition = Vector2.right * remaining * edge;
            shade.color = new Color32(0, 0, 0, (byte)Mathf.RoundToInt(77f * (1f - remaining)));
        }

        void OnDisable()
        {
            if (detail) detail.gameObject.SetActive(false);
        }

        void OpenSettings()
        {
            if (closing) return;
            if (!settings)
            {
                settings = Instantiate(settingsPrefab, layout, false);
                settings.Build(CloseSettings);
            }
            actions.interactable = false;
            if (detail) detail.gameObject.SetActive(false);
            settings.Open();
        }

        void CloseSettings()
        {
            settings.gameObject.SetActive(false);
            RefreshNames();
            actions.interactable = true;
            MenuNavigation.Open(buttons[2]);
        }
    }
}
