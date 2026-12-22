using S.Battle;
using S.AppServices;
using S.Core;
using S.Infrastructure.Flow;
using UnityEngine;
using UnityEngine.UI;

namespace S.UI
{
    [RequireComponent(typeof(Button))]
    public sealed class StartMenuPlay : MonoBehaviour
    {
        [SerializeField] Button settingsButton;
        [SerializeField] Button quitButton;
        [SerializeField] Sprite panelTrack;
        [SerializeField] Sprite[] tabIcons;
        [SerializeField] Material settingArrow;
        [SerializeField] S.Battle.UI.BattleItemChoiceView trialLibrary;
        Button play, closeButton, resume, select;
        SaveMenu saves;
        TrialMenu trials;
        MenuSettingsPanel panel;

        void Awake()
        {
            S.AppServices.RunContext.Reset();
            BattleSession.StartingLoadout = null;
            SaveSlots.ReadMenu();
            play = GetComponent<Button>();
            play.GetComponentInChildren<Text>().text = "新游戏";
            resume = AddEntry("继续游戏", () => LoadSlot(SaveSlots.Latest));
            select = AddEntry("选择存档", () => OpenSaves());
            saves = new SaveMenu(play, LoadSlot, CloseSaves);
            var entries = new[] { resume, select, play, settingsButton, quitButton };
            for (int i = 0; i < entries.Length; i++)
            {
                var rect = (RectTransform)entries[i].transform;
                rect.anchoredPosition = new Vector2(248f, -269f - 104f * i);
            }
            resume.interactable = SaveSlots.Latest >= 0;
            closeButton = ProgressionPanel.CloseButton(play.GetComponentInParent<Canvas>().rootCanvas.transform, Quit);
            trials = new TrialMenu(play, trialLibrary, OpenTrials, CloseTrials, SelectTrial, EnterRange);
        }

        Button AddEntry(string caption, UnityEngine.Events.UnityAction click)
        {
            var button = Instantiate(settingsButton, transform.parent, false);
            button.name = caption;
            button.GetComponentInChildren<Text>().text = caption;
            button.onClick.AddListener(click);
            return button;
        }

        void OpenSaves(string notice = null)
        {
            if (SceneLoadingView.IsLoading) return;
            SetMenuEnabled(false);
            saves.Open(notice);
        }

        void CloseSaves()
        {
            SetMenuEnabled(true);
            MenuNavigation.Open(select);
        }

        void LoadSlot(int index)
        {
            if (index < 0 || SceneLoadingView.IsLoading) return;
            SetMenuEnabled(false);
            try
            {
                SaveSlots.Select(index);
                saves.Hide();
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning(ex);
                BattleSession.StartingLoadout = null;
                RunContext.Reset();
                SaveSlots.ReadMenu();
                OpenSaves("存档加载失败，原存档已保留");
            }
        }

        void EnterRange()
        {
            if (!trials.RangeEntry.interactable || SceneLoadingView.IsLoading) return;
            SetMenuEnabled(false);
            try { SceneFlowService.Load(SceneId.PracticeRange); }
            catch { SetMenuEnabled(true); throw; }
        }

        void OpenTrials()
        {
            SetMenuEnabled(false);
            trials.Open();
        }

        void CloseTrials()
        {
            trials.Close();
            SetMenuEnabled(true);
            MenuNavigation.Open(trials.Entry);
        }

        void SelectTrial(TrialLoadout preset)
        {
            if (!trials.IsOpen) return;
            trials.Close();
            BeginRun(preset);
        }

        void Start() => MenuNavigation.Open(resume.interactable ? resume : play);

        void LateUpdate()
        {
            if (saves.IsOpen && Input.GetKeyDown(KeyCode.Escape)) saves.Back();
            else if (trials.IsOpen && Input.GetKeyDown(KeyCode.Escape))
                CloseTrials();
        }

        void OnEnable()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            play.onClick.AddListener(EnterStartRoom);
            settingsButton.onClick.AddListener(OpenSettings);
            quitButton.onClick.AddListener(Quit);
        }

        void OnDisable()
        {
            play.onClick.RemoveListener(EnterStartRoom);
            settingsButton.onClick.RemoveListener(OpenSettings);
            quitButton.onClick.RemoveListener(Quit);
        }

        void OpenSettings()
        {
            if (!panel)
            {
                var root = new GameObject("Display settings", typeof(RectTransform));
                root.transform.SetParent(transform.parent, false);
                panel = root.AddComponent<MenuSettingsPanel>();
                panel.Build(play, panelTrack, tabIcons, settingArrow, CloseSettings);
            }
            SetMenuEnabled(false);
            panel.Open();
        }

        void CloseSettings()
        {
            panel.gameObject.SetActive(false);
            SetMenuEnabled(true);
            MenuNavigation.Open(settingsButton);
        }

        void SetMenuEnabled(bool value)
        {
            play.interactable = settingsButton.interactable = quitButton.interactable = trials.Entry.interactable = trials.RangeEntry.interactable = value;
            resume.interactable = value && SaveSlots.Latest >= 0;
            select.interactable = value;
            closeButton.gameObject.SetActive(value);
        }

        static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        internal static AsyncOperation LoadStartRoom()
        {
            S.AppServices.RunContext.Reset();
            return SceneFlowService.Load(SceneId.StartRoom);
        }

        void EnterStartRoom()
        {
            if (play.interactable) BeginRun(null);
        }

        void BeginRun(TrialLoadout preset)
        {
            if (SceneLoadingView.IsLoading) return;
            if (SaveSlots.Full) { OpenSaves(); return; }
            BattleSession.StartingLoadout = preset;
            SetMenuEnabled(false);
            try
            {
                if (SaveSlots.Enabled) SaveSlots.Create(preset);
                var camera = Camera.main;
                if (camera && camera.TryGetComponent<S.World.StartMenuDayNightCycle>(out var cycle))
                    cycle.ContinueInStartRoom();
                LoadStartRoom();
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning(ex);
                BattleSession.StartingLoadout = null;
                SaveSlots.ReadMenu();
                OpenSaves("新游戏启动失败，请检查存档和磁盘空间");
            }
        }
    }
}
