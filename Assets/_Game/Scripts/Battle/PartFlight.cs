using System;
using System.Collections.Generic;
using S.Core;
using S.Infrastructure.PhysicsQuery;
using UnityEngine;

namespace S.Battle
{
    // One instance per flight. Reset also clears contacts when a pooled round is reused.
    internal sealed class PartFlight
    {
        const float HomingDegreesPerSecond = 100f;
        internal const float OrbitRadius = 12f;
        readonly HashSet<Collider> pierced = new HashSet<Collider>();
        BattleEnemy locked;

        public void Reset() { pierced.Clear(); locked = null; }

        internal static Vector3 TurnTowards(Vector3 forward, Vector3 desired, float dt)
        {
            if (desired.sqrMagnitude < 1e-10f) return forward;
            return Vector3.RotateTowards(forward, desired.normalized, HomingDegreesPerSecond * Mathf.Deg2Rad * dt, 0f);
        }

        public Vector3 Step(BattleSession game, Shot shot, Vector3 point, Vector3 forward, float speed, float dt)
        {
            switch (shot.Trajectory)
            {
                case Part.Homing:
                    locked = game.Track(locked, shot.Range);
                    if (locked) forward = TurnTowards(forward, locked.Aim - point, dt);
                    break;
                case Part.Guidance:
                    forward = game.Aim(point, shot.Range);
                    break;
                case Part.Orbit:
                    Vector3 centre = game.PlayerAimPosition;
                    Vector3 radial = Vector3.ProjectOnPlane(point - centre, Vector3.up);
                    if (radial.sqrMagnitude < .00001f) radial = game.transform.forward;
                    float step = shot.OrbitSpeed * dt;
                    Vector3 goal = centre + Quaternion.AngleAxis(step / OrbitRadius * Mathf.Rad2Deg, Vector3.up) * radial.normalized * OrbitRadius;
                    return Vector3.MoveTowards(point, goal, Mathf.Max(speed, shot.OrbitSpeed) * dt) - point;
            }
            return forward * speed * dt;
        }

        public bool Sweep(Vector3 start, float radius, Vector3 dir, float distance, int mask, int pierce,
            Action<RaycastHit, Vector3> contact)
        {
            if (pierce == 0)
            {
                if (!Physics.SphereCast(start, radius, dir, out var hit, distance, mask, QueryTriggerInteraction.Ignore))
                    return false;
                contact(hit, dir);
                return true;
            }

            using var scope = PhysicsQueryService.SphereCastSorted(start, radius, dir, distance, mask);
            for (int i = 0; i < scope.Count; i++)
            {
                var hit = scope.Buffer[i];
                if (pierced.Contains(hit.collider)) continue;
                contact(hit, dir);
                if (hit.collider.gameObject.layer != BattleSession.EnemyLayer || pierced.Count >= pierce) return true;
                pierced.Add(hit.collider);
            }
            return false;
        }
    }
}
