using UnityEngine;
using UnityEngine.UI;

namespace S.UI
{
    // Deform only the painted glass. The labels, delete button and hit areas stay still.
    internal sealed class SaveBubbleMotion : BaseMeshEffect
    {
        SaveMenu.Slot slot;
        int index;
        double openedAt, focusedAt;
        bool focused;

        internal void Bind(SaveMenu.Slot slot, int index)
        {
            this.slot = slot;
            this.index = index;
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            openedAt = Time.unscaledTimeAsDouble;
            focusedAt = double.NegativeInfinity;
            focused = false;
        }

        void LateUpdate()
        {
            if (!Application.isPlaying || graphic.canvasRenderer.cull) return;
            if (slot != null)
            {
                bool active = slot.card is WaveButton { HasFocus: true } ||
                              slot.action is WaveButton { HasFocus: true };
                double now = Time.unscaledTimeAsDouble;
                if (active && !focused && now - focusedAt > .5) focusedAt = now;
                focused = active;
            }
            graphic.SetVerticesDirty();
        }

        static float Spring(float seconds, float speed)
        {
            float phase = seconds * speed;
            return phase > 0f && phase < 6f * Mathf.PI ? Mathf.Sin(phase) * Mathf.Exp(-.26f * phase) : 0f;
        }

        public override void ModifyMesh(VertexHelper mesh)
        {
            if (!IsActive() || !Application.isPlaying || mesh.currentVertCount != 4) return;
            bool outer = slot == null;
            double now = Time.unscaledTimeAsDouble;
            float age = (float)(now - openedAt);
            float speed = outer ? 11f : 18f;
            float period = outer ? 5.2f : 3.2f + .22f * index;

            // Stagger the opening bounce, then send gentler pulses through the bubbles.
            float bounce = Spring(age - index * .075f, speed);
            bounce += .48f * Spring(Mathf.Repeat(age + 1.1f, period), speed);
            if (!outer) bounce += .75f * Spring((float)(now - focusedAt), speed);
            float phase = age * (outer ? 1.45f : 2.2f) + index * 2.4f;
            float squeeze = Mathf.Clamp(bounce + .12f * Mathf.Sin(phase), -.6f, .8f) * (outer ? .026f : .105f);
            float ripple = outer ? .012f : .024f;

            // Subdivide the original Image quad, preserving sprite padding and atlas UVs.
            var min = UIVertex.simpleVert;
            var max = UIVertex.simpleVert;
            mesh.PopulateUIVertex(ref min, 0);
            mesh.PopulateUIVertex(ref max, 2);
            var half = (max.position - min.position) * .5f;
            var center = min.position + half;
            mesh.Clear();
            int cols = outer ? 24 : 12;
            int rows = outer ? 16 : 8;
            System.Span<float> waves = stackalloc float[cols + 1];
            for (int col = 0; col <= cols; col++)
                waves[col] = ripple * Mathf.Sin(phase - 3.6f * (2f * col / cols - 1f));

            var vertex = min;
            for (int row = 0; row <= rows; row++)
            {
                float v = (float)row / rows;
                float y = 2f * v - 1f;
                float sway = ripple * Mathf.Sin(phase * .83f + 2.6f * y);
                float bulge = squeeze * (1.1f - .4f * y * y);
                // Leave clearance over the slot title when the top edge dips.
                float titleGuard = outer ? 0f : Mathf.SmoothStep(0f, .8f, y * 1.35f);
                vertex.uv0.y = Mathf.Lerp(min.uv0.y, max.uv0.y, v);
                for (int col = 0; col <= cols; col++)
                {
                    float u = (float)col / cols;
                    float x = 2f * u - 1f;
                    // The middle bulges as the top sinks. Let the two sides rebound out of phase.
                    float lift = waves[col] * (1f + .35f * y) - squeeze * (y + .25f * x);
                    if (lift < 0f) lift *= 1f - titleGuard * (1f - x * x) * (1f - x * x);
                    vertex.position.x = center.x + half.x * (x * (1f + bulge) + sway);
                    vertex.position.y = center.y + half.y * (y + lift);
                    vertex.uv0.x = Mathf.Lerp(min.uv0.x, max.uv0.x, u);
                    int i = mesh.currentVertCount;
                    mesh.AddVert(vertex);
                    if (row == 0 || col == 0) continue;
                    mesh.AddTriangle(i - cols - 2, i - 1, i);
                    mesh.AddTriangle(i, i - cols - 1, i - cols - 2);
                }
            }
        }
    }
}
