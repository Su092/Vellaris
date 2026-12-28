using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace S.Player
{
    // Approximate each convex surface with support vertices sampled from the
    // actual skin once. At runtime only the reduced sets are skinned, with no
    // BakeMesh, colliders or changes to the locomotion/arm spring state.
    internal sealed class TavernClearance
    {
        readonly struct Vertex
        {
            readonly Vector3 point;
            readonly BoneWeight weight;
            public Vertex(Vector3 p, BoneWeight w) { point = p; weight = w; }

            public Vector3 Pose(Matrix4x4[] matrices)
            {
                var w = weight;
                var p = matrices[w.boneIndex0].MultiplyPoint3x4(point) * w.weight0;
                if (w.weight1 > 0) p += matrices[w.boneIndex1].MultiplyPoint3x4(point) * w.weight1;
                if (w.weight2 > 0) p += matrices[w.boneIndex2].MultiplyPoint3x4(point) * w.weight2;
                if (w.weight3 > 0) p += matrices[w.boneIndex3].MultiplyPoint3x4(point) * w.weight3;
                return p;
            }
        }

        sealed class Surface
        {
            readonly Vertex[] probes;
            readonly Vector3[] points;
            public Surface(List<int> indices, Vector3[] rest, BoneWeight[] weights, int count)
            {
                var selected = new HashSet<int>();
                for (int i = 0; i < count && indices.Count > 0; i++)
                {
                    float y = (i + .5f) * 2 / count - 1;
                    float radius = Sqrt(1 - y * y);
                    var dir = new Vector3(Cos(i * 2.4f) * radius, y, Sin(i * 2.4f) * radius);
                    int best = indices[0];
                    foreach (int k in indices)
                        if (Vector3.Dot(rest[k] - rest[best], dir) > 0) best = k;
                    selected.Add(best);
                }
                probes = new Vertex[selected.Count];
                points = new Vector3[probes.Length];
                int j = 0;
                foreach (int k in selected) probes[j++] = new Vertex(rest[k], weights[k]);
            }

            public void Pose(Matrix4x4[] matrices)
            {
                for (int i = 0; i < probes.Length; i++) points[i] = probes[i].Pose(matrices);
            }

            public float Support(Vector3 direction)
            {
                float result = float.NegativeInfinity;
                foreach (var p in points) result = Max(result, Vector3.Dot(p, direction));
                return result;
            }
        }

        static readonly Vector3[] normals = Directions();
        static Vector3[] Directions()
        {
            var directions = new List<Vector3>();
            for (int i = -3; i <= 3; i++)
            {
                float y = i * .29f, radius = Sqrt(1 - y * y);
                for (int j = -5; j <= 5; j++)
                    directions.Add(new Vector3(radius * Cos(j * PI / 10), y, radius * Sin(j * PI / 10)));
            }
            directions.Add(Vector3.down);
            directions.Add(Vector3.up);
            return directions.ToArray();
        }

        readonly Transform body;
        readonly Transform[] bones;
        readonly Matrix4x4[] matrices, bind;
        readonly Surface torso, left, right, hat;
        readonly float tolerance, slide, limit;
        Vector3 offsetL, offsetR;

        internal TavernClearance(Transform body, SkinnedMeshRenderer skin, TavernRole role,
            TavernArm leftArm, TavernArm rightArm)
        {
            this.body = body;
            bones = skin.bones;
            var mesh = skin.sharedMesh;
            bind = mesh.bindposes;
            matrices = new Matrix4x4[bones.Length];
            var v = mesh.vertices;
            var weights = mesh.boneWeights;
            var rim = new List<int>();
            var shell = new List<int>();
            var l = new List<int>();
            var r = new List<int>();
            var toModel = body.worldToLocalMatrix * skin.transform.localToWorldMatrix;
            var links = new int[bones.Length];
            for (int i = 0; i < bones.Length; i++)
            {
                var b = bones[i];
                if (b == leftArm.Shoulder || b == leftArm.Elbow || b == leftArm.Hand) links[i] = -1;
                else if (b == rightArm.Shoulder || b == rightArm.Elbow || b == rightArm.Hand) links[i] = 1;
                else if (b.name == "Hat" || b.name == "Helmet" || b.name == "Cap") links[i] = 3;
                else if (b.name == "Chest" || b.name == "Head" || b.name == "Hips") links[i] = 2;
            }
            for (int i = 0; i < v.Length; i++)
            {
                int link = links[weights[i].boneIndex0];
                var p = toModel.MultiplyPoint3x4(v[i]);
                if (link == 3) rim.Add(i);
                else if (link == 2)
                {
                    if (role != TavernRole.Elder || p.z < .39f) shell.Add(i);
                }
                else if (link != 0)
                {
                    var arm = link < 0 ? leftArm : rightArm;
                    var u = body.InverseTransformPoint(arm.Shoulder.position);
                    var axis = body.InverseTransformPoint(arm.Hand.position) - u;
                    if (Vector3.Dot(p - u, axis) > .69f * axis.sqrMagnitude) (link < 0 ? l : r).Add(i);
                }
            }
            if (rim.Count > 0) hat = new Surface(rim, v, weights, 66);
            torso = new Surface(shell, v, weights, 96);
            left = new Surface(l, v, weights, 36);
            right = new Surface(r, v, weights, 36);
            // Fused arms must keep their shared shoulder seam. The larger
            // round hands are allowed to sink a little where they rest.
            (tolerance, slide, limit) = role switch
            {
                TavernRole.Qingci => (.025f, .016f, 18f),
                TavernRole.Longarm => (.027f, .008f, 7f),
                TavernRole.Strongman => (.054f, .045f, 14f),
                TavernRole.Elder => (.022f, .058f, 22f),
                TavernRole.Cloud => (.007f, .022f, 11f),
                TavernRole.Cap => (.009f, .046f, 22f),
                _ => (.014f, .044f, 22f)
            };
        }

        // Look for the shallowest separating plane on this side of the body.
        // Blend nearby normals so a turn through a facet is continuous.
        Vector3 Separation(Surface surface, Surface hand, float side, float margin, Vector3 offset)
        {
            float best = float.PositiveInfinity;
            Vector3 sum = default;
            float total = 0;
            foreach (var dir in normals)
            {
                var normal = new Vector3(side * dir.x, dir.y, dir.z);
                float depth = surface.Support(normal) + hand.Support(-normal) - Vector3.Dot(offset, normal);
                if (depth <= margin) return Vector3.zero;
                if (depth < best)
                {
                    float fade = Exp((depth - best) * 85);
                    total *= fade;
                    sum *= fade;
                    best = depth;
                }
                if (depth - best > .08f) continue;
                float w = Exp((best - depth) * 85);
                total += w;
                sum += w * normal;
            }
            return sum / total * Max(0, best - margin);
        }

        void Solve(TavernArm arm, Surface hand, float side, float contact, float dt, ref Vector3 correction)
        {
            var desired = Separation(torso, hand, side, Lerp(tolerance, .005f, contact), Vector3.zero);
            if (hat != null) desired += Separation(hat, hand, side, .005f, desired);
            correction = Vector3.Lerp(correction, desired, 1 - Exp(-26 * dt));
            if (correction.sqrMagnitude < 1e-8f) return;
            var shoulder = arm.Shoulder;
            var delta = body.TransformVector(correction);
            var axis = arm.Hand.position - shoulder.position;
            var aim = Quaternion.FromToRotation(axis, axis + delta * .81f);
            var turn = Quaternion.RotateTowards(Quaternion.identity, aim, limit);
            shoulder.rotation = turn * shoulder.rotation;
            shoulder.position += Vector3.ClampMagnitude(delta - (turn * axis - axis), slide);
        }

        internal void Apply(TavernArm l, TavernArm r, float leftGrip, float rightGrip, float dt)
        {
            var model = body.worldToLocalMatrix;
            for (int i = 0; i < bones.Length; i++)
                matrices[i] = model * bones[i].localToWorldMatrix * bind[i];
            torso.Pose(matrices);
            hat?.Pose(matrices);
            left.Pose(matrices);
            right.Pose(matrices);
            Solve(l, left, -1, leftGrip, dt, ref offsetL);
            Solve(r, right, 1, rightGrip, dt, ref offsetR);
        }
    }
}
