using System;
using System.IO;
using UnityEngine;

namespace S.Battle
{
    // QCM3 stores the imported FBX topology, UVs, sparse vertex offsets and short
    // independent curves. All live state belongs to the equipped instance.
    internal sealed class QingciWeaponMotion : IDisposable
    {
        sealed class Shape
        {
            readonly int[] indices;
            readonly Vector3[] offsets;

            public Shape(BinaryReader input)
            {
                int count = input.ReadInt32();
                float scale = input.ReadSingle();
                indices = new int[count];
                offsets = new Vector3[count];
                for (int j = 0; j < count; j++)
                {
                    indices[j] = input.ReadUInt16();
                    offsets[j] = new Vector3(input.ReadInt16(), input.ReadInt16(), input.ReadInt16()) * scale;
                }
            }

            public void Add(Vector3[] points, float weight)
            {
                if (Mathf.Abs(weight) < 1e-7f) return;
                for (int i = 0; i < indices.Length; i++)
                    points[indices[i]] += offsets[i] * weight;
            }
        }

        readonly struct Curve
        {
            readonly int last;
            readonly float[] keys;
            public Curve(BinaryReader input, int stride)
            {
                last = input.ReadInt32() - 1;
                keys = new float[(last + 1) * stride];
                for (int i = 0; i < keys.Length; i++) keys[i] = input.ReadSingle();
            }
            public void Mix(float[] output, float progress, float strength)
            {
                if (strength == 0) return;
                float frame = Mathf.Clamp01(progress) * last;
                int i = Mathf.Min(last - 1, (int)frame);
                float t = frame - i;
                int a = i * output.Length, b = a + output.Length;
                for (int j = 0; j < output.Length; j++)
                    output[j] += Mathf.LerpUnclamped(keys[a + j], keys[b + j], t) * strength;
            }
        }

        readonly BattleHeldWeapon owner;
        readonly WeaponFlex flex;
        readonly MeshFilter filter;
        readonly Mesh source, mesh;
        readonly Vector3[] rest, points, vertices;
        readonly int[] map, rotor;
        readonly Shape[] shapes;
        readonly float[] mix;
        readonly Curve idle, shot, rapid, reload, beam, unload;
        readonly int channels;
        readonly Curve[] charge = new Curve[4];
        readonly int id;
        readonly Transform pivot, muzzle;
        readonly Vector3 authoredMuzzle;
        readonly float pitchLimit;

        internal QingciWeaponMotion(BattleHeldWeapon owner, TextAsset data)
        {
            this.owner = owner;
            pivot = owner.Motion;
            muzzle = owner.Muzzle;
            authoredMuzzle = muzzle.localPosition;
            filter = pivot.GetComponentInChildren<MeshFilter>(true);
            source = filter.sharedMesh;
            using var input = new BinaryReader(new MemoryStream(data.bytes, false));
            if (input.ReadUInt32() != 0x334D4351) throw new InvalidDataException(data.name);
            id = input.ReadInt32();
            pitchLimit = id switch { 2 => 4.5f, 3 => 6.5f, 4 => 7, 5 => 8, 6 or 9 => 5, 7 => 3.5f, 8 => 3, 10 => 4, 12 => 22, _ => 6 };
            int count = input.ReadInt32(), corners = input.ReadInt32(), indexCount = input.ReadInt32();
            int blades = input.ReadInt32(), rank = input.ReadInt32();
            rest = new Vector3[count]; points = new Vector3[count];
            map = new int[corners]; vertices = new Vector3[corners];
            for (int i = 0; i < count; i++)
                rest[i] = new Vector3(input.ReadSingle(), input.ReadSingle(), input.ReadSingle());
            for (int i = 0; i < corners; i++) map[i] = input.ReadUInt16();
            var uv = new Vector2[corners];
            for (int i = 0; i < corners; i++) uv[i] = new Vector2(input.ReadSingle(), input.ReadSingle());
            var triangles = new int[indexCount];
            for (int i = 0; i < triangles.Length; i++) triangles[i] = input.ReadUInt16();
            rotor = new int[blades];
            for (int i = 0; i < blades; i++) rotor[i] = input.ReadUInt16();
            shapes = new Shape[rank];
            for (int i = 0; i < rank; i++) shapes[i] = new Shape(input);
            // Conch V4 also carries wrist roll and angular velocity about its moving nozzle.
            channels = id == 12 ? 7 : 5;
            mix = new float[rank + channels];
            idle = new Curve(input, mix.Length);
            shot = new Curve(input, mix.Length);
            rapid = new Curve(input, mix.Length);
            reload = new Curve(input, mix.Length);
            for (int i = 0; i < charge.Length; i++) charge[i] = new Curve(input, mix.Length);
            beam = new Curve(input, mix.Length);
            if (id == 12)
            {
                unload = new Curve(input, mix.Length);
                angle = 15.47f;
            }
            if (input.BaseStream.Position != input.BaseStream.Length)
                throw new InvalidDataException(data.name);
            mesh = new Mesh { name = source.name + " (Qingci motion)", hideFlags = HideFlags.DontSave };
            mesh.MarkDynamic();
            mesh.vertices = vertices;
            mesh.uv = uv;
            if (source.subMeshCount == 1) mesh.triangles = triangles;
            else
            {
                mesh.subMeshCount = source.subMeshCount;
                int offset = 0;
                for (int i = 0; i < source.subMeshCount; i++)
                {
                    int length = (int)source.GetIndexCount(i);
                    mesh.SetTriangles(triangles, offset, length, i, false);
                    offset += length;
                }
                if (offset != triangles.Length) throw new InvalidDataException(data.name);
            }
            mesh.bounds = new Bounds(source.bounds.center, source.bounds.size + Vector3.one * .45f);
            flex = new WeaponFlex(id, rest, authoredMuzzle);
            filter.sharedMesh = mesh;
            Apply(authoredMuzzle);
        }

