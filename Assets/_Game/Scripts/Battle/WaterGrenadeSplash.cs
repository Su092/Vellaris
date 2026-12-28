using UnityEngine;
using UnityEngine.Pool;
using UnityEngine.Rendering;

namespace S.Battle
{
    public sealed class WaterGrenadeSplash : MonoBehaviour
    {
        const int MaxDrops = 48;
        const float CrownEnd = .44f;
        WaterGrenadeMarks.Ground ground;
        WaterGrenadeMarks marks;

        struct Drop
        {
            public Vector3 start, end, normal;
            public float delay, flight, height, radius;
        }

        readonly Drop[] drops = new Drop[MaxDrops];
        readonly ParticleSystem.Particle[] particles = new ParticleSystem.Particle[MaxDrops];
        BattleSession session;
        SkinnedMeshRenderer crown;
        ParticleSystem spray;
        ParticleSystemRenderer sprayRenderer;
        Vector3 crownScale;
        float age, lastLanding, dryAt;
        int count;

        internal static ObjectPool<WaterGrenadeSplash> CreatePool()
        {
            var ground = new WaterGrenadeMarks.Ground();
            WaterGrenadeSplash Create()
            {
                var root = new GameObject("Grenade water splash");
                var fx = root.AddComponent<WaterGrenadeSplash>();
                fx.ground = ground;
                fx.marks = new WaterGrenadeMarks(root.transform, ground);
                var rim = new GameObject("Water crown");
                rim.transform.SetParent(root.transform, false);
                fx.crown = rim.AddComponent<SkinnedMeshRenderer>();
                fx.crown.shadowCastingMode = ShadowCastingMode.Off;
                var glaze = new MaterialPropertyBlock();
                glaze.SetFloat("_SplashEffect", 1f);
                fx.spray = root.AddComponent<ParticleSystem>();
                fx.spray.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = fx.spray.main;
                main.playOnAwake = false;
                main.maxParticles = MaxDrops;
                main.startSize3D = true;
                main.startRotation3D = true;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                var emission = fx.spray.emission;
                emission.enabled = false;
                fx.sprayRenderer = root.GetComponent<ParticleSystemRenderer>();
                fx.sprayRenderer.renderMode = ParticleSystemRenderMode.Mesh;
                fx.sprayRenderer.alignment = ParticleSystemRenderSpace.World;
                fx.sprayRenderer.shadowCastingMode = ShadowCastingMode.Off;
                fx.sprayRenderer.SetPropertyBlock(glaze);
                return fx;
            }
            return new ObjectPool<WaterGrenadeSplash>(Create, fx => fx.gameObject.SetActive(true),
                fx => fx.gameObject.SetActive(false), fx => Destroy(fx.gameObject));
        }

