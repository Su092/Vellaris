using System;
using UnityEngine;
using Object = UnityEngine.Object;

namespace S.Player
{
    // Add elbow weights only to the instance used for unarmed tavern motion.
    // Keep the imported wrist path intact for the Generic clips and weapon rig.
    internal sealed class TavernSkin
    {
        readonly SkinnedMeshRenderer skin;
        readonly Mesh original, copy;
        readonly Transform[] originalBones;
        readonly int bulge;

        internal TavernSkin(SkinnedMeshRenderer skin, TavernRole role, TavernArm left, TavernArm right)
        {
            this.skin = skin;
            original = skin.sharedMesh;
            originalBones = skin.bones;
            int l = Array.IndexOf(originalBones, left.Shoulder);
            int r = Array.IndexOf(originalBones, right.Shoulder);
            if (l < 0 || r < 0) return;
            if (!original.isReadable)
            {
                Debug.LogError($"Enable Read/Write for tavern elbows on {original.name}", skin);
                return;
            }
            var weights = original.boneWeights;
            if (role >= TavernRole.DouKui)
                FreeCaps(weights, original.triangles, Array.FindIndex(originalBones, t => t.name == "Chest"), l, r);

            int first = originalBones.Length;
            var bones = new Transform[first + 2];
            originalBones.CopyTo(bones, 0);
            var bind = original.bindposes;
            Array.Resize(ref bind, bones.Length);
            copy = Object.Instantiate(original);
            var vertices = original.vertices;
            var normals = original.normals;
            var faces = original.triangles;
            bulge = copy.blendShapeCount;

            void AddForearm(TavernArm arm, int upper, int elbow)
            {
                int wrist = Array.IndexOf(originalBones, arm.Hand);
                bones[elbow] = arm.Elbow;
                // The new joint is a translation along the original arm in bind space.
                Vector3 pivot = arm.Elbow.localPosition;
                bind[elbow] = Matrix4x4.Translate(-pivot) * bind[upper];
                var puff = new Vector3[vertices.Length];
                float width = role switch
                {
                    TavernRole.Cloud or TavernRole.Blossom => .003f,
                    TavernRole.Cap or TavernRole.Unicorn or TavernRole.Lantern => .006f,
                    TavernRole.Ink or TavernRole.Chef or TavernRole.Elder => .009f,
                    TavernRole.Strongman or TavernRole.Longarm => .012f,
                    _ => .008f
                };
                var axis = bind[upper].inverse.MultiplyVector(pivot);
                float length = axis.magnitude;
                axis.Normalize();
                var basePoint = bind[upper].inverse.MultiplyPoint3x4(Vector3.zero);
                for (int i = 0; i < weights.Length; ++i)
                {
                    var w = weights[i];
                    float influence = 0;
                    if (w.boneIndex0 == upper || w.boneIndex0 == wrist) influence += w.weight0;
                    if (w.boneIndex1 == upper || w.boneIndex1 == wrist) influence += w.weight1;
                    if (influence <= 0) continue;
                    float t = Vector3.Dot(vertices[i] - basePoint, axis) / length;
                    // Grow perpendicular to the limb, fading at the shoulder seam and fingers.
                    float envelope = Mathf.SmoothStep(0, 1, (t + .05f) / .8f)
                        * Mathf.SmoothStep(0, 1, (2.55f - t) / .92f);
                    var radial = Vector3.ProjectOnPlane(normals[i], axis);
                    puff[i] = radial * (width * envelope * influence);
                    float bend = Mathf.SmoothStep(0, 1, (t - .54f) / .88f);
                    if (bend <= 0) continue;
                    // The hand follows the elbow in addition to its own wrist rotation.
                    // Split only upper-arm weight. Keep every chest/hand contribution.
                    if (w.boneIndex0 == upper && w.weight3 == 0)
                    {
                        w.boneIndex3 = elbow;
                        w.weight3 = w.weight0 * bend;
                        w.weight0 -= w.weight3;
                    }
                    else if (w.boneIndex1 == upper && w.weight3 == 0)
                    {
                        w.boneIndex3 = elbow;
                        w.weight3 = w.weight1 * bend;
                        w.weight1 -= w.weight3;
                    }
                    else continue;
                    // Unity requires descending weights even for two-bone quality.
                    Sort(ref w);
                    weights[i] = w;
                }
                // A thin hand may have very short edges where the fingertip caps
                // meet. Limit the change across each edge rather than inflating
                // all hard normals independently.
                for (int pass = 0; pass < 4; pass++)
                {
                    for (int j = 0; j < faces.Length; j++)
                    {
                        int u = faces[j], v = faces[j % 3 == 2 ? j - 2 : j + 1];
                        var delta = puff[u] - puff[v];
                        float square = delta.sqrMagnitude;
                        if (square < 1e-11f) continue;
                        float limit = .36f * (vertices[u] - vertices[v]).sqrMagnitude;
                        if (square <= limit) continue;
                        var correction = delta * (.5f * (1 - Mathf.Sqrt(limit / square)));
                        puff[u] -= correction;
                        puff[v] += correction;
                    }
                }
                copy.AddBlendShapeFrame("Tavern." + arm.Elbow.name, 100, puff, null, null);
            }
            AddForearm(left, l, first);
            AddForearm(right, r, first + 1);
            copy.bindposes = bind;
            copy.boneWeights = weights;
            skin.bones = bones;
            skin.sharedMesh = copy;
        }

