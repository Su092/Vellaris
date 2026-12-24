using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace S.UI
{
    // Only the background mesh moves. The button rect, label and hit target stay fixed.
    public sealed class StartMenuButtonSurface : Image
    {
        readonly List<UIVertex> source = new List<UIVertex>(36);
        [SerializeField] StartMenuButtonSurface liquid;
        [SerializeField] bool fixedFrame;
        [SerializeField] Vector2 notchOffset;
        float suction;
        Vector3 intake;
        StartMenuButtonSurface frame;
        ButtonFocusWave motion;

        // A layered face draws Liquid, optional Droplet, Rim, then its foreground content.
        internal RectTransform FaceRect => liquid ? (RectTransform)transform.parent : rectTransform;

        protected override void OnEnable()
        {
            base.OnEnable();
            if (!liquid) return;
            liquid.frame = this;
            if (Application.isPlaying && GetComponentInParent<BattleLiquidPreview>() is { } preview)
                ApplyLiquidMaterial(preview.LiquidMaterial);
            int seed = fixedFrame ? unchecked(GetHashCode() * 397) : GetHashCode();
            motion.StartFlow((seed & 1023) * (2f * Mathf.PI / 1024f));
        }

        internal void ApplyLiquidMaterial(Material value)
        {
            if (!liquid) return;
            liquid.material = value;
            if (fixedFrame && FaceRect.Find("Droplet") is { } drop)
                drop.GetComponent<Image>().material = value;
        }

        // Button transitions drive the original target graphic. Tint both layers together.
        public override void CrossFadeColor(Color target, float duration, bool unscaled, bool alpha, bool rgb)
        {
            base.CrossFadeColor(target, duration, unscaled, alpha, rgb);
            if (liquid) liquid.CrossFadeColor(target, duration, unscaled, alpha, rgb);
        }

        public void SetFocus(bool value) => motion.SetFocus(value);

        internal void SetCardSuction(float progress, Vector3 iconCenter)
        {
            if (!fixedFrame || !liquid || liquid.suction == progress) return;
            liquid.suction = progress;
            liquid.intake = liquid.rectTransform.InverseTransformPoint(iconCenter);
            liquid.SetVerticesDirty();
        }

        void Update()
        {
            if (frame || !Application.isPlaying) return;
            bool changed = motion.Advance();
            if (liquid)
            {
                liquid.color = color;
                if (liquid.suction >= 1f || (canvasRenderer.cull && liquid.canvasRenderer.cull)) return;
                motion.AdvanceFlow();
                liquid.SetVerticesDirty();
                if (fixedFrame) return;
                changed = true;
            }
            if (changed) SetVerticesDirty();
        }

        protected override void OnDisable()
        {
            motion = default;
            suction = 0f;
            base.OnDisable();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            if (suction >= 1f)
            {
                mesh.Clear();
                return;
            }
            base.OnPopulateMesh(mesh);
            if (fixedFrame) return;
            if (!motion.IsVisible && !(Application.isPlaying && (frame || liquid))) return;
            if (type != Type.Sliced && (type != Type.Simple || useSpriteMesh)) return;

            // Subdivide the image quads to let the long edges bend smoothly.
            source.Clear();
            var vertex = UIVertex.simpleVert;
            for (int i = 0; i < mesh.currentVertCount; i++)
            {
                mesh.PopulateUIVertex(ref vertex, i);
                source.Add(vertex);
            }
            mesh.Clear();
            // Flexible buttons share a coordinate system. Card liquid instead
            // anchors its own bottom edge, independent of the glass inset.
            var rect = GetPixelAdjustedRect();
            if (frame && !frame.fixedFrame)
            {
                rect = frame.GetPixelAdjustedRect();
                rect.position -= rectTransform.anchoredPosition;
            }
            // Only the selected liquid needs horizontal cross-sections for the neck.
            int rows = suction > 0f ? 24 : 1;
            int stride = rows + 1;
            for (int i = 0; i < source.Count; i += 4)
            {
                var left = source[i];
                var top = source[i + 1];
                var right = source[i + 3];
                int spans = Mathf.Max(1, Mathf.CeilToInt((right.position.x - left.position.x) / 16f));
                for (int col = 0; col <= spans; col++)
                {
                    float fraction = (float)col / spans;
                    float x = Mathf.Lerp(left.position.x, right.position.x, fraction);
                    float u = Mathf.Lerp(left.uv0.x, right.uv0.x, fraction);
                    var bottomEdge = EdgeVertex(left, rect, x, u);
                    var topEdge = EdgeVertex(top, rect, x, u);
                    for (int row = 0; row <= rows; row++)
                    {
                        int index = mesh.currentVertCount;
                        if (rows == 1) mesh.AddVert(row == 0 ? bottomEdge : topEdge);
                        else mesh.AddVert(PullLiquid(bottomEdge, topEdge, (float)row / rows, fraction, rect.width));
                        if (col == 0 || row == 0) continue;
                        mesh.AddTriangle(index - stride - 1, index - stride, index);
                        mesh.AddTriangle(index, index - 1, index - stride - 1);
                    }
                }
            }
        }

        UIVertex EdgeVertex(UIVertex vertex, Rect rect, float x, float u)
        {
            vertex.position.x = x;
            if (frame && frame.fixedFrame) vertex.position = frame.motion.DeformCardLiquid(vertex.position, rect, frame.notchOffset);
            else if (frame) vertex.position = frame.motion.DeformFlow(vertex.position, rect, true);
            else if (liquid) vertex.position = motion.DeformFlow(vertex.position, rect, false);
            else vertex.position = motion.Deform(vertex.position, rect);
            vertex.uv0.x = u;
            return vertex;
        }

        UIVertex PullLiquid(UIVertex bottom, UIVertex top, float height, float column, float width)
        {
            // Pinch the top into a stream before lifting the heavier, rounded tail.
            float t = suction;
            float pull = Mathf.SmoothStep(0f, 1f, t * 2.1f);
            float neck = pull * Mathf.SmoothStep(0f, 1f, (height - .08f) / .45f);
            float side = 2f * column - 1f;
            float curl = pull * side * side * (1f - height) * .14f;
            float sway = Mathf.Sin(13f * t + 5f * height) * .045f * pull * width;
            var delta = Vector3.Lerp(bottom.position, top.position, height) - intake;
            delta.x = (delta.x + sway) * (1f - .865f * neck) * (1f - t * t);
            delta.y *= (1f - t * t * t) * (1f - .28f * neck - curl);
            bottom.position = intake + delta;
            bottom.uv0 = Vector4.Lerp(bottom.uv0, top.uv0, height);
            return bottom;
        }
    }
}
