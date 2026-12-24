using System;
using UnityEngine;
using UnityEngine.UI;

namespace S.Battle.UI
{
    internal struct UiPressAnimator
    {
        RectTransform pressedFace;
        Action commit;
        float pressedTime;

        public bool IsAnimating => pressedFace != null;

        public static Vector3 SelectionStretch(float t, out float spring)
        {
            float squash = Mathf.Sin(Mathf.Clamp01(t / .18f) * Mathf.PI);
            float release = Mathf.Clamp01((t - .18f) / .82f);
            spring = Mathf.Sin(release * Mathf.PI * 4f) * Mathf.Exp(-release * 4.5f) * (1f - release);
            return new Vector3(1f + squash * .1f - spring * .1f, 1f - squash * .12f + spring * .18f, 1f);
        }

        public bool TryBegin(Button button, Action action)
        {
            if (pressedFace || !button || !button.IsInteractable()) return false;
            pressedFace = button.targetGraphic is S.UI.StartMenuButtonSurface surface
                ? surface.FaceRect : button.targetGraphic.rectTransform;
            pressedTime = Time.unscaledTime;
            commit = action;
            return true;
        }

        public void Tick(float duration)
        {
            if (!pressedFace) return;
            float t = Mathf.Clamp01((Time.unscaledTime - pressedTime) / Mathf.Max(.1f, duration));
            pressedFace.localScale = SelectionStretch(t, out float spring);
            pressedFace.anchoredPosition = Vector2.up * (spring * pressedFace.rect.height * .06f);
            if (t < 1f) return;
            var action = commit;
            Reset();
            action?.Invoke();
        }

        public void Reset()
        {
            if (pressedFace)
            {
                pressedFace.localScale = Vector3.one;
                pressedFace.anchoredPosition = Vector2.zero;
            }
            pressedFace = null;
            commit = null;
        }
    }
}
