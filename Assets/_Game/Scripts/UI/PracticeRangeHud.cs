using S.UI;
using UnityEngine;
using UnityEngine.UI;

namespace S.Battle.UI
{
    internal sealed class PracticeRangeHud
    {
        readonly BattleSession game;
        readonly PracticeRange range;
        readonly RectTransform root;
        GameSettings shownSettings;
        GameLanguage shownLanguage;
        readonly Text[] labels;
        readonly double[] values;

        internal PracticeRangeHud(RectTransform parent, BattleSession owner, PracticeRange practice, RectTransform prefab)
        {
            game = owner;
            range = practice;
            root = Object.Instantiate(prefab, parent, false);
            root.name = "靶场统计";
            labels = new Text[range.Targets.Length];
            values = new double[labels.Length];
            var template = root.Find("Target").GetComponent<Text>();
            for (int i = 0; i < labels.Length; i++)
            {
                labels[i] = Object.Instantiate(template, root, false);
                labels[i].name = "单靶 " + (i + 1);
                labels[i].color = PartVisualLibrary.IvoryInk;
                values[i] = -1;
            }
        }

        BattleItemChoiceView.CardSlot detail;
        Text firstSlot, secondSlot;
        BattleHeldWeapon shownWeapon;
        bool detailOnLeft;

        internal void SetVisible(bool visible)
        {
            if (!visible) HideDetail();
            root.gameObject.SetActive(visible);
        }

        void HideDetail()
        {
            if (detail != null && detail.root.activeSelf) detail.root.SetActive(false);
            shownWeapon = null;
        }

        void CreateDetail()
        {
            detail = ((BattleItemChoiceView)game.Menus.PartVisuals).CloneCard(root);
            detail.root.name = "Rack weapon detail";
            detail.button.enabled = false;
            detail.selectionGlow.gameObject.SetActive(false);
            if (!detail.root.TryGetComponent(out CanvasGroup group)) group = detail.root.AddComponent<CanvasGroup>();
            group.blocksRaycasts = group.interactable = false;
            var rect = (RectTransform)detail.root.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
            rect.localRotation = Quaternion.identity;
            detail.cardBase.color = new Color32(150, 164, 219, 255);
            if (rect.Find("Liquid") is RectTransform liquid && liquid.TryGetComponent<Image>(out var fill))
                fill.color = new Color32(70, 76, 128, 255);
            detail.nameText.color = PartVisualLibrary.IvoryInk;
            detail.nameText.rectTransform.anchoredPosition = new Vector2(0f, 59f);

            firstSlot = CreateSlotHint(rect, "Slot 1", -21f);
            secondSlot = CreateSlotHint(rect, "Slot 2", -57f);
        }

        Text CreateSlotHint(RectTransform rect, string name, float offset)
        {
            var hint = new GameObject(name, typeof(RectTransform), typeof(Text), typeof(Shadow));
            hint.layer = detail.root.layer;
            hint.transform.SetParent(rect, false);
            var equipHint = hint.GetComponent<Text>();
            equipHint.raycastTarget = false;
            equipHint.alignment = TextAnchor.MiddleLeft;
            equipHint.fontSize = 29 * PartCardBinder.TextSampling;
            equipHint.horizontalOverflow = HorizontalWrapMode.Overflow;
            equipHint.color = PartVisualLibrary.IvoryInk;
            var line = equipHint.rectTransform;
            line.anchorMin = line.anchorMax = new Vector2(.5f, 0f);
            line.anchoredPosition = new Vector2(0f, offset);
            var shadow = hint.GetComponent<Shadow>();
            shadow.effectColor = PartVisualLibrary.PlumInk;
            shadow.effectDistance = new Vector2(2f, -2f) * PartCardBinder.TextSampling;
            return equipHint;
        }

        void BindSlot(Text label, int index, GameAction action)
        {
            LanguageFonts.ApplyButton(label);
            var key = GameSettings.Caption(action);
            var carried = game.PracticeWeaponAt(index);
            label.text = carried
                ? Loc.Format("practice.replace", key, BattlePauseView.WeaponName(carried.Frame))
                : Loc.Format("practice.equip", key);
        }

