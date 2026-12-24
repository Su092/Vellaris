using UnityEngine;
using UnityEngine.UI;

namespace S.Battle
{
    // Four separate porcelain pieces, batched in one pooled UI graphic.
    internal sealed class FocusPips : RawImage
    {
        internal const float BurstLife = .17f;
        internal int Lit { get; private set; }
        internal float Opacity { get; private set; }
        float pulse, spread, scale;

        internal void Pose(int lit, float age, float remaining)
        {
            bool burst = lit == 4;
            float t = Mathf.Clamp01(age / BurstLife);
            float pop = Mathf.Clamp01(age / .135f);
            float nextPulse = burst ? 1f : 1f + .23f * Mathf.Sin(Mathf.PI * pop);
            float nextSpread = 1f, nextScale = 1f;
            float alpha = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(remaining * 2f));
            if (burst)
            {
                float gather = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / .37f));
                float scatter = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.37f, 1f, t));
                nextSpread = 1f - .49f * gather + .98f * scatter;
                nextScale = 1.08f - .24f * gather - .45f * scatter;
                alpha = 1f - scatter;
            }
            else if (lit == 3)
            {
                float breath = .5f - .5f * Mathf.Cos(age * 8.5f);
                nextScale += .055f * breath;
                alpha *= 1f - .14f * breath;
            }
            if (Lit == lit && pulse == nextPulse && spread == nextSpread && scale == nextScale && Opacity == alpha) return;
            Lit = lit;
            pulse = nextPulse;
            spread = nextSpread;
            scale = nextScale;
            Opacity = alpha;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var box = rectTransform.rect;
            float size = box.width;
            Vector2 outward = Vector2.up;
            for (int i = 0; i < 4; i++)
            {
                // Top petal from the empty and lit cells of the existing 384px sheet.
                float u = (i < Lit ? 192f : 64f) / 384f;
                const float v = 1f - 22f / 384f, du = 18f / 384f, dv = 11f / 384f;
                Vector2 right = new Vector2(outward.y, -outward.x);
                Vector2 center = box.center + outward * (size * .326f * spread);
                float k = size * scale * (i == Lit - 1 ? pulse : 1f);
                Vector2 x = right * (.226f * k), y = outward * (.146f * k);
                Color32 tint = new Color(1f, 1f, 1f, Opacity);
                int n = vh.currentVertCount;
                vh.AddVert(center-x-y, tint, new Vector2(u-du,v-dv));
                vh.AddVert(center-x+y, tint, new Vector2(u-du,v+dv));
                vh.AddVert(center+x+y, tint, new Vector2(u+du,v+dv));
                vh.AddVert(center+x-y, tint, new Vector2(u+du,v-dv));
                vh.AddTriangle(n,n+1,n+2);
                vh.AddTriangle(n+2,n+3,n);
                outward = right;
            }
        }
    }
}
