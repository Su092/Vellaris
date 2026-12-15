using UnityEngine;
using UnityEngine.Pool;
using UnityEngine.Rendering;

namespace S.Battle
{
    public sealed class WaterGrenadeSplash : MonoBehaviour
    {
        const int MaxDrops = 48;
        const float LandSpread = .14f, Hold = .38f, Dry = .54f;

        struct Drop
        {
            public Vector3 start, end, normal;
            public Quaternion footprint;
            public float delay, flight, height, radius;
        }

        readonly Drop[] drops = new Drop[MaxDrops];
        readonly ParticleSystem.Particle[] particles = new ParticleSystem.Particle[MaxDrops];
        BattleSession session;
        SkinnedMeshRenderer crown;
        ParticleSystem spray;
        ParticleSystemRenderer sprayRenderer;
        Vector3 crownScale;
        float age, lastLanding;
        int count;

        internal static ObjectPool<WaterGrenadeSplash> CreatePool()
        {
            WaterGrenadeSplash Create()
            {
                var root = new GameObject("Grenade water splash");
                var fx = root.AddComponent<WaterGrenadeSplash>();
                var rim = new GameObject("Water crown");
                rim.transform.SetParent(root.transform, false);
                fx.crown = rim.AddComponent<SkinnedMeshRenderer>();
                fx.crown.shadowCastingMode = ShadowCastingMode.Off;
                var glaze = new MaterialPropertyBlock();
                glaze.SetFloat("_SplashEffect", 1f);
                glaze.SetFloat("_WaterCrownGlaze", 1f);
                fx.crown.SetPropertyBlock(glaze);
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
                glaze.SetFloat("_WaterCrownGlaze", 0f);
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
            var surface = Quaternion.FromToRotation(Vector3.up, normal) * Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
            transform.SetPositionAndRotation(point + normal * .012f, Quaternion.identity);
            crown.transform.rotation = surface;
            crown.sharedMesh = round.landingCrown;
            crown.localBounds = round.landingCrown.bounds;
            crown.sharedMaterial = owner.white;
            crownScale = new Vector3(1f, pattern.crownHeight, 1f) * size;
            sprayRenderer.mesh = round.impact;
            sprayRenderer.sharedMaterial = owner.white;
            spray.Play();
            spray.Pause();

            int total = Mathf.Clamp(pattern.count, 1, MaxDrops);
            for (int i = 0; i < total; i++)
            {
                float angle = (i + Random.Range(-.35f, .35f)) * (2f * Mathf.PI / total);
                float lobe = pattern.lobes > 0 ? .78f + .22f * Mathf.Cos(angle * pattern.lobes) : 1f;
                Vector3 radial = surface * new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                float reach = size * pattern.reach * Random.Range(.68f, 1f) * lobe;
                Vector3 target = point + radial * reach;
                float probe = size + 2f;
                if (!owner.ground.Raycast(new Ray(target + Vector3.up * probe, Vector3.down), out var hit, probe * 2f))
                    continue;

                float height = size * pattern.height * Random.Range(.6f, 1.15f);
                Vector3 start = point + normal * (.075f * size) + radial * (.14f * size);
                // Clear both ends on uphill throws; the apex determines the time of flight.
                float apex = Mathf.Max(start.y, hit.point.y) + height;
                const float gravity = 12f;
                float upTime = Mathf.Sqrt(2f * (apex - start.y) / gravity);
                float flight = upTime + Mathf.Sqrt(2f * (apex - hit.point.y) / gravity);
                var drop = new Drop
                {
                    start = start, end = hit.point + hit.normal * .012f, normal = hit.normal,
                    footprint = Quaternion.LookRotation(Vector3.ProjectOnPlane(radial, hit.normal).normalized, hit.normal),
                    height = gravity * flight * flight / 8f,
                    radius = size * pattern.dropRadius * Random.Range(.72f, 1.25f),
                    delay = Random.Range(.055f, .16f), flight = flight
                };
                drops[count++] = drop;
                lastLanding = Mathf.Max(lastLanding, drop.delay + drop.flight);
            }
            lastLanding = Mathf.Max(lastLanding, .65f);
            SetPose();
        }

        void Update()
        {
            if (!session) { Destroy(gameObject); return; }
            age += session.EffectDeltaTime;
            if (age >= lastLanding + LandSpread + Hold + Dry)
            {
                session.GrenadeSplashes.Release(this);
                return;
            }
            SetPose();
        }

        void SetPose()
        {
            float open = Mathf.SmoothStep(0f, 1f, age / .13f);
            // One uninterrupted fall through the broad spray pose to the footprint.
            float fall = Mathf.SmoothStep(0f, 1f, (age - .13f) / .36f);
            float scatter = Mathf.Clamp01(fall * 2f);
            float settle = Mathf.Clamp01(fall * 2f - 1f);
            float remaining = 1f - Mathf.SmoothStep(0f, 1f, (age - lastLanding - LandSpread - Hold) / Dry);
            crown.SetBlendShapeWeight(0, 100f * (open - scatter));
            crown.SetBlendShapeWeight(1, 100f * (scatter - settle));
            crown.SetBlendShapeWeight(2, 100f * settle);
            crown.transform.localScale = crownScale * remaining;

            int visible = 0;
            for (int i = 0; i < count; i++)
            {
                ref Drop d = ref drops[i];
                float time = age - d.delay;
                if (time < 0f) continue;
                float t = Mathf.Clamp01(time / d.flight);
                Vector3 contactCenter = d.end + d.normal * (.87f * d.radius);
                Vector3 path = contactCenter - d.start;
                Vector3 position = d.start + path * t + Vector3.up * (4f * d.height * t * (1f - t));
                Vector3 tangent = path + Vector3.up * (4f * d.height * (1f - 2f * t));
                Quaternion rotation = Quaternion.LookRotation(tangent);
                Vector3 scale = new Vector3(.87f, .87f, 1.25f) * d.radius;
                if (time >= d.flight)
                {
                    float spread = Mathf.SmoothStep(0f, 1f, (time - d.flight) / LandSpread);
                    rotation = Quaternion.Slerp(rotation, d.footprint, spread);
                    scale = Vector3.Lerp(scale, new Vector3(1.5f, .18f, 1.7f) * d.radius, spread);
                    position = d.end + d.normal * (scale.y * remaining);
                }
                particles[visible++] = new ParticleSystem.Particle
                {
                    position = position, rotation3D = rotation.eulerAngles, startSize3D = scale * remaining,
                    startColor = Color.white, startLifetime = 10f, remainingLifetime = 10f
                };
            }
            spray.SetParticles(particles, visible);
        }
    }
}
