using System.Collections;
using System.Collections.Generic;
using S.AppServices;
using S.Core;
using UnityEngine;
using UnityEngine.UI;

namespace S.Battle.UI
{
    public sealed class BattleSettlementView : MonoBehaviour
    {
        public RectTransform layout;
        public Image shade;
        public Button statistics;
        public RectTransform breakdown;
        Text resultCue;

        internal void Open(BattleSession game, BattleHeldWeapon[] choices,
            IPartVisualProvider parts, PartDetailView detailPrefab)
        {
            Fit();

            var summary = (RectTransform)layout.Find("Summary");
            if (GetComponentInParent<S.UI.BattleLiquidPreview>() is { } preview)
            {
                // The settlement artwork has its rose fill painted into each panel.
                preview.RegisterFill(summary.GetComponent<Image>());
                preview.RegisterFill(summary.Find("Time").GetComponent<Image>());
                preview.RegisterFill(summary.Find("Kills").GetComponent<Image>());
                preview.RegisterInk(summary.Find("Level badge").GetComponent<Image>());
                preview.RegisterInk(layout.Find("Weapon 1/Name").GetComponent<Text>());
                preview.RegisterInk(layout.Find("Weapon 2/Name").GetComponent<Text>());
            }

            bool won = game.Screen == ScreenState.Victory;
            var heading = summary.Find("Heading").GetComponent<Text>();
            LanguageFonts.Apply(heading);
            // The longer challenge title needs the wide centre of the curved panel.
            if (game.IsChallenge)
                heading.rectTransform.anchoredPosition = new Vector2(0f, heading.rectTransform.anchoredPosition.y);
            heading.text = game.IsChallenge ? Loc.T(won ? "challenge.win" : "challenge.loss")
                : Loc.T(won ? "stats.win" : "stats.loss");
            LocalizedText.Bind(summary, "Time/Label", game.IsChallenge && won ? "challenge.time" : "stats.time");
            LocalizedText.Bind(summary, "Kills/Label", "stats.kills");
            LocalizedText.Button(statistics, "stats.damage");
            SetText(summary, "Level badge/Level", $"Lv.{game.Run.Level}");
            int seconds = Mathf.FloorToInt(game.TotalElapsed);
            SetText(summary, "Time/Value", $"{seconds / 60:00}:{seconds % 60:00}");
            SetText(summary, "Kills/Value", game.Kills.ToString());

            var player = game.GetComponent<BattlePlayerView>();
            var equipped = player.WeaponPrefab;
            if (game.IsChallenge)
            {
                var name = summary.Find("Character").GetComponent<Text>();
                name.supportRichText = false;
                name.font = LanguageFonts.For(GameLanguage.Simplified);
                name.rectTransform.sizeDelta = new Vector2(258f, 54f);
                name.resizeTextForBestFit = true;
                name.resizeTextMinSize = 14;
                name.text = game.ChallengeNickname;
                var time = summary.Find("Time/Value").GetComponent<Text>();
                LanguageFonts.Apply(time);
                time.horizontalOverflow = HorizontalWrapMode.Wrap;
                time.resizeTextForBestFit = true;
                time.resizeTextMinSize = 16;
                time.text = ChallengeScores.Format(ChallengeScores.TimeValue(game.TotalElapsed));
            }
            else SetText(summary, "Character", BattlePauseView.WeaponName(equipped.Frame));
            ShowDamage(breakdown, game, choices, equipped);
            statistics.onClick.AddListener(() =>
            {
                bool show = !breakdown.gameObject.activeSelf;
                if (show) S.UI.BattleLiquidPreview.BeforeOpen(this);
                breakdown.gameObject.SetActive(show);
                summary.Find("Time").gameObject.SetActive(!show);
                summary.Find("Kills").gameObject.SetActive(!show);
            });
            BindWeapon(layout.Find("Weapon 1"), equipped, game, parts, detailPrefab);
            var second = layout.Find("Weapon 2");
            second.gameObject.SetActive(false);
            foreach (var weapon in choices)
            {
                if (weapon == equipped || !game.OwnsWeapon(weapon)) continue;
                BindWeapon(second, weapon, game, parts, detailPrefab);
                second.gameObject.SetActive(true);
                break;
            }

            var back = layout.Find("Return").GetComponent<Button>();
            LocalizedText.Button(back, "common.back");
            back.navigation = new Navigation { mode = Navigation.Mode.None };
            if (game.IsChallenge)
            {
                var retry = Instantiate(back, layout, false);
                retry.name = "Challenge retry";
                ((RectTransform)retry.transform).anchoredPosition += Vector2.left * 400f;
                LocalizedText.Button(retry, "challenge.retry");
                back.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnLeft = retry };
                retry.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnRight = back };
                retry.onClick.AddListener(() =>
                {
                    if (!back.interactable || S.UI.SceneLoadingView.IsLoading) return;
                    game.Restart();
                    back.interactable = retry.interactable = false;
                    if (won) Destroy(gameObject);
                });
            }
            void ReturnToRoom()
            {
                if (!back.interactable) return;
                if (game.IsChallenge) game.ReturnFromChallenge();
                else if (!won) S.UI.StartMenuPlay.LoadStartRoom();
                back.interactable = false;
                if (won) Destroy(gameObject);
            }
            back.onClick.AddListener(ReturnToRoom);
            if (won) S.UI.SceneLoadingView.HoldForVictory(this);
            StartCoroutine(Reveal(shade, heading, won, back));
        }

        IEnumerator Reveal(Image shade, Text heading, bool won, Button back)
        {
            var panel = layout.GetComponent<CanvasGroup>();
            panel.alpha = 0f;
            panel.blocksRaycasts = panel.interactable = back.interactable = false;

            shade.color = Color.clear;
            if (won)
                while (!S.UI.SceneLoadingView.Covered) yield return null;

            resultCue = Instantiate(heading, transform, false);
            resultCue.name = "Result cue";
            resultCue.raycastTarget = false;
            resultCue.alignment = TextAnchor.MiddleCenter;
            resultCue.resizeTextForBestFit = false;
            resultCue.fontSize = 76;
            var rect = resultCue.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
            rect.sizeDelta = new Vector2(420f, 120f);
            Fit();

            Color accent = won ? new Color32(179, 237, 211, 255) : new Color32(255, 178, 177, 255);
            Color veil = Color.black;
            const float sceneHold = .16f, cueIn = .25f, cueHold = .42f, panelIn = .38f;
            float elapsed = 0f;
            while (elapsed < sceneHold + cueIn + cueHold + panelIn)
            {
                float appear = Mathf.SmoothStep(0f, 1f, (elapsed - sceneHold) / cueIn);
                float reveal = Mathf.SmoothStep(0f, 1f, (elapsed - sceneHold - cueIn - cueHold) / panelIn);
                accent.a = appear * (1f - reveal);
                resultCue.color = accent;
                rect.anchoredPosition = Vector2.down * ((1f - appear) * 14f * layout.localScale.y);
                veil.a = appear * Mathf.Lerp(.54f, won ? .52f : .3f, reveal);
                shade.color = veil;
                panel.alpha = reveal;
                yield return null;
                elapsed += Time.unscaledDeltaTime;
            }

            Destroy(resultCue.gameObject);
            shade.color = new Color32(0, 0, 0, won ? (byte)133 : (byte)77);
            panel.alpha = 1f;
            panel.blocksRaycasts = panel.interactable = back.interactable = true;
            S.UI.MenuNavigation.Open(back);
        }

        static void ShowDamage(RectTransform summary, BattleSession game, BattleHeldWeapon[] choices, BattleHeldWeapon equipped)
        {
            var weapons = new List<BattleHeldWeapon> { equipped };
            foreach (var weapon in choices)
                if (weapon != equipped && (game.OwnsWeapon(weapon) || game.DamageFor(weapon.Frame) > 0d))
                    weapons.Add(weapon);
            double total = 0d;
            foreach (var weapon in weapons) total += game.DamageFor(weapon.Frame);

            var nameTemplate = (RectTransform)summary.Find("种子手枪");
            var trackTemplate = (RectTransform)summary.Find("种子手枪 Track");
            var fillTemplate = (RectTransform)summary.Find("种子手枪 Fill");
            var valueTemplate = (RectTransform)summary.Find("种子手枪 Count");
            for (int i = 0; i < weapons.Count; i++)
            {
                float y = -38f - Mathf.Min(60f, 300f / weapons.Count) * i;
                RectTransform Place(RectTransform template, string label, float x, float width)
                {
                    var rect = i == 0 ? template : Instantiate(template, summary, false);
                    rect.name = $"Damage {i + 1} {label}";
                    rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
                    rect.anchoredPosition = new Vector2(x, y);
                    return rect;
                }
                var weapon = weapons[i];
                var amount = game.DamageFor(weapon.Frame);
                var name = Place(nameTemplate, "Name", 158f, 214f).GetComponent<Text>();
                name.text = BattlePauseView.WeaponName(weapon.Frame);
                name.resizeTextForBestFit = true;
                const float left = 278f, width = 250f;
                Place(trackTemplate, "Track", left + width / 2f, width);
                float fillWidth = total > 0d ? width * (float)(amount / total) : 0f;
                Place(fillTemplate, "Fill", left + fillWidth / 2f, fillWidth);
                var value = Place(valueTemplate, "Value", 623f, 174f).GetComponent<Text>();
                value.text = amount.ToString("0.#");
                value.resizeTextForBestFit = true;
            }
        }

        void BindWeapon(Transform row, BattleHeldWeapon weapon, BattleSession game,
            IPartVisualProvider parts, PartDetailView detailPrefab)
        {
            LocalizedText.Bind(row, "Slot label", "common.weapon");
            SetText(row, "Name", BattlePauseView.WeaponName(weapon.Frame));
            var rack = game.RackFor(weapon);
            var detail = Instantiate(detailPrefab, layout, false);
            detail.gameObject.SetActive(false);
            int count = GunStats.For(weapon.Frame).Slots;
            var slots = new BattlePauseView.Slot[count];
            for (int i = 0; i < 12; i++)
            {
                var slot = (RectTransform)row.Find($"Slot {i + 1}");
                slot.gameObject.SetActive(i < count);
                if (i >= count) continue;
                var item = rack[i];
                slot.GetComponent<Image>().raycastTarget = true;
                if (!slot.TryGetComponent<PartSlotTarget>(out var target))
                    target = slot.gameObject.AddComponent<PartSlotTarget>();
                target.Bind(detail, item, index: i);
                slots[i].target = target;
                PartVisualLibrary.BindIcon(slot.Find("Part").GetComponent<Image>(), parts, item?.Kind);
                var frame = slot.Find("Quality").GetComponent<Image>();
                frame.sprite = item == null ? null : parts.FrameFor(item.Kind);
                frame.enabled = frame.sprite;
            }
            detail.BindEquipment(game.GunFor(weapon), slots);
        }

        static void SetText(Transform parent, string path, string value) =>
            parent.Find(path).GetComponent<Text>().text = value;

        void OnRectTransformDimensionsChange() => Fit();

        void Fit()
        {
            if (!layout) return;
            var size = ((RectTransform)transform).rect.size;
            layout.localScale = Vector3.one * Mathf.Min(size.x / layout.sizeDelta.x, size.y / layout.sizeDelta.y);
            if (resultCue) resultCue.rectTransform.localScale = layout.localScale;
        }
    }
}
