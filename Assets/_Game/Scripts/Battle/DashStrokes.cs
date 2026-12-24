using UnityEngine;
using UnityEngine.Rendering;

namespace S.Battle
{
    // One reusable strip mesh per moving actor. All strokes share the battle's
    // porcelain material. Cosmetic randomness never advances the gameplay RNG.
    internal sealed class DashStrokes
    {
        const int Samples = 7;
        struct Stroke
        {
            public float angle, reach, weight, radius, progress, rate, lead, bend;
        }

        readonly bool ram;
        readonly DashDust dust;
        readonly MeshRenderer renderer;
        readonly Mesh mesh;
        readonly Stroke[] tracks;
        readonly Vector3[] vertices;
        readonly Color32[] colors;
        readonly System.Random random;
        float yaw, yawSpeed;
        float strength, rotation, windTime;
        bool running;
        static int sequence = System.Environment.TickCount;

        internal DashStrokes(Transform actor, BattleSession battle, bool ram)
        {
            this.ram = ram;
            random = new System.Random(unchecked(++sequence * 1000003));
            tracks = new Stroke[ram ? 14 : 11];
            var go = new GameObject(ram ? "Ram dash strokes" : "Roll strokes");
            go.transform.SetParent(actor, false);
            renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = battle.AmmoArt.ParticleBrush;
            dust = new DashDust(actor, battle.ground, ram, random);
            renderer.enabled = false;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            mesh = new Mesh { name = go.name };
            mesh.MarkDynamic();
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            vertices = new Vector3[(tracks.Length + (ram ? 6 : 0)) * Samples * 2];
            colors = new Color32[vertices.Length];
            var uv = new Vector2[vertices.Length];
            var triangles = new int[vertices.Length / (Samples * 2) * (Samples - 1) * 6];
            int t = 0;
            for (int i = 0; i < vertices.Length; i += 2)
            {
                int sample = i / 2 % Samples;
                // Use the centre slice of the brush. The edge and the centre
                // use the same porcelain white, with only alpha tapering off.
                uv[i] = new Vector2(.5f, 0);
                uv[i + 1] = new Vector2(.5f, 1);
                if (sample == 0) continue;
                triangles[t++] = i - 2; triangles[t++] = i - 1; triangles[t++] = i;
                triangles[t++] = i; triangles[t++] = i - 1; triangles[t++] = i + 1;
            }
            mesh.vertices = vertices;
            mesh.uv = uv;
            mesh.colors32 = colors;
            mesh.triangles = triangles;
        }

        internal void Dispose()
        {
            dust.Dispose();
            if (renderer) Object.Destroy(renderer.gameObject);
            if (mesh) Object.Destroy(mesh);
        }

        float Range(float lo, float hi) => Mathf.Lerp(lo, hi, (float)random.NextDouble());

        void Renew(int i, float phase)
        {
            tracks[i] = new Stroke
            {
                angle = rotation + (i + Range(-.37f, .37f)) * (2f * Mathf.PI / tracks.Length),
                reach = Range(.55f, 1.26f), weight = Range(.61f, 1.30f), radius = Range(.89f, 1.27f),
                progress = phase, rate = Range(3.2f, 6.4f), lead = Range(-.09f, .26f), bend = Range(-.016f, .016f)
            };
        }

        // The two sides of the pressure front hug the silhouette of the horns.
        // Shorter, staggered strokes break away from it and stream back.
        void BowWave(Vector3 eye)
        {
            var axis = new Vector3(-eye.y, eye.x, 0);
            if (axis.sqrMagnitude < .001f) axis = Vector3.right;
            axis.Normalize();
            var across = new Vector3(-axis.y, axis.x, 0);
            for (int i = 0; i < 6; ++i)
            {
                bool crest = i < 2;
                float sign = (i & 1) == 0 ? 1f : -1f;
                float age = Mathf.Repeat(windTime * 4.1f + .31f * i + rotation, 1f);
                float intensity = strength * (crest ? 1f : Mathf.Sin(age * Mathf.PI));
                float gap = crest ? 0 : .09f + .23f * age;
                for (int j = 0; j < Samples; ++j)
                {
                    float u = j / (Samples - 1f);
                    float t = crest ? u : .15f + .48f * age + .54f * u;
                    float w = (.84f + gap) * t * (1.46f - .46f * t);
                    float z = .97f + .034f * Mathf.Sin(windTime * 32f) - 1.19f * t * t;
                    var p = axis * (sign * w) + Vector3.forward * z;
                    if (!crest) p += across * ((i < 4 ? 1 : -1) * .21f);
                    if (p.y < 0f) p.y *= .45f;
                    var tangent = axis * (sign * (.84f + gap) * (1.46f - .92f * t)) - Vector3.forward * (2.38f * t);
                    if (p.y < 0f) tangent.y *= .45f;
                    float taper = Mathf.Sin(u * Mathf.PI);
                    float width = crest ? .048f * (1 - u) * (.55f + 1.2f * taper) : .017f * taper;
                    var side = Vector3.Cross(tangent, eye - p).normalized * (width * strength);
                    int n = ((tracks.Length + i) * Samples + j) * 2;
                    vertices[n] = p - side;
                    vertices[n + 1] = p + side;
                    byte alpha = (byte)(intensity * (crest ? 240f : 185f) * (1 - u * .64f));
                    colors[n] = colors[n + 1] = new Color32(255, 246, 212, alpha);
                }
            }
        }

