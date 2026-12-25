using S.AppServices;
using S.Battle.UI;
using S.Player;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace S.UI
{
    internal sealed class RoomTestPanel
    {
        readonly LandscapeWalkTest walker;
        readonly GameObject panel;
        readonly Text line, iconCaption;
        readonly GameObject sticker, crayon;
        // Slot 0 is random. Keep number keys independent of the prefab sibling order.
        readonly Button[] shortcuts = new Button[9];
        CursorLockMode previousLock;
        bool previousCursor;

        internal bool IsOpen => panel && panel.activeSelf;

        internal RoomTestPanel(LandscapeWalkTest walker)
        {
            this.walker = walker;
            panel = Object.Instantiate(Resources.Load<GameObject>("Room_Prefab_TestDialogue"), walker.transform, false);
            panel.name = "Map tests";
            panel.SetActive(false);
            var content = panel.transform.Find("Conversation");
            LocalizedText.Bind(content, "Name", "room.testTitle");
            line = content.Find("Line").GetComponent<Text>();

            var maps = RunContext.AvailableMaps();
            var random = content.Find("Random").GetComponent<Button>();
            LocalizedText.Button(random, "room.testRandom");
            random.interactable = maps.Count > 0;
            random.onClick.AddListener(() => Enter(maps[Random.Range(0, maps.Count)]));
            shortcuts[0] = random;
            for (int i = 1; i < shortcuts.Length; i++)
            {
                string id = $"Map{i:00}";
                var button = content.Find(id).GetComponent<Button>();
                button.interactable = maps.Contains(id);
                button.onClick.AddListener(() => Enter(id));
                shortcuts[i] = button;
            }

            var practice = content.Find("Practice").GetComponent<Button>();
            LocalizedText.Button(practice, "room.testRange");
            practice.onClick.AddListener(() => Enter(null));
            var style = content.Find("IconStyle").GetComponent<Button>();
            iconCaption = style.GetComponentInChildren<Text>(true);
            sticker = style.transform.Find("Face/Sticker").gameObject;
            crayon = style.transform.Find("Face/Crayon").gameObject;
            style.onClick.AddListener(ToggleIcons);
            var cancel = content.Find("Cancel").GetComponent<Button>();
            LocalizedText.Button(cancel, "room.testClose");
            cancel.onClick.AddListener(Close);
            content.Find("CloseButton").GetComponent<Button>().onClick.AddListener(Close);
        }

        void ToggleIcons()
        {
            PartVisualLibrary.ToggleIconStyle();
            ShowIconStyle();
        }

        void ShowIconStyle()
        {
            PartVisualLibrary.ShowIconStyle(iconCaption);
            sticker.SetActive(!PartVisualLibrary.CrayonIcons);
            crayon.SetActive(PartVisualLibrary.CrayonIcons);
        }

        internal void Open()
        {
            previousLock = Cursor.lockState;
            previousCursor = Cursor.visible;
            walker.enabled = false;
            LanguageFonts.Apply(line);
            line.text = Loc.T("room.testLine");
            ShowIconStyle();
            panel.SetActive(true);
            MenuNavigation.Open(shortcuts[1]);
        }

        internal void InputStep()
        {
            if (Input.GetKeyDown(KeyCode.F12) || Input.GetKeyDown(KeyCode.Escape))
            {
                Close();
                return;
            }
            if (PartVisualLibrary.IconShortcutPressed)
            {
                ToggleIcons();
                return;
            }
            for (int i = 0; i < shortcuts.Length; i++)
            {
                if (!Input.GetKeyDown(KeyCode.Alpha0 + i) && !Input.GetKeyDown(KeyCode.Keypad0 + i)) continue;
                if (shortcuts[i].IsInteractable()) shortcuts[i].onClick.Invoke();
                return;
            }
            if (!GameSettings.Down(GameAction.Interact)) return;
            var selected = EventSystem.current?.currentSelectedGameObject;
            if (selected && selected.transform.IsChildOf(panel.transform) &&
                selected.TryGetComponent<Button>(out var button) && button.IsInteractable())
                button.onClick.Invoke();
        }

        void Enter(string mapId)
        {
            if (!IsOpen || SceneLoadingView.IsLoading) return;
            try
            {
                if (mapId == null) RoomTestVisit.EnterRange();
                else RunContext.BeginMapTest(mapId);
            }
            catch (System.Exception ex)
            {
                line.text = Loc.T("room.retry");
                Debug.LogWarning(ex.Message);
            }
        }

        internal void Close()
        {
            if (!IsOpen) return;
            panel.SetActive(false);
            if (walker) walker.enabled = true;
            Cursor.lockState = previousLock;
            Cursor.visible = previousCursor;
        }
    }
}
