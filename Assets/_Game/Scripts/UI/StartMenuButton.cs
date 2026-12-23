using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace S.UI
{
    public sealed class StartMenuButton : WaveButton
    {
        [SerializeField] Image focusDot;
        [SerializeField] Graphic[] tintOnFocus;
        static readonly int FocusTime = Shader.PropertyToID("_FocusTime");
        Material focusMaterial;
        double selectedAt;
        bool pointerFocus;

        protected override void Awake()
        {
            base.Awake();
            if (!Application.isPlaying || !focusDot) return;
            focusMaterial = new Material(focusDot.material);
            focusDot.material = focusMaterial;
            focusDot.enabled = false;
        }

        public override void OnPointerEnter(PointerEventData eventData)
        {
            base.OnPointerEnter(eventData);
            if (!IsInteractable()) return;
            pointerFocus = true;
            // Select skips the transition if the keyboard already selected this button.
            if (focusDot) focusDot.enabled = false;
            Select();
        }

        public override void OnPointerExit(PointerEventData eventData)
        {
            base.OnPointerExit(eventData);
            var events = EventSystem.current;
            if (pointerFocus && events && events.currentSelectedGameObject == gameObject)
                events.SetSelectedGameObject(null, eventData);
            pointerFocus = false;
        }

        public override void OnMove(AxisEventData eventData)
        {
            pointerFocus = false;
            base.OnMove(eventData);
        }

        public override void OnDeselect(BaseEventData eventData)
        {
            pointerFocus = false;
            base.OnDeselect(eventData);
        }

        protected override void DoStateTransition(SelectionState state, bool instant)
        {
            base.DoStateTransition(state, instant);
            if (!Application.isPlaying) return;
            bool selected = state == SelectionState.Selected || state == SelectionState.Pressed;
            if (tintOnFocus != null)
                foreach (var graphic in tintOnFocus)
                    graphic.CrossFadeColor(selected ? new Color32(255,244,219,255) : new Color32(81,35,62,255),
                        instant ? 0 : colors.fadeDuration, true, true);
            bool showDot = selected && !pointerFocus;
            if (!focusMaterial || showDot == focusDot.enabled) return;

            focusDot.enabled = showDot;
            if (showDot)
            {
                selectedAt = Time.unscaledTimeAsDouble;
                focusMaterial.SetFloat(FocusTime, 0f);
            }
        }

        void Update()
        {
            if (focusMaterial && focusDot.enabled)
                focusMaterial.SetFloat(FocusTime, (float)(Time.unscaledTimeAsDouble - selectedAt));
        }

        protected override void OnDisable()
        {
            if (focusMaterial) focusDot.enabled = false;
            base.OnDisable();
        }

        protected override void OnDestroy()
        {
            if (focusMaterial) Destroy(focusMaterial);
            base.OnDestroy();
        }
    }
}
