using UnityEngine;
using UnityEngine.UI;

namespace S.Battle.UI
{
    // A single untextured mesh. Color lives on the rings; only renderer opacity is animated.
    [AddComponentMenu("")]
    public sealed class BattleDamageVignette : Graphic
    {
        const int SideSteps = 24, RingSize = SideSteps * 4;
        static readonly float[] Insets = { 0f, .022f, .065f, .15f };
        static readonly Color[] RingColors =
        {
            new Color32(112, 32, 66, 177),
            new Color32(238, 66, 110, 166),
            new Color32(252, 112, 135, 79),
            new Color32(255, 153, 159, 0)
        };

        internal float Opacity { get; private set; }

        internal static BattleDamageVignette Create(Transform parent)
        {
            var effect = new GameObject("Damage Vignette", typeof(RectTransform), typeof(CanvasRenderer), typeof(BattleDamageVignette))
                .GetComponent<BattleDamageVignette>();
            var rect = effect.rectTransform;
            rect.SetParent(parent, false);
            rect.SetAsFirstSibling();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            effect.raycastTarget = false;
            effect.SetOpacity(0f);
            return effect;
        }

        internal void SetOpacity(float value)
        {
            Opacity = value;
            if (value > 0f)
            {
                if (!enabled) enabled = true;
                canvasRenderer.SetAlpha(value);
            }
            else if (enabled)
            {
                canvasRenderer.SetAlpha(0f);
                enabled = false;
            }
        }

        protected override void OnPopulateMesh(VertexHelper vertices)
        {
            vertices.Clear();
            var rect = GetPixelAdjustedRect();
            float scale = Mathf.Min(rect.width, rect.height);
            if (scale <= 0f) return;
            for (int ring = 0; ring < Insets.Length; ring++)
            for (int side = 0; side < 4; side++)
            for (int step = 0; step < SideSteps; step++)
            {
                float t = (float)step / SideSteps;
                float along = side + t;
                float corner = Mathf.Pow(Mathf.Abs(2f * t - 1f), 2.5f);
                float wave = 1f + .10f * Mathf.Cos(along * Mathf.PI * 3f + .8f)
                                + .06f * Mathf.Sin(along * Mathf.PI * 5f);
                float inset = scale * Insets[ring] * (.72f + .43f * corner) * wave;
                float left = rect.xMin + inset, right = rect.xMax - inset;
                float bottom = rect.yMin + inset, top = rect.yMax - inset;
                var position = side switch
                {
                    0 => new Vector2(Mathf.Lerp(left, right, t), bottom),
                    1 => new Vector2(right, Mathf.Lerp(bottom, top, t)),
                    2 => new Vector2(Mathf.Lerp(right, left, t), top),
                    _ => new Vector2(left, Mathf.Lerp(top, bottom, t))
                };
                Color tint = RingColors[ring];
                tint.a *= .43f + .57f * corner;
                vertices.AddVert(position, tint, Vector2.zero);
            }

            for (int ring = 0; ring < Insets.Length - 1; ring++)
            for (int i = 0; i < RingSize; i++)
            {
                int outer = ring * RingSize + i;
                int next = ring * RingSize + (i + 1) % RingSize;
                vertices.AddTriangle(outer, outer + RingSize, next);
                vertices.AddTriangle(next, outer + RingSize, next + RingSize);
            }
        }
    }
}
