using UnityEngine;

namespace S.Battle
{
    // Direction is the travel of the blow in world space, from source to victim.
    // Keep it independent of facing changes, clip interruptions and motor knockback.
    internal struct HitReaction
    {
        Vector3 start, peak, current;
        float age;

        internal bool Active => peak != Vector3.zero;

        internal static float Strength(DamageKind kind) => kind switch
        {
            DamageKind.Critical or DamageKind.Blast or DamageKind.Collision => 1.22f,
            DamageKind.Gravity or DamageKind.Trail or DamageKind.Magnet => .48f,
            _ => 1f
        };

        internal static Vector3 Planar(Vector3 direction)
        {
            direction.y = 0f;
            return direction.sqrMagnitude < .0001f ? Vector3.zero : direction.normalized;
        }

        internal void Strike(Vector3 direction, float strength = 1f)
        {
            // A burn tick or a vertical hit can still compress the rig. It must
            // neither invent a side nor cancel a concurrent directional reaction.
            var push = Planar(direction);
            if (push == Vector3.zero) return;
            start = current;
            peak = push * strength;
            age = 0f;
        }

        internal Vector3 Sample(Transform frame, float dt)
        {
            if (!Active) return Vector3.zero;
            const float rise = .055f, settle = .26f;
            age += Mathf.Min(dt, .1f);
            if (age >= settle)
            {
                this = default;
                return Vector3.zero;
            }
            current = age < rise
                ? Vector3.Lerp(start, peak, Mathf.SmoothStep(0f, 1f, age / rise))
                : peak * Mathf.SmoothStep(1f, 0f, (age - rise) / (settle - rise));
            return frame.InverseTransformDirection(current);
        }

        // Positive pitch takes the chest forward, negative roll takes it right.
        internal static Vector3 Tilt(Vector3 local) => new Vector3(local.z, 0f, -local.x);
    }
}
