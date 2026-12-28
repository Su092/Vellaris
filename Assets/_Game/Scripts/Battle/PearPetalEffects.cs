using UnityEngine;

namespace S.Battle
{
    internal static class PearPetalEffects
    {
        // Keep the centre shot and distribute the other petals around the aim axis.
        internal static Vector3 Direction(Quaternion aim, int index, int count, float fullAngle)
        {
            if (index == 0) return aim * Vector3.forward;
            float edge = Mathf.Cos(fullAngle * .5f * Mathf.Deg2Rad);
            float z = Mathf.Lerp(1f, edge, (float)index / (count - 1));
            float r = Mathf.Sqrt(Mathf.Max(0f, 1f - z * z));
            float phase = (index * 137.50776f + 17f) * Mathf.Deg2Rad;
            float x = r * Mathf.Cos(phase);
            float y = r * Mathf.Sin(phase);
            // Lift only the lower half towards the aim plane. Shallow rays level out,
            // steep ones still travel down, and no ray leaves the configured cone.
            if (y < 0f) y = Mathf.Min(0f, y + .5f * r);
            return aim * new Vector3(x, y, z).normalized;
        }

        // Mesh local XY is the glazed face. Tilt it without steering the collision sweep.
        internal static void Pose(Transform pose, int index, float radius, float age, float left, int variant)
        {
            float phase = index * 2.4f + variant * .74f;
            float turn = variant * 24f + age * (1f + .16f * variant) * ((index & 1) == 0 ? 255f : -215f);
            pose.rotation *= Quaternion.AngleAxis(index * 137.5f + turn, Vector3.forward)
                * Quaternion.Euler(22f * Mathf.Cos(phase + 13f * age), 32f + 26f * Mathf.Sin(phase + 17f * age), 0f);
            float end = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(left / .066f));
            float aspect = 1f + .14f * variant;
            pose.localScale = new Vector3(aspect, 1f / aspect, 1f) * (radius * (1.92f + .14f * variant) * end);
        }

        internal static void Flash(SpecialAmmoPresentation art, Vector3 point, Quaternion aim)
        {
            for (int i = 0; i < 7; i++)
            {
                float angle = i * (360f / 7f);
                var rot = aim * Quaternion.Euler(0f, 0f, angle) * Quaternion.Euler(0f, 23f + 7f * (i % 2), 0f);
                Vector3 dir = rot * Vector3.forward;
                art.Play("IvoryShard", point + dir * .11f, rot, .062f, .083f,
                    .65f, 1f, dir * (.26f + .047f * (i % 3)));
            }
        }
    }
}
