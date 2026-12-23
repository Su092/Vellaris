using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace S.World
{
    // Retained by the splash pool. Capture the last inflated pose only once, then move
    // the three pieces with transforms rather than skinning another body every frame.
    sealed class EnemyRupture
    {
        // Only the shell and flying scraps use this rate after the skin opens.
        public const float FragmentSpeed = 4f / 3f;
        public const float CompressionEnd = .5f;

        public static float CompressionDuration(float roll) =>
            CompressionEnd / (1f + Mathf.Lerp(-.5f, .5f, roll));

        // Stretch only the initial squeeze. The rebound keeps its authored duration.
        public static float PoseTime(float elapsed, float duration) =>
            elapsed < duration ? CompressionEnd * (elapsed / duration) : CompressionEnd + (elapsed - duration);

        public const int Count = 3;
        public const float End = .305f;
        const float Release = .165f;

        sealed class Piece
        {
            public readonly Mesh mesh;
            public readonly MeshRenderer renderer;
            public readonly Transform root;
            public Vector3 pivot, direction, lift;

            public Piece(Transform owner)
            {
                var go = new GameObject("Torn shell") { layer = owner.gameObject.layer };
                root = go.transform;
                root.SetParent(owner, false);
                mesh = new Mesh { name = "Enemy shell" };
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                renderer = go.AddComponent<MeshRenderer>();
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.enabled = false;
            }
        }

        // Only used synchronously during Capture, never retained by individual splashes.
        static readonly List<Vector3> source = new(), sourceNormals = new(), points = new(), normals = new();
        static readonly List<Vector2> sourceUV = new(), uv = new();
        static readonly List<int> triangles = new(), indices = new();
        static int[] remap = Array.Empty<int>();
        static int[] region = Array.Empty<int>();
        readonly Piece[] pieces = new Piece[Count];
        readonly MaterialPropertyBlock block = new();

        public EnemyRupture(Transform owner)
        {
            for (int i = 0; i < Count; ++i) pieces[i] = new Piece(owner);
        }

        public void Capture(SkinnedMeshRenderer body, Transform owner, float size, float angle)
        {
            // The first mesh also serves as scratch storage until all source channels are read.
            var baked = pieces[0].mesh;
            body.BakeMesh(baked, false);
            baked.GetVertices(source);
            baked.GetNormals(sourceNormals);
            baked.GetUVs(0, sourceUV);
            baked.GetTriangles(triangles, 0);
            body.GetPropertyBlock(block);
            var toSplash = owner.worldToLocalMatrix * body.transform.localToWorldMatrix;
            var normalMatrix = toSplash.inverse.transpose;
            var hull = new Bounds(toSplash.MultiplyPoint3x4(source[0]), Vector3.zero);
            for (int v = 0; v < source.Count; ++v)
            {
                source[v] = toSplash.MultiplyPoint3x4(source[v]);
                sourceNormals[v] = normalMatrix.MultiplyVector(sourceNormals[v]).normalized;
                hull.Encapsulate(source[v]);
            }

            // Tilt the seams through the torso. Assign whole triangles so the ragged
            // boundaries still meet exactly at time zero, even on disconnected appendages.
            for (int i = 0; i < Count; ++i)
            {
                float a = angle + i * (2f * Mathf.PI / Count);
                var p = pieces[i];
                p.direction = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                p.lift = size * (.245f * p.direction + Vector3.up * (.215f - i * .065f));
            }
            if (region.Length < triangles.Count / 3) Array.Resize(ref region, triangles.Count / 3);
            if (remap.Length < source.Count) Array.Resize(ref remap, source.Count);
            var span = Vector3.Max(hull.size, Vector3.one * .001f);
            var inverseSpan = new Vector3(1f / span.x, 1f / span.y, 1f / span.z);
            // Bias the split toward the body mass, away from long tails and horns.
            Vector3 mass = Vector3.zero;
            for (int v = 0; v < source.Count; ++v) mass += source[v];
            var origin = Vector3.Lerp(hull.center, mass / source.Count, .64f);
            for (int t = 0; t < triangles.Count; t += 3)
            {
                var centre = (source[triangles[t]] + source[triangles[t+1]] + source[triangles[t+2]]) / 3f;
                var q = Vector3.Scale(centre - origin, inverseSpan);
                float best = float.NegativeInfinity;
                for (int i = 0; i < Count; ++i)
                {
                    float score = Vector3.Dot(q, pieces[i].direction) + (.67f - i * .67f) * q.y;
                    if (score <= best) continue;
                    best = score;
                    region[t / 3] = i;
                }
            }
            for (int i = 0; i < Count; ++i)
            {
                var p = pieces[i];
                points.Clear();
                normals.Clear();
                uv.Clear();
                indices.Clear();
                Array.Clear(remap, 0, source.Count);
                for (int t = 0; t < triangles.Count; t += 3)
                {
                    if (region[t / 3] != i) continue;
                    for (int k = t; k < t + 3; k++)
                    {
                        int v = triangles[k];
                        if (remap[v] == 0)
                        {
                            points.Add(source[v]);
                            normals.Add(sourceNormals[v]);
                            uv.Add(sourceUV[v]);
                            remap[v] = points.Count;
                        }
                        indices.Add(remap[v] - 1);
                    }
                }
                // The ruptured skin is an open shell. Give its underside the reverse
                // winding so a turning flap never blinks out between two frames.
                int count = indices.Count;
                for (int t = 0; t < count; t += 3)
                {
                    indices.Add(indices[t]);
                    indices.Add(indices[t + 2]);
                    indices.Add(indices[t + 1]);
                }
                p.mesh.Clear(false);
                p.mesh.SetVertices(points);
                p.mesh.SetNormals(normals);
                p.mesh.SetUVs(0, uv);
                p.mesh.SetTriangles(indices, 0);
                Vector3 sum = Vector3.zero;
                for (int k = 0; k < points.Count; ++k) sum += points[k];
                p.pivot = Vector3.Lerp(p.mesh.bounds.center, sum / Mathf.Max(1, points.Count), .65f);
                p.renderer.sharedMaterial = body.sharedMaterial;
                p.renderer.SetPropertyBlock(block);
                p.renderer.enabled = true;
            }
        }

        public static float Split(int piece) => Release + .012f * piece;

        public Vector3 Direction(int piece) => pieces[piece].direction;

        // Both the shell and its scraps follow this path through the handoff.
        public Vector3 Centre(int piece, float time)
        {
            var p = pieces[piece];
            float t = Mathf.Clamp01(time / End);
            float opening = t * (2f - t) * Mathf.SmoothStep(.28f, 1f, time / .105f);
            return p.pivot + p.lift * opening;
        }

        public void Sample(float time)
        {
            for (int i = 0; i < Count; ++i)
            {
                var p = pieces[i];
                if (time >= End)
                {
                    if (p.renderer.enabled) p.renderer.enabled = false;
                    continue;
                }
                float t = time / End;
                float tear = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(Split(i) - .04f, End, time));
                float shrink = (1f - .56f * t) * (1f - tear);
                var scale = new Vector3(shrink, shrink * (1f - .72f * t), shrink);
                var rotation = Quaternion.AngleAxis(70f * t * t, Vector3.Cross(Vector3.up, p.direction));
                p.root.localScale = scale;
                p.root.SetLocalPositionAndRotation(Centre(i, time) - rotation * Vector3.Scale(scale, p.pivot), rotation);
            }
        }

        public void Dispose()
        {
            foreach (var p in pieces) UnityEngine.Object.Destroy(p.mesh);
        }
    }
}
