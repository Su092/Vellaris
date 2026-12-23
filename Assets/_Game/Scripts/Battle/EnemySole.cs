using System;
using System.Collections.Generic;
using UnityEngine;

namespace S.Battle
{
    // Keep a small support hull per foot, pad or tentacle. Build it once per roster entry
    // from the bind pose. No mesh baking, physics queries or allocations in the pose loop.
    internal readonly struct EnemySole
    {
        internal readonly int bone;
        internal readonly Vector3 centre;
        readonly Vector3[] points;

        EnemySole(int bone, Vector3 centre, Vector3[] points)
        {
            this.bone = bone;
            this.centre = centre;
            this.points = points;
        }

        public static EnemySole[] Build(Transform model, SkinnedMeshRenderer skin, float height, bool fullRotation = false)
        {
            var mesh = skin.sharedMesh;
            if (!mesh.isReadable) return Array.Empty<EnemySole>();
            var vertices = mesh.vertices;
            var weights = mesh.boneWeights;
            var bind = mesh.bindposes;
            var toModel = model.worldToLocalMatrix * skin.transform.localToWorldMatrix;
            var positions = new Vector3[vertices.Length];
            var groups = new List<int>[bind.Length];
            for (int i = 0; i < vertices.Length; ++i)
            {
                positions[i] = toModel.MultiplyPoint3x4(vertices[i]);
                if (!fullRotation && positions[i].y > height * .17f) continue;
                int b = weights[i].boneIndex0;
                (groups[b] ??= new List<int>()).Add(i);
            }
            var result = new List<EnemySole>();
            // The bottoms are rounded. A sparse grid misses the contact patch
            // near level, especially on wide feet and on the slime's skirt.
            var slopes = new[] { -.84f, -.4f, -.19f, -.08f, -.025f, 0, .025f, .08f, .19f, .4f, .84f };
            var hull = new List<Vector3>(32);
            for (int b = 0; b < groups.Length; ++b)
            {
                if (groups[b] == null) continue;
                // Floating crescents sit above the sole cutoff, and a folded wing
                // can land on its upper edge. These only need a single query at death.
                if (fullRotation)
                {
                    var points = new Vector3[groups[b].Count];
                    for (int k = 0; k < points.Length; k++)
                        points[k] = bind[b].MultiplyPoint3x4(vertices[groups[b][k]]);
                    result.Add(new EnemySole(b, Vector3.zero, points));
                    continue;
                }
                // The toe may be well ahead of the ankle. Use the low patch
                // itself as the support centre for pitch and roll.
                float bottom = float.PositiveInfinity;
                foreach (int i in groups[b]) bottom = Mathf.Min(bottom, positions[i].y);
                var centre = Vector3.zero;
                int count = 0;
                foreach (int i in groups[b])
                {
                    if (positions[i].y > bottom + .012f * height) continue;
                    centre += positions[i];
                    count++;
                }
                hull.Clear();
                foreach (var x in slopes)
                foreach (var z in slopes)
                {
                    var axis = new Vector3(x, 1, z);
                    int best = -1;
                    float lowest = float.PositiveInfinity;
                    foreach (int i in groups[b])
                    {
                        float d = Vector3.Dot(axis, positions[i]);
                        if (d >= lowest) continue;
                        best = i;
                        lowest = d;
                    }
                    var point = bind[b].MultiplyPoint3x4(vertices[best]);
                    if (!hull.Contains(point)) hull.Add(point);
                }
                result.Add(new EnemySole(b, centre / count, hull.ToArray()));
            }
            return result.ToArray();
        }

        // Only needed where the support area crosses a change in slope.
        internal Vector3 LowestPoint(Transform[] bones, Vector3 normal)
        {
            var m = bones[bone].localToWorldMatrix;
            var axis = m.transpose.MultiplyVector(normal);
            var best = points[0];
            float score = Vector3.Dot(axis, best);
            for (int i = 1; i < points.Length; i++)
            {
                float d = Vector3.Dot(axis, points[i]);
                if (d >= score) continue;
                score = d;
                best = points[i];
            }
            return m.MultiplyPoint3x4(best);
        }

        public float LowestY(Transform[] bones)
        {
            var m = bones[bone].localToWorldMatrix;
            float min = float.PositiveInfinity;
            foreach (var p in points)
                min = Mathf.Min(min, m.m10 * p.x + m.m11 * p.y + m.m12 * p.z + m.m13);
            return min;
        }
    }
}