        internal void Tick(Camera camera, Vector3 feet, float height, Vector3 velocity, bool active, bool firstPerson, float dt)
        {
            dust.Tick(feet, velocity, active, dt);
            var center = feet + Vector3.up * height;
            if (!active && strength <= 0f) { running = false; return; }
            velocity.y = 0;
            if (active && !running)
            {
                windTime = 0f;
                rotation = Mathf.Repeat(rotation + Range(.74f, 5.54f), 2f * Mathf.PI);
                for (int i = 0; i < tracks.Length; i++) Renew(i, Range(0f, 1f));
            }
            float speed = velocity.magnitude;
            if (active && speed > .25f)
            {
                // Start on the actual heading. Only the streaks lag later turns,
                // following the shortest horizontal arc even for a reversal.
                float target = Mathf.Atan2(velocity.x, velocity.z) * Mathf.Rad2Deg;
                if (!running || strength <= 0f)
                {
                    yaw = target;
                    yawSpeed = 0f;
                }
                else if (dt > 0f)
                    yaw = Mathf.SmoothDampAngle(yaw, target, ref yawSpeed, .066f, 1400f, dt);
            }
            running = active;
            float drive = active ? Mathf.InverseLerp(.35f, ram ? SummonAgent.DashSpeed : 4.8f, speed) : 0f;
            strength = Mathf.MoveTowards(strength, drive, dt * (drive > strength ? 19f : 9f));
            if (strength <= 0f) { renderer.enabled = false; return; }

            // Screen-edge strokes occupy the scene near plane in first person.
            // Keep the ribbons aligned to travel, with a little perspective compensation.
            var lens = camera.transform;
            var travel = Quaternion.Euler(0f, yaw, 0f);
            var heading = firstPerson ? lens.rotation : travel;
            float depth = camera.nearClipPlane + .035f;
            var origin = firstPerson ? lens.position + lens.forward * depth : center;
            renderer.transform.SetPositionAndRotation(origin, heading);
            var eye = Quaternion.Inverse(heading) * (lens.position - origin);
            float halfY = depth * Mathf.Tan(camera.fieldOfView * .5f * Mathf.Deg2Rad);
            float aspect = camera.aspect;
            var strafe = lens.InverseTransformDirection(travel * Vector3.forward);
            var drift = new Vector3(strafe.x * .34f, strafe.y * .26f, 0);
            for (int i = 0; i < tracks.Length; i++)
            {
                ref var line = ref tracks[i];
                line.progress += dt * line.rate;
                if (line.progress >= 1f) Renew(i, Mathf.Repeat(line.progress, 1f));
                float u = line.progress;
                float envelope = Mathf.SmoothStep(0, 1, Mathf.Clamp01(u * 4.3f))
                    * Mathf.SmoothStep(0, 1, Mathf.Clamp01((1 - u) * 2.7f));
                float gain = strength * envelope;
                float x = Mathf.Cos(line.angle), y = Mathf.Sin(line.angle);
                var radial = new Vector3(x, y, 0);
                float length = line.reach * (.46f + .54f * gain) * (ram ? 2.25f : .94f);
                float width = line.weight * (.46f + .54f * gain) * (ram ? .022f : .022f);
                var ring = new Vector3(x * aspect, y, 0) / Mathf.Max(Mathf.Abs(x), Mathf.Abs(y));
                // Peripheral groups share a direction along each edge rather than
                // pointing every line back at the reticle.
                bool horizontal = Mathf.Abs(x) > Mathf.Abs(y);
                var outward = horizontal ? new Vector3(Mathf.Sign(x) * aspect, 0, 0)
                    : new Vector3(0, Mathf.Sign(y), 0);
                var edge = Vector3.Lerp(outward, ring, .22f) - drift * .32f;
                var screenSide = new Vector3(-edge.y, edge.x, 0).normalized;
                for (int j = 0; j < Samples; j++)
                {
                    float k = j / (Samples - 1f);
                    float taper = Mathf.Sqrt(1 - k) * Mathf.Min(1, k * 6f);
                    Vector3 p, side;
                    if (firstPerson)
                    {
                        float offset = -.43f + line.radius * .13f + .25f * u + k * line.reach * .25f;
                        p = halfY * (ring + edge * offset);
                        side = screenSide * (.0054f * halfY * line.weight * taper);
                    }
                    else
                    {
                        float radius = line.radius * (ram ? .64f : .438f);
                        var lane = radial * radius;
                        lane.y *= ram ? .83f : 1.25f;
                        if (lane.y < 0) lane.y *= ram ? .46f : .63f;
                        float z = line.lead - u * (ram ? .57f : .36f);
                        // Counter some of the apparent fan-out of near tails in a
                        // chase view. Reduce the correction near the motion axis.
                        float offAxis = new Vector2(eye.x, eye.y).magnitude;
                        float correction = Mathf.Clamp01(offAxis / (radius * 2.8f))
                            * Mathf.Clamp(-eye.z / Mathf.Max(1f, eye.sqrMagnitude), -.12f, .12f);
                        var tangent = Vector3.back + radial * .018f - lane * correction
                            + new Vector3(-y, x, 0) * line.bend;
                        p = lane + Vector3.forward * z + tangent * (length * k);
                        side = Vector3.Cross(tangent, eye - p).normalized * (width * taper);
                    }
                    int n = (i * Samples + j) * 2;
                    vertices[n] = p - side;
                    vertices[n + 1] = p + side;
                    byte alpha = (byte)(gain * (firstPerson ? 164f : 230f) * (1 - .73f * k));
                    colors[n] = colors[n + 1] = new Color32(255, 246, 212, alpha);
                }
            }
            if (ram)
            {
                windTime += dt;
                BowWave(eye);
            }
            mesh.vertices = vertices;
            mesh.colors32 = colors;
            mesh.RecalculateBounds();
            renderer.enabled = true;
        }
    }
}