        static void Sort(ref BoneWeight w)
        {
            if (w.weight0 < w.weight1)
            {
                (w.weight0, w.weight1) = (w.weight1, w.weight0);
                (w.boneIndex0, w.boneIndex1) = (w.boneIndex1, w.boneIndex0);
            }
            if (w.weight2 < w.weight3)
            {
                (w.weight2, w.weight3) = (w.weight3, w.weight2);
                (w.boneIndex2, w.boneIndex3) = (w.boneIndex3, w.boneIndex2);
            }
            if (w.weight0 < w.weight2)
            {
                (w.weight0, w.weight2) = (w.weight2, w.weight0);
                (w.boneIndex0, w.boneIndex2) = (w.boneIndex2, w.boneIndex0);
            }
            if (w.weight1 < w.weight3)
            {
                (w.weight1, w.weight3) = (w.weight3, w.weight1);
                (w.boneIndex1, w.boneIndex3) = (w.boneIndex3, w.boneIndex1);
            }
            if (w.weight1 < w.weight2)
            {
                (w.weight1, w.weight2) = (w.weight2, w.weight1);
                (w.boneIndex1, w.boneIndex2) = (w.boneIndex2, w.boneIndex1);
            }
        }

        internal void Round(float left, float right)
        {
            if (!copy || skin.sharedMesh != copy) return;
            skin.SetBlendShapeWeight(bulge, 100 * left);
            skin.SetBlendShapeWeight(bulge + 1, 100 * right);
        }

        static void FreeCaps(BoneWeight[] weights, int[] triangles, int chest, int armL, int armR)
        {
            // Connected components, including cap vertices with only chest weight.
            var parent = new int[weights.Length];
            int Find(int i)
            {
                while (parent[i] != i) i = parent[i] = parent[parent[i]];
                return i;
            }
            for (int i = 0; i < parent.Length; ++i) parent[i] = i;
            for (int i = 0; i < triangles.Length; i += 3)
            {
                int a = Find(triangles[i]);
                parent[Find(triangles[i + 1])] = a;
                parent[Find(triangles[i + 2])] = a;
            }
            var armByPart = new int[weights.Length];
            for (int i = 0; i < weights.Length; ++i)
            {
                int bone = weights[i].boneIndex0;
                if (bone != armL && bone != armR) continue;
                int part = Find(i);
                if (armByPart[part] != 0 && armByPart[part] != bone + 1) return;
                armByPart[part] = bone + 1;
            }
            for (int i = 0; i < weights.Length; ++i)
            {
                int arm = armByPart[Find(i)] - 1;
                if (arm < 0) continue;
                var w = weights[i];
                if (w.boneIndex0 == chest && (w.weight1 == 0 || w.boneIndex1 == arm))
                {
                    w.boneIndex0 = arm;
                    w.boneIndex1 = chest;
                    w.weight1 = w.weight0 * .17f;
                    w.weight0 = 1 - w.weight1 - w.weight2 - w.weight3;
                }
                else if (w.boneIndex0 == arm && w.boneIndex1 == chest)
                {
                    w.weight0 += .83f * w.weight1;
                    w.weight1 *= .17f;
                }
                weights[i] = w;
            }
        }

        internal void Dispose()
        {
            if (!copy) return;
            if (skin)
            {
                skin.sharedMesh = original;
                skin.bones = originalBones;
            }
            Object.Destroy(copy);
        }
    }
}
