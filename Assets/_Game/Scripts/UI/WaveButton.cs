using UnityEngine.UI;

namespace S.UI
{
    public class WaveButton : Button
    {
        internal bool HasFocus { get; private set; }

        protected override void DoStateTransition(SelectionState state, bool instant)
        {
            base.DoStateTransition(state, instant);
            UpdateWave(state);
        }

        protected override void OnDisable()
        {
            UpdateWave(SelectionState.Disabled);
            base.OnDisable();
        }

        void UpdateWave(SelectionState state)
        {
            HasFocus = state != SelectionState.Disabled && state != SelectionState.Normal;
            if (targetGraphic is StartMenuButtonSurface surface)
                surface.SetFocus(HasFocus);
            else if (targetGraphic is WaveButtonText label)
                label.SetFocus(HasFocus);
        }
    }
}
