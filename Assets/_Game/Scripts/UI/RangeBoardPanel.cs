using System.Collections.Generic;
using S.AppServices;
using S.Battle;
using S.Battle.UI;
using S.Player;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using static S.UI.RangeBoardUI;

namespace S.UI
{
    // Reuse the room dialogue, including its animated buttons, close control and input layer.
    internal sealed class RangeBoardPanel
    {
        readonly LandscapeWalkTest walker;
        readonly BattleSession range;
        readonly GameObject panel;
        readonly RectTransform content;
        readonly Button close, template;
        readonly Art art;
        RangeBuildView builds;
        RangeRankingView ranking;
        CursorLockMode previousLock;
        bool previousCursor, hudVisible;
        float previousTime;
        int opened;

        internal bool IsOpen => panel && panel.activeSelf;

        internal RangeBoardPanel(LandscapeWalkTest walker, BattleSession game, Art art)
        {
            this.walker = walker;
            this.art = art;
            range = game;
            panel = Object.Instantiate(Resources.Load<GameObject>("Room_Prefab_TestDialogue"), walker.transform, false);
            panel.name = "Range boards";
            panel.SetActive(false);
            panel.GetComponent<Image>().color = new Color32(23, 14, 48, 174);
            panel.GetComponent<CanvasScaler>().screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            content = (RectTransform)panel.transform.Find("Conversation");
            content.sizeDelta = new Vector2(1420, 800);
            content.localScale = Vector3.one * 1.17f;
            template = content.Find("Random").GetComponent<Button>();
            close = content.Find("CloseButton").GetComponent<Button>();
            foreach (Transform child in content) child.gameObject.SetActive(child == close.transform);
            var background = content.GetComponent<Image>();
            var glass = Box(content, "Glass", 0, 0, 1420, 800).gameObject.AddComponent<Image>();
            glass.sprite = art.glass = background.sprite;
            glass.raycastTarget = false;
            glass.transform.SetAsFirstSibling();
            background.sprite = art.backing;
            content.gameObject.AddComponent<Mask>();
            ((RectTransform)close.transform).anchoredPosition = new Vector2(598, 285);
            close.onClick.AddListener(Close);
        }

        void Begin()
        {
            previousCursor = Cursor.visible;
            previousLock = Cursor.lockState;
            previousTime = Time.timeScale;
            hudVisible = range.Hud.gameObject.activeSelf;
            opened = Time.frameCount;
            walker.enabled = false;
            range.Hud.gameObject.SetActive(false);
            Time.timeScale = 0f;
            panel.SetActive(true);
        }

        internal void OpenBuilds()
        {
            if (IsOpen) return;
            builds ??= new RangeBuildView(content, template, range, art, Close);
            Begin();
            builds.Open();
        }

        internal void OpenScores(List<ChallengeScores.Entry> scores)
        {
            if (IsOpen) return;
            ranking ??= new RangeRankingView(content, template, art, close, range);
            Begin();
            ranking.Open(scores);
        }

        internal void InputStep()
        {
            if (opened == Time.frameCount) return;
            if (SceneLoadingView.IsLoading) { Close(); return; }
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (ranking?.Back() != true) Close();
                return;
            }
            if (!GameSettings.Down(GameAction.Interact)) return;
            var selected = EventSystem.current?.currentSelectedGameObject;
            if (selected && selected.transform.IsChildOf(panel.transform) &&
                selected.TryGetComponent<Button>(out var button) && button.IsInteractable())
                button.onClick.Invoke();
        }

        internal void Close()
        {
            if (!IsOpen) return;
            builds?.Hide();
            ranking?.Hide();
            panel.SetActive(false);
            MenuNavigation.Open();
            Time.timeScale = previousTime;
            if (walker) walker.enabled = true;
            if (hudVisible && range && range.Hud && walker && walker.ActiveBattle == range)
                range.Hud.gameObject.SetActive(true);
            Cursor.lockState = previousLock;
            Cursor.visible = previousCursor;
        }
    }
}
