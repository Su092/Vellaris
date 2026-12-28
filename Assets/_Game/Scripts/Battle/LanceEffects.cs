using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace S.Battle
{
    // One pooled line per shot and a separate, short-lived contact flash per collision.
    internal sealed class LanceEffects
    {
        static readonly int TintId = Shader.PropertyToID("_ImpactTint");
        static readonly int FadeId = Shader.PropertyToID("_GameFxFade");
        static readonly int SplashId = Shader.PropertyToID("_SplashEffect");
        static Vector4 Boost(int defeats) => new Vector4(1f + .18f * defeats, 1f + .15f * defeats,
            1f + .09f * defeats, 1f);
        static readonly int Flash = Shader.PropertyToID("_Flash");
        readonly Transform parent;
        readonly Mesh nail, quad;
        readonly Material glaze, stroke, spark;
        readonly Vector3[] rest, normals;
        readonly Vector2[] flex;
        readonly MaterialPropertyBlock flashPose = new MaterialPropertyBlock();
        readonly List<Wake> wakes = new List<Wake>();
        readonly List<Glint> glints = new List<Glint>();

        internal LanceEffects(Transform root, Mesh mesh, Material material, Mesh brush, Material energy, Material contact)
        {
            parent = root;
            nail = mesh;
            glaze = material;
            quad = brush;
            stroke = energy;
            spark = contact;

            // The tip stays fixed. Bend the shaft and fletching in opposite directions.
            rest = nail.vertices;
            normals = nail.normals;
            flex = new Vector2[rest.Length];
            for (int i = 0; i < rest.Length; i++)
            {
                float u = Mathf.Clamp01((nail.bounds.max.z - rest[i].z) / nail.bounds.size.z);
                float angle = Mathf.PI * u;
                flex[i] = new Vector2(u * u - .43f * Mathf.Sin(angle),
                    (.43f * Mathf.PI * Mathf.Cos(angle) - 2f * u) / nail.bounds.size.z);
            }
        }

        internal sealed class Wake
        {
            readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();
            static readonly int Flow = Shader.PropertyToID("_WakeFlow");
            readonly MaterialPropertyBlock trailProperties = new MaterialPropertyBlock();
            readonly Vector3[] points = new Vector3[12];
            readonly LineRenderer line;
            readonly LanceEffects owner;
            readonly Mesh bent;
            readonly Vector3[] vertices, bentNormals;
            MeshFilter filter;
            Renderer body;
            int count, defeats;
            float width, fade;
            internal int Defeats => defeats;
            internal bool Available => !body && !line.enabled;

            internal Wake(LanceEffects effects)
            {
                owner = effects;
                vertices = new Vector3[owner.rest.Length];
                bentNormals = new Vector3[owner.rest.Length];
                bent = Object.Instantiate(owner.nail);
                bent.name = "Lance release";
                bent.MarkDynamic();
                var node = new GameObject("Lance thread");
                node.transform.SetParent(owner.parent, false);
                line = node.AddComponent<LineRenderer>();
                line.sharedMaterial = owner.stroke;
                line.useWorldSpace = true;
                line.shadowCastingMode = ShadowCastingMode.Off;
                line.receiveShadows = false;
                line.textureMode = LineTextureMode.Stretch;
                line.enabled = false;
            }

            internal int variant;
            internal void Bind(MeshFilter mesh, Renderer surface, Vector3 origin, float radius)
            {
                filter = mesh;
                body = surface;
                count = 1;
                points[0] = origin;
                defeats = 0;
                fade = 0f;
                width = radius * (2.58f + .28f * variant);
                FlowAt(0f);
                line.positionCount = 0;
                line.enabled = false;
                Pose();
            }

            void Pose()
            {
                if (defeats == 0) body.SetPropertyBlock(null);
                else
                {
                    properties.SetVector(TintId, Boost(defeats));
                    body.SetPropertyBlock(properties);
                }
                line.widthMultiplier = width * (1f + .18f * defeats);
                line.startColor = new Color(1f, 1f, 1f, defeats == 0 ? .77f : 1f);
                line.endColor = new Color(1f, 1f, 1f, 0f);
            }

            internal void Empower()
            {
                defeats = Mathf.Min(2, defeats + 1);
                Pose();
            }

            // Use projectile age, not wall time. Only the renderer flexes, never the sweep.
            Vector3 Release(float age)
            {
                const float duration = .21f;
                if (age >= duration)
                {
                    if (filter.sharedMesh == bent) filter.sharedMesh = owner.nail;
                    return Vector3.zero;
                }
                float envelope = 1f - age / duration;
                float phase = 2f * Mathf.PI * (10.5f + variant * 1.6f) * age;
                var deflection = new Vector3(.31f * Mathf.Sin(phase), .18f * Mathf.Sin(phase * 1.08f), 0f)
                    * (envelope * envelope * (1f + .22f * variant));
                for (int i = 0; i < vertices.Length; i++)
                {
                    var shape = owner.flex[i];
                    vertices[i] = owner.rest[i] + deflection * shape.x;
                    var n = owner.normals[i];
                    n.z -= shape.y * Vector3.Dot(n, deflection);
                    bentNormals[i] = n.normalized;
                }
                bent.vertices = vertices;
                bent.normals = bentNormals;
                bent.RecalculateBounds();
                filter.sharedMesh = bent;
                return body.transform.TransformVector(deflection);
            }

            void FlowAt(float age)
            {
                trailProperties.SetVector(Flow, new Vector4(age * 4.9f, .13f, defeats * .34f, 1f));
                line.SetPropertyBlock(trailProperties);
            }

            internal void Follow(Vector3 position, Vector3 heading, float radius, float age)
            {
                FlowAt(age);
                var tail = position - heading * (radius * 9.6f) + Release(age) * .55f;
                if (count == 1 && Vector3.Dot(tail - points[0], heading) <= 0f) return;
                Sample(tail);
            }

            internal void Sample(Vector3 position)
            {
                if ((position - points[0]).sqrMagnitude < .00001f) return;
                count = Mathf.Min(points.Length, count + 1);
                for (int i = count - 1; i > 0; i--) points[i] = points[i - 1];
                points[0] = position;
                float left = 2.25f + .22f * defeats;
                for (int i = 1; i < count; i++)
                {
                    var segment = points[i] - points[i - 1];
                    float length = segment.magnitude;
                    if (length >= left)
                    {
                        points[i] = points[i - 1] + segment * (left / length);
                        count = i + 1;
                        break;
                    }
                    left -= length;
                }
                line.positionCount = count;
                line.SetPositions(points);
                line.enabled = true;
            }

            internal void Finish()
            {
                body.SetPropertyBlock(null);
                filter.sharedMesh = owner.nail;
                filter = null;
                body = null;
            }

            internal void Tick(float dt)
            {
                if (body || !line.enabled) return;
                fade += dt / .085f;
                if (fade >= 1f)
                {
                    line.enabled = false;
                    line.positionCount = 0;
                    return;
                }
                line.widthMultiplier = width * (1f + .18f * defeats) * (1f - fade);
                for (int i = 1; i < count; i++)
                    line.SetPosition(i, Vector3.Lerp(points[i], points[0], fade * fade));
            }

            internal void Dispose()
            {
                if (line) Object.Destroy(line.gameObject);
                if (bent) Object.Destroy(bent);
            }
        }

        internal Wake Begin(MeshFilter filter, Renderer surface, Vector3 origin, float radius, int variant)
        {
            filter.sharedMesh = nail;
            surface.sharedMaterial = glaze;
            surface.transform.localScale = Vector3.one * (radius / .18f);
            Wake item = null;
            foreach (var w in wakes)
                if (w.Available) { item = w; break; }
            if (item == null)
            {
                item = new Wake(this);
                wakes.Add(item);
            }
            item.variant = variant;
            item.Bind(filter, surface, origin, radius);
            return item;
        }

        // The gameplay projectile has already finished. These pooled copies have no colliders
        // and only query scenery, so a descending lance cannot score an extra hit.
        sealed class Pin
        {
            internal MeshRenderer surface;
            internal Vector3 tip, velocity, heading;
            internal float radius, elapsed, hold;
            internal int charge;
            internal bool falling;
        }

        readonly List<Pin> pins = new List<Pin>();
        readonly System.Random holdTimes = new System.Random();
        readonly MaterialPropertyBlock pinPose = new MaterialPropertyBlock();

        Pin Acquire(float radius, int charge)
        {
            Pin item = null;
            foreach (var p in pins)
                if (!p.surface.enabled) { item = p; break; }
            if (item == null)
            {
                var node = new GameObject("Lance afterflight");
                node.transform.SetParent(parent, false);
                node.AddComponent<MeshFilter>().sharedMesh = nail;
                var surface = node.AddComponent<MeshRenderer>();
                surface.shadowCastingMode = ShadowCastingMode.Off;
                surface.receiveShadows = false;
                item = new Pin { surface = surface };
                pins.Add(item);
            }
            item.radius = radius;
            item.charge = charge;
            item.elapsed = 0f;
            item.surface.sharedMaterial = glaze;
            item.surface.enabled = true;
            item.surface.transform.localScale = Vector3.one * (radius / .18f);
            Tint(item, 1f);
            return item;
        }

        void Tint(Pin p, float alpha)
        {
            // The original Player Ink pass supports a per-renderer screen-door fade.
            pinPose.Clear();
            if (p.charge > 0) pinPose.SetVector(TintId, Boost(p.charge));
            if (alpha < 1f)
            {
                pinPose.SetFloat(SplashId, 1f);
                pinPose.SetFloat(FadeId, 1f - alpha);
            }
            p.surface.SetPropertyBlock(pinPose);
        }

        internal void Drop(Vector3 centre, Vector3 direction, float radius, int charge)
        {
            var p = Acquire(radius, charge);
            p.falling = true;
            p.heading = direction;
            p.tip = centre + direction * radius;
            p.velocity = direction * 6f;
            p.surface.transform.SetPositionAndRotation(centre, Quaternion.LookRotation(direction));
        }

        internal void Stick(RaycastHit hit, Vector3 direction, float radius, int charge)
        {
            Embed(Acquire(radius, charge), hit, direction);
        }

        void Embed(Pin p, RaycastHit hit, Vector3 direction)
        {
            p.falling = false;
            p.hold = 1.5f + 1.5f * (float)holdTimes.NextDouble();
            p.elapsed = 0f;
            // Ensure the point bites even for a grazing shot. Keep most of the shaft exposed.
            float incidence = Vector3.Dot(-hit.normal, direction);
            p.heading = (direction - hit.normal * Mathf.Max(0f, .48f - incidence)).normalized;
            bool ground = hit.normal.y > .65f;
            if (ground)
            {
                // Leave the cap above low grass and keep the shaft slanted on steep landings.
                var tangent = Vector3.ProjectOnPlane(direction, hit.normal);
                if (tangent.sqrMagnitude < .0001f) tangent = Vector3.ProjectOnPlane(Vector3.forward, hit.normal);
                float tilt = Mathf.Clamp(Mathf.Asin(Mathf.Clamp01(incidence)), .97f, 1.17f);
                p.heading = tangent.normalized * Mathf.Cos(tilt) - hit.normal * Mathf.Sin(tilt);
            }
            p.tip = hit.point + p.heading * (p.radius * (ground ? 1.65f : 2.45f));
            p.surface.transform.SetPositionAndRotation(p.tip - p.heading * p.radius, Quaternion.LookRotation(p.heading));
            Impact(hit.point, hit.normal, p.radius, false, true);
        }

        void Advance(Pin p, float dt)
        {
            p.elapsed += dt;
            if (!p.falling)
            {
                if (p.elapsed < p.hold) return;
                float t = (p.elapsed - p.hold) / .2f;
                if (t >= 1f) { p.surface.enabled = false; return; }
                Tint(p, 1f - Mathf.SmoothStep(0f, 1f, t));
                return;
            }

            Vector3 dv = Vector3.down * (18f * dt);
            Vector3 step = (p.velocity + .5f * dv) * dt;
            p.velocity += dv;
            if (step.sqrMagnitude > 0f && Physics.Raycast(p.tip, step.normalized, out var hit,
                step.magnitude, BattleSession.MapMask, QueryTriggerInteraction.Ignore))
            {
                Embed(p, hit, step.normalized);
                return;
            }
            p.tip += step;
            p.heading = p.velocity.normalized;
            p.surface.transform.SetPositionAndRotation(p.tip - p.heading * p.radius, Quaternion.LookRotation(p.heading));
            // A shot sent over the edge of an open map may never encounter a surface.
            if (p.elapsed >= 4f) p.surface.enabled = false;
        }

        sealed class Glint
        {
            internal MeshRenderer surface;
            internal float age, duration, size;
            internal bool defeated, wall;
        }

        internal void Impact(Vector3 point, Vector3 normal, float radius, bool killed, bool wall)
        {
            Glint item = null;
            foreach (var g in glints)
                if (!g.surface.enabled) { item = g; break; }
            if (item == null)
            {
                var node = new GameObject("Lance contact");
                node.transform.SetParent(parent, false);
                node.AddComponent<MeshFilter>().sharedMesh = quad;
                var surface = node.AddComponent<MeshRenderer>();
                surface.sharedMaterial = spark;
                surface.shadowCastingMode = ShadowCastingMode.Off;
                surface.receiveShadows = false;
                item = new Glint { surface = surface };
                glints.Add(item);
            }
            item.age = 0f;
            item.defeated = killed;
            item.wall = wall;
            item.duration = killed ? .16f : .095f;
            item.size = radius * (killed ? 11f : 6.7f);
            item.surface.transform.position = point + normal * .032f;
            item.surface.enabled = true;
            Draw(item);
        }

        void Draw(Glint g)
        {
            float t = g.age / g.duration;
            float rise = Mathf.SmoothStep(.54f, 1f, t * 3f);
            g.surface.transform.localScale = Vector3.one * (g.size * rise * (1f - .43f * t * t));
            flashPose.SetVector(Flash, new Vector4(1f, t, g.defeated ? 1f : 0f, g.wall ? 1f : 0f));
            g.surface.SetPropertyBlock(flashPose);
        }

        internal void Tick(float dt)
        {
            if (dt <= 0f) return;
            foreach (var w in wakes) w.Tick(dt);
            foreach (var p in pins) if (p.surface.enabled) Advance(p, dt);
            foreach (var g in glints)
            {
                if (!g.surface.enabled) continue;
                g.age += dt;
                if (g.age >= g.duration) g.surface.enabled = false;
                else Draw(g);
            }
        }

        internal void Dispose()
        {
            foreach (var w in wakes) w.Dispose();
            foreach (var g in glints)
                if (g.surface) Object.Destroy(g.surface.gameObject);
            foreach (var p in pins)
                if (p.surface) Object.Destroy(p.surface.gameObject);
        }
    }
}
