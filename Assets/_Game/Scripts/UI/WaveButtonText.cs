using UnityEngine;
using UnityEngine.UI;

namespace S.UI
{
    // The HUD pause button uses its glyphs as its only visible surface.
    public sealed class WaveButtonText : Text
    {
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
            var rect = GetPixelAdjustedRect();
            var vertex = UIVertex.simpleVert;
            for (int i = 0; i < mesh.currentVertCount; i++)
            {
                mesh.PopulateUIVertex(ref vertex, i);
                vertex.position = motion.Deform(vertex.position, rect);
                mesh.SetUIVertex(vertex, i);
            }
        }
    }
}
