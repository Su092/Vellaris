using UnityEngine;
using S.Infrastructure.PhysicsQuery;

namespace S.Battle
{
    // Only the conch's own split spawns these. Modifier fragments keep their normal flight.
    internal sealed class ButterflyFlight
    {
        BattleEnemy host, target;
        internal const float RiseTime = .3f;
        const float LaunchBoost = 2f;
        const float SearchHalfHeight = 2f;
        internal static float TravelBudget(float speed, float life) =>
            speed * (life + Mathf.Min(RiseTime, life) * (LaunchBoost - 1f));
        float radius, phase, turn;
        bool rising;
        int index;
        Vector3 centre;

        internal void Begin(Vector3 origin, BattleEnemy source, int index, float range)
        {
            rising = true;
            centre = origin;
            host = source;
            target = null;
            radius = range;
            this.index = index;
            phase = index * 2.4f;
            turn = (index % 2 == 0 ? 1f : -1f) * (5.6f + index * .31f);
        }

        internal void Clear() => target = host = null;

        BattleEnemy Find(Vector3 point)
        {
            BattleEnemy nearest = null, fallback = null;
            float best = radius * radius;
            // The capsule gathers candidates. The flat caps and circular XZ footprint below
            // decide which aim points really lie in the vertical cylinder.
            var height = Vector3.up * SearchHalfHeight;
            using var hits = PhysicsQueryService.OverlapCapsule(point - height, point + height,
                radius, 1 << BattleSession.EnemyLayer);
            for (int i = 0; i < hits.Count; i++)
            {
                if (!hits.Buffer[i].TryGetComponent<BattleEnemy>(out var enemy) ||
                    !enemy.isActiveAndEnabled || enemy.IsDead || enemy.Hp <= 0f) continue;
                var aim = enemy.Aim;
                var delta = aim - point;
                if (Mathf.Abs(delta.y) > SearchHalfHeight) continue;
                float distance = delta.x * delta.x + delta.z * delta.z;
                if (distance > best || Physics.Linecast(point, aim, BattleSession.MapMask)) continue;
                if (enemy == host)
                {
                    fallback = enemy;
                    continue;
                }
                nearest = enemy;
                best = distance;
            }
            return nearest ? nearest : fallback;
        }

        internal static Vector3 LaunchHeading(Vector3 flat, int index, float t = 0f)
        {
            // Steep launch with a late crest keeps the original target within the 2 m vertical reach.
            float t3 = t * t * t;
            float pitch = (78f + 4f * Mathf.Sin(index * 2.4f)) * (1f - t3 * t3) * Mathf.Deg2Rad;
            return flat * Mathf.Cos(pitch) + Vector3.up * Mathf.Sin(pitch);
        }

        internal Vector3 Step(Vector3 point, Vector3 heading, float speed, float age, float dt)
        {
            // Keep the fan free of steering until it has cleared the point of impact.
            // Sample the rising arc at mid-step so the crest stays consistent across frame rates.
            bool crest = rising;
            if (rising)
            {
                float ascent = Mathf.Clamp(RiseTime - (age - dt), 0f, dt);
                float t = Mathf.Clamp01((age - dt + ascent * .5f) / RiseTime);
                var flat = Vector3.ProjectOnPlane(heading, Vector3.up).normalized;
                if (ascent > .000001f)
                {
                    float distance = speed * (dt + ascent * (LaunchBoost - 1f));
                    return LaunchHeading(flat, index, t) * distance;
                }
                rising = false;
                heading = flat;
                centre.y = point.y;
            }

            var next = Find(point);
            if (!next && target) centre = point;
            target = next;
            float beat = Mathf.Sin(age * 16f + phase);
            if (target)
            {
                var aim = target.Aim - point;
                aim.y += .075f * beat * Mathf.Clamp01(aim.magnitude - .4f);
                // Start the dive as the wings emerge, before outward momentum can carry us past the target.
                heading = crest ? aim.normalized : Vector3.RotateTowards(heading, aim.normalized, 14f * dt, 0f);
            }
            else
            {
                // A local turning circle, with a gentle correction after losing a moving target.
                var inward = centre - point;
                var flat = Vector3.ProjectOnPlane(heading, Vector3.up).normalized;
                flat = Quaternion.AngleAxis(turn * Mathf.Rad2Deg * dt, Vector3.up) * flat;
                float lift = Mathf.Clamp(.33f * beat + inward.y * 1.65f, -.55f, .55f);
                inward.y = 0f;
                if (inward.sqrMagnitude > 1.21f)
                    flat = Vector3.RotateTowards(flat, inward.normalized, 8f * dt, 0f);
                heading = (flat + Vector3.up * lift).normalized;
            }
            return heading * (speed * dt);
        }
    }
}
