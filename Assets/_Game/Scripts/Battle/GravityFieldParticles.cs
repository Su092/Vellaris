using UnityEngine;
using UnityEngine.Rendering;

namespace S.Battle
{
    // Both the incoming sparks and the well use the existing pooled brush renderer.
    internal sealed class GravityFieldParticles
    {
        internal const float CollapseTime = .28f;
        // The largest variant on the unit sphere peaks below 0.43 m radius at
        // normal scale, including opening overshoot and breathing.
        internal static float CoreRadius(float areaScale) => .45f * areaScale;
        const int HitLimit = 12, FlightCount = 4;
        const int Capacity = 24 + 6 * 6 + HitLimit * 2;
        const float Tau = 2f * Mathf.PI;
        readonly ParticleSystem system;
        readonly ParticleSystem.Particle[] dabs;
        readonly Vector3[] hits;
        float radius, detailRadius, lastPulse, seed;
        internal int Variant { private get; set; }
        int count, hitCount;
        Vector3 view;
        static readonly int RimState = Shader.PropertyToID("_RimState");
        static readonly int CollapsePhase = Shader.PropertyToID("_CollapsePhase");
        const int MaxGrid = 25;
        int grid;
        S.World.GrassForces gusts;
        CoreBrush brush;
        MeshRenderer rim, distortion;
        Mesh terrainRim;
        Vector3[] profile, fitted;
        float[] heights;
        float fittedRadius;
        bool grounded;
        MaterialPropertyBlock rimProperties;
        static readonly Color32 Jade = new Color32(119, 210, 201, 225);
        static readonly Color32 Pearl = new Color32(250, 250, 234, 248);

        internal GravityFieldParticles(Transform parent, Vector3 point, float radius, Material brush, Mesh stroke,
            bool flight = false)
        {
            dabs = new ParticleSystem.Particle[flight ? FlightCount : Capacity];
            if (!flight) hits = new Vector3[HitLimit];
            var obj = new GameObject(flight ? "引力弹碎光" : "引力场粒子");
            obj.transform.SetParent(parent, false);
            system = obj.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = system.main;
            if (flight) main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.playOnAwake = false;
            main.maxParticles = dabs.Length;
            main.startSize3D = true;
            main.startRotation3D = true;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            var emission = system.emission;
            emission.enabled = false;
            var renderer = obj.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Mesh;
            renderer.mesh = stroke;
            renderer.alignment = ParticleSystemRenderSpace.Local;
            renderer.sharedMaterial = brush;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            if (flight) obj.transform.localPosition = Vector3.zero;
            else Rebind(parent, point, radius);
        }

        internal void Rebind(Transform parent, Vector3 point, float newRadius)
        {
            radius = newRadius;
            lastPulse = 0f;
            hitCount = 0;
            seed = Mathf.Repeat(point.x * .71f + point.z * .47f + Time.time * .61f, Tau);
            count = 0;
            var go = system.gameObject;
            if (go.transform.parent != parent) go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(point, Quaternion.identity);
            go.SetActive(true);
            system.Clear();
            system.Play();
            system.Pause();
        }

        internal void Deactivate()
        {
            if (!system) return;
            count = 0;
            if (distortion) distortion.enabled = false;
            system.Clear();
            system.gameObject.SetActive(false);
        }

        internal bool IsAlive => system != null;

        internal void Fly(float age)
        {
            if (age == 0f)
            {
                system.gameObject.SetActive(true);
                system.Clear();
                system.Play();
                system.Pause();
            }
            count = 0;
            for (int i = 0; i < FlightCount; i++)
            {
                float t = Mathf.Repeat(age * 6f + i * .25f, 1f);
                float angle = i * 2.4f + t * .85f;
                var radial = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f);
                var pos = radial * (1.09f - .69f * t * t) - Vector3.forward * (1.75f * (1f - t));
                var q = Quaternion.LookRotation(Vector3.Cross(-radial, Vector3.back), Vector3.back);
                Dab(pos, q, .42f, .145f, i % 2 == 0 ? Jade : Pearl, Mathf.Sin(t * Mathf.PI));
            }
            system.SetParticles(dabs, count);
        }