        internal void Play(BattleSession owner, WaterGrenadeRound round, Vector3 point, Vector3 normal, float size)
        {
            session = owner;
            age = lastLanding = 0f;
            count = 0;
            var pattern = round.PickLandingPattern();
            // An enemy contact can have a horizontal normal. Orient the falling
            // spray to the lake surface without moving the damage origin.
            float probe = size + 2f;
            bool overGround = owner.ground.Raycast(new Ray(point + Vector3.up * probe, Vector3.down),
                out var center, probe * 2f) && Vector3.Distance(center.point, point) < size;
            if ((!overGround || Mathf.Abs(point.y - center.point.y) > .18f) && round.wallSpray)
            {
                var state = Random.state;
                owner.ImpactSplashes.Get().Burst(owner, point, normal, Vector3.zero, 0f,
                    size * .16f, owner.white, round.wallSpray, null, .86f);
                Random.state = state;
            }
            normal = overGround ? center.normal : Vector3.up;
            // Reserve the full square of each ground mark, including the landing ripple.
            float stampRadius = size * pattern.dropRadius * ((.46f + 1.17f) * .5f) * 2.85f;
            float clearance = stampRadius * 1.03f * Mathf.Sqrt(2f);
            float scatter = size * .33f * pattern.reach;
            ground.Begin(owner.ground, point, size + scatter + 2f * clearance);
            dryAt = CrownEnd;
            if (overGround)
            {
                dryAt = ground.RandomRange(1.8f, 3.2f);
                ground.Stamp(point, size, 0f, dryAt, true);
                owner.AmmoArt.Gusts?.Wave(center.point, size, 1.26f, .36f);
            }
            var surface = Quaternion.FromToRotation(Vector3.up, normal) * Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
            transform.SetPositionAndRotation(point + normal * .012f, Quaternion.identity);
            crown.enabled = overGround;
            sprayRenderer.enabled = true;
            crown.transform.SetPositionAndRotation(center.point + normal * .008f, surface);
            crown.sharedMesh = round.landingCrown;
            var bounds = round.landingCrown.bounds;
            bounds.Expand(.024f); // Lake Crown displaces the lip by up to .012 per side.
            crown.localBounds = bounds;
            crown.sharedMaterial = round.crownFilm;
            crownScale = new Vector3(.81f, pattern.crownHeight * .85f, .81f) * size;
            sprayRenderer.mesh = round.impact;
            sprayRenderer.sharedMaterial = owner.white;
            spray.Play();
            spray.Pause();

            int total = Mathf.Clamp(pattern.count, 1, MaxDrops);
            float inner = ground.MainExtent + clearance + size * .012f;
            // Leave a clear sector, then scatter unequal groups of droplets.
            // The random surface rotation changes the open side on each impact.
            int groups = Mathf.Min(total, Mathf.Clamp(total / 6 + (int)ground.RandomRange(0f, 3f), 4, 8));
            float sector = (2f * Mathf.PI - ground.RandomRange(.45f, .98f)) / groups;
            int group = 0, nextGroup = 0;
            float axis = 0f, halfSpan = 0f, band = 0f;
            for (int i = 0; i < total; i++)
            {
                if (i == nextGroup)
                {
                    int left = groups - group;
                    int n = Mathf.RoundToInt((total - i) * ground.RandomRange(.55f, 1.55f) / left);
                    nextGroup = left == 1 ? total : i + Mathf.Clamp(n, 1, total - i - left + 1);
                    axis = sector * (group + ground.RandomRange(.35f, .65f));
                    halfSpan = sector * ground.RandomRange(.17f, .39f);
                    band = ground.RandomRange(.04f, .78f);
                    group++;
                }
                float jitter = Random.Range(-1f, 1f), travel = Random.value;
                Vector3 target = point, radial = Vector3.zero;
                // Reject nearly coincident landings without adding physics queries.
                for (int attempt = 0; attempt < 5; attempt++)
                {
                    float angle = axis + jitter * halfSpan;
                    radial = surface * new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                    float lobe = pattern.lobes > 0 ? .78f + .22f * Mathf.Cos(angle * pattern.lobes) : 1f;
                    float reach = inner + scatter * (.46f * band + .54f * travel * travel) * lobe;
                    Vector3 outward = new Vector3(radial.x, 0f, radial.z).normalized;
                    target = point + outward * reach;
                    if (IsSpaced(target, stampRadius * 1.15f)) break;
                    jitter = ground.RandomRange(-1f, 1f);
                    travel = ground.RandomRange(0f, 1f);
                }
                if (!overGround || !owner.ground.Raycast(new Ray(target + Vector3.up * probe, Vector3.down), out var hit, probe * 2f))
                    continue;

                float height = size * pattern.height * Random.Range(.42f, 1.15f);
                Vector3 start = point + normal * (.075f * size) + radial * (ground.RandomRange(.09f, .29f) * size);
                // Clear both ends on uphill throws; the apex determines the time of flight.
                float apex = Mathf.Max(start.y, hit.point.y) + height;
                const float gravity = 12f;
                float upTime = Mathf.Sqrt(2f * (apex - start.y) / gravity);
                float flight = upTime + Mathf.Sqrt(2f * (apex - hit.point.y) / gravity);
                var drop = new Drop
                {
                    start = start, end = hit.point, normal = hit.normal,
                    height = gravity * flight * flight / 8f,
                    radius = size * pattern.dropRadius * Random.Range(.46f, 1.17f),
                    delay = Random.Range(.025f, .17f), flight = flight
                };
                drops[count++] = drop;
                float land = drop.delay + drop.flight;
                float life = ground.RandomRange(1.2f, 3.2f);
                ground.Stamp(hit.point, stampRadius, land, life, false);
                lastLanding = Mathf.Max(lastLanding, land);
                dryAt = Mathf.Max(dryAt, land + life);
            }
            marks.Commit(round.waterMarks, owner.white);
            SetPose();
        }

