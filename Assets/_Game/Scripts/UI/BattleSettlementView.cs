using System.Collections;
using System.Collections.Generic;
using S.Core;
using UnityEngine;
using UnityEngine.UI;

namespace S.Battle.UI
{
    internal sealed class BattleSettlementView : MonoBehaviour
    {
        RectTransform layout;
        Text resultCue;

        internal void Open(RectTransform prefab, BattleSession game, BattleHeldWeapon[] choices,
            IPartVisualProvider parts, PartDetailView detailPrefab)
        {
            var overlay = (RectTransform)transform;
            overlay.anchorMin = Vector2.zero;
            overlay.anchorMax = Vector2.one;
            overlay.offsetMin = overlay.offsetMax = Vector2.zero;
            var shade = gameObject.AddComponent<Image>();
            shade.color = Color.clear;
            layout = Instantiate(prefab, overlay, false);
            Fit();

            var summary = (RectTransform)layout.Find("Summary");
            bool won = game.Screen == ScreenState.Victory;
            var heading = summary.Find("Heading").GetComponent<Text>();
            heading.text = won ? "成功" : "失败";
            SetText(summary, "Level badge/Level", $"Lv. {game.Run.Level}");
            int seconds = Mathf.FloorToInt(game.TotalElapsed);
            SetText(summary, "Time/Value", $"{seconds / 60:00}:{seconds % 60:00}");
            SetText(summary, "Kills/Value", game.Kills.ToString());

            var player = game.GetComponent<BattlePlayerView>();
            SetText(summary, "Character", player.Character.displayName);
            var equipped = player.WeaponPrefab;
            ShowDamage(summary, game, choices, equipped);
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
            back.navigation = new Navigation { mode = Navigation.Mode.None };
            void ReturnToRoom()
            {
                if (!back.interactable) return;
                back.interactable = false;
                S.UI.StartMenuPlay.LoadStartRoom();
            }
            back.onClick.AddListener(ReturnToRoom);
            S.UI.ProgressionPanel.CloseButton(layout, ReturnToRoom);
            StartCoroutine(Reveal(shade, heading, won, back));
        }

        IEnumerator Reveal(Image shade, Text heading, bool won, Button back)
        {
            var panel = layout.gameObject.AddComponent<CanvasGroup>();
            panel.alpha = 0f;
            panel.blocksRaycasts = panel.interactable = back.interactable = false;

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
            Color veil = new Color32(27, 18, 33, 255);
            const float sceneHold = .16f, cueIn = .25f, cueHold = .42f, panelIn = .38f;
            float elapsed = 0f;
            while (elapsed < sceneHold + cueIn + cueHold + panelIn)
            {
                float appear = Mathf.SmoothStep(0f, 1f, (elapsed - sceneHold) / cueIn);
                float reveal = Mathf.SmoothStep(0f, 1f, (elapsed - sceneHold - cueIn - cueHold) / panelIn);
                accent.a = appear * (1f - reveal);
                resultCue.color = accent;
                rect.anchoredPosition = Vector2.down * ((1f - appear) * 14f * layout.localScale.y);
                veil.a = .54f * appear * (1f - reveal);
                shade.color = veil;
                panel.alpha = reveal;
                yield return null;
                elapsed += Time.unscaledDeltaTime;
            }

            Destroy(resultCue.gameObject);
            shade.color = Color.clear;
            panel.alpha = 1f;
            panel.blocksRaycasts = panel.interactable = back.interactable = true;
            S.UI.MenuNavigation.Open(back);
        }

        static void ShowDamage(RectTransform summary, BattleSession game, BattleHeldWeapon[] choices, BattleHeldWeapon equipped)
        {
            SetText(summary, "Breakdown", "武器伤害");
            foreach (var sample in new[] { "音叉", "音叉 Track", "音叉 Fill", "音叉 Count", "Rewards", "Reward divider" })
                summary.Find(sample).gameObject.SetActive(false);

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
                float y = -606f - 64f * i;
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
            float height = 670f + 64f * (weapons.Count - 1);
            summary.anchoredPosition += Vector2.up * (summary.rect.height - height) * (1f - summary.pivot.y);
            summary.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
        }

        void BindWeapon(Transform row, BattleHeldWeapon weapon, BattleSession game,
            IPartVisualProvider parts, PartDetailView detailPrefab)
        {
            SetText(row, "Name", BattlePauseView.WeaponName(weapon.Frame));
            var rack = game.RackFor(weapon);
            var detail = Instantiate(detailPrefab, layout, false);
            detail.gameObject.SetActive(false);
            int count = GunStats.For(weapon.Frame).Slots;
            var slots = new BattlePauseView.Slot[count];
            var template = (RectTransform)row.Find("Slot 1");
            var last = (RectTransform)row.Find("Slot 8");
            var start = template.anchoredPosition;
            float span = last.anchoredPosition.x - start.x;
            for (int i = 0; i < count; i++)
            {
                string name = $"Slot {i + 1}";
                var slot = (RectTransform)row.Find(name);
                if (!slot)
                {
                    slot = Instantiate(template, row, false);
                    slot.name = name;
                }
                slot.anchoredPosition = start + Vector2.right * (span * i / (count - 1));
                slot.localScale = Vector3.one * Mathf.Min(1f, 8f / count);
                var item = rack[i];
                slot.GetComponent<Image>().raycastTarget = true;
                if (!slot.TryGetComponent<PartSlotTarget>(out var target))
                    target = slot.gameObject.AddComponent<PartSlotTarget>();
                target.Bind(detail, item, index: i);
                slots[i].target = target;
                var icon = SlotImage(slot, template, "Part", item != null);
                if (icon) PartVisualLibrary.BindIcon(icon, parts, item?.Kind);
                var frame = SlotImage(slot, template, "Quality", item != null);
                if (frame)
                {
                    frame.sprite = item == null ? null : parts.FrameFor(item.Kind);
                    frame.enabled = frame.sprite;
                }
            }
            detail.BindEquipment(game.GunFor(weapon), slots);
        }

        static Image SlotImage(Transform slot, Transform template, string name, bool required)
        {
            var child = slot.Find(name);
            if (!child && !required) return null;
            if (!child)
            {
                child = Instantiate(template.Find(name), slot, false);
                child.name = name;
            }
            return child.GetComponent<Image>();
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
