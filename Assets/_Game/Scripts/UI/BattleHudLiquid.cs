using UnityEngine;
using UnityEngine.UI;

namespace S.Battle.UI
{
    // Deform the painted fill only. The mask, label and measured fill width stay fixed.
    public sealed class BattleHudLiquid : Image
    {
        [SerializeField] bool experience;
        [SerializeField, Min(0f)] float roundedEndInset;
        readonly UIVertex[] slices = new UIVertex[12];
        double stirredAt;
        float impulse;

        internal void Stir(float delta)
        {
            stirredAt = Time.unscaledTimeAsDouble;
            impulse = delta == 0f ? 0f : Mathf.Sign(delta) * Mathf.Lerp(.4f, 1f, Mathf.Abs(delta) * 5f);
        }

        void Update()
        {
            if (Application.isPlaying && !canvasRenderer.cull) SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            base.OnPopulateMesh(mesh);
            // Both HUD sprites have three horizontal slices and no vertical borders.
            if (type != Type.Sliced || mesh.currentVertCount != 12 || !rectTransform.parent) return;

            Rect rect = GetPixelAdjustedRect();
            float width = rectTransform.anchoredPosition.x;
            if (rect.width <= 0f || rect.height <= 0f || width <= 0f) return;

            // At low values the left part of the minimum-width sprite is behind the mask.
            float room = ((RectTransform)rectTransform.parent).rect.width - width;
            bool open = room > 0f;
            // Keep both caps only when the visible span fits the sliced sprite.
            bool keepCaps = roundedEndInset > 0f && rectTransform.rect.width <= width && rect.width > 2f * roundedEndInset;
            if (!Application.isPlaying && !open && !keepCaps) return;
            float strength = Application.isPlaying ? Mathf.Clamp01(width / 40f) : 0f;
            float freeEnd = Mathf.Clamp01(room / 16f);
            double now = Time.unscaledTimeAsDouble;
            float phase = (float)(now * (experience ? 3.3 : 2.55) % (2 * Mathf.PI)) + (experience ? 2f : 0f);
            float age = (float)(now - stirredAt);
            float rebound = age < 1.2f ? impulse * Mathf.Exp(-4f * age) * Mathf.Sin(17f * age) : 0f;

            int count = mesh.currentVertCount;
            for (int i = 0; i < count; i++) mesh.PopulateUIVertex(ref slices[i], i);
            if (open && !keepCaps)
            {
                // Reveal the sprite from the left at native scale. Stop before the
                // painted right cap so only the top and bottom lines reach the liquid edge.
                float u0 = slices[0].uv0.x;
                float unitsToUV = (slices[3].uv0.x - u0) / (slices[3].position.x - slices[0].position.x);
                rect.xMin = rect.xMax - width;
                slices[0].position.x = rect.xMin;
                slices[3].position.x = rect.xMax;
                slices[3].uv0.x = Mathf.Min(slices[8].uv0.x, u0 + width * unitsToUV);
                count = 4;
            }

            float spanScale = keepCaps ? (rect.width - 2f * roundedEndInset) / rect.width : 1f;
            mesh.Clear();
            const int rows = 8;
            for (int i = 0; i < count; i += 4)
            {
                var left = slices[i];
                var top = slices[i + 1];
                var right = slices[i + 3];
                float x0 = left.position.x, x1 = right.position.x;
                for (int row = 0; row <= rows; row++)
                {
                    float t = (float)row / rows;
                    float y = Mathf.Lerp(slices[i].position.y, top.position.y, t);
                    float side = (y - rect.center.y) * 2f / rect.height;
                    // Pin the top and bottom. At the ends of the track sway inward only.
                    float weight = strength * Mathf.SmoothStep(0f, 1f, (1f - Mathf.Abs(side)) * 1.6f);
                    float wave = Mathf.Sin(phase + 1.7f * side);
                    float start = weight * (1.7f + 1.7f * wave);
                    float end = weight * Mathf.Lerp(1.7f * (wave - 1f), 4f * wave + 10f * rebound, freeEnd);
                    if (keepCaps)
                    {
                        // Inset the fill and its cloned damage trail without moving the HP anchor.
                        start = roundedEndInset + start * spanScale;
                        end = Mathf.Min(room, end * spanScale) - roundedEndInset;
                    }
                    left.position.x = x0 + Mathf.Lerp(start, end, (x0 - rect.xMin) / rect.width);
                    right.position.x = x1 + Mathf.Lerp(start, end, (x1 - rect.xMin) / rect.width);
                    left.position.y = right.position.y = y;
                    left.uv0.y = right.uv0.y = Mathf.Lerp(slices[i].uv0.y, top.uv0.y, t);

                    int index = mesh.currentVertCount;
                    mesh.AddVert(left);
                    mesh.AddVert(right);
                    if (row == 0) continue;
                    mesh.AddTriangle(index - 2, index, index + 1);
                    mesh.AddTriangle(index + 1, index - 1, index - 2);
                }
            }
        }
    }
}
