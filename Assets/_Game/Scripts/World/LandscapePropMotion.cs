using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace S.World
{
    // The scene owns one clock on its existing palette material. Transforms, gameplay
    // colliders and the ground shadow atlas remain at their authored rest positions.
    internal sealed class LandscapePropMotion
    {
        [System.Serializable]
        public struct Pair
        {
            public Mesh original, animated;
        }

        const float Period = 12f;
        const float Tau = 2f * Mathf.PI;
        static readonly int MotionId = Shader.PropertyToID("_ArenaMotion");
        readonly List<(MeshFilter filter, Pair pair)> bindings = new();
        readonly List<(MeshRenderer tree, Matrix4x4 frame, float seed)> maples = new();
        readonly Material palette;
        readonly Mesh leaf;
        readonly float leafScale;
        float cycle;

        public LandscapePropMotion(MeshRenderer[] props, Material material, Pair[] meshes, Mesh maple, Mesh mapleLeaf)
        {
            palette = material;
            leaf = mapleLeaf;
            if (leaf) leafScale = .05f / Mathf.Max(.001f, leaf.bounds.size.x);
            foreach (var prop in props)
            {
                if (!prop || !prop.TryGetComponent(out MeshFilter filter)) continue;
                foreach (var pair in meshes)
                {
                    if (!pair.original || !pair.animated || filter.sharedMesh != pair.original) continue;
                    bindings.Add((filter, pair));
                    filter.sharedMesh = pair.animated;
                    if (leaf && pair.original == maple)
                    {
                        var bounds = maple.bounds;
                        var frame = prop.localToWorldMatrix * Matrix4x4.TRS(
                            bounds.center - Vector3.up * bounds.extents.y,
                            Quaternion.identity, Vector3.one * bounds.size.y);
                        var p = prop.transform.position;
                        maples.Add((prop, frame, Mathf.Repeat(.114f + .173f*p.x + .291f*p.z, 1f)));
                    }
                    break;
                }
            }
        }

        public void Tick(float delta)
        {
            cycle = Mathf.Repeat(cycle + delta / Period, 1f);
            palette.SetVector(MotionId, new Vector4(cycle * Tau, 1f, 0f, 0f));
            foreach (var (tree, frame, seed) in maples)
            {
                if (!tree || !tree.isVisible) continue;
                var draw = new RenderParams(palette)
                {
                    layer = tree.gameObject.layer,
                    shadowCastingMode = ShadowCastingMode.Off,
                    receiveShadows = false
                };
                for (int i = 0; i < 2; i++)
                {
                    float t = Mathf.Repeat(cycle + seed + .5f*i, 1f) / .71f;
                    if (t >= 1f) continue;
                    float swing = Mathf.Sin(Tau*t + i);
                    var position = new Vector3((i == 0 ? .33f : -.19f) - .136f*t - .045f*swing,
                        (i == 0 ? .635f : .7f)*(1f-t) + .018f, .155f + .075f*i + .034f*Mathf.Cos(Tau*t));
                    var rotation = Quaternion.Euler(Mathf.Rad2Deg * new Vector3(.4f + .72f*swing,
                        -3.6f*t - i, -.55f*Mathf.Cos(3f*Mathf.PI*t + i)));
                    float size = leafScale * Mathf.Clamp01(Mathf.Min(t*13f, (1f-t)*16f));
                    if (size > 0f)
                        Graphics.RenderMesh(draw, leaf, 0, frame * Matrix4x4.TRS(position, rotation, Vector3.one * size));
                }
            }
        }

        public void Restore()
        {
            foreach (var (filter, pair) in bindings)
                if (filter && filter.sharedMesh == pair.animated) filter.sharedMesh = pair.original;
        }
    }
}
