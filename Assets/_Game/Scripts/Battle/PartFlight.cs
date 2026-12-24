using S.Core;
using UnityEngine;

namespace S.Battle
{
    // Reset target tracking before reusing a pooled projectile.
    internal sealed class PartFlight
    {
        const float HomingDegreesPerSecond = 100f;
        internal const float OrbitRadius = 3f;
        BattleEnemy locked;

        public void Reset(BattleEnemy initialTarget = null) => locked = initialTarget;

        internal static Vector3 TurnTowards(Vector3 forward, Vector3 desired, float dt)
        {
            if (desired.sqrMagnitude < 1e-10f) return forward;
            return Vector3.RotateTowards(forward, desired.normalized, HomingDegreesPerSecond * Mathf.Deg2Rad * dt, 0f);
        }

        public Vector3 Step(BattleSession game, Shot shot, Vector3 point, Vector3 forward, float speed, float dt)
        {
            switch (shot.Trajectory)
            {
                case Part.Split:
                    // A split round may follow its original local target, never acquire a distant one.
                    if (locked && locked.isActiveAndEnabled && !locked.IsDead)
                    {
                        var toTarget = locked.Aim - point;
                        if (toTarget.sqrMagnitude > .0001f) forward = toTarget.normalized;
                    }
                    break;
                case Part.Homing:
                    if (shot.Fragment)
                    {
                        if (!locked || locked.IsDead || !locked.isActiveAndEnabled)
                            locked = game.Combat.Nearest(point, shot.Range);
                        if (locked) return Vector3.RotateTowards(forward, (locked.Aim - point).normalized,
                            12f * dt, 0f) * speed * dt;
                    }
                    else if (shot.SummonerId != 0)
                    {
                        // A mushroom can be firing behind the player, outside the camera cone.
                        if (!locked || !locked.isActiveAndEnabled || locked.IsDead)
                            locked = game.Combat.Nearest(point, shot.Range);
                    }
                    else locked = game.Track(locked, shot.Range);
                    if (locked) forward = TurnTowards(forward, locked.Aim - point, dt);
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
    }
}
