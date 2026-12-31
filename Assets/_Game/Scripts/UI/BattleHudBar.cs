using UnityEngine;
using UnityEngine.UI;

namespace S.Battle.UI
{
    [ExecuteAlways]
    public sealed class BattleHudBar : MonoBehaviour
    {
        [SerializeField] RectTransform viewport;
        [SerializeField] Image fill;
        [SerializeField, Range(0, 1)] float value = 1f;
        Image damageTrail;
        float trailValue;
        public float Value => value;
        internal RectTransform FillMask => viewport;
        internal Color FillColor { get => fill.color; set => fill.color = value; }
        public void SetValue(float normalized)
        {
            normalized = Mathf.Clamp01(normalized);
            if (value == normalized) return;
            value = normalized;
            Refresh();
        }

        internal void Stir(float delta)
        {
            if (fill is BattleHudLiquid liquid) liquid.Stir(delta);
            if (damageTrail is BattleHudLiquid trail) trail.Stir(delta);
        }

        internal void SetDamageTrail(float normalized, Color tint)
        {
            trailValue = Mathf.Clamp01(normalized);
            if (!damageTrail && trailValue > 0)
            {
                // Match the current HP fill's rounded cap and stencil.
                damageTrail = Instantiate(fill, fill.transform.parent, false);
                damageTrail.name = "Damage Trail";
                damageTrail.raycastTarget = false;
                damageTrail.transform.SetSiblingIndex(fill.transform.GetSiblingIndex());
            }
            if (!damageTrail) return;
            damageTrail.color = tint;
            ResizeFill(damageTrail, trailValue);
        }

        void OnEnable() => Refresh();
        void OnRectTransformDimensionsChange() => Refresh();
#if UNITY_EDITOR
        void OnValidate() => UnityEditor.EditorApplication.delayCall += RefreshIfAlive;
        void RefreshIfAlive() { if (this) Refresh(); }
#endif
        void Refresh()
        {
            ResizeFill(fill, value);
            if (damageTrail) ResizeFill(damageTrail, trailValue);
        }

        void ResizeFill(Image image, float normalized)
        {
            if (!viewport || !image || !image.sprite) return;
            float width = viewport.rect.width * normalized;
            image.enabled = width > 0;
            if (!image.enabled) return;
            var border = image.sprite.border;
            // Keep both painted caps at native scale. At low health the mask reveals
            // only the remaining span, including the rounded right edge.
            float minimum = (border.x + border.z) / (image.pixelsPerUnit * image.pixelsPerUnitMultiplier) + 1f;
            var rt = image.rectTransform;
            rt.sizeDelta = new Vector2(Mathf.Max(minimum, width), 0);
            rt.anchoredPosition = new Vector2(width, 0);
        }
    }
}
