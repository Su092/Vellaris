using UnityEngine;
using UnityEngine.UI;

namespace S.Battle.UI
{
    // The Image supplies the artwork. Deform only its mesh, never the panel's controls.
    [RequireComponent(typeof(Image))]
    public sealed class MergePanelSurface : BaseMeshEffect
    {
        float compression, sway, ripple;

        internal void SetJelly(float squash, float lean, float wave)
        {
            if (compression == squash && sway == lean && ripple == wave) return;
            compression = squash;
            sway = lean;
            ripple = wave;
            graphic.SetVerticesDirty();
        }

        public override void ModifyMesh(VertexHelper mesh)
        {
            if (!IsActive() || mesh.currentVertCount != 4) return;

            // Subdivide the simple Image quad, retaining the supplied sprite's UVs and tint.
            UIVertex lower = default, upper = default;
            mesh.PopulateUIVertex(ref lower, 0);
            mesh.PopulateUIVertex(ref upper, 2);
            mesh.Clear();

            const int columns = 12, rows = 8;
            Vector3 size = upper.position - lower.position;
            for (int row = 0; row <= rows; row++)
            {
                float v = row / (float)rows;
                for (int col = 0; col <= columns; col++)
                {
                    float u = col / (float)columns;
                    float side = 2f * u - 1f;
                    var vertex = lower;
                    vertex.uv0.x = Mathf.Lerp(lower.uv0.x, upper.uv0.x, u);
                    vertex.uv0.y = Mathf.Lerp(lower.uv0.y, upper.uv0.y, v);

                    // Weight the bottom and let the two shoulders rebound out of phase.
                    float dx = .36f * side * compression + .0215f * sway * v;
                    float dy = (.35f - v) * compression - ripple * side * (.0085f + .014f * v);
                    vertex.position.x += (u + dx) * size.x;
                    vertex.position.y += (v + dy) * size.y;
                    int index = mesh.currentVertCount;
                    mesh.AddVert(vertex);
                    if (col == 0 || row == 0) continue;
                    int below = index - columns - 1;
                    mesh.AddTriangle(below - 1, index - 1, index);
                    mesh.AddTriangle(below - 1, index, below);
                }
            }
        }
    }
}