        // Unit radius, bevelled towards the outside. The lower lip remains visible edge-on.
        internal static Mesh CreateRimMesh()
        {
            const int segments = 96;
            // Radius, height and distance along the section for the double glaze line.
            var section = new[]
            {
                new Vector3(.735f, .021f, 0f), new Vector3(.875f, .072f, .32f),
                new Vector3(.953f, .099f, .58f), new Vector3(.979f, .112f, .70f),
                new Vector3(1f, .083f, .84f), new Vector3(.995f, .043f, 1f)
            };
            int stride = section.Length;
            var vertices = new Vector3[(segments + 1) * stride];
            var uv = new Vector2[vertices.Length];
            var indices = new int[segments * (stride - 1) * 6];
            int next = 0;
            for (int i = 0; i <= segments; i++)
            {
                float u = (float)i / segments;
                var radial = Radial(i == segments ? 0f : u * Tau);
                for (int j = 0; j < stride; j++)
                {
                    int k = i * stride + j;
                    vertices[k] = radial * section[j].x + Vector3.up * section[j].y;
                    uv[k] = new Vector2(u, section[j].z);
                    if (i == segments || j == stride - 1) continue;
                    indices[next++] = k;
                    indices[next++] = k + stride;
                    indices[next++] = k + 1;
                    indices[next++] = k + 1;
                    indices[next++] = k + stride;
                    indices[next++] = k + stride + 1;
                }
            }
            var mesh = new Mesh { name = "引力场边缘", vertices = vertices, uv = uv, triangles = indices };
            mesh.MarkDynamic();
            return mesh;
        }

        void CreateSurfaces(SpecialAmmoPresentation art)
        {
            var edge = new GameObject("引力场边缘", typeof(MeshFilter), typeof(MeshRenderer));
            edge.transform.SetParent(system.transform, false);
            terrainRim = art.NewGravityRim();
            profile = terrainRim.vertices;
            fitted = new Vector3[profile.Length];
            heights = new float[MaxGrid * MaxGrid];
            edge.GetComponent<MeshFilter>().sharedMesh = terrainRim;
            rim = edge.GetComponent<MeshRenderer>();
            rim.sharedMaterial = art.GravityRim;
            rim.receiveShadows = false;
            rim.shadowCastingMode = ShadowCastingMode.Off;
            rimProperties = new MaterialPropertyBlock();

            var lens = new GameObject("引力坍缩扭曲", typeof(MeshFilter), typeof(MeshRenderer));
            lens.transform.SetParent(system.transform, false);
            lens.GetComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            distortion = lens.GetComponent<MeshRenderer>();
            distortion.sharedMaterial = art.GravityCollapse;
            distortion.receiveShadows = false;
            distortion.shadowCastingMode = ShadowCastingMode.Off;
            distortion.enabled = false;
        }

        // Cache the static terrain once per impact. Neither the pulse nor the collapse performs raycasts.
        internal void BindSurface(SpecialAmmoPresentation art, MeshCollider ground, bool found, float areaScale)
        {
            brush = art.Brush;
            gusts = art.Gusts;
            grounded = found;
            if (!grounded)
            {
                system.gameObject.SetActive(false);
                return;
            }
            if (!rim) CreateSurfaces(art);
            distortion.enabled = false;
            fittedRadius = -1f;
            var origin = system.transform.position;
            var bounds = ground.bounds;
            // Level changes the footprint. Keep the original art scale for the core, lens and stroke widths.
            detailRadius = 3.2f * areaScale;
            grid = 2 * Mathf.Clamp(Mathf.CeilToInt(radius * 1.5f), 6, (MaxGrid - 1) / 2) + 1;
            for (int i = 0; i < grid * grid; i++)
            {
                float x = (2f * (i % grid) / (grid - 1) - 1f) * radius;
                float z = (2f * (i / grid) / (grid - 1) - 1f) * radius;
                var above = new Vector3(origin.x + x, bounds.max.y + 1f, origin.z + z);
                heights[i] = ground.Raycast(new Ray(above, Vector3.down), out var hit, bounds.size.y + 2f)
                    ? hit.point.y - origin.y : 0f;
            }
        }

        float Height(Vector3 p)
        {
            float inv = .5f * (grid - 1) / radius;
            float u = Mathf.Clamp(p.x * inv + (grid - 1) * .5f, 0f, grid - 1);
            float v = Mathf.Clamp(p.z * inv + (grid - 1) * .5f, 0f, grid - 1);
            int x = Mathf.Min((int)u, grid - 2), z = Mathf.Min((int)v, grid - 2);
            int k = z * grid + x;
            return Mathf.Lerp(Mathf.Lerp(heights[k], heights[k + 1], u - x),
                Mathf.Lerp(heights[k + grid], heights[k + grid + 1], u - x), v - z);
        }

