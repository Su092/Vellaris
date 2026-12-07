using UnityEngine.UI;

namespace S.UI
{
    public class WaveButton : Button
    {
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
            bool focused = state != SelectionState.Disabled && state != SelectionState.Normal;
            if (targetGraphic is StartMenuButtonSurface surface)
                surface.SetFocus(focused);
            else if (targetGraphic is WaveButtonText label)
                label.SetFocus(focused);
        }
    }
}
