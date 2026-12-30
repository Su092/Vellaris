using UnityEngine;

namespace S.Battle.UI
{
    [RequireComponent(typeof(CanvasGroup))]
    public sealed class MergePanelMotion : MonoBehaviour
    {
        [SerializeField] RectTransform glass;
        [SerializeField] MergePanelSurface jelly;
        CanvasGroup group;
        RectTransform panel;
        float openedAt;

        void OnEnable()
        {
            panel = (RectTransform)transform;
            group = GetComponent<CanvasGroup>();
            openedAt = Time.unscaledTime;
            Draw(0f);
        }

        void Update() => Draw(Time.unscaledTime - openedAt);

        void Draw(float elapsed)
        {
            float t = Mathf.Clamp01(elapsed / CardRevealMotion.Duration);
            float eased = CardRevealMotion.EaseOutBack(t);
            float start = ((RectTransform)panel.parent).rect.yMin - panel.rect.height * .6f - 64f;
            // This panel nearly fills the safe area. Shorten the last part of the rise
            // so the spring still overshoots without clipping the glass.
            float travel = 1f - eased;
            float distance = Mathf.Lerp(.24f, 1f, Mathf.SmoothStep(0f, 1f, travel * 2f));
            panel.anchoredPosition = Vector2.up * (start * travel * distance);
            panel.localScale = Vector3.one * CardRevealMotion.Scale(eased);
            group.alpha = CardRevealMotion.Opacity(t);
            bool ready = t >= .65f;
            if (group.interactable != ready) group.interactable = group.blocksRaycasts = ready;

            // Keep the inventory and hit targets still while the two surfaces move.
            float idle = Mathf.Max(0f, elapsed - CardRevealMotion.Duration);
            glass.anchoredPosition = Vector2.up * CardRevealMotion.FloatOffset(idle);

            // A brief squash on landing followed by a damped, asymmetric ripple.
            float age = Mathf.Clamp01(elapsed - .30f);
            float damping = Mathf.Exp(-3.6f * age) * (1f - Mathf.SmoothStep(0f, 1f, (age - .75f) * 4f));
            // Blend in a continuous squash and a smaller, delayed rebound.
            // The slower lean and edge ripple keep the two shoulders out of phase.
            float blend = Mathf.SmoothStep(0f, .595f, idle / .36f);
            float phase = idle * (2f * Mathf.PI / 4.8f);
            float squash = .019f * Mathf.Sin(5f * phase) + .007f * Mathf.Sin(10f * phase - .8f);
            float lean = .31f * Mathf.Sin(2f * phase - .5f);
            float ripple = .42f * Mathf.Sin(8f * phase + .7f);
            jelly.SetJelly(.054f * damping * Mathf.Sin(age * 31f) + blend * squash,
                damping * Mathf.Sin(age * 24f) + blend * lean,
                damping * Mathf.Sin(age * 37f) + blend * ripple);
        }
    }
}