        void FitRim(float extent)
        {
            if (extent == fittedRadius) return;
            fittedRadius = extent;
            rim.enabled = extent > .001f;
            if (!rim.enabled) return;
            rim.transform.localScale = Vector3.one * extent;
            for (int i = 0; i < profile.Length; i++)
            {
                Vector3 p = profile[i];
                // Ground the foot of the bevel even as the ring changes radius.
                p.y = Mathf.Max(0f, p.y - .041f) + (Height(p * extent) + .015f) / extent;
                fitted[i] = p;
            }
            terrainRim.SetVertices(fitted);
            terrainRim.RecalculateBounds();
        }

        internal void Pulse(float age)
        {
            lastPulse = age;
            hitCount = 0;
        }

        internal void Hit(Vector3 point)
        {
            if (hitCount < HitLimit) hits[hitCount++] = point - system.transform.position;
        }

        static Vector3 Radial(float a) => new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));

        internal void Draw(Transform orb, Transform camera, float age, float tail)
        {
            if (!grounded) { orb.gameObject.SetActive(false); return; }
            count = 0;
            bool first = lastPulse == 0f;
            float since = age - lastPulse + tail;
            float end = Mathf.Clamp01(tail / CollapseTime);
            float collapse = Mathf.SmoothStep(0f, 1f, end);
            float size = (.196f + .016f * Variant) * detailRadius;
            float scale = 1f + .033f * Mathf.Sin(age * 4.5f);
            if (first)
                scale *= .16f + 1.06f * Mathf.SmoothStep(0, 1, age / .175f)
                              - .22f * Mathf.SmoothStep(0, 1, (age - .175f) / .15f);
            else
                scale *= 1f - .19f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(since / .22f));
            scale *= 1f - Mathf.SmoothStep(0f, 1f, (end - .22f) / .78f);
            var center = Vector3.up * (size * scale * .445f);
            orb.position = system.transform.position + center;
            orb.localScale = Vector3.one * (size * scale);
            view = ((camera.position - orb.position).normalized + Vector3.up * .8f).normalized;
            float fade = 1f - collapse;
            float opening = Mathf.SmoothStep(0f, 1f, age / .22f);
            float spread = Mathf.Lerp(.08f * detailRadius / radius, 1f, opening);

            FitRim(radius * spread * fade);
            gusts?.Hold(this, system.transform.position, radius * spread * fade,
                -(.59f + .29f * Mathf.Exp(-since * 9f)) * fade);
            brush.Gravity(orb.position, system.transform.position, size * scale, radius * spread * fade, age + tail, since, end);
            float flash = 1f - Mathf.SmoothStep(0f, 1f, since / .24f);
            rimProperties.SetVector(RimState, new Vector4(age * .65f + seed, flash, fade, 0f));
            rim.SetPropertyBlock(rimProperties);
            // A named screen grab is requested only by visible lenses in the final 0.23 s.
            distortion.enabled = end > .15f && end < 1f;
            if (distortion.enabled)
            {
                distortion.transform.localPosition = Vector3.up * (.065f * detailRadius);
                distortion.transform.localScale = Vector3.one * (.96f * detailRadius);
                rimProperties.SetFloat(CollapsePhase, (end - .15f) / .85f);
                distortion.SetPropertyBlock(rimProperties);
            }

            // Stagger four streams. Angular speed and inward travel increase towards the mouth.
            for (int arm = 0; arm < 4; arm++)
            {
                float k = arm * (Tau / 4f) + seed;
                float spin = 1.68f + .42f * Variant + .30f * Mathf.Cos(k * 3f);
                float phase = age * (.67f + .085f * Mathf.Sin(k)) + arm * .37f;
                for (int i = 0; i < 6; i++)
                {
                    float t = Mathf.Repeat(phase + (i + .21f * Mathf.Sin(4f * i + k)) / 6f, 1f);
                    float reach = (.93f - .46f * t - .39f * t * t) * radius * spread;
                    float a = k + t * (.84f + spin * t) + age * (.45f + .11f * Variant) + .7f * collapse;
                    var radial = Radial(a);
                    float lift = .035f + (.13f + .09f * Mathf.Cos(k + i)) * Mathf.Sin(t * Mathf.PI);
                    var pos = radial * reach + Vector3.up * (lift * detailRadius + center.y * t);
                    var tangent = Vector3.Cross(radial, Vector3.up) * ((.84f + 2f * spin * t) * reach)
                                - radial * ((.46f + .78f * t + collapse) * radius) + Vector3.up * (center.y - pos.y);
                    pos = Vector3.Lerp(pos, center, collapse);
                    pos.y += Height(pos);
                    Streak(pos, tangent, (.062f + .16f * t) * fade * spread, .026f,
                        (arm + i) % 3 == 0 ? Pearl : Jade, opening * fade * Mathf.Sin(Mathf.PI * t));
                }
            }

            float wave = since / (first ? .34f : .25f);
            if (wave < 1f)
            {
                float radius01 = Mathf.Lerp(first ? .98f : .86f, .085f, wave * wave);
                for (int i = 0; i < 6; i++)
                {
                    float a = seed + i * Tau / 6f + .39f * wave + lastPulse;
                    float height = Mathf.Lerp(.035f * detailRadius, center.y, wave);
                    Arc(a, radius01 * spread, height * spread, .135f, first ? .037f : .027f, 6,
                        (first ? 1f : .78f) * (1f - wave * wave), i);
                }
            }

            float travel = since / .25f;
            if (travel < 1f)
            {
                for (int i = 0; i < hitCount; i++)
                for (int j = -1; j <= 1; j += 2)
                {
                    var start = hits[i] + Radial(seed + i) * (j * .08f * detailRadius);
                    var pos = Vector3.Lerp(start, center, travel * travel);
                    pos.y += .11f * detailRadius * Mathf.Sin(Mathf.PI * travel);
                    Streak(pos, center - pos, .095f, .035f, j < 0 ? Pearl : Jade, 1f - travel * travel);
                }
            }
            system.SetParticles(dabs, count);
        }

        void Arc(float angle, float reach, float height, float spacing, float width, int steps, float opacity, int index)
        {
            float r = radius * reach;
            for (int j = 0; j < steps; j++)
            {
                float a = angle + spacing * j;
                float tip = Mathf.Sin((j + .5f) * Mathf.PI / steps);
                var q = Quaternion.Euler(32f, -90f - a * Mathf.Rad2Deg, 0f);
                float y = height + .043f * r * Mathf.Sin(3f * a + seed);
                var groundPoint = Radial(a) * r;
                Dab(groundPoint + Vector3.up * (Height(groundPoint) + Mathf.Max(.018f, y)), q, r * spacing * 1.34f, width * detailRadius * tip,
                    index % 3 == 0 ? Pearl : Jade, opacity * (.55f + .45f * tip));
            }
        }

        void Streak(Vector3 point, Vector3 tangent, float length, float width, Color32 ink, float opacity)
        {
            var across = Vector3.Cross(tangent, view);
            if (across.sqrMagnitude < .000001f) return;
            Dab(point, Quaternion.LookRotation(across, Vector3.Cross(across, tangent)), length * detailRadius, width * detailRadius, ink, opacity);
        }

        void Dab(Vector3 point, Quaternion rotation, float length, float width, Color32 ink, float opacity)
        {
            if (opacity < .01f) return;
            ink.a = (byte)(ink.a * Mathf.Clamp01(opacity));
            dabs[count++] = new ParticleSystem.Particle
            {
                position = point, rotation3D = rotation.eulerAngles,
                startSize3D = new Vector3(length, 1f, width),
                startColor = ink, startLifetime = 10f, remainingLifetime = 10f
            };
        }

        internal static Mesh CreateBrushMesh()
        {
            var mesh = new Mesh { name = "引力粒子笔触" };
            mesh.vertices = new[] { new Vector3(-.5f, 0, -.5f), new Vector3(.5f, 0, -.5f),
                new Vector3(.5f, 0, .5f), new Vector3(-.5f, 0, .5f) };
            mesh.uv = new[] { Vector2.zero, Vector2.right, Vector2.one, Vector2.up };
            mesh.colors32 = new[] { (Color32)Color.white, (Color32)Color.white, (Color32)Color.white, (Color32)Color.white };
            mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            mesh.RecalculateNormals();
            return mesh;
        }

        internal void Dispose() { if (system) Object.Destroy(system.gameObject); }
    }
}
