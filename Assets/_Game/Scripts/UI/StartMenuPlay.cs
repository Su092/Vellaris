using S.Battle;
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
        [SerializeField] Sprite[] trialIcons;
        Button play, closeButton;
        TrialMenu trials;
        MenuSettingsPanel panel;

        void Awake()
        {
            S.AppServices.RunContext.Reset();
            BattleSession.StartingLoadout = null;
            play = GetComponent<Button>();
            closeButton = ProgressionPanel.CloseButton(play.GetComponentInParent<Canvas>().rootCanvas.transform, Quit);
            trials = new TrialMenu(play, trialIcons, OpenTrials, CloseTrials, SelectTrial, EnterRange);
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

        void Start() => MenuNavigation.Open(play);

        void LateUpdate()
        {
            if (trials.IsOpen && Input.GetKeyDown(KeyCode.Escape))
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
            BattleSession.StartingLoadout = preset;
            SetMenuEnabled(false);
            try
            {
                var camera = Camera.main;
                if (camera && camera.TryGetComponent<S.World.StartMenuDayNightCycle>(out var cycle))
                    cycle.ContinueInStartRoom();
                LoadStartRoom();
            }
            catch
            {
                BattleSession.StartingLoadout = null;
                SetMenuEnabled(true);
                throw;
            }
        }
    }
}
