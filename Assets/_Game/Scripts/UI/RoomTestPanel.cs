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
        readonly ChallengePortal challenge;
        readonly ChallengeEntryView entry;
        readonly Text line, iconCaption;
        readonly GameObject sticker, crayon;
        // Slot 0 is random. Keep number keys independent of the prefab sibling order.
        readonly Button[] shortcuts = new Button[9];
        CursorLockMode previousLock;
        bool previousCursor;
        GameObject hiddenHud;

        internal bool IsOpen => panel && panel.activeSelf;

        internal RoomTestPanel(LandscapeWalkTest walker, ChallengePortal challenge = null)
        {
            this.walker = walker;
            this.challenge = challenge;
            panel = Object.Instantiate(Resources.Load<GameObject>("Room_Prefab_TestDialogue"), walker.transform, false);
            panel.name = challenge ? "Challenge maps" : "Map tests";
            panel.SetActive(false);
            var content = panel.transform.Find("Conversation");
            if (challenge)
            {
                content.Find("Line").gameObject.SetActive(false);
                line = content.Find("Name").GetComponent<Text>();
                line.alignment = TextAnchor.MiddleCenter;
                var title = line.rectTransform;
                title.anchoredPosition = new Vector2(0, title.anchoredPosition.y);
                title.sizeDelta = new Vector2(780f, title.sizeDelta.y);
            }
            else
            {
                LocalizedText.Bind(content, "Name", "room.testTitle");
                line = content.Find("Line").GetComponent<Text>();
            }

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
            var style = content.Find("IconStyle").GetComponent<Button>();
            var cancel = content.Find("Cancel").GetComponent<Button>();
            if (challenge)
            {
                panel.GetComponent<Image>().color = new Color32(28, 15, 48, 174);
                foreach (var label in content.GetComponentsInChildren<Text>(true))
                    if (label.GetComponentInParent<Button>(true))
                        label.color = new Color32(99, 30, 61, 255);
                Fit(line);
                practice.gameObject.SetActive(false);
                style.gameObject.SetActive(false);
                entry = new ChallengeEntryView(content, random, ShowMaps);
                // The two remaining actions share the centre of the bottom row.
                var left = (RectTransform)random.transform;
                var right = (RectTransform)cancel.transform;
                left.anchoredPosition = new Vector2(-128f, left.anchoredPosition.y);
                right.anchoredPosition = new Vector2(128f, right.anchoredPosition.y);
            }
            else
            {
                iconCaption = style.GetComponentInChildren<Text>(true);
                sticker = style.transform.Find("Face/Sticker").gameObject;
                crayon = style.transform.Find("Face/Crayon").gameObject;
                LocalizedText.Button(practice, "room.testRange");
                practice.onClick.AddListener(() => Enter(null));
                style.onClick.AddListener(ToggleIcons);
            }
            LocalizedText.Button(cancel, "room.testClose");
            cancel.onClick.AddListener(Close);
            content.Find("CloseButton").GetComponent<Button>().onClick.AddListener(Close);
        }

        static void Fit(Text label)
        {
            label.resizeTextMaxSize = label.fontSize;
            label.resizeTextMinSize = 17;
            label.resizeTextForBestFit = true;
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
            if (IsOpen) return;
            previousLock = Cursor.lockState;
            previousCursor = Cursor.visible;
            if (challenge && walker.ActiveBattle && walker.ActiveBattle.Hud.gameObject.activeSelf)
            {
                hiddenHud = walker.ActiveBattle.Hud.gameObject;
                hiddenHud.SetActive(false);
            }
            walker.enabled = false;
            LanguageFonts.Apply(line);
            line.text = Loc.T(challenge ? "challenge.title" : "room.testLine");
            if (challenge)
            {
                for (int i = 1; i < shortcuts.Length; i++)
                {
                    var label = shortcuts[i].GetComponentInChildren<Text>(true);
                    Fit(label);
                    LanguageFonts.Apply(label);
                    label.text = $"{i}   " + Loc.T($"challenge.map{i}");
                }
            }
            else ShowIconStyle();
            panel.SetActive(true);
            if (challenge)
            {
                foreach (var button in shortcuts) button.gameObject.SetActive(false);
                entry.Open();
            }
            else MenuNavigation.Open(shortcuts[1]);
        }

        void ShowMaps()
        {
            if (!IsOpen || !entry.Visible || !ChallengeScores.Valid(entry.Nickname)) return;
            entry.Hide();
            foreach (var button in shortcuts) button.gameObject.SetActive(true);
            MenuNavigation.Open(shortcuts[1]);
        }

        internal void InputStep()
        {
            if ((!challenge && Input.GetKeyDown(KeyCode.F12)) || Input.GetKeyDown(KeyCode.Escape))
            {
                Close();
                return;
            }
            // Text input owns digits and the interact key until confirmation.
            if (entry?.Visible == true) return;
            if (!challenge && PartVisualLibrary.IconShortcutPressed)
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
                if (challenge)
                {
                    if (entry.Visible) return;
                    challenge.Enter(mapId, walker.ActiveBattle, entry.Nickname);
                    // Close the selector without restoring movement or the range HUD
                    // underneath the expanding portal. Cancel still calls Close().
                    panel.SetActive(false);
                }
                else if (mapId == null) RoomTestVisit.EnterRange();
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
            if (hiddenHud && walker && walker.ActiveBattle) hiddenHud.SetActive(true);
            hiddenHud = null;
            Cursor.lockState = previousLock;
            Cursor.visible = previousCursor;
        }
    }
}