        struct Impact { public float age, strength; public bool train; }
        readonly Impact[] hits = new Impact[12];
        int active;
        float clock, lastShot = 10, chargeLevel, chargeAge, release, channelTime, tail, reloadT = -1;
        float angle, speed = 72, boost;
        bool charging, sustained;

        internal void ResetFlex() => flex.Reset();

        internal void Fire(bool hold, bool automatic)
        {
            if (hold && sustained) return; // focus damage ticks are not additional recoil events
            sustained = hold;
            channelTime = tail = 0;
            reloadT = -1;
            bool train = automatic || lastShot < .22f;
            float power = hold ? .72f : (1f + .18f * chargeLevel);
            if (lastShot < .11f) power *= .72f;
            if (active < hits.Length)
                hits[active++] = new Impact { strength = power, train = train && !hold };
            lastShot = 0;
            charging = false;
            release = 12f;
            if (id == 5) { speed = Mathf.Max(0, speed); boost = Mathf.Min(420, boost + 245); }
            Apply(authoredMuzzle);
        }

        internal void Tick(float dt, float reloadProgress, bool chargeActive, float progress, bool channel)
        {
            dt = Mathf.Max(0, dt);
            clock = Mathf.Repeat(clock + dt, id == 12 ? 16 : 5);
            lastShot += dt;
            for (int i = active - 1; i >= 0; i--)
            {
                hits[i].age += dt;
                if (hits[i].age >= (id == 12 ? .5f : .4f)) hits[i] = hits[--active];
            }
            reloadT = reloadProgress;
            if (chargeActive)
            {
                chargeAge = charging ? chargeAge + dt : 0;
                chargeLevel = Mathf.Min(1, chargeAge * 5) * (.15f + .85f * Mathf.Clamp01(progress));
                release = chargeLevel / .30f;
            }
            else
            {
                chargeAge += dt;
                chargeLevel = Mathf.MoveTowards(chargeLevel, 0, release * dt);
            }
            charging = chargeActive;
            if (channel)
            {
                channelTime = sustained ? channelTime + dt : 0;
                sustained = true;
                tail = 0;
            }
            else
            {
                if (sustained) tail = Mathf.Min(1, channelTime * 10);
                sustained = false;
                tail = Mathf.MoveTowards(tail, 0, dt / .4f);
            }
            if (id == 5)
            {
                float target = 72 + boost;
                if (channel) target = 360;
                else if (charging) target = -8.4f - 414 * Mathf.Pow(1 - Mathf.Clamp01(progress), 1.35f);
                else if (reloadT >= 0)
                    target *= 1 - .975f * Mathf.SmoothStep(0, 1, Mathf.Min((reloadT - .28f) * 5, (.8f - reloadT) * 5));
                speed = Mathf.MoveTowards(speed, target, dt * (charging || channel || lastShot < .1f ? 5400 : 870));
                angle = Mathf.Repeat(angle + speed * dt, 360);
                boost = Mathf.MoveTowards(boost, 0, 520 * dt);
            }
            Apply(authoredMuzzle, dt);
        }

