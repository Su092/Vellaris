using UnityEngine;
using UnityEngine.Rendering;

namespace S.Battle
{
    // Horizontal brush dabs. Both layers share the gameplay clock.
    internal sealed class GravityFieldParticles
    {
        const int Rim = 32, Inflow = 30, Burst = 46;
        readonly ParticleSystem system;
        readonly ParticleSystem.Particle[] dabs = new ParticleSystem.Particle[Rim + Inflow + Burst];
        float radius;
        float lastPulse = -1f;
        int count;
        static readonly Color32 Jade = new Color32(114, 177, 163, 235);
        static readonly Color32 Pearl = new Color32(255, 236, 197, 255);
        static readonly Color32 Mauve = new Color32(157, 118, 146, 220);

        internal GravityFieldParticles(Transform parent, Vector3 point, float radius, Material brush, Mesh stroke)
        {
            var obj = new GameObject("引力场粒子");
            obj.transform.SetParent(parent, false);
            system = obj.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = system.main;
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
            Rebind(parent, point, radius);
        }

        internal void Rebind(Transform parent, Vector3 point, float newRadius)
        {
            radius = newRadius;
            lastPulse = -1f;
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
            system.Clear();
            system.gameObject.SetActive(false);
        }

        internal bool IsAlive => system != null;

        internal void Draw(float age, float envelope, bool damage)
        {
            if (damage) lastPulse = age;
            count = 0;
            for (int i = 0; i < Rim && envelope > 0; i++)
            {
                float angle = i * (2 * Mathf.PI / Rim) + age * .24f;
                Dab(angle, .984f, .023f, i % 4 == 0 ? .145f : .09f, i % 4 == 0 ? .027f : .018f, 90, i % 4 == 0 ? Pearl : Jade, envelope);
            }
            const int arms = 5;
            int strokesPerArm = Inflow / arms;
            for (int arm = 0; arm < arms && envelope > 0; arm++)
            {
                for (int stroke = 0; stroke < strokesPerArm; stroke++)
                {
                    float t = Mathf.Repeat(age * .65f + (stroke + .34f * (arm % 2)) / strokesPerArm, 1);
                    float reach = Mathf.Lerp(.95f, .075f, t);
                    float angle = arm * (2 * Mathf.PI / arms) + age * .34f + 2.25f * t;
                    float tangent = Mathf.Atan2(2.25f * reach, -.875f) * Mathf.Rad2Deg;
                    float fade = Mathf.Sin(t * Mathf.PI);
                    Dab(angle, reach, .045f + .035f * fade, .12f - .04f * t, .028f, tangent,
                        stroke % 3 == 0 ? Mauve : Jade, fade * envelope);
                }
            }
            float pulse = (age - lastPulse) / .33f;
            if (pulse >= 0 && pulse < 1)
            {
                float reach = Mathf.Lerp(.13f, 1, 1 - (1 - pulse) * (1 - pulse));
                for (int i = 0; i < Burst; i++)
                    Dab(i * (2 * Mathf.PI / Burst) + lastPulse * .47f, reach, .064f,
                        .12f, .025f, 90, i % 3 == 0 ? Jade : Pearl, 1 - pulse * pulse);
            }
            system.SetParticles(dabs, count);
        }

        void Dab(float angle, float reach, float height, float length, float width, float turn, Color32 ink, float opacity)
        {
            ink.a = (byte)(ink.a * Mathf.Clamp01(opacity));
            var rotation = Quaternion.Euler(0, -angle * Mathf.Rad2Deg - turn, 0);
            dabs[count++] = new ParticleSystem.Particle
            {
                position = new Vector3(Mathf.Cos(angle) * reach, height, Mathf.Sin(angle) * reach) * radius,
                rotation3D = rotation.eulerAngles,
                startSize3D = new Vector3(length, 1, width) * radius,
                startColor = ink, startLifetime = 10, remainingLifetime = 10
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
