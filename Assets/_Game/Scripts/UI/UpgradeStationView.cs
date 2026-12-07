using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using S.Core;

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
        BattleItemChoiceView library;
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
        const string HoldHint = "停留 1.5 秒丢弃";
        readonly List<StationPartMotion> motions = new List<StationPartMotion>();
        internal bool Dragging => dragSource != null;

        internal void Open(BattleSession game, BattleItemChoiceView icons, BattleHeldWeapon weapon)
        {
            FinishMotions();
            session = game;
            library = icons;
            CancelDrag();
            available = System.Array.FindAll(weaponChoices, game.CanSelectWeapon);
            previousWeapon.interactable = nextWeapon.interactable = available.Length > 1;
            weaponIndex = System.Array.FindIndex(available,choice => choice.Round.CorePart == weapon.Round.CorePart);
            gameObject.SetActive(true);
            BattlePauseView.FitBagSlots(ref bag, game.Run.Bag.Length);
            Fit();
            Refresh();
            preview.Detail = detail;
            preview.Show(weapon);
        }

        void Awake()
        {
            discardRect = (RectTransform)discard.transform;
            discardRect.anchorMin = discardRect.anchorMax = new Vector2(1, 0);
            discardRect.pivot = new Vector2(1, 0);
            discardRect.anchoredPosition = new Vector2(-52, 44);
            discardRect.sizeDelta = new Vector2(268, 80);
            discardLabel = discard.GetComponentInChildren<Text>(true);
            var caption = discardLabel.rectTransform;
            caption.anchorMin = Vector2.zero;
            caption.anchorMax = Vector2.one;
            caption.offsetMin = new Vector2(72, 0);
            caption.offsetMax = new Vector2(-10, 0);
            discardLabel.text = HoldHint;
            fullArea = StationProgressBorder.Create(layout, "Full slots outline");
            fullArea.rectTransform.anchorMin = fullArea.rectTransform.anchorMax = Vector2.one * .5f;
            fullArea.transform.SetSiblingIndex(detail.transform.GetSiblingIndex());
            discardBorder = StationProgressBorder.Create(dragIcon.rectTransform, "Discard hold progress");
            previousWeapon.onClick.AddListener(() => CycleWeapon(-1));
            nextWeapon.onClick.AddListener(() => CycleWeapon(1));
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
            if (vanishTime > 0)
            {
                vanishTime = Mathf.Max(0, vanishTime - Time.unscaledDeltaTime);
                dragIcon.rectTransform.localScale = Vector3.one * Mathf.SmoothStep(0, 1, vanishTime / .16f);
                if (vanishTime == 0) dragIcon.gameObject.SetActive(false);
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
            var units = new Vector2(bounds.x / Screen.width,bounds.y / Screen.height);
            var safe = Screen.safeArea;
            var available = Vector2.Scale(safe.size,units);
            layout.localScale = Vector3.one * Mathf.Min(available.x / 1920,available.y / 1080);
            layout.anchoredPosition = Vector2.Scale(safe.center,units)-bounds*.5f;
        }

        void Refresh()
        {
            var run = session.Run;
            int count = run.ActiveSlots;
            detail.BindEquipment(session.Gun, equipment);
            for (int i=0;i<equipment.Length;i++)
            {
                var slot = equipment[i];
                slot.root.gameObject.SetActive(i<count);
                if (i>=count) continue;
                slot.root.anchoredPosition = new Vector2((i-(count-1)*.5f)*Mathf.Min(114,1100f/(count-1)),0);
                Bind(slot,run.Equipment[i],i);
            }
            for (int i=0;i<bag.Length;i++) Bind(bag[i],run.Bag[i],run.Equipment.Length+i);

        }

        void Bind(BattlePauseView.Slot slot,ChainItem item,int index)
        {
            slot.Bind(item,library);
            slot.target.Bind(detail,item,this,index);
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
            var destination = equipped ? run.Bag : run.Equipment;
            int count = equipped ? run.Bag.Length : run.ActiveSlots;
            int free = System.Array.FindIndex(destination,0,count,item => item == null);
            if (free >= 0) MovePart(from, free + (equipped ? run.Equipment.Length : 0), animateFlight);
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
            fullArea.rectTransform.sizeDelta = max - min + Vector2.one * 18;
            rejectedIcon = SlotAt(from).icon.rectTransform;
            iconRestScale = rejectedIcon.localScale;
            rejectedAt = Time.unscaledTime;
            DrawRejection();
        }

        void DrawRejection()
        {
            float t = Mathf.Clamp01((Time.unscaledTime - rejectedAt) / .32f);
            if (t >= 1) { ClearRejection(); return; }
            rejectedIcon.localScale = iconRestScale * (1 - .16f * Mathf.Sin(2 * Mathf.PI * t) * (1 - t));
            fullArea.Show(1, new Color(1f, .64f, .47f, 1f - t));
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
            bool merge = ItemFusion.CanMerge(item, session.Run.At(to));
            if (!session.MovePart(from, to)) return;

            RevealSlot(from);
            RevealSlot(to);
            if (animateFlight || merge)
            {
                var tint = BattleItemChoiceView.RarityColor(BattleItemChoiceView.GetInfo(item.Kind).Rarity);
                var motion = StationPartMotion.Begin(layout, detail.transform.GetSiblingIndex(), SlotAt(from),
                    SlotAt(to), to, merge, dragIcon.rectTransform.anchoredPosition, tint);
                motions.Add(motion);
            }
        }

        internal void StartPartDrag(PartSlotTarget source,ChainItem item,PointerEventData e)
        {
            if (Dragging || session.Screen != ScreenState.Bag || session.Run.At(source.Index) != item) return;
            RevealSlot(source.Index);
            vanishTime = 0;
            dragIcon.rectTransform.localScale = Vector3.one;
            dragSource = source;
            draggedItem = item;
            pointerId = e.pointerId;
            dragIcon.sprite = library.IconFor(item.Kind);
            dragIcon.gameObject.SetActive(true);
            discard.gameObject.SetActive(source.Index >= session.Run.Equipment.Length);
            Refresh();
            TrackPartDrag(source,e);
        }

        internal void TrackPartDrag(PartSlotTarget source,PointerEventData e)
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
                discardBorder.Show(progress, progress >= 1 ? Color.white : new Color32(255, 163, 127, 255));
                discardLabel.text = progress >= 1 ? "松手丢弃" : HoldHint;
                Vector2 iconCentre = new Vector2(discardRect.rect.xMin + 43, discardRect.rect.center.y);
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

        internal void FinishPartDrag(PartSlotTarget source,PointerEventData e)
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
                    {
                        run.Bag[from - run.Equipment.Length] = null;
                        discarded = true;
                    }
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
            vanishTime = 0;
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
