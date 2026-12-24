using UnityEngine;
using UnityEngine.Rendering;

namespace S.Battle
{
    // One dynamic mesh per trail. Puffs stay at their point of contact when
    // the actor turns, and finish fading after the dash stops.
    internal sealed class DashDust
    {
        const int Capacity = 32;
        static readonly int Night = Shader.PropertyToID("_Night");
        struct Puff
        {
            public Vector3 contact, normal, drift;
            public float age, life, radius, lift, opacity, seed;
        }

        readonly MeshCollider ground;
        readonly Renderer surface;
        readonly bool ram;
        readonly System.Random random;
        readonly Material material;
        readonly Mesh mesh;
        readonly MeshRenderer renderer;
        readonly Puff[] puffs = new Puff[Capacity];
        readonly Vector3[] vertices = new Vector3[Capacity * 4];
        readonly Vector3[] normals = new Vector3[Capacity * 4];
        readonly Vector3[] contacts = new Vector3[Capacity * 4];
        readonly Color[] parameters = new Color[Capacity * 4];
        float untilNext;
        int cursor;
        bool alive;

        internal DashDust(Transform actor, MeshCollider ground, bool ram, System.Random random)
        {
            this.ground = ground;
            surface = ground.GetComponent<Renderer>();
            this.ram = ram;
            this.random = random;
            var go = new GameObject(ram ? "Ram dust" : "Roll dust");
            go.transform.SetParent(actor, false);
            material = new Material(Resources.Load<Shader>("SpecialAmmo/Battle_Shader_DashDust"));
            renderer = go.AddComponent<MeshRenderer>();
            renderer.enabled = false;
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            mesh = new Mesh { name = go.name };
            mesh.MarkDynamic();
            var uv = new Vector2[vertices.Length];
            var indices = new int[Capacity * 6];
            for (int i = 0; i < Capacity; i++)
            {
                int v = i * 4, t = i * 6;
                uv[v] = new Vector2(-1, -1);
                uv[v + 1] = new Vector2(-1, 1);
                uv[v + 2] = new Vector2(1, 1);
                uv[v + 3] = new Vector2(1, -1);
                indices[t] = v; indices[t + 1] = v + 1; indices[t + 2] = v + 2;
                indices[t + 3] = v; indices[t + 4] = v + 2; indices[t + 5] = v + 3;
            }
            mesh.vertices = vertices;
            mesh.uv = uv;
            mesh.triangles = indices;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
        }

        float Range(float a, float b) => Mathf.Lerp(a, b, (float)random.NextDouble());

        void Emit(Vector3 feet, Vector3 forward)
        {
            var at = feet - forward * (ram ? .59f : .24f);
            if (!ground.Raycast(new Ray(at + Vector3.up * .46f, Vector3.down), out var hit, .75f)) return;
            Vector3 right = Vector3.Cross(hit.normal, forward).normalized;
            float size = ram ? 1f : .72f;
            for (int i = -1; i <= 1; ++i)
            {
                float side = (i + Range(-.32f, .32f)) * size;
                puffs[cursor] = new Puff
                {
                    contact = hit.point + right * (.15f * side),
                    normal = hit.normal,
                    drift = right * (side * Range(.16f, .34f)) - forward * Range(.07f, .33f),
                    life = Range(.38f, .54f) * (ram ? 1f : .78f),
                    radius = Range(.18f, .29f) * size * (i == 0 ? 1.15f : .88f),
                    lift = Range(.16f, .34f) * size,
                    opacity = Range(.76f, 1f) * (ram ? .60f : .29f),
                    seed = Range(0, 1)
                };
                cursor = (cursor + 1) % Capacity;
            }
        }

        internal void Tick(Vector3 feet, Vector3 velocity, bool active, float dt)
        {
            if (!active && !alive) return;
            velocity.y = 0;
            float speed = velocity.magnitude;
            if (active && speed > .45f && ground)
            {
                var dir = velocity / speed;
                float step = Mathf.Min(speed * dt, .85f);
                untilNext -= step;
                while (untilNext <= 0f)
                {
                    Emit(feet + dir * untilNext, dir);
                    untilNext += Range(.29f, .40f);
                }
            }
            else untilNext = 0;

            int count = 0;
            var toLocal = renderer.transform.worldToLocalMatrix;
            for (int i = 0; i < Capacity; ++i)
            {
                ref var puff = ref puffs[(cursor + i) % Capacity];
                if (puff.age >= puff.life) continue;
                float t = puff.age / puff.life;
                puff.age += dt;
                float travel = t * (2f - t);
                var centre = puff.contact + puff.drift * travel + puff.normal * (.048f + puff.lift * t);
                var local = toLocal.MultiplyPoint3x4(centre);
                float alpha = puff.opacity * Mathf.SmoothStep(0f, 1f, t * 8f) * (1f - Mathf.SmoothStep(0, 1, t));
                var settings = new Color(puff.radius * (.42f + .91f * travel), puff.seed, t, alpha);
                for (int j = 0; j < 4; ++j)
                {
                    vertices[count] = local;
                    normals[count] = puff.normal;
                    contacts[count] = puff.contact;
                    parameters[count++] = settings;
                }
            }
            renderer.enabled = alive = count > 0;
            if (count == 0) return;
            var terrain = surface ? surface.sharedMaterial : null;
            material.SetFloat(Night, terrain && terrain.HasProperty(Night) ? terrain.GetFloat(Night) : 0f);
            System.Array.Clear(parameters, count, parameters.Length - count);
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.SetUVs(1, contacts);
            mesh.colors = parameters;
            mesh.SetSubMesh(0, new SubMeshDescriptor(0, count / 4 * 6), MeshUpdateFlags.DontRecalculateBounds);
            var bounds = new Bounds(vertices[0], Vector3.zero);
            for (int i = 4; i < count; i += 4) bounds.Encapsulate(vertices[i]);
            bounds.Expand(1.4f);
            mesh.bounds = bounds;
        }

        internal void Dispose()
        {
            if (renderer) Object.Destroy(renderer.gameObject);
            if (mesh) Object.Destroy(mesh);
            if (material) Object.Destroy(material);
        }
    }
}
