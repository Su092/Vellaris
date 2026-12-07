using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace S.UI
{
    // Only the background mesh moves. The button rect, label and hit target stay fixed.
    public sealed class StartMenuButtonSurface : Image
    {
        readonly List<UIVertex> source = new List<UIVertex>(36);
        ButtonFocusWave motion;

        public void SetFocus(bool value) => motion.SetFocus(value);

        void Update()
        {
            if (motion.Advance()) SetVerticesDirty();
        }

        protected override void OnDisable()
        {
            motion = default;
            base.OnDisable();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            base.OnPopulateMesh(mesh);
            if (!motion.IsVisible) return;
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
            var rect = GetPixelAdjustedRect();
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
                    int index = mesh.currentVertCount;
                    AddVertex(mesh, left, rect, x, u);
                    AddVertex(mesh, top, rect, x, u);
                    if (col == 0) continue;
                    mesh.AddTriangle(index - 2, index - 1, index + 1);
                    mesh.AddTriangle(index + 1, index, index - 2);
                }
            }
        }

        void AddVertex(VertexHelper mesh, UIVertex vertex, Rect rect, float x, float u)
        {
            vertex.position.x = x;
            vertex.position = motion.Deform(vertex.position, rect);
            vertex.uv0.x = u;
            mesh.AddVert(vertex);
        }
    }
}
