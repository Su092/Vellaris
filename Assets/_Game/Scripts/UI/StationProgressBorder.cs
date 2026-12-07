using UnityEngine;
using UnityEngine.UI;

namespace S.Battle.UI
{
    // Trace clockwise from the top centre. Length is measured along the perimeter.
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class StationProgressBorder : MaskableGraphic
    {
        float progress;
        public static StationProgressBorder Create(RectTransform parent, string name)
        {
            var border = new GameObject(name, typeof(RectTransform)).AddComponent<StationProgressBorder>();
            border.rectTransform.SetParent(parent, false);
            border.rectTransform.anchorMin = Vector2.zero;
            border.rectTransform.anchorMax = Vector2.one;
            border.rectTransform.offsetMin = Vector2.one * -4;
            border.rectTransform.offsetMax = Vector2.one * 4;
            border.raycastTarget = false;
            border.enabled = false;
            return border;
        }

        public void Show(float fraction, Color ink)
        {
            fraction = Mathf.Clamp01(fraction);
            if (enabled && fraction == progress && ink == color) return;
            progress = fraction;
            color = ink;
            enabled = true;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var r = GetPixelAdjustedRect();
            Trace(mesh, r, 1, new Color(.27f, .15f, .25f, .63f * color.a));
            Trace(mesh, r, progress, color);
        }

        static void Trace(VertexHelper mesh, Rect r, float fraction, Color tint)
        {
            var start = new Vector2(r.center.x, r.yMax);
            var point = start;
            float left = fraction * 2 * (r.width + r.height);
            Edge(new Vector2(r.xMax, r.yMax));
            Edge(new Vector2(r.xMax, r.yMin));
            Edge(new Vector2(r.xMin, r.yMin));
            Edge(new Vector2(r.xMin, r.yMax));
            Edge(start);

            void Edge(Vector2 end)
            {
                if (left <= 0) return;
                Vector2 delta = end - point;
                float length = delta.magnitude;
                if (length <= 0) return;
                Vector2 direction = delta / length;
                Vector2 tip = point + direction * Mathf.Min(length, left);
                Vector2 inset = new Vector2(direction.y, -direction.x) * 3f;
                int index = mesh.currentVertCount;
                mesh.AddVert(point, tint, Vector2.zero);
                mesh.AddVert(tip, tint, Vector2.zero);
                mesh.AddVert(tip + inset, tint, Vector2.zero);
                mesh.AddVert(point + inset, tint, Vector2.zero);
                mesh.AddTriangle(index, index + 1, index + 2);
                mesh.AddTriangle(index, index + 2, index + 3);
                left -= length;
                point = end;
            }
        }
    }
}
