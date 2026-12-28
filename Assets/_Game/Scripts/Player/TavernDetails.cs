using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace S.Player
{
    // Room-only secondary motion. The imported hierarchy and the animation
    // paths used by the player in combat are left intact.
    internal sealed class TavernDetails
    {
        sealed class Part
        {
            public Transform joint;
            public bool authored;
            public float gain, frequency, limit, side;
            public Quaternion sampled;
            public Vector3 pivot, angle, rate;
        }

        readonly TavernRole role;
        readonly Transform head, body;
        readonly List<Part> parts = new();
        readonly List<(SkinnedMeshRenderer skin, Mesh source, Transform[] bones, Mesh copy)> owned = new();
        Quaternion previous;
        Vector3 position, velocity;
        bool started, posed;
        public Transform Rim { get; private set; }

        void Add(string name, Vector3 pivot, float gain, float frequency, float limit, float side = 0)
        {
            var joint = new GameObject(name).transform;
            joint.SetParent(head, false);
            joint.position = body.TransformPoint(pivot);
            parts.Add(new Part { pivot = joint.localPosition, joint = joint, gain = gain, frequency = frequency, limit = limit, side = side });
        }

        void Existing(string name, float gain, float frequency, float limit, float side = 0)
        {
            var joint = head.Find(name);
            if (joint) parts.Add(new Part { joint = joint, gain = gain, frequency = frequency, limit = limit, side = side, authored = true });
        }

        void Pair(string name, float x, float y, float z, float gain, float frequency, float limit)
        {
            Add(name + ".L", new Vector3(-x, y, z), gain, frequency, limit, -1);
            Add(name + ".R", new Vector3(x, y, z), gain, frequency, limit, 1);
        }

        internal TavernDetails(Transform model, Transform head, TavernRole role)
        {
            body = model;
            this.head = head;
            this.role = role;
            switch (role)
            {
                case TavernRole.Longarm: Pair("Ear", .157f, .92f, 0, 1, 16, 18); break;
                case TavernRole.Cloud:
                    Add("Hat", new Vector3(.025f, .477f, 0), .86f, 17, 13);
                    Rim = parts[0].joint;
                    break;
                case TavernRole.Ink: Add("Ink", new Vector3(0, .57f, .245f), .54f, 12, 7); break;
                case TavernRole.Sprout:
                    Add("Bud", new Vector3(0, .34f, 0), 1.55f, 13, 29);
                    Add("Leaf", new Vector3(0, .337f, 0), 1.26f, 18, 24); break;
                case TavernRole.Stag: Pair("Antler", .22f, .79f, 0, .82f, 16, 12); break;
                case TavernRole.Chef:
                    Add("Toque", new Vector3(0, .739f, 0), .87f, 15, 12);
                    Pair("Moustache", .033f, .603f, .263f, 1.23f, 18, 19);
                    Pair("Horn", .17f, .80f, 0, .58f, 21, 9); break;
                case TavernRole.Unicorn: Add("Horn", new Vector3(0, .736f, .131f), .74f, 19, 11); break;
                case TavernRole.Elder:
                    Add("Tuft", new Vector3(0, 1.058f, 0), 1.54f, 14, 25);
                    Add("Braid", new Vector3(0, .687f, .431f), 1, 13, 13);
                    Add("Tassel", new Vector3(0, .393f, .409f), 1.51f, 10, 21);
                    Pair("Brow", .045f, .89f, .365f, .69f, 21, 9); break;
                case TavernRole.Lantern:
                    Add("Stalk", new Vector3(0, .718f, 0), 1.55f, 12, 25);
                    Add("Light", new Vector3(.097f, .948f, 0), 1.78f, 9, 33); break;
                case TavernRole.Cap:
                    Add("Cap", new Vector3(0, .556f, 0), .55f, 18, 8);
                    Rim = parts[0].joint;
                    Pair("Horn", .19f, .654f, 0, .98f, 15, 15); break;
                case TavernRole.Blossom:
                    Pair("Petal.Upper", .073f, .645f, 0, 1.38f, 13, 24);
                    Pair("Petal.Lower", .184f, .51f, 0, 1.12f, 17, 19); break;
                case TavernRole.Strongman: Pair("Horn", .205f, .808f, 0, .83f, 19, 14); break;
                case TavernRole.LiMao: Existing("Hat", .68f, 16, 9); break;
                case TavernRole.DouKui: Existing("Helmet", .38f, 20, 5); break;
                case TavernRole.SanYe: Existing("Plume.Center", 1, 14, 14); break;
            }
            if (role >= TavernRole.Qingci)
            {
                foreach (string side in new[] { "L", "R" })
                {
                    float sign = side == "L" ? -1 : 1;
                    Existing("Horn." + side, .72f, 17, 11, sign);
                    Existing("Helmet/Horn." + side, .64f, 17, 10, sign);
                    Existing("Plume." + side, 1.09f, 15, 17, sign);
                }
                return;
            }
            if (parts.Count == 0) return;
            foreach (var skin in body.GetComponentsInChildren<SkinnedMeshRenderer>(true)) Bind(skin);
        }

        // The source FBXs have two LODs with different vertex counts. Select
        // connected pieces by their rest bounds in metres, never by vertex ID.
        int Piece(Bounds b)
        {
            var lo = b.min;
            var hi = b.max;
            int side = b.center.x < 0 ? 0 : 1;
            return role switch
            {
                TavernRole.Longarm when lo.y > .84f && hi.y > 1 => side,
                TavernRole.Cloud when lo.y > .42f => 0,
                TavernRole.Ink when lo.y > .41f && b.size.x > .32f => 0,
                TavernRole.Sprout when lo.y > .30f => hi.y > .46f ? 0 : 1,
                TavernRole.Stag when lo.y > .71f => side,
                TavernRole.Chef when lo.y > .75f && Abs(b.center.x) > .13f => 3 + side,
                TavernRole.Chef when lo.y > .69f && b.size.x > .25f => 0,
                TavernRole.Chef when lo.y > .52f && hi.y < .69f && lo.z > .17f => 1 + side,
                TavernRole.Unicorn when lo.y > .67f => 0,
                TavernRole.Elder when lo.y > 1 => 0,
                TavernRole.Elder when lo.z > .3f && hi.y < .74f => hi.y < .42f ? 2 : 1,
                TavernRole.Elder when lo.y > .83f && b.size.x > .16f => 3 + side,
                TavernRole.Lantern when lo.y > .68f => lo.y > .82f ? 1 : 0,
                TavernRole.Cap when lo.y > .58f && hi.z < .12f => 1 + side,
                TavernRole.Cap when lo.y > .46f && (b.size.x > .6f || lo.z > .19f) => 0,
                TavernRole.Blossom when lo.y > .445f && hi.z < .13f => (lo.y > .56f ? 0 : 2) + side,
                TavernRole.Strongman when lo.y > .73f && hi.z < .13f => side,
                _ => -1
            };
        }

        void Bind(SkinnedMeshRenderer skin)
        {
            var mesh = skin.sharedMesh;
            var original = skin.bones;
            int face = System.Array.IndexOf(original, head);
            if (face < 0 || !mesh.isReadable) return;
            bool bare = role == TavernRole.Stag || role == TavernRole.Sprout;
            if (!bare && !System.Array.Exists(original, b => b && b.name == "Elbow.L")) return;
            int start = original.Length;
            var bones = new Transform[start + parts.Count];
            original.CopyTo(bones, 0);
            var poses = new Matrix4x4[bones.Length];
            mesh.bindposes.CopyTo(poses, 0);
            var model = body.worldToLocalMatrix * head.localToWorldMatrix * poses[face];
            for (int i = 0; i < parts.Count; i++)
            {
                var bone = parts[i].joint;
                bones[start + i] = bone;
                poses[start + i] = bone.worldToLocalMatrix * head.localToWorldMatrix * poses[face];
            }
            var vertices = mesh.vertices;
            var weights = mesh.boneWeights;
            var triangles = mesh.triangles;
            var ids = new int[vertices.Length];
            var bounds = new Bounds[vertices.Length];
            int Root(int i)
            {
                while (ids[i] != i) i = ids[i] = ids[ids[i]];
                return i;
            }
            for (int i = 0; i < ids.Length; i++)
            {
                ids[i] = i;
                bounds[i] = new Bounds(model.MultiplyPoint3x4(vertices[i]), Vector3.zero);
            }
            for (int i = 0; i < triangles.Length; i += 3)
            {
                int a = Root(triangles[i]);
                ids[Root(triangles[i + 1])] = a;
                ids[Root(triangles[i + 2])] = a;
            }
            for (int i = 0; i < ids.Length; i++) bounds[Root(i)].Encapsulate(bounds[i].center);
            for (int i = 0; i < ids.Length; i++)
            {
                int piece = Piece(bounds[Root(i)]);
                if (piece < 0) continue;
                weights[i] = new BoneWeight { boneIndex0 = start + piece, weight0 = 1 };
            }

            // Visitors with arms already have an instance mesh from TavernSkin.
            if (bare)
            {
                var copy = Object.Instantiate(mesh);
                owned.Add((skin, mesh, original, copy));
                mesh = copy;
            }
            mesh.bindposes = poses;
            mesh.boneWeights = weights;
            skin.bones = bones;
            skin.sharedMesh = mesh;
        }

        internal void Restore()
        {
            if (!posed) return;
            foreach (var part in parts)
                if (part.joint)
                {
                    if (part.authored) part.joint.localRotation = part.sampled;
                    else part.joint.SetLocalPositionAndRotation(part.pivot, Quaternion.identity);
                }
            posed = false;
        }

        internal void Apply(float dt, float contact)
        {
            if (parts.Count == 0 || dt <= 0) return;
            Quaternion rotation = head.rotation;
            var delta = Quaternion.Inverse(rotation) * previous;
            float sign = delta.w < 0 ? -1 : 1;
            var spin = new Vector3(delta.x, delta.y, delta.z) * (sign * 2 * Rad2Deg / dt);
            var speed = (head.position - position) / dt;
            bool reset = !started || speed.sqrMagnitude > 49;
            var change = Quaternion.Inverse(rotation) * (speed - velocity);
            velocity = speed;
            position = head.position;
            previous = rotation;
            started = posed = true;
            if (reset) velocity = spin = change = Vector3.zero;
            int steps = Max(1, CeilToInt(dt * 120));
            foreach (var part in parts)
            {
                var bone = part.joint;
                part.sampled = bone.localRotation;
                float side = part.side;
                bool hanging = role == TavernRole.Elder && (bone == parts[1].joint || bone == parts[2].joint);
                float vertical = hanging ? -1 : 1;
                float grip = bone == Rim || bone.name == "Hat" || bone.name == "Helmet" ? 1 - .83f * contact : 1;
                float gain = part.gain * grip * (part.authored ? 1.12f : 1.45f);
                var target = new Vector3(spin.x, .48f * spin.y, spin.z + side * .21f * spin.x);
                target = Vector3.ClampMagnitude(target * (.087f * gain), part.limit * 1.3f);
                if (reset) part.angle = part.rate = Vector3.zero;
                var kick = new Vector3(-change.z * vertical, 0, change.x * vertical + side * change.y);
                part.rate += Vector3.ClampMagnitude(kick, 1.8f) * (116 * gain);
                for (int i = 0; i < steps; i++)
                    QingciElasticMotion.Spring(ref part.angle, ref part.rate, target, part.frequency, .52f, dt / steps);
                var offset = part.angle;
                // The ink mark slides tangentially across the face. Keep its
                // centre and both eyes fixed against the surface.
                if (role == TavernRole.Ink) offset = new Vector3(0, 0, .7f * offset.z + .34f * offset.y);
                if (role == TavernRole.Elder && hanging) offset.x = Min(0, offset.x);
                bone.localRotation = QingciRetarget.Ornament.Rotation(offset, part.limit) * part.sampled;
            }
            if (role == TavernRole.Cap) Carry(0, 1, 2);
            if (role == TavernRole.Elder) Carry(1, 2);
            if (role == TavernRole.Lantern) Carry(0, 1);
        }

        // Translate the pivot along the parent piece, without adding the
        // parent's full angular displacement twice at the loose end.
        void Carry(int root, int first, int last = -1)
        {
            var parent = parts[root].joint;
            for (int i = first; i <= Max(first, last); i++)
            {
                var child = parts[i].joint;
                child.localPosition = parent.localPosition + parent.localRotation * (parts[i].pivot - parent.localPosition);
            }
        }

        internal void Dispose()
        {
            Restore();
            foreach (var (skin, source, bones, copy) in owned)
            {
                if (skin) { skin.sharedMesh = source; skin.bones = bones; }
                Object.Destroy(copy);
            }
            foreach (var part in parts)
                if (!part.authored && part.joint) Object.Destroy(part.joint.gameObject);
        }
    }
}
