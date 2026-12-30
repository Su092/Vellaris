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
        Text localizedTitle;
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
            BindGameTitle();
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

        void BindGameTitle()
        {
            // The English wordmark is already part of the cover artwork.
            var logo = cover.transform.Find("Vellaris");
            if (!logo) return;
            var go = new GameObject("Localized title", typeof(RectTransform), typeof(Text), typeof(Shadow));
            go.layer = logo.gameObject.layer;
            localizedTitle = go.GetComponent<Text>();
            var rect = localizedTitle.rectTransform;
            rect.SetParent(logo, false);
            rect.anchorMin = rect.anchorMax = new Vector2(.5f, 0f);
            rect.sizeDelta = new Vector2(420f, 44f);
            rect.anchoredPosition = new Vector2(0f, -10f);
            localizedTitle.alignment = TextAnchor.MiddleCenter;
            localizedTitle.fontSize = 32;
            localizedTitle.raycastTarget = false;
            localizedTitle.color = new Color32(255, 249, 241, 255);
            var shadow = go.GetComponent<Shadow>();
            shadow.effectColor = new Color32(125, 48, 65, 125);
            shadow.effectDistance = new Vector2(0f, -2f);
        }

        void RefreshGameTitle()
        {
            if (!localizedTitle) return;
            localizedTitle.enabled = Loc.Current != GameLanguage.English;
            LanguageFonts.Apply(localizedTitle);
            localizedTitle.text = Loc.T("menu.gameTitle");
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
            Loc.Changed += RefreshGameTitle;
            RefreshGameTitle();
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            play.onClick.AddListener(ChooseSave);
            settingsButton.onClick.AddListener(OpenSettings);
            quitButton.onClick.AddListener(Quit);
        }

        void OnDisable()
        {
            Loc.Changed -= RefreshGameTitle;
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
