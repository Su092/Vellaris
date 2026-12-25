using System;
using System.Collections.Generic;
using S.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace S.Battle.UI
{
    public sealed class UpgradeStationView : MonoBehaviour
    {
        public RectTransform layout;
        public BattlePauseView.Slot[] equipment, bag;
        public StationWeaponPreview preview;
        public PartDetailView detail;
        public Button discard;
        public Button previousWeapon, nextWeapon;
        public BattleHeldWeapon[] weaponChoices;
        BattleHeldWeapon[] available;
        int weaponIndex;
        BattleSession session;
        IPartVisualProvider library;
        public Image dragIcon;
        public RectTransform weaponSurface, bagSurface;
        PartSlotTarget dragSource;
        ChainItem draggedItem;
        int pointerId;
        const double DiscardHoldSeconds = 1.5;
        double discardEntered = -1;
        RectTransform discardRect;
        Text discardLabel;
        StationProgressBorder discardBorder;
        Vector2 dragScreenPoint;
        Camera dragCamera;
        float vanishTime;
        StationProgressBorder fullArea;
        RectTransform rejectedIcon;
        Vector3 iconRestScale;
        float rejectedAt;
        static string HoldHint => Loc.T("station.hold");
        readonly List<StationPartMotion> motions = new List<StationPartMotion>();
        internal bool Dragging => dragSource != null;

        internal void Open(BattleSession game, IPartVisualProvider icons, BattleHeldWeapon weapon)
        {
            FinishMotions();
            session = game;
            library = icons;
            CancelDrag();
            available = Array.FindAll(weaponChoices, game.CanSelectWeapon);
            previousWeapon.gameObject.SetActive(available.Length > 1);
            nextWeapon.gameObject.SetActive(available.Length > 1);
            weaponIndex = Array.FindIndex(available, choice => choice.Frame == weapon.Frame);
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            InventorySlotGrid.FitBagSlots(ref bag, game.Run.Bag.Length, game.IsPractice);
            if (game.IsPractice && !tiers) BuildPracticeControls();
            if (returnHint)
            {
                ShowIconStyle();
                LanguageFonts.Apply(returnHint);
                returnHint.text = Loc.Format("station.back", GameSettings.Caption(GameAction.Bag));
                for (int i = 0; i < tierLabels.Length; i++)
                {
                    LanguageFonts.Apply(tierLabels[i]);
                    tierLabels[i].text = Loc.Format("station.tier", i + 1);
                }
            }
            LanguageFonts.Apply(discardLabel);
            discardLabel.text = HoldHint;
            Fit();
            Refresh();
            preview.gameObject.SetActive(available.Length > 1 || game.IsPractice);
            if (preview.gameObject.activeSelf)
            {
                preview.Detail = detail;
                preview.Show(weapon);
            }
        }

        RectTransform tiers;
        Text returnHint, iconCaption;

        internal void ShowIconStyle()
        {
            if (iconCaption) PartVisualLibrary.ShowIconStyle(iconCaption);
        }

        readonly Text[] tierLabels = new Text[ItemFusion.MaxLevel];

        void BuildPracticeControls()
        {
            tiers = S.UI.MenuSettingsPanel.Place(layout, "靶场装配", 0, 474, 1360, 82);
            var background = tiers.gameObject.AddComponent<Image>();
            background.color = new Color32(65, 33, 54, 225);
            background.raycastTarget = false;
            Text Caption(Transform parent, string text, float x, int width)
            {
                var label = S.UI.MenuSettingsPanel.Place(parent, "Label", x, 0, width, 64).gameObject.AddComponent<Text>();
                label.font = session.Menus.LocalizedFont;
                label.fontSize = 26;
                label.resizeTextForBestFit = true;
                label.resizeTextMinSize = 14;
                label.resizeTextMaxSize = 26;
                label.alignment = TextAnchor.MiddleCenter;
                label.color = PartVisualLibrary.IvoryInk;
                label.raycastTarget = false;
                label.text = text;
                return label;
            }

            LocalizedText.Bind(Caption(tiers, "", -312, 720), "station.free");
            returnHint = Caption(tiers, "", 564, 220);
            var style = S.UI.MenuSettingsPanel.Place(layout, "IconStyle", 0, -405, 360, 64);
            var surface = style.gameObject.AddComponent<Image>();
            surface.color = PartVisualLibrary.RoseInk;
            var toggle = style.gameObject.AddComponent<Button>();
            toggle.targetGraphic = surface;
            toggle.onClick.AddListener(session.Menus.ToggleIconStyle);
            iconCaption = Caption(style, "", 0, 336);

            var buttons = new Button[ItemFusion.MaxLevel];
            void Select(int tier)
            {
                if (Dragging) return;
                FinishMotions();
                session.SelectPracticeTier(tier);
                for (int j = 0; j < buttons.Length; j++)
                {
                    bool selected = tier == j + 1;
                    buttons[j].image.color = selected ? new Color32(164, 233, 205, 255) : PartVisualLibrary.RoseInk;
                    buttons[j].GetComponentInChildren<Text>().color = selected ? PartVisualLibrary.PlumInk : PartVisualLibrary.IvoryInk;
                }
                Refresh();
            }
            for (int i = 0; i < buttons.Length; i++)
            {
                int tier = i + 1;
                float step = 400f / buttons.Length;
                var rect = S.UI.MenuSettingsPanel.Place(tiers, "取用等级 " + tier, 48 + step * (i + .5f), 0, step - 8, 58);
                var image = rect.gameObject.AddComponent<Image>();
                var button = buttons[i] = rect.gameObject.AddComponent<Button>();
                button.targetGraphic = image;
                button.onClick.AddListener(() => Select(tier));
                tierLabels[i] = Caption(rect, "", 0, (int)step);
            }
            Select(session.Run.Bag[0].Level);
        }

        void Awake()
        {
            discardRect = (RectTransform)discard.transform;
            discardRect.anchorMin = discardRect.anchorMax = new Vector2(1f, 0f);
            discardRect.pivot = new Vector2(1f, 0f);
            discardRect.anchoredPosition = new Vector2(-52f, 44f);
            discardRect.sizeDelta = new Vector2(268f, 80f);
            discardLabel = discard.GetComponentInChildren<Text>(true);
            discardLabel.resizeTextForBestFit = true;
            discardLabel.resizeTextMinSize = 15;
            discardLabel.resizeTextMaxSize = discardLabel.fontSize;
            var caption = discardLabel.rectTransform;
            caption.anchorMin = Vector2.zero;
            caption.anchorMax = Vector2.one;
            caption.offsetMin = new Vector2(72f, 0f);
            caption.offsetMax = new Vector2(-10f, 0f);
            discardLabel.text = HoldHint;
            fullArea = StationProgressBorder.Create(layout, "Full slots outline");
            fullArea.rectTransform.anchorMin = fullArea.rectTransform.anchorMax = Vector2.one * .5f;
            fullArea.transform.SetSiblingIndex(detail.transform.GetSiblingIndex());
            discardBorder = StationProgressBorder.Create(dragIcon.rectTransform, "Discard hold progress");
            previousWeapon.onClick.AddListener(() => CycleWeapon(-1));
            nextWeapon.onClick.AddListener(() => CycleWeapon(1));
            layout.Find("Resume").GetComponent<Button>().onClick.AddListener(() => session.Resume());
        }

        void CycleWeapon(int direction)
        {
            if (session.Screen != ScreenState.Bag || available.Length < 2) return;
            weaponIndex = (weaponIndex + direction + available.Length) % available.Length;
            var weapon = available[weaponIndex];
            FinishMotions();
            session.SelectStationWeapon(weapon);
            CancelDrag();
            Refresh();
            preview.Show(weapon);
        }

        void LateUpdate()
        {
            Fit();
            if (Dragging) UpdateDiscardHover();
            if (rejectedIcon) DrawRejection();
            if (vanishTime > 0f)
            {
                vanishTime = Mathf.Max(0f, vanishTime - Time.unscaledDeltaTime);
                dragIcon.rectTransform.localScale = Vector3.one * Mathf.SmoothStep(0f, 1f, vanishTime / .16f);
                if (vanishTime == 0f) dragIcon.gameObject.SetActive(false);
            }
            for (int i = motions.Count - 1; i >= 0; i--)
                if (motions[i].Advance(Time.unscaledDeltaTime)) FinishMotion(i);
        }

        void FinishMotion(int index)
        {
            motions[index].Finish();
            motions.RemoveAt(index);
        }

        void FinishMotions()
        {
            for (int i = motions.Count - 1; i >= 0; i--) FinishMotion(i);
        }

        void RevealSlot(int index)
        {
            for (int i = motions.Count - 1; i >= 0; i--)
                if (motions[i].Destination == index) FinishMotion(i);
        }

        void Fit()
        {
            var bounds = ((RectTransform)transform).rect.size;
            if (Screen.width == 0 || Screen.height == 0) return;
            var units = new Vector2(bounds.x / Screen.width, bounds.y / Screen.height);
            var safe = Screen.safeArea;
            var availableArea = Vector2.Scale(safe.size, units);
            float scale = Mathf.Min(availableArea.x / 1920f, availableArea.y / 1080f);
            if (scale <= 0f) return;
            // Keep the rack centered while corner controls follow the full safe area.
            layout.localScale = Vector3.one * scale;
            layout.sizeDelta = availableArea / scale;
            layout.anchoredPosition = Vector2.Scale(safe.center, units) - bounds * .5f;

            // Leave the minimap and counters clear, and use the extra width on wide screens.
            float rackWidth = Mathf.Min(layout.rect.width - 504f, 2040f) / weaponSurface.localScale.x;
            if (!Mathf.Approximately(weaponSurface.rect.width, rackWidth))
            {
                weaponSurface.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, rackWidth);
                LayoutEquipment();
            }
        }

        void LayoutEquipment()
        {
            // The catalogue scales its slots to fit, so use the displayed bag icon as the reference.
            var sample = bag[0];
            var iconSize = sample.icon.rectTransform.rect.size * (sample.root.localScale.x / weaponSurface.localScale.x);
            var frameSize = sample.frame.rectTransform.rect.size / weaponSurface.localScale.x;
            float pitch = Mathf.Min(frameSize.x + 4f, (weaponSurface.rect.width - 32f) / equipment.Length);
            var cell = new Vector2(pitch - 4f, 80f);
            int count = session.Run.ActiveSlots;
            for (int i = 0; i < count; i++)
            {
                var slot = equipment[i];
                slot.root.anchoredPosition = Vector2.right * ((i - (count - 1) * .5f) * pitch);
                slot.root.sizeDelta = cell;
                slot.frame.preserveAspect = false;
                slot.frame.rectTransform.sizeDelta = new Vector2(cell.x, frameSize.y);
                slot.target.ring.preserveAspect = false;
                slot.target.ring.rectTransform.sizeDelta = cell + Vector2.one * 6f;
                slot.icon.rectTransform.sizeDelta = iconSize;
                slot.levelText.rectTransform.anchoredPosition = Vector2.down * (cell.y * .5f);
            }
        }

        void Refresh()
        {
            var run = session.Run;
            int count = run.ActiveSlots;
            LayoutEquipment();
            detail.BindEquipment(session.Gun, equipment);
            for (int i = 0; i < equipment.Length; i++)
            {
                var slot = equipment[i];
                slot.root.gameObject.SetActive(i < count);
                if (i >= count) continue;
                Bind(slot, run.At(i), i);
            }
            int bagBase = run.Equipment.Length;
            for (int i = 0; i < bag.Length; i++)
            {
                bag[i].root.gameObject.SetActive(i < run.Bag.Length);
                if (i < run.Bag.Length) Bind(bag[i], run.At(bagBase + i), bagBase + i);
            }
        }

        void Bind(BattlePauseView.Slot slot, ChainItem item, int index)
        {
            slot.Bind(item, library);
            slot.target.Bind(detail, item, this, index);
        }

        internal void QuickMove(int index)
        {
            if (session.Screen != ScreenState.Bag || Dragging) return;
            MoveToFreeSlot(index, true);
            Refresh();
        }

        void MoveToFreeSlot(int from, bool animateFlight)
        {
            var run = session.Run;
            bool equipped = from < run.Equipment.Length;
            int start = equipped ? run.Equipment.Length : 0;
            int count = equipped ? run.Bag.Length : run.ActiveSlots;
            if (session.IsPractice && equipped)
            {
                RevealSlot(from);
                session.MovePart(from, start);
                return;
            }
            int free = -1;
            for (int i = 0; i < count; i++)
            {
                if (run.At(start + i) == null) { free = start + i; break; }
            }
            if (free >= 0) MovePart(from, free, animateFlight);
            else ShowFullArea(from, equipped ? bag : equipment, count);
        }

        void ShowFullArea(int from, BattlePauseView.Slot[] slots, int count)
        {
            ClearRejection();
            if (count == 0) return;
            var min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
            var max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
            for (int i = 0; i < count; i++)
            {
                var rect = slots[i].root;
                min = Vector2.Min(min, layout.InverseTransformPoint(rect.TransformPoint(rect.rect.min)));
                max = Vector2.Max(max, layout.InverseTransformPoint(rect.TransformPoint(rect.rect.max)));
            }
            fullArea.rectTransform.anchoredPosition = (min + max) * .5f;
            fullArea.rectTransform.sizeDelta = max - min + Vector2.one * 18f;
            rejectedIcon = SlotAt(from).icon.rectTransform;
            iconRestScale = rejectedIcon.localScale;
            rejectedAt = Time.unscaledTime;
            DrawRejection();
        }

        void DrawRejection()
        {
            float t = Mathf.Clamp01((Time.unscaledTime - rejectedAt) / .32f);
            if (t >= 1f) { ClearRejection(); return; }
            rejectedIcon.localScale = iconRestScale * (1f - .16f * Mathf.Sin(2f * Mathf.PI * t) * (1f - t));
            fullArea.Show(1f, new Color(1f, .64f, .47f, 1f - t));
        }

        void ClearRejection()
        {
            if (rejectedIcon) rejectedIcon.localScale = iconRestScale;
            rejectedIcon = null;
            if (fullArea) fullArea.enabled = false;
        }

        BattlePauseView.Slot SlotAt(int index) => index < equipment.Length ? equipment[index] : bag[index - equipment.Length];

        void MovePart(int from, int to, bool animateFlight)
        {
            var item = session.Run.At(from);
            bool merge = (!session.IsPractice || (from < equipment.Length && to < equipment.Length)) &&
                ItemFusion.CanMerge(item, session.Run.At(to));
            if (!session.MovePart(from, to)) return;

            RevealSlot(from);
            RevealSlot(to);
            if (animateFlight || merge)
            {
                var tint = PartVisualLibrary.RarityColor(PartVisualLibrary.GetInfo(item.Kind).Rarity);
                var motion = StationPartMotion.Begin(layout, detail.transform.GetSiblingIndex(), SlotAt(from),
                    SlotAt(to), to, merge, dragIcon.rectTransform.anchoredPosition, tint);
                motions.Add(motion);
            }
        }

        internal void StartPartDrag(PartSlotTarget source, ChainItem item, PointerEventData e)
        {
            if (Dragging || session.Screen != ScreenState.Bag || session.Run.At(source.Index) != item) return;
            RevealSlot(source.Index);
            vanishTime = 0f;
            dragIcon.rectTransform.localScale = Vector3.one;
            dragSource = source;
            draggedItem = item;
            pointerId = e.pointerId;
            PartVisualLibrary.BindIcon(dragIcon, library, item.Kind);
            dragIcon.gameObject.SetActive(true);
            discard.gameObject.SetActive(!session.IsPractice && source.Index >= session.Run.Equipment.Length);
            Refresh();
            TrackPartDrag(source, e);
        }

        internal void TrackPartDrag(PartSlotTarget source, PointerEventData e)
        {
            if (source != dragSource || e.pointerId != pointerId) return;
            dragScreenPoint = e.position;
            dragCamera = e.pressEventCamera;
            UpdateDiscardHover();
        }

        bool OverDiscard(Vector2 screenPoint, Camera camera) =>
            discard.gameObject.activeInHierarchy &&
            RectTransformUtility.RectangleContainsScreenPoint(discardRect, screenPoint, camera);

        void UpdateDiscardHover()
        {
            bool inside = OverDiscard(dragScreenPoint, dragCamera);
            if (inside)
            {
                double now = Time.unscaledTimeAsDouble;
                if (discardEntered < 0) discardEntered = now;
                float progress = Mathf.Clamp01((float)((now - discardEntered) / DiscardHoldSeconds));
                discardBorder.Show(progress, progress >= 1f ? Color.white : new Color32(255, 163, 127, 255));
                discardLabel.text = progress >= 1f ? Loc.T("station.release") : HoldHint;
                Vector2 iconCentre = new Vector2(discardRect.rect.xMin + 43f, discardRect.rect.center.y);
                dragIcon.rectTransform.position = discardRect.TransformPoint(iconCentre);
            }
            else
            {
                ResetDiscardHold();
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(layout, dragScreenPoint, dragCamera, out var local))
                    dragIcon.rectTransform.anchoredPosition = local;
            }
        }

        void ResetDiscardHold()
        {
            discardEntered = -1;
            discardBorder.enabled = false;
            discardLabel.text = HoldHint;
        }

        internal void FinishPartDrag(PartSlotTarget source, PointerEventData e)
        {
            if (source != dragSource || e.pointerId != pointerId) return;
            var hit = e.pointerCurrentRaycast.gameObject;
            var run = session.Run;
            int from = source.Index;
            bool discarded = false;
            if (hit && session.Screen == ScreenState.Bag && run.At(from) == draggedItem)
            {
                var slot = hit.GetComponentInParent<PartSlotTarget>();
                if (from >= run.Equipment.Length && OverDiscard(e.position, e.pressEventCamera))
                {
                    if (discardEntered >= 0 && Time.unscaledTimeAsDouble - discardEntered >= DiscardHoldSeconds)
                        discarded = session.DiscardPart(from);
                }
                else if (slot && slot.transform.IsChildOf(layout))
                    MovePart(from, slot.Index, false);
                else if ((hit.transform == bagSurface && from < run.Equipment.Length) ||
                         (hit.transform == weaponSurface && from >= run.Equipment.Length))
                    MoveToFreeSlot(from, false);
            }
            CancelDrag();
            if (discarded)
            {
                vanishTime = .16f;
                dragIcon.gameObject.SetActive(true);
            }
            Refresh();
        }

        void CancelDrag()
        {
            vanishTime = 0f;
            if (discardBorder) ResetDiscardHold();
            dragSource = null;
            draggedItem = null;
            dragIcon.gameObject.SetActive(false);
            discard.gameObject.SetActive(false);
        }

        void OnDisable()
        {
            FinishMotions();
            ClearRejection();
            CancelDrag();
        }

        void OnApplicationFocus(bool focused)
        {
            if (focused || !Dragging) return;
            CancelDrag();
            Refresh();
        }
    }
}
