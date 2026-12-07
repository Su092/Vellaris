using S.Core;
using S.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace S.Battle.UI
{
    public sealed class PartSlotTarget : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler,
        IPointerClickHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        public Image ring;
        PartDetailView detail;
        ChainItem item;
        UpgradeStationView station;
        StartMenuButtonSurface surface;
        bool hovered, affected;
        Color focusColor;

        void Awake()
        {
            surface = GetComponent<StartMenuButtonSurface>();
            if (ring) focusColor = ring.color;
        }

        internal void SetAffected(bool value)
        {
            if (affected == value) return;
            affected = value;
            UpdateRing();
        }

        void UpdateRing()
        {
            bool focused = hovered && (item != null || (station && station.Dragging));
            if (ring)
            {
                ring.enabled = focused || affected;
                ring.color = focused ? focusColor : (Color)BattleItemChoiceView.DotActiveColor;
            }
            if (surface) surface.SetFocus(focused);
        }

        internal int Index { get; private set; }

        internal void Bind(PartDetailView popup, ChainItem value, UpgradeStationView editor = null, int index = -1)
        {
            detail = popup;
            item = value;
            station = editor;
            Index = index;
            UpdateFocus();
        }

        void UpdateFocus()
        {
            bool dragging = station && station.Dragging;
            UpdateRing();
            if (!detail) return;
            if (hovered && item != null && !dragging) detail.Show(this,item);
            else detail.Leave(this);
        }

        public void OnPointerEnter(PointerEventData e) { hovered = true; UpdateFocus(); }
        public void OnPointerExit(PointerEventData e) { hovered = false; UpdateFocus(); }

        public void OnPointerClick(PointerEventData e)
        {
            if (station && item != null && !e.dragging && !station.Dragging &&
                e.button == PointerEventData.InputButton.Left)
                station.QuickMove(Index);
        }

        public void OnBeginDrag(PointerEventData e)
        {
            if (!station || e.button != PointerEventData.InputButton.Left) return;
            e.eligibleForClick = false;
            if (item != null) station.StartPartDrag(this,item,e);
        }

        public void OnDrag(PointerEventData e)
        {
            if (station) station.TrackPartDrag(this,e);
        }

        public void OnEndDrag(PointerEventData e)
        {
            if (station) station.FinishPartDrag(this,e);
        }

        void OnDisable()
        {
            hovered = affected = false;
            if (surface) surface.SetFocus(false);
            if (ring) ring.enabled = false;
            if (detail) detail.Leave(this);
        }
    }
}
