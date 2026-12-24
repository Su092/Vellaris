using UnityEngine;

namespace S.Battle
{
    // The arena's terrain is the support surface. Cover must never become a step.
    internal static class BubbleFlight
    {
        internal static Vector3 Heading(Vector3 aim, Vector3 fallback)
        {
            aim.y = 0f;
            if (aim.sqrMagnitude < .00001f) aim = Vector3.ProjectOnPlane(fallback, Vector3.up);
            return aim.sqrMagnitude > .00001f ? aim.normalized : Vector3.forward;
        }

        static Vector3 FollowFloor(MeshCollider terrain, Vector3 point, Vector3 heading, float distance,
            float radius, float time, float dt, out Vector4 contact)
        {
            var goal = point + heading * distance;
            var ray = new Ray(goal + Vector3.up * (radius + 1f), Vector3.down);
            if (terrain.Raycast(ray, out var floor, radius * 2f + 10f) && floor.normal.y > .55f)
            {
                // The trough below zero is absorbed by the membrane, not by the collider.
                const float period = 1.60f;
                const float skin = .022f;
                float hover = .25f - .32f * Mathf.Cos((time + .20f) * (2f * Mathf.PI / period));
                float clearance = radius / floor.normal.y;
                float target = floor.point.y + clearance + Mathf.Max(skin, hover);
                // Ease out of a low muzzle and down ledges, but clear rising terrain.
                float minimum = floor.point.y + clearance + skin;
                float lift = Mathf.Min(minimum, point.y + distance * 1.6f);
                goal.y = Mathf.Max(lift, Mathf.MoveTowards(point.y, target, 3.2f * dt));
                float gap = (goal.y - floor.point.y) * floor.normal.y - radius;
                bool landed = gap <= skin + .001f && hover < skin;
                contact = new Vector4(floor.normal.x, floor.normal.y, floor.normal.z, landed ? 1f : 0f);
            }
            else
            {
                contact = Vector4.zero;
            }
            return goal;
        }

        internal static bool Advance(MeshCollider terrain, ref Vector3 point, ref Vector3 heading,
            float travel, float radius, float age, float dt, out Vector4 contact,
            out Vector3 impact)
        {
            contact = Vector4.zero;
            impact = Vector3.zero;
            int samples = Mathf.Max(1, Mathf.CeilToInt(travel / .32f));
            float slice = dt / samples;
            for (int i = 0; i < samples; i++)
            {
                float time = age - (samples - i - 1) * slice;
                float remaining = travel / samples;
                float seconds = slice;
                // Spend the remainder of a step along the reflected path. Bound retries in corners.
                for (int cast = 0; cast < 4; cast++)
                {
                    var goal = FollowFloor(terrain, point, heading, remaining, radius,
                        time, seconds, out contact);
                    var delta = goal - point;
                    float distance = delta.magnitude;
                    if (distance < .000001f) break;
                    if (!Physics.SphereCast(point, radius, delta / distance, out var wall, distance,
                        BattleSession.MapMask, QueryTriggerInteraction.Ignore))
                    {
                        point = goal;
                        break;
                    }

                    // Walkable floor seams must not reverse the projectile.
                    if (wall.collider == terrain && wall.normal.y > .55f)
                    {
                        var raised = delta + Vector3.up * .09f;
                        if (!Physics.SphereCast(point, radius, raised.normalized, out wall, raised.magnitude,
                            BattleSession.MapMask, QueryTriggerInteraction.Ignore))
                        {
                            point += raised;
                            contact.w = 0f;
                            break;
                        }
                        delta = raised;
                        distance = delta.magnitude;
                        if (wall.collider == terrain && wall.normal.y > .55f) break;
                    }

                    float fraction = Mathf.Clamp01(wall.distance / distance);
                    point += delta * fraction;
                    // Reflect the horizontal bearing. A grazing roof or flat ledge only clips Y.
                    var normal = Vector3.ProjectOnPlane(wall.normal, Vector3.up);
                    if (normal.sqrMagnitude < .0001f)
                    {
                        var slide = heading * (remaining * (1f - fraction));
                        if (slide.sqrMagnitude > .0000001f && !Physics.SphereCast(point, radius,
                            heading, out _, slide.magnitude, BattleSession.MapMask,
                            QueryTriggerInteraction.Ignore)) point += slide;
                        contact.w = 0f;
                        break;
                    }
                    normal.Normalize();
                    if (Vector3.Dot(heading, normal) < 0f)
                    {
                        heading = Vector3.Reflect(heading, normal).normalized;
                        impact = -normal;
                    }
                    point += normal * .001f;
                    remaining *= 1f - fraction;
                    seconds *= 1f - fraction;
                    if (remaining < .00001f) break;
                }
            }
            return impact.sqrMagnitude > .5f;
        }
    }
}