        void RefreshDetail(bool textChanged)
        {
            var rack = game.RoomRack;
            var frame = rack && rack.Focused ? rack.InspectedFrame : null;
            if (!frame.HasValue) { HideDetail(); return; }
            if (detail == null) CreateDetail();
            if (!shownWeapon || shownWeapon.Frame != frame.Value || textChanged || !detail.root.activeInHierarchy)
            {
                shownWeapon = System.Array.Find(game.Menus.WeaponChoices, w => w.Frame == frame.Value);
                if (!shownWeapon) { HideDetail(); return; }
                detail.root.SetActive(true);
                EliteChestView.BindWeapon(detail, shownWeapon, detailed: true);
                detailOnLeft = game.RackGaze.x > 0f;
                var preview = (RectTransform)detail.root.GetComponentInChildren<StationWeaponPreview>().transform;
                preview.anchoredPosition = new Vector2(0f, 162f);
                preview.localScale = Vector3.one * 1.55f;
                BindSlot(firstSlot, 0, GameAction.Slot1);
                BindSlot(secondSlot, 1, GameAction.Slot2);
                // Centre the two lines as a group so the key captions stay aligned.
                float width = Mathf.Ceil(Mathf.Max(firstSlot.preferredWidth, secondSlot.preferredWidth)) + 2f;
                float available = ((RectTransform)detail.root.transform).rect.width;
                float scaleHint = Mathf.Min(1f / PartCardBinder.TextSampling, available / width);
                firstSlot.rectTransform.localScale = secondSlot.rectTransform.localScale = Vector3.one * scaleHint;
                firstSlot.rectTransform.sizeDelta = secondSlot.rectTransform.sizeDelta =
                    new Vector2(width, 36f * PartCardBinder.TextSampling);
            }

            // Keep the card on the side opposite the selected weapon, clear of the reticle.
            var rect = (RectTransform)detail.root.transform;
            Vector2 area = root.rect.size;
            float scale = Mathf.Min(area.y * .7f / rect.rect.height, area.x * .42f / rect.rect.width);
            rect.localScale = Vector3.one * scale;
            float edge = area.x * .47f - rect.rect.width * scale * .5f;
            rect.anchoredPosition = new Vector2(detailOnLeft ? -edge : edge, area.y * .125f);
        }

        internal void Refresh()
        {
            if (!game.Playing) { HideDetail(); return; }
            if (game.InRoomRange)
                RefreshDetail(shownSettings != GameSettings.Current || shownLanguage != Loc.Current);
            shownLanguage = Loc.Current;
            shownSettings = GameSettings.Current;

            double now = Time.timeAsDouble;
            range.Combined.Advance(now);
            for (int i = 0; i < labels.Length; i++)
            {
                var target = range.Targets[i];
                var meter = target.Meter;
                meter.Advance(now);
                var pos = game.eyes.WorldToViewportPoint(game.InRoomRange ? target.Aim + Vector3.up * .92f :
                    target.transform.position + Vector3.up * 2.52f);
                var plate = labels[i].rectTransform;
                double dps = meter.DisplayDps(now);
                bool visible = dps > 0 && pos.z > 0 && pos.z < 20 &&
                    pos.x > 0 && pos.x < 1 && pos.y > 0 && pos.y < 1;
                if (plate.gameObject.activeSelf != visible) plate.gameObject.SetActive(visible);
                if (!visible) continue;
                plate.localScale = Vector3.one * Mathf.Clamp(10f / pos.z, .55f, 1f);
                plate.anchoredPosition = Vector2.Scale(root.rect.size, new Vector2(pos.x - .5f, pos.y - .5f));
                double whole = System.Math.Truncate(dps);
                if (values[i] == whole) continue;
                values[i] = whole;
                labels[i].text = whole.ToString("0", System.Globalization.CultureInfo.InvariantCulture);
            }
        }
    }
}
