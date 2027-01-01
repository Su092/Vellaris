using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace S.Battle
{
    // One world-space draw for all core accents. Sources submit value snapshots only.
    // No renderer lookups, particle spawns, physics queries or random calls in the drawing path.
    internal sealed partial class CoreBrush
    {
        enum Shape { Well, Pole, Fish, Drop, TwinContact, GravityShot, Bubble, MeteorFront, Burst, Firework }
        struct Pose
        {
            internal Shape shape;
            internal Vector3 p, axis;
            internal float radius, age, value, phase;
            internal bool positive;
        }

        const int MaxVertices = 16384, MaxPoses = 256;
        readonly List<Pose> pending = new List<Pose>(MaxPoses);
        readonly List<Vector3> vertices = new List<Vector3>(MaxVertices);
        readonly List<Color32> colors = new List<Color32>(MaxVertices);
        readonly List<int> triangles = new List<int>(MaxVertices * 3);
        readonly Material paint;
        readonly Mesh mesh;
        readonly MeshRenderer surface;
        Vector3 right, up, near;
        int frame = -1, steps;
        static readonly Color paper = Tint(0xfff2d9), mint = Tint(0x8de1cf), ink = Tint(0x432343),
            red = Tint(0xe56575), plum = Tint(0x563348), aqua = Tint(0x72d4bf), cream = Tint(0xffebc9),
            lemon = Tint(0xffda87);

        static Color Tint(int rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
        static Color Fade(Color c, float a) { c.a *= Clamp01(a); return c; }
        Vector3 Polar(float a) => right * Cos(a) + up * Sin(a);
        static Vector3 Flat(float a) => new Vector3(Cos(a), 0, Sin(a));

        internal CoreBrush(Shader shader)
        {
            if (!shader || !shader.isSupported) return;
            paint = new Material(shader) { name = "弹芯笔触" };
            mesh = new Mesh { name = "弹芯笔触" };
            mesh.MarkDynamic();
            var go = new GameObject("弹芯笔触", typeof(MeshFilter), typeof(MeshRenderer));
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            surface = go.GetComponent<MeshRenderer>();
            surface.sharedMaterial = paint;
            surface.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            surface.receiveShadows = false;
            surface.enabled = false;
        }

        internal void Dispose()
        {
            if (surface) Object.Destroy(surface.gameObject);
            if (paint) Object.Destroy(paint);
            if (mesh) Object.Destroy(mesh);
        }

        void Add(Pose pose)
        {
            int current = Time.frameCount;
            if (frame != current) { pending.Clear(); frame = current; }
            if (pending.Count < MaxPoses) pending.Add(pose);
        }

        internal void Render(Camera camera)
        {
            if (!surface || !camera) return;
            if (frame != Time.frameCount || pending.Count == 0) { surface.enabled = false; return; }
            var eye = camera.transform;
            right = eye.right;
            up = eye.up;
            near = -eye.forward;
            vertices.Clear();
            colors.Clear();
            triangles.Clear();
            for (int i = 0; i < pending.Count; i++)
            {
                var s = pending[i];
                var delta = s.p - eye.position;
                bool field = s.shape == Shape.Well || s.shape == Shape.Burst || s.shape == Shape.MeteorFront;
                if (Vector3.Dot(delta, near) > (field ? s.value + 1 : 1.5f)) continue;
                if (!field && delta.sqrMagnitude > 900f) continue;
                steps = delta.sqrMagnitude > 196f ? 6 : 12;
                // Skip optional detail first, never touch the primary projectile or gameplay boundary.
                int reserve = s.shape == Shape.Well ? 1850 : s.shape == Shape.GravityShot ? 720 :
                    s.shape == Shape.Firework ? 820 : 480;
                if (vertices.Count + reserve > MaxVertices) continue;
                switch (s.shape)
                {
                    case Shape.Well: DrawWell(s); break;
                    case Shape.Pole: DrawPole(s); break;
                    case Shape.Fish: DrawFish(s); break;
                    case Shape.Drop: DrawDrop(s); break;
                    case Shape.TwinContact: DrawContact(s); break;
                    case Shape.GravityShot: Lens(s.p, s.radius, s.age*4, 0, true); break;
                    case Shape.Bubble: DrawBubble(s); break;
                    case Shape.MeteorFront: DrawFront(s); break;
                    case Shape.Burst: DrawBurst(s); break;
                    case Shape.Firework: DrawFirework(s); break;
                }
            }
            surface.enabled = vertices.Count != 0;
            if (!surface.enabled) return;
            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetTriangles(triangles, 0);
        }

        void Vertex(Vector3 p, Color color)
        {
            vertices.Add(p);
            colors.Add(color);
        }

        void Triangle(int a, int b, int c)
        {
            triangles.Add(a);
            triangles.Add(b);
            triangles.Add(c);
        }

        void Point(Vector3 p, float size, Color color, bool star = false, float angle = 0f)
        {
            if (size < .0002f || color.a < .01f) return;
            int j = vertices.Count;
            Vertex(p, color);
            for (int b = 0; b < 8; b++)
            {
                Vertex(p + Polar(angle + PI * .25f * b) * (size * (star && b % 2 == 1 ? .31f : 1f)), color);
                Triangle(j, j + 1 + b, j + 1 + (b + 1) % 8);
            }
        }

        void Pair(Vector3 p, Vector3 edge, Color color, int i)
        {
            int j = vertices.Count;
            Vertex(p - edge, color);
            Vertex(p + edge, color);
            if (i == 0) return;
            Triangle(j - 2, j - 1, j);
            Triangle(j, j - 1, j + 1);
        }

        void Arc(Vector3 p, float radius, float width, float angle, float span, Color color, float endRadius = -1f)
        {
            if (width < .0001f) return;
            if (endRadius < 0f) endRadius = radius;
            int count = steps + 4;
            for (int i = 0; i <= count; i++)
            {
                float u = (float)i / count;
                var v = Polar(angle + span * u);
                Pair(p + v * Lerp(radius, endRadius, u), v * (width * Sin(PI * u)), color, i);
            }
        }

        // Quadratic brush with a tapered head and spare, thinner tail.
        void Stroke(Vector3 from, Vector3 control, Vector3 to, float width, Color color, float bias = .35f)
        {
            if (width < .0001f || color.a < .01f) return;
            for (int i = 0; i <= steps; i++)
            {
                float u = (float)i / steps;
                var a = Vector3.LerpUnclamped(from, control, u);
                var b = Vector3.LerpUnclamped(control, to, u);
                var normal = Vector3.Cross(near, b - a).normalized;
                Pair(Vector3.LerpUnclamped(a, b, u), normal * (width * Sin(PI * u) * (1 + bias * (2*u - 1))), color, i);
            }
        }
    }
}
