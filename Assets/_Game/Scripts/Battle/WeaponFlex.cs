using UnityEngine;

namespace S.Battle
{
    // Secondary motion is applied to the shared QCM points before UV seams are expanded.
    // Each equipped weapon owns its history. Rigid grips and mechanical parts have zero weight.
    internal sealed class WeaponFlex
    {
        readonly float[] weights;
        readonly Vector3 probe;
        readonly bool lily;
        readonly float lipWeight;
        readonly Vector3 calyxRest;
        Vector3 previous, velocity, offset, rate, tip, tipRate;
        bool initialized;

        internal WeaponFlex(int id, Vector3[] rest, Vector3 muzzle)
        {
            lily = id == 8 && rest.Length == 2107;
            // Only a moving lip carries the port. Leaves, fins and tendrils do not.
            lipWeight = id == 4 && rest.Length == 3314 ? .36f : id == 10 && rest.Length == 2445 ? .26f : 0f;
            probe = lily ? new Vector3(0, .57f, .086f) : id == 6 ? Vector3.down * .11f : muzzle;
            if (lily) calyxRest = rest[134];
            weights = new float[rest.Length];
            for (int i = 0; i < rest.Length; i++)
                weights[i] = Weight(id, rest.Length, i, rest[i]);
        }

        static float Ramp(float start, float end, float value) =>
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(start, end, value));

        // The ranges are point islands of the shipped QCM3 files, not render vertex indices.
        // Check topology sizes so a new export cannot accidentally animate the grip.
        static float Weight(int id, int count, int i, Vector3 p)
        {
            switch (id)
            {
                case 1 when count == 2601: // Flute sprout and fin
                    if (i >= 158 && i < 243) return .09f * Ramp(.037f, .071f, p.y);
                    if (i >= 243 && i < 308) return .19f * Ramp(.16f, .204f, p.y);
                    break;
                case 2 when count == 1622: // Bud above the clamp
                    if (i >= 1436 && i < 1518) return .13f * Ramp(.178f, .218f, p.y);
                    break;
                case 3 when count == 3617: // Seed pod calyx
                    if (i >= 1890 && i < 2402) return .15f * Ramp(.046f, .103f, new Vector2(p.x, p.y - .085f).magnitude);
                    break;
                case 4 when count == 3314: // Five petals, leaving the core rigid
                    if (i >= 777 && i < 2722) return .36f * Ramp(.107f, .33f, p.z);
                    break;
                case 5 when count == 2233: // Fruit shoot, not the rotor
                    if (i >= 838 && i < 927) return .18f * Ramp(.20f, .25f, p.y);
                    break;
                case 6 when count == 2817: // Four jellyfish tendrils
                    if (i >= 2049) return Ramp(.055f, -.125f, p.y);
                    break;
                case 7 when count == 1235:
                    if (i < 263) return .24f * Ramp(.024f, .085f, Mathf.Abs(p.z - .01f));
                    break;
                case 8 when count == 2107:
                    if (i < 134 || (i >= 389 && i < 523)) return .22f * Ramp(.29f, .39f, p.y);
                    if (i >= 1865 || (i >= 298 && i < 389)) return Ramp(.396f, .566f, p.y);
                    break;
                case 9 when count == 2176: // Leaf ears
                    if (i < 99) return .23f * Ramp(.14f, .212f, p.y);
                    if (i < 198) return .21f * Ramp(.048f, -.015f, p.z);
                    break;
                case 10 when count == 2445: // Rear leaf and flower lip
                    if (i >= 1503 && i < 1718) return .16f * Ramp(.06f, .12f, p.y);
                    if (i < 1322) return .26f * Ramp(.34f, .48f, p.z);
                    break;
                case 11 when count == 2165:
                    if (i < 1248) return .4f * Ramp(.153f, .267f, p.y);
                    break;
                case 12 when count == 2020: // Four flexible tips around the conch nozzle
                    if (i < 480) return .23f * Ramp(.073f, .16f, new Vector2(p.x, p.y - .0834f).magnitude);
                    break;
            }
            return 0f;
        }

        internal void Reset()
        {
            initialized = false;
            velocity = offset = rate = tip = tipRate = Vector3.zero;
        }

        void Advance(Vector3 position, float dt)
        {
            var travel = position - previous;
            previous = position;
            if (!initialized || dt > .12f || travel.sqrMagnitude > .8f * .8f)
            {
                Reset();
                initialized = true;
                return;
            }

            // Respond to changes in world velocity, including turns around the player's wrist.
            // Constant travel has no drag. Substeps keep both springs stable at low frame rates.
            var next = Vector3.ClampMagnitude(travel / dt, 12f);
            rate -= Vector3.ClampMagnitude(next - velocity, 4f) * .52f;
            velocity = next;
            int steps = Mathf.CeilToInt(dt * 120f);
            float h = dt / steps;
            for (int i = 0; i < steps; i++)
            {
                rate -= (offset * 361f + rate * 21f) * h;
                offset = Vector3.ClampMagnitude(offset + rate * h, .049f);
                tipRate += ((offset - tip) * 225f - tipRate * 14f) * h;
                tip = Vector3.ClampMagnitude(tip + tipRate * h, .045f);
            }
        }

        internal void Apply(Transform pivot, float dt, Vector3[] points, ref Vector3 muzzle)
        {
            if (pivot.lossyScale.x < .9f) { Reset(); return; }
            // Fire can resample a second pose this frame. Reuse the displacement without advancing time.
            if (dt > 0f) Advance(pivot.TransformPoint(probe), dt);
            if (!initialized) return;
            var inv = Quaternion.Inverse(pivot.rotation);
            var bend = inv * offset;
            var follow = inv * tip;
            var drift = bend * .67f + follow * .33f;
            if (!lily)
            {
                muzzle += Vector3.LerpUnclamped(bend, follow, lipWeight * .64f) * lipWeight;
                for (int i = 0; i < points.Length; i++)
                {
                    float w = weights[i];
                    if (w > 0f) points[i] += Vector3.LerpUnclamped(bend, follow, w * .64f) * w;
                }
                return;
            }

            // The arch bends progressively from the staff. Above the bend the whole arch
            // rotates together, including its returning end, so the flower stays attached.
            var root = Vector3.up * .393f;
            var sideways = Vector3.ProjectOnPlane(bend, Vector3.up);
            var arch = Quaternion.FromToRotation(Vector3.up, Vector3.up + sideways * 3.6f);
            var lift = Vector3.up * (drift.y * .38f);
            var hinge = probe + (points[134] - calyxRest);
            var moved = root + arch * (hinge - root) + lift;
            var hang = Quaternion.FromToRotation(Vector3.down,
                Vector3.down + Vector3.ProjectOnPlane(follow, Vector3.up) * 5.2f);

            for (int i = 0; i < points.Length; i++)
            {
                var p = points[i];
                if ((i >= 134 && i < 298) || (i >= 1108 && i < 1865))
                    points[i] = moved + hang * (p - hinge); // calyx and flower
                else if (i >= 1865 || (i >= 298 && i < 389))
                    points[i] = Vector3.LerpUnclamped(p, root + arch * (p - root) + lift, weights[i]);
                else if (weights[i] > 0f)
                    points[i] += drift * weights[i];
            }
            muzzle = moved + hang * (muzzle - hinge);
        }
    }
}
