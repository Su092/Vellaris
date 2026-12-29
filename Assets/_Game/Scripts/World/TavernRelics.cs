using S.Player;
using UnityEngine;

namespace S.World
{
    // Animate both LODs from one clock. All offsets are relative to the exported pivots.
    internal sealed class TavernRelics
    {
        readonly struct Part
        {
            readonly Transform near, far;
            readonly Vector3 rest;
            readonly Vector3 restScale;
            readonly Quaternion orientation;

            public Part(Transform root, string name)
            {
                near = root.Find(name + "_Near");
                far = root.Find(name + "_Far");
                rest = near.localPosition;
                restScale = near.localScale;
                orientation = near.localRotation;
            }

            public void Pose(Quaternion rotation, float height = 0, float radius = 1, float size = 1)
            {
                var position = new Vector3(rest.x * radius, rest.y + height, rest.z * radius);
                var turn = rotation * orientation;
                near.SetLocalPositionAndRotation(position, turn);
                far.SetLocalPositionAndRotation(position, turn);
                near.localScale = far.localScale = restScale * size;
            }
        }

        readonly Transform globe, altar;
        static readonly int WaveSpeed = Shader.PropertyToID("_WaveSpeed");
        static readonly int TimeOffset = Shader.PropertyToID("_TimeOffset");
        readonly Material orbMaterial;
        readonly Part orbits, orb, crystal;
        readonly Part[] stars;
        float time, angle, spin, speed, speedV, power, powerV;

        internal TavernRelics(Transform globe, Transform altar)
        {
            this.globe = globe;
            this.altar = altar;
            orbits = new Part(globe, "NPC_D_Orbits");
            orb = new Part(globe, "NPC_D_Orb");
            orbMaterial = globe.Find("NPC_D_Orb_Near").GetComponent<Renderer>().sharedMaterial;
            crystal = new Part(altar, "NPC_O_Crystal");
            stars = new Part[3];
            for (int i = 0; i < stars.Length; i++) stars[i] = new Part(altar, "NPC_O_Star" + i);
        }

        static float Near(Transform prop, Vector3 p) =>
            Mathf.SmoothStep(0, 1, Mathf.InverseLerp(3.3f, 1.1f, Vector3.Distance(p, prop.position)));

        internal void Step(float dt, Vector3 viewer, float spell, bool interactions)
        {
            float gaze = interactions ? Near(globe, viewer) : 0;
            float charge = interactions ? Mathf.Max(spell, Near(altar, viewer) * .8f) : 0;
            int steps = Mathf.Max(1, Mathf.CeilToInt(dt * 100));
            for (int i = 0; i < steps; i++)
            {
                QingciElasticMotion.Spring(ref speed, ref speedV, gaze, 8, .72f, dt / steps);
                QingciElasticMotion.Spring(ref power, ref powerV, charge, 13, .48f, dt / steps);
            }
            time += dt;
            angle = Mathf.Repeat(angle + dt * (13 + 24 * speed), 360);
            spin = Mathf.Repeat(spin + dt * (22 + 58 * power), 360);
            // Rings, star and crescent share a frame so their mounting gaps stay constant.
            orbits.Pose(Quaternion.Euler(0, angle, 0));
            // The shell shader follows the same scaled clock. Keep the hover on the transform.
            float waveSpeed = orbMaterial.GetFloat(WaveSpeed);
            float shellTime = Time.time * waveSpeed + orbMaterial.GetFloat(TimeOffset);
            float bob = -.016f * Mathf.Cos(shellTime * (2f * Mathf.PI / 1.53f));
            orb.Pose(Quaternion.Euler(0, -angle * 2, 0), bob + .016f * speed,
                size: 1 + .025f * speed * Mathf.Sin(time * waveSpeed * 4));
            float wave = Mathf.Sin(time * 2.7f);
            crystal.Pose(Quaternion.Euler(3 * wave, spin, 4 * Mathf.Sin(time * 1.8f)),
                .027f * wave + .088f * power, size: 1 + .048f * power);
            for (int i = 0; i < stars.Length; ++i)
            {
                float phase = time * 3.2f + i * 2.0944f;
                float twinkle = Mathf.Pow(.5f + .5f * Mathf.Sin(phase), 3);
                stars[i].Pose(Quaternion.Euler(0, 0, 23 * Mathf.Cos(phase)),
                    .036f * Mathf.Sin(phase) + power * .069f, 1 + .18f * power,
                    .76f + .45f * twinkle + .2f * power);
            }
        }
    }
}
