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
        public Sprite tabGlass, tabFill, pageArrow;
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
            if (game.IsPractice) OpenCatalogue();
            else
            {
                InventorySlotGrid.EnsureCapacity(ref bag, game.Run.Bag.Length);
                LayoutTray(game.Run.Bag.Length);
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

        const int Columns = 10, PageSize = Columns * 2;
        readonly List<int> cores = new List<int>(), plugins = new List<int>();
        List<int> category;
        int page;
        int PageCount => Mathf.Max(1, (category.Count + PageSize - 1) / PageSize);
        RectTransform catalogue;
        Button coreTab, pluginTab, previousPage, nextPage;
        Button[] tierButtons;
        static readonly Color MutedTab = new Color32(155, 136, 175, 220);

        void OpenCatalogue()
        {
            InventorySlotGrid.EnsureCapacity(ref bag, PageSize);
            if (!catalogue) BuildCatalogue();
            cores.Clear();
            plugins.Clear();
            var items = session.Run.Bag;
            HighlightTier();
            for (int i = 0; i < items.Length; i++)
                (Parts.IsBullet(items[i].Kind) ? cores : plugins).Add(i);
            ShowPage(cores.Count > 0 ? cores : plugins, 0);
        }

        void BuildCatalogue()
        {
            catalogue = S.UI.MenuSettingsPanel.Place(layout, "Catalogue", 0, 0, 1920, 1080);
            catalogue.SetSiblingIndex(detail.transform.GetSiblingIndex());

            Text Caption(Transform parent, string text, float x, float y, int size)
            {
                var label = S.UI.MenuSettingsPanel.Place(parent, "Label", x, y, 150, 54).gameObject.AddComponent<Text>();
                label.font = session.Menus.LocalizedFont;
                label.fontSize = size;
                label.alignment = TextAnchor.MiddleCenter;
                label.color = PartVisualLibrary.IvoryInk;
                label.raycastTarget = false;
                label.text = text;
                var shadow = label.gameObject.AddComponent<Shadow>();
                shadow.effectColor = new Color32(62, 26, 55, 155);
                shadow.effectDistance = new Vector2(1, -2);
                return label;
            }

            Button GlassButton(string name, float x, float y, float width, float height)
            {
                var rect = S.UI.MenuSettingsPanel.Place(catalogue, name, x, y, width, height);
                var fill = rect.gameObject.AddComponent<Image>();
                fill.sprite = tabFill;
                var glass = S.UI.MenuSettingsPanel.Place(rect, "Glass", 0, 0, width * 1.06f, height * 1.125f).gameObject.AddComponent<Image>();
                glass.sprite = tabGlass;
                glass.raycastTarget = false;
                var button = rect.gameObject.AddComponent<Button>();
                button.targetGraphic = fill;
                return button;
            }

            Button Tab(string name, string key, float x, List<int> items)
            {
                var button = GlassButton(name, x, 78, 168, 64);
                LocalizedText.Bind(Caption(button.transform, "", 0, 2, 32), key, true);
                button.onClick.AddListener(() =>
                {
                    if (category == items || Dragging) return;
                    ShowPage(items, 0);
                    Refresh();
                });
                return button;
            }

            Button Arrow(string name, string key, int step)
            {
                var rect = S.UI.MenuSettingsPanel.Place(catalogue, name, step * 778, -134, 86, 86);
                var arrow = rect.gameObject.AddComponent<Image>();
                arrow.sprite = pageArrow;
                arrow.preserveAspect = true;
                rect.localRotation = Quaternion.Euler(0, 0, step * 90);
                var button = rect.gameObject.AddComponent<Button>();
                button.targetGraphic = arrow;
                button.onClick.AddListener(() => TurnPage(step));
                Caption(catalogue, key, step * 778, -203, 28);
                return button;
            }

            coreTab = Tab("Cores", "station.cores", -557, cores);
            pluginTab = Tab("Plugins", "station.plugins", -360, plugins);
            previousPage = Arrow("Previous", "Q", -1);
            nextPage = Arrow("Next", "E", 1);
            tierButtons = new Button[ItemFusion.MaxLevel];
            for (int i = 0; i < tierButtons.Length; i++)
            {
                int tier = i + 1;
                float x = 524f + (i - (tierButtons.Length - 1) * .5f) * 90f;
                var button = tierButtons[i] = GlassButton("Tier " + tier, x, -355, 80, 48);
                button.navigation = new Navigation { mode = Navigation.Mode.None };
                var label = Caption(button.transform, PartVisualLibrary.TierLabel(tier), 0, 1, 25);
                LanguageFonts.ApplyButton(label);
                label.rectTransform.sizeDelta = new Vector2(76, 44);
                label.resizeTextForBestFit = true;
                label.resizeTextMinSize = 16;
                label.resizeTextMaxSize = 25;
                button.onClick.AddListener(() => SetPracticeTier(tier));
            }
        }

        void Update()
        {
            if (!session || !session.IsPractice || session.Screen != ScreenState.Bag || Dragging) return;
            if (Input.GetKeyDown(KeyCode.Q)) TurnPage(-1);
            else if (Input.GetKeyDown(KeyCode.E)) TurnPage(1);
        }

        void HighlightTier()
        {
            int tier = session.Run.Bag[0].Level;
            for (int i = 0; i < tierButtons.Length; i++)
            {
                bool active = tier == i + 1;
                tierButtons[i].image.color = active ? Color.white : MutedTab;
                tierButtons[i].transform.localScale = Vector3.one * (active ? 1.06f : .96f);
            }
        }

        void SetPracticeTier(int tier)
        {
            if (Dragging || session.Run.Bag[0].Level == tier) return;
            FinishMotions();
            session.SelectPracticeTier(tier);
            HighlightTier();
            Refresh();
        }

        internal void TurnPage(int step)
        {
            if (Dragging || !session.IsPractice || PageCount <= 1) return;
            ShowPage(category, (page + step + PageCount) % PageCount);
            Refresh();
        }

        void ShowPage(List<int> items, int number)
        {
            FinishMotions();
            ClearRejection();
            category = items;
            page = number;
            coreTab.image.color = items == cores ? Color.white : MutedTab;
            pluginTab.image.color = items == plugins ? Color.white : MutedTab;
            previousPage.interactable = nextPage.interactable = PageCount > 1;

            LayoutTray(Mathf.Min(PageSize, items.Count - page * PageSize));
        }

        void LayoutTray(int count)
        {
            int columns = count > Columns ? (count + 1) / 2 : count;
            for (int i = 0; i < bag.Length; i++)
            {
                var rect = bag[i].root;
                if (i < count)
                {
                    int row = i / columns;
                    int used = Mathf.Min(columns, count - row * columns);
                    float x = (i % columns - (used - 1) * .5f) * 127f;
                    rect.anchoredPosition = new Vector2(x, count > Columns ? -78 - row * 130 : -143);
                    rect.localScale = Vector3.one * .81f;
                }
                rect.gameObject.SetActive(i < count);
            }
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
            if (session.IsPractice)
            {
                // The visible slots are reused. Drag, quick equip and motion all use the original bag index.
                int offset = page * PageSize;
                for (int i = 0; i < PageSize && offset + i < category.Count; i++)
                {
                    int index = category[offset + i];
                    Bind(bag[i], run.Bag[index], bagBase + index);
                }
                return;
            }
            for (int i = 0; i < run.Bag.Length; i++)
                Bind(bag[i], run.Bag[i], bagBase + i);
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

        BattlePauseView.Slot SlotAt(int index)
        {
            if (index < equipment.Length) return equipment[index];
            int bagIndex = index - equipment.Length;
            return bag[session.IsPractice ? category.IndexOf(bagIndex) - page * PageSize : bagIndex];
        }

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
