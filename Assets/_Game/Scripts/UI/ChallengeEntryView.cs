using System.Collections.Generic;
using S.AppServices;
using UnityEngine;
using UnityEngine.UI;

namespace S.UI
{
    internal sealed class ChallengeEntryView
    {
        const int Rows = 5;
        readonly RectTransform page;
        readonly InputField input;
        readonly Button confirm, previous, next;
        readonly Text empty;
        readonly Text[] names = new Text[Rows], times = new Text[Rows];
        List<ChallengeScores.Entry> scores;
        int offset;

        internal bool Visible => page.gameObject.activeSelf;
        internal string Nickname => input.text.Trim();

        internal ChallengeEntryView(Transform content, Button template, UnityEngine.Events.UnityAction proceed)
        {
            page = new GameObject("Challenge entry", typeof(RectTransform)).GetComponent<RectTransform>();
            page.SetParent(content, false);
            page.sizeDelta = ((RectTransform)content).sizeDelta;
            var ink = content.Find("Name").GetComponent<Text>().color;

            Text Label(Transform parent, string name, float x, float y, float width, int size, string key = null)
            {
                var label = new GameObject(name, typeof(RectTransform)).AddComponent<Text>();
                label.rectTransform.SetParent(parent, false);
                label.rectTransform.anchoredPosition = new Vector2(x, y);
                label.rectTransform.sizeDelta = new Vector2(width, 46);
                label.color = ink;
                label.alignment = TextAnchor.MiddleCenter;
                label.raycastTarget = label.supportRichText = false;
                label.fontSize = label.resizeTextMaxSize = size;
                label.resizeTextMinSize = 16;
                label.resizeTextForBestFit = true;
                if (key != null) LocalizedText.Bind(label, key);
                else label.font = LanguageFonts.For(GameLanguage.Simplified);
                return label;
            }

            Button Action(string name, string key, float x, float y, float scale)
            {
                var button = Object.Instantiate(template, page, false);
                button.name = name;
                ((RectTransform)button.transform).anchoredPosition = new Vector2(x, y);
                button.transform.localScale = Vector3.one * scale;
                LocalizedText.Button(button, key);
                return button;
            }

            Label(page, "Nickname label", -274, 65, 410, 34, "challenge.nickname");
            var field = new GameObject("Nickname", typeof(RectTransform)).AddComponent<Image>();
            field.rectTransform.SetParent(page, false);
            field.rectTransform.anchoredPosition = new Vector2(-274, -5);
            field.rectTransform.sizeDelta = new Vector2(422, 72);
            field.color = new Color32(255, 249, 232, 245);
            var value = Label(field.transform, "Value", 0, 0, 392, 28);
            value.resizeTextForBestFit = false;
            var hint = Label(field.transform, "Hint", 0, 0, 392, 24, "challenge.placeholder");
            hint.color = new Color(ink.r, ink.g, ink.b, .66f);
            input = field.gameObject.AddComponent<InputField>();
            input.targetGraphic = field;
            input.textComponent = value;
            input.placeholder = hint;
            input.characterLimit = ChallengeScores.NameLimit;
            input.lineType = InputField.LineType.SingleLine;
            confirm = Action("Choose map", "challenge.select", -128, -239, 1f);
            confirm.onClick.AddListener(proceed);
            input.onValueChanged.AddListener(text => confirm.interactable = ChallengeScores.Valid(text));
            input.onSubmit.AddListener(_ =>
            {
                if (confirm.IsInteractable() && !input.wasCanceled) proceed();
            });

            Label(page, "Board", 230, 169, 500, 32, "challenge.board");
            Label(page, "Names", 120, 115, 302, 23, "challenge.nickname");
            Label(page, "Times", 397, 115, 200, 23, "challenge.time");
            empty = Label(page, "Empty", 230, 0, 500, 25, "challenge.empty");
            for (int i = 0; i < Rows; i++)
            {
                float y = 70 - i * 44;
                names[i] = Label(page, $"Name {i}", 120, y, 324, 25);
                times[i] = Label(page, $"Time {i}", 397, y, 200, 25);
            }
            previous = Action("Previous", "common.previous", 142, -164, .67f);
            next = Action("Next", "common.next", 320, -164, .67f);
            previous.onClick.AddListener(() => ShowScores(offset - Rows));
            next.onClick.AddListener(() => ShowScores(offset + Rows));
        }

        void ShowScores(int start)
        {
            offset = start;
            empty.gameObject.SetActive(scores.Count == 0);
            previous.gameObject.SetActive(scores.Count > Rows);
            next.gameObject.SetActive(scores.Count > Rows);
            previous.interactable = start > 0;
            next.interactable = start + Rows < scores.Count;
            for (int i = 0; i < Rows; i++)
            {
                int index = start + i;
                var score = index < scores.Count ? scores[index] : null;
                names[i].text = score == null ? "" : $"{index + 1}.  {score.nickname}";
                times[i].text = score == null ? "" : ChallengeScores.Format(score.centiseconds);
            }
        }

        internal void Open()
        {
            scores = ChallengeScores.Read();
            page.gameObject.SetActive(true);
            ShowScores(0);
            confirm.interactable = ChallengeScores.Valid(input.text);
            MenuNavigation.Open(input);
            input.Select();
            input.ActivateInputField();
        }

        internal void Hide() => page.gameObject.SetActive(false);
    }
}
