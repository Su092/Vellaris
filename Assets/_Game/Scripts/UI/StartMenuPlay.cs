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
        [SerializeField] SaveMenu savePrefab;
        [SerializeField] TrialMenu trialPrefab;
        [SerializeField] MenuSettingsPanel settingsPrefab;
        [SerializeField] S.Battle.UI.BattleItemChoiceView trialLibrary;
        [SerializeField] CanvasGroup cover;
        Button play;
        SaveMenu saves;
        TrialMenu trials;
        MenuSettingsPanel panel;

        void Awake()
        {
            S.AppServices.RunContext.Reset();
            BattleSession.StartingLoadout = null;
            SaveSlots.ReadMenu();
            play = GetComponent<Button>();
            LocalizedText.Button(play, "menu.start");
            LocalizedText.Button(settingsButton, "menu.settings");
            LocalizedText.Button(quitButton, "menu.quit");
            saves = Instantiate(savePrefab, cover.transform.parent, false);
            saves.Bind(LoadSlot, index => BeginRun(null, index), CloseSaves);
            trials = Instantiate(trialPrefab, cover.transform.parent, false);
            trials.Bind(trialLibrary, CloseTrials, SelectTrial);
            saves.trial.onClick.AddListener(OpenTrials);
            saves.range.onClick.AddListener(EnterRange);
        }

        void OpenSaves(string notice = null)
        {
            if (SceneLoadingView.IsLoading) return;
            SetMenuEnabled(false);
            cover.alpha = 0;
            saves.Open(notice);
        }

        void CloseSaves()
        {
            SetMenuEnabled(true);
            cover.alpha = 1;
            MenuNavigation.Open(play);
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
                OpenSaves(Loc.T("save.loadError"));
            }
        }

        void EnterRange()
        {
            if (!saves.range.interactable || SceneLoadingView.IsLoading) return;
            SetMenuEnabled(false);
            try { SceneFlowService.Load(SceneId.PracticeRange); }
            catch { OpenSaves(Loc.T("menu.rangeError")); throw; }
        }

        void OpenTrials()
        {
            SetMenuEnabled(false);
            saves.Hide();
            trials.Open();
        }

        void CloseTrials()
        {
            trials.Close();
            OpenSaves();
        }

        void SelectTrial(TrialLoadout preset)
        {
            if (!trials.IsOpen) return;
            trials.Close();
            BeginRun(preset);
        }

        void Start() => MenuNavigation.Open(play);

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
            play.onClick.AddListener(ChooseSave);
            settingsButton.onClick.AddListener(OpenSettings);
            quitButton.onClick.AddListener(Quit);
        }

        void OnDisable()
        {
            play.onClick.RemoveListener(ChooseSave);
            settingsButton.onClick.RemoveListener(OpenSettings);
            quitButton.onClick.RemoveListener(Quit);
        }

        void OpenSettings()
        {
            if (!panel)
            {
                panel = Instantiate(settingsPrefab, cover.transform.parent, false);
                panel.Build(CloseSettings);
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
            play.interactable = settingsButton.interactable = quitButton.interactable = value;
            cover.blocksRaycasts = value;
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

        void ChooseSave()
        {
            if (play.interactable) OpenSaves();
        }

        void BeginRun(TrialLoadout preset, int slot = -1)
        {
            if (SceneLoadingView.IsLoading) return;
            if (SaveSlots.Full) { OpenSaves(); return; }
            BattleSession.StartingLoadout = preset;
            SetMenuEnabled(false);
            try
            {
                if (SaveSlots.Enabled) SaveSlots.Create(preset, slot);
                var camera = Camera.main;
                if (camera && camera.TryGetComponent<S.World.StartMenuDayNightCycle>(out var cycle))
                    cycle.ContinueInStartRoom();
                LoadStartRoom();
                saves.Hide();
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning(ex);
                BattleSession.StartingLoadout = null;
                SaveSlots.ReadMenu();
                OpenSaves(Loc.T("save.createError"));
            }
        }
    }
}