        bool IsSpaced(Vector3 target, float spacing)
        {
            for (int i = 0; i < count; i++)
            {
                var offset = drops[i].end - target;
                if (offset.x * offset.x + offset.z * offset.z < spacing * spacing) return false;
            }
            return true;
        }

        void OnDestroy() => marks?.Dispose();

        void Update()
        {
            if (!session) { Destroy(gameObject); return; }
            float previousAge = age;
            age += session.EffectDeltaTime;
            if (previousAge < lastLanding && session.AmmoArt.Gusts != null)
            {
                for (int i = 0; i < count; i++)
                {
                    ref var d = ref drops[i];
                    float landed = d.delay + d.flight;
                    if (previousAge < landed && age >= landed)
                        session.AmmoArt.Gusts.Wave(d.end, Mathf.Clamp(d.radius*3.4f, .38f, .90f), .61f, .15f);
                }
            }
            if (age >= dryAt)
            {
                session.GrenadeSplashes.Release(this);
                return;
            }
            SetPose();
        }

        void SetPose()
        {
            marks.Sample(age);
            if (crown.enabled)
            {
                float open = Mathf.SmoothStep(.08f, 1f, age / .115f);
                float scatter = Mathf.SmoothStep(0f, 1f, (age - .115f) / .18f);
                float sink = Mathf.SmoothStep(0f, 1f, (age - .155f) / (CrownEnd - .155f));
                crown.SetBlendShapeWeight(0, 100f * (open - scatter));
                crown.SetBlendShapeWeight(1, 100f * scatter);
                // Never leave the flat third pose hanging over uneven terrain.
                crown.SetBlendShapeWeight(2, 0f);
                // Collapse into the landing mark without fading the white glaze.
                crown.transform.localScale = Vector3.Scale(crownScale, new Vector3(1f + .13f * sink, Mathf.Lerp(1f, .001f, sink), 1f + .13f * sink));
                crown.enabled = age < CrownEnd;
            }
            if (!sprayRenderer.enabled) return;
            if (age >= lastLanding)
            {
                spray.Clear();
                sprayRenderer.enabled = false;
                return;
            }
            int visible = 0;
            for (int i = 0; i < count; i++)
            {
                ref Drop d = ref drops[i];
                float time = age - d.delay;
                if (time < 0f || time >= d.flight) continue;
                float t = Mathf.Clamp01(time / d.flight);
                Vector3 contactCenter = d.end + d.normal * (.87f * d.radius);
                Vector3 path = contactCenter - d.start;
                Vector3 position = d.start + path * t + Vector3.up * (4f * d.height * t * (1f - t));
                Vector3 tangent = path + Vector3.up * (4f * d.height * (1f - 2f * t));
                Quaternion rotation = tangent.sqrMagnitude < .00001f ? Quaternion.identity : Quaternion.LookRotation(tangent);
                float flatten = Mathf.SmoothStep(0f, 1f, (t - .94f) / .06f);
                Vector3 scale = Vector3.Lerp(new Vector3(.87f, .87f, 1.25f),
                    new Vector3(1.16f, 1.16f, .18f), flatten) * d.radius;
                position -= d.normal * (.69f * d.radius * flatten);
                particles[visible++] = new ParticleSystem.Particle
                {
                    position = position, rotation3D = rotation.eulerAngles, startSize3D = scale,
                    startColor = Color.white, startLifetime = 10f, remainingLifetime = 10f
                };
            }
            spray.SetParticles(particles, visible);
        }
    }
}
