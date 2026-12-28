using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace S.Player
{
    // NPC_C has a single weighted Head from nose to rump. Keep the authored
    // face and tail paths, and split the flexible parts on both room LODs.
    internal sealed class TavernFirefly
    {
        readonly Transform body, head, middle, rear, tail, tip;
        readonly Transform[] joints;
        readonly List<(SkinnedMeshRenderer skin, Mesh source, Transform[] bones, Mesh copy)> skins = new();
        readonly List<(Vector3 point, float middle, float rear)> belly = new();
        readonly Vector3 backOffset;
        Vector3 centre, centreV, back, backV, tuft, tuftV;
        Vector2 ears, ends;
        float earLV, earRV, endLV, endRV;
        internal Vector3 Curl;
        internal Vector2 Flick;

        static Transform Add(Transform parent, string name, Vector3 pivot)
        {
            var node = new GameObject(name).transform;
            node.SetParent(parent, false);
            node.localPosition = pivot;
            return node;
        }

        internal TavernFirefly(Transform body, Transform head, Transform tail, Transform tip)
        {
            this.body = body;
            this.head = head;
            this.tail = tail;
            this.tip = tip;
            middle = Add(head, "Middle", new Vector3(0, 0, .068f));
            rear = Add(middle, "Rear", new Vector3(0, 0, -.143f));
            backOffset = middle.localPosition + rear.localPosition;
            var l = Add(head, "Ear.L", new Vector3(-.046f, .066f, .09f));
            var r = Add(head, "Ear.R", new Vector3(.046f, .066f, .09f));
            joints = new[] { middle, rear, l, Add(l, "Tip.L", new Vector3(-.018f, .076f, 0)),
                r, Add(r, "Tip.R", new Vector3(.018f, .076f, 0)) };
            foreach (var skin in body.GetComponentsInChildren<SkinnedMeshRenderer>(true)) Bind(skin);
        }

        static BoneWeight Blend(int a, int b, float t)
        {
            if (t > .5f) return new BoneWeight { boneIndex0 = b, boneIndex1 = a, weight0 = t, weight1 = 1 - t };
            return new BoneWeight { boneIndex0 = a, boneIndex1 = b, weight0 = 1 - t, weight1 = t };
        }

        void Bind(SkinnedMeshRenderer skin)
        {
            var source = skin.sharedMesh;
            var original = skin.bones;
            int face = System.Array.IndexOf(original, head);
            if (face < 0) return;
            if (!source.isReadable)
            {
                Debug.LogError($"Enable Read/Write for the firefly rig on {source.name}", skin);
                return;
            }

            int start = original.Length;
            var bones = new Transform[start + joints.Length];
            original.CopyTo(bones, 0);
            joints.CopyTo(bones, start);
            var poses = new Matrix4x4[bones.Length];
            source.bindposes.CopyTo(poses, 0);
            for (int i = start; i < bones.Length; i++)
                poses[i] = bones[i].worldToLocalMatrix * head.localToWorldMatrix * poses[face];

            // The ears overlap the forehead. Classify connected shells before
            // painting gradients so the cheeks don't pull with the ear tips.
            var points = source.vertices;
            var edges = source.triangles;
            var ids = new int[points.Length];
            var bounds = new Bounds[points.Length];
            var model = body.worldToLocalMatrix * head.localToWorldMatrix * poses[face];
            int Root(int i)
            {
                while (ids[i] != i) i = ids[i] = ids[ids[i]];
                return i;
            }
            for (int i = 0; i < points.Length; i++)
            {
                ids[i] = i;
                bounds[i] = new Bounds(model.MultiplyPoint3x4(points[i]), Vector3.zero);
            }
            for (int i = 0; i < edges.Length; i += 3)
            {
                int id = Root(edges[i]);
                ids[Root(edges[i + 1])] = id;
                ids[Root(edges[i + 2])] = id;
            }
            for (int i = 0; i < points.Length; i++) bounds[Root(i)].Encapsulate(bounds[i].center);
            int stem = System.Array.IndexOf(original, tail);
            int bulb = System.Array.IndexOf(original, tip);
            var weights = source.boneWeights;
            for (int i = 0; i < points.Length; i++)
            {
                var box = bounds[Root(i)];
                var p = model.MultiplyPoint3x4(points[i]);
                if (box.min.z < -.1f && box.max.z > .17f)
                {
                    float mid = SmoothStep(0, 1, (.15f - p.z) / .15f);
                    float rump = SmoothStep(0, 1, -p.z / .16f);
                    weights[i] = p.z > 0 ? Blend(face, start, mid) : Blend(start, start + 1, rump);
                    if (p.y < .125f) belly.Add((poses[face].MultiplyPoint3x4(points[i]), mid - rump, rump));
                }
                else if (box.min.z > .01f && box.max.y > .29f && box.max.z < .19f)
                {
                    int ear = start + (box.center.x < 0 ? 2 : 4);
                    weights[i] = p.y < .21f ? Blend(face, ear, SmoothStep(0, 1, (p.y - .14f) / .07f))
                        : Blend(ear, ear + 1, SmoothStep(0, 1, (p.y - .21f) / .08f));
                }
                else if (box.max.z < -.14f && box.max.z > -.21f && stem >= 0 && bulb >= 0)
                {
                    // Project along the curved stem. Smooth both joints across
                    // several rings, keeping the detached ball rigid on Tip.
                    float distance = .8f * (-p.z - .17f) + .6f * (p.y - .086f);
                    weights[i] = distance < .065f ? Blend(start + 1, stem, SmoothStep(0, 1, distance / .065f))
                        : Blend(stem, bulb, SmoothStep(0, 1, (distance - .065f) / .106f));
                }
            }
            var copy = Object.Instantiate(source);
            copy.bindposes = poses;
            copy.boneWeights = weights;
            skin.bones = bones;
            skin.sharedMesh = copy;
            skins.Add((skin, source, original, copy));
        }

        internal void Dispose()
        {
            foreach (var (skin, source, bones, copy) in skins)
            {
                if (skin) { skin.sharedMesh = source; skin.bones = bones; }
                Object.Destroy(copy);
            }
            if (middle) Object.Destroy(middle.gameObject);
            if (joints[2]) Object.Destroy(joints[2].gameObject);
            if (joints[4]) Object.Destroy(joints[4].gameObject);
        }

        // Evaluate only the vertical row of the three skinning matrices.
        // Both LODs share the same support height, even during a deep coil.
        float Floor()
        {
            var front = head.localToWorldMatrix.GetRow(1);
            var mid = (middle.localToWorldMatrix * Matrix4x4.Translate(-middle.localPosition)).GetRow(1) - front;
            var end = (rear.localToWorldMatrix * Matrix4x4.Translate(-backOffset)).GetRow(1) - front;
            float low = float.PositiveInfinity;
            foreach (var (p, m, r) in belly)
                low = Min(low, Vector4.Dot(front + mid * m + end * r, new Vector4(p.x, p.y, p.z, 1)));
            return low;
        }

        internal void Pose(float dt, float time, float pace, float wag, float lift, Transform bounce)
        {
            if (belly.Count == 0) return;
            var angles = (Quaternion.Inverse(body.rotation) * head.rotation).eulerAngles;
            var front = new Vector3(DeltaAngle(0, angles.x), DeltaAngle(0, angles.y), DeltaAngle(0, angles.z));
            float wave = Sin(time * 3.1f);
            var target = front * .64f + Curl + new Vector3(2.6f * wave, 3.5f * Sin(2 * time), 0);
            int steps = Max(1, CeilToInt(dt * 120));
            float h = dt / steps;
            for (int i = 0; i < steps; i++)
            {
                QingciElasticMotion.Spring(ref centre, ref centreV, target, 15, .72f, h);
                QingciElasticMotion.Spring(ref back, ref backV, centre * .73f - .49f * Curl, 12, .62f, h);
                QingciElasticMotion.Spring(ref tuft, ref tuftV, back, 10, .56f, h);
                float trail = Clamp(centre.x - front.x - centreV.x * .08f - 12 * pace, -19, 19);
                QingciElasticMotion.Spring(ref ears.x, ref earLV, trail + Flick.x + 5 * wave, 21, .54f, h);
                QingciElasticMotion.Spring(ref ears.y, ref earRV, trail + Flick.y + 4 * Sin(time * 3.1f - 1), 19, .52f, h);
                QingciElasticMotion.Spring(ref ends.x, ref endLV, ears.x, 15, .45f, h);
                QingciElasticMotion.Spring(ref ends.y, ref endRV, ears.y, 14, .49f, h);
            }
            var bend = Vector3.ClampMagnitude(centre - front, 22);
            middle.localRotation = Quaternion.Euler(bend);
            rear.localRotation = Quaternion.Euler(Vector3.ClampMagnitude(back - front - bend, 19));
            for (int i = 0; i < 2; ++i)
            {
                float spread = (i == 0 ? 1 : -1) * (.22f * Abs(ears[i]) + 2);
                joints[2 + 2 * i].localRotation = Quaternion.Euler(ears[i] * .68f, 0, spread - .26f * front.z);
                joints[3 + 2 * i].localRotation = Quaternion.Euler(ends[i] - ears[i] * .58f, 0, spread * .52f);
            }

            // Follow the new rump without changing the original Tail path.
            float up = Clamp(8 + 7 * wave + tuft.x - back.x, 1, 23);
            var swing = Quaternion.Euler(up, wag * Sin(time * 5) + Clamp(tuft.y - back.y, -16, 16), 0);
            tail.SetPositionAndRotation(rear.TransformPoint(tail.localPosition - backOffset),
                rear.rotation * swing * tail.localRotation);
            tip.rotation = rear.rotation * Quaternion.Euler(9 * Sin(time * 3 - 1), wag * Sin(time * 5 - .85f), 0)
                * Quaternion.Inverse(rear.rotation) * tip.rotation;
            bounce.position += Vector3.up * (body.position.y + Max(0, lift) + .001f - Floor());
        }
    }
}