        void Apply(Vector3 origin, float dt = 0)
        {
            Array.Clear(mix, 0, mix.Length);
            float force = sustained ? Mathf.SmoothStep(0, 1, channelTime * 10) : Mathf.SmoothStep(0, 1, tail);
            // Mix in and out of the current idle phase, including a quick reload.
            float loading = reloadT < 0 ? 0 : Mathf.SmoothStep(0, 1, Mathf.Min(reloadT, id == 9 ? 1 : 1 - reloadT) * 16);
            if (reloadT >= 0) reload.Mix(mix, reloadT, loading);
            float remaining = 1 - loading;
            idle.Mix(mix, clock / (id == 12 ? 16 : 5), remaining * (1 - chargeLevel) * (1 - force));
            if (chargeLevel > 0)
            {
                float stage = chargeLevel * 4;
                float phase = Mathf.Repeat(chargeAge * 2, 1);
                for (int i = 0; i < charge.Length; i++)
                    charge[i].Mix(mix, phase, remaining * (1 - force) * Mathf.Max(0, 1 - Mathf.Abs(stage - i - 1)));
            }
            beam.Mix(mix, Mathf.Repeat(channelTime / (id == 12 ? 3 : .5f), 1), remaining * force);
            if (id == 12 && tail > 0) unload.Mix(mix, 1 - tail, remaining);
            float weight = 0;
            for (int i = 0; i < active; i++)
                weight += hits[i].strength * Mathf.Clamp01(1 - hits[i].age * 7);
            float limit = 1 / Mathf.Max(1, weight / 1.18f);
            for (int i = 0; i < active; i++)
            {
                var h = hits[i];
                // The automatic curves for 01–11 already contain sustained pressure.
                // Transfer that part to the next shot instead of stacking a second hold.
                float power = limit * h.strength;
                if (h.train && id != 12 && h.age > lastShot + .001f)
                    power *= 1 - Mathf.SmoothStep(0, 1, lastShot * 20) * Mathf.SmoothStep(0, 1, (h.age - .075f) * 9);
                float progress = h.age * (h.train ? 60f / 19 : id == 12 ? 2f : 2.5f);
                (h.train ? rapid : shot).Mix(mix, progress, power);
            }
            Array.Copy(rest, points, rest.Length);
            for (int j = 0; j < shapes.Length; j++) shapes[j].Add(points, mix[channels + j]);
            if (rotor.Length > 0)
            {
                var hub = new Vector3(0, .142f, 0);
                if (id == 12)
                {
                    // Local +Z is the barrel axis. Its vertical position follows the shell.
                    hub = new Vector3(.00026f, .0834f + mix[3], 0);
                    angle = Mathf.Repeat(angle + Mathf.Clamp(mix[6], 0, 455) * dt, 360);
                }
                var spin = Quaternion.AngleAxis(angle, Vector3.forward);
                foreach (int j in rotor) points[j] = hub + spin * (points[j] - hub);
            }
            pivot.localRotation = Quaternion.Euler(-Mathf.Min(mix[0], pitchLimit), -mix[1], id == 12 ? mix[5] : 0);
            owner.AlignGrip();
            var port = origin + new Vector3(mix[2], mix[3], mix[4]);
            flex.Apply(pivot, dt, points, ref port);
            muzzle.localPosition = port;
            for (int i = 0; i < vertices.Length; i++) vertices[i] = points[map[i]];
            mesh.SetVertices(vertices, 0, vertices.Length, UnityEngine.Rendering.MeshUpdateFlags.DontRecalculateBounds);
            mesh.RecalculateNormals();
        }

#if UNITY_EDITOR
        internal void Preview(int clip, float t, Vector3 origin)
        {
            flex.Reset();
            active = 0;
            sustained = clip == 4;
            tail = 0;
            clock = clip == 0 ? 0 : t * 5;
            reloadT = clip == 2 ? t : -1;
            chargeLevel = clip == 3 ? t : 0;
            channelTime = chargeAge = t * 2;
            angle = clip == 0 ? 0 : clip == 3 ? -360 * (2 * t - t * t) : t * 360;
            if (id == 12)
            {
                if (clip == 4) channelTime = t * 3.5f;
                clock = clip == 1 ? 2 + t * .5f : clip == 2 ? 13.05f + t * 1.5f : clock;
                angle = clip switch
                {
                    1 => 291 + 67*t + 27*Mathf.SmoothStep(0, 1, t),
                    2 => 108 + 39*Mathf.SmoothStep(0, 1, t*3) + 66*Mathf.SmoothStep(0, 1, (t-.6f)*2.5f),
                    3 => 237 + 50*t + 16*Mathf.SmoothStep(0, 1, 4*t),
                    4 => 302 + 1060*t,
                    _ => 15.47f
                };
            }
            if (clip == 1) hits[active++] = new Impact { age = t * (id == 12 ? .5f : .4f), strength = 1 };
            Apply(origin);
            if (clip == 0) { pivot.localRotation = Quaternion.identity; muzzle.localPosition = origin; }
        }
#endif
        public void Dispose()
        {
            if (filter && filter.sharedMesh == mesh) filter.sharedMesh = source;
            if (Application.isPlaying) UnityEngine.Object.Destroy(mesh);
            else UnityEngine.Object.DestroyImmediate(mesh);
        }
    }
}
