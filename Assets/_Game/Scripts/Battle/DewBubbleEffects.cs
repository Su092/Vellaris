using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace S.Battle
{
    // Contact and expiry effects can finish after the projectile returns to the pool.
    internal sealed class DewBubbleEffects
    {
        readonly Transform root;
        readonly Mesh sphere;
        readonly Material film, ivory, jade;
        internal Material Film => film;
        readonly Stack<Body> spare = new Stack<Body>();
        readonly Stack<Burst> idle = new Stack<Burst>();
        readonly List<Burst> active = new List<Burst>();
        static readonly int Floor = Shader.PropertyToID("_DewFloor");
        static readonly int State = Shader.PropertyToID("_DewState");

        internal DewBubbleEffects(Transform root, Mesh sphere, Shader shader)
        {
            this.root = root;
            this.sphere = sphere;
            film = new Material(shader) { name = "露珠薄膜" };
            ivory = new Material(shader) { name = "碎釉白" };
            jade = new Material(shader) { name = "碎釉青" };
            ivory.SetFloat("_Style", 1);
            jade.SetFloat("_Style", 2);
        }

        static MeshRenderer Surface(string name, Transform parent, Mesh mesh, Material material)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return renderer;
        }

        int shotIndex;

        internal sealed class Body
        {
            internal readonly MeshRenderer Shell;
            readonly float diameter;
            readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
            Vector3 axis, groundNormal;
            float touch, landing, phase, groundStrength, impactStrength;
            internal float elasticity;
            bool grounded;

            // Sample once per impulse, independently of frame rate and gameplay RNG.
            float Variation()
            {
                phase = Mathf.Repeat(phase + .618034f, 1f);
                return phase;
            }

            // Rapid compression, delayed stretch, then a smaller settling motion.
            static float Response(float age, float attack, float recovery)
            {
                if (age < attack)
                {
                    float t = age / attack;
                    return t * (2f - t);
                }
                float u = (age - attack) / recovery;
                return u >= 3f ? 0f : Mathf.Exp(-u * u) * Mathf.Cos(3.4f * u);
            }

            internal Body(DewBubbleEffects fx)
            {
                Shell = Surface("浮泡", fx.root, fx.sphere, fx.film);
                diameter = fx.sphere.bounds.size.x;
                Shell.localBounds = new Bounds(Vector3.zero, Vector3.one * (diameter * 1.49f));
            }

            internal void Begin(Vector3 point, float radius, int seed)
            {
                phase = Mathf.Repeat(seed * .414214f, 1f);
                grounded = false;
                touch = landing = -2f;
                groundNormal = Vector3.up;
                groundStrength = impactStrength = 0f;
                axis = Vector3.forward;
                Shell.transform.SetPositionAndRotation(point, Quaternion.identity);
                Shell.transform.localScale = Vector3.one * (radius * 2f / diameter);
                Pose(point, 0f, Vector4.zero);
                Shell.gameObject.SetActive(true);
            }

            internal void Press(float time, Vector3 direction)
            {
                // One visible impulse even if two colliders are hit in this simulation step.
                if (touch == time) return;
                touch = time;
                impactStrength = Mathf.Clamp01(Variation() + elasticity);
                axis = direction.normalized;
            }

            internal void Pose(Vector3 point, float time, Vector4 contact)
            {
                Shell.transform.position = point;
                bool resting = contact.w > 0f;
                if (resting && !grounded && time - landing > .25f)
                {
                    landing = time;
                    groundStrength = Mathf.Clamp01(Variation() + elasticity);
                }
                grounded = resting;
                if (resting) groundNormal = new Vector3(contact.x, contact.y, contact.z);

                float press = (.75f + .25f * groundStrength) * Response(time - landing,
                    .117f - .052f * groundStrength, .32f + .135f * groundStrength);
                float squash = (.23f + .07f * impactStrength) * Response(time - touch,
                    .049f - .022f * impactStrength, .14f + .067f * impactStrength);
                block.SetVector(State, new Vector4(axis.x, axis.y, axis.z, squash));
                block.SetVector(Floor, new Vector4(groundNormal.x, groundNormal.y, groundNormal.z, press));
                Shell.SetPropertyBlock(block);
            }
        }

        internal Body Acquire(Vector3 point, float radius, int variant)
        {
            var body = spare.Count == 0 ? new Body(this) : spare.Pop();
            body.elasticity = variant * .36f;
            body.Begin(point, radius * (1f + .045f * variant), shotIndex++ & 1023);
            return body;
        }

        internal void Release(Body body)
        {
            body.Shell.gameObject.SetActive(false);
            spare.Push(body);
        }

        sealed class Burst
        {
            internal readonly GameObject Root;
            readonly Transform[] flecks = new Transform[8];
            readonly Vector3[] paths = new Vector3[8];
            readonly float diameter;
            float age;
            bool hit;

            internal Burst(DewBubbleEffects fx)
            {
                diameter = fx.sphere.bounds.size.x;
                Root = new GameObject("碎釉");
                Root.transform.SetParent(fx.root, false);
                for (int i = 0; i < flecks.Length; i++)
                    flecks[i] = Surface("釉片", Root.transform, fx.sphere, i % 3 == 1 ? fx.jade : fx.ivory).transform;
            }

            internal void Open(Vector3 point, Vector3 normal, float size, bool contact)
            {
                hit = contact;
                age = 0;
                Root.name = hit ? "露珠命中" : "露珠破碎";
                Root.transform.position = point;
                Root.transform.localScale = Vector3.one * size;
                Root.SetActive(true);
                // A short fan off the enemy surface, or rising fragments at expiry.
                var tangent = Vector3.Cross(normal, Mathf.Abs(normal.y) < .95f ? Vector3.up : Vector3.right).normalized;
                var other = Vector3.Cross(tangent, normal);
                for (int i = 0; i < flecks.Length; i++)
                {
                    float a = i * 2.4f + .23f;
                    var side = tangent * Mathf.Cos(a) + other * Mathf.Sin(a);
                    paths[i] = hit
                        ? side * (.64f + .17f * (i % 4)) + normal * (.38f + .12f * (i % 3)) + Vector3.up * .17f
                        : side * (.17f + .067f * (i % 4)) + Vector3.up * (.20f + .095f * (i % 3));
                }
                Step(0);
            }

            internal bool Step(float dt)
            {
                age += dt;
                float t = age / (hit ? .21f : .39f);
                if (t >= 1f) return false;
                float spread = hit ? 1f - (1f - t) * (1f - t) : t;
                for (int i = 0; i < flecks.Length; i++)
                {
                    var piece = flecks[i];
                    var path = paths[i];
                    float gravity = hit ? .26f : .46f;
                    piece.localPosition = path * (.13f + spread) - Vector3.up * (gravity * t * t);
                    piece.localRotation = Quaternion.FromToRotation(Vector3.up, path - Vector3.up * (2 * gravity * t));
                    float width = hit ? .128f + .023f * (i % 3) : .04f + .012f * (i % 3);
                    float stretch = hit ? Mathf.Lerp(2.8f, 1.15f, t) : 1.65f;
                    piece.localScale = new Vector3(1f, stretch, 1f) * (width * (1f - t) / diameter);
                }
                return true;
            }
        }

        void Scatter(Vector3 point, Vector3 normal, float size, bool hit)
        {
            var burst = idle.Count == 0 ? new Burst(this) : idle.Pop();
            burst.Open(point, normal, size, hit);
            active.Add(burst);
        }

        internal void Hit(Vector3 point, Vector3 normal, float radius) =>
            Scatter(point, normal, Mathf.Min(radius, .9f), true);

        internal void Pop(Vector3 point, float radius) =>
            Scatter(point, Vector3.up, radius, false);

        internal void Tick(float dt)
        {
            if (dt <= 0f) return;
            for (int i = active.Count - 1; i >= 0; i--)
            {
                var burst = active[i];
                if (burst.Step(dt)) continue;
                burst.Root.SetActive(false);
                idle.Push(burst);
                active.RemoveAt(i);
            }
        }

        internal void Dispose()
        {
            Object.Destroy(film);
            Object.Destroy(ivory);
            Object.Destroy(jade);
        }
    }
}
