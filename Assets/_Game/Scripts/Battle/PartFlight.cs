using S.Core;
using UnityEngine;

namespace S.Battle
{
    // The first P40 carries the rising trail. Its companions unfold from the flash,
    // travel along individual rays, then curl gently before seeking starts.
    internal readonly struct FireworkBurst
    {
        internal const float Duration = 1.5f, Pop = .38f;
        internal readonly float Release;
        internal readonly Vector3 Center;
        readonly Vector3 origin, radial, lane;
        internal float Phase => Mathf.Atan2(radial.z, radial.x);
        readonly float length, radius, tilt, bend, rate;

        internal FireworkBurst(Vector3 origin, Vector3 radial, bool indoors, int index, System.Random random,
            Vector3 lane = default)
        {
            this.origin = origin;
            this.radial = radial;
            this.lane = lane;
            bool lead = index == 0;
            float Sample(float low, float high) => Mathf.Lerp(low, high, (float)random.NextDouble());

            // Heights are relative to the muzzle. The highest spark reaches 70% of the
            // previous crown (5.20 m under the rafters, 10.47 m in the open).
            float peak = indoors ? 3.64f : 7.33f;
            float lift = indoors ? 2.50f : 4.25f;
            Center = origin + Vector3.up * lift;
            Release = Pop + (lead ? 0f : Sample(0f, .105f));
            float height = peak - (lead ? 0f : indoors ? Sample(0f, .105f) : Sample(0f, 1.55f));
            radius = indoors ? Sample(.085f, .165f) : Sample(.52f, 1.18f);
            float reach = lead ? 2f * radius : indoors ? Sample(.92f, 3.12f) : Sample(2.45f, 6.65f);
            if (indoors && Physics.Raycast(origin + Vector3.up, radial, out var wall, reach + .35f,
                    BattleSession.MapMask, QueryTriggerInteraction.Ignore))
                reach = Mathf.Min(reach, Mathf.Max(2f * radius, wall.distance - .35f));

            // Join the ejection ray to an arc at its tangent. In the low room let the
            // last few degrees roll down the firing lane to clear the front rail.
            float x = reach - radius, y = height - lift - radius;
            length = Mathf.Sqrt(x * x + y * y - radius * radius);
            tilt = Mathf.Max(0f, Mathf.Atan2(x, y) - Mathf.Atan2(radius, length));
            float turn = Mathf.PI - tilt + (lane.sqrMagnitude > 0f ? 13f * Mathf.Deg2Rad : 0f);
            // Even the shortest ray must enter the arc moving forward, without accelerating.
            float straight = (Duration - Release) * length / (length + radius * turn);
            bend = Mathf.Min(Release + Mathf.Min(Sample(.33f, .64f), straight),
                Duration - turn / (PartFlight.FireworkTurn * Mathf.Deg2Rad));
            rate = turn / (Duration - bend);
        }

        internal Vector3 Position(float time, out Vector3 forward)
        {
            if (time <= Release)
            {
                float t = Mathf.Min(time / Pop, 1f);
                float heading = tilt * (time / Release);
                forward = radial * Mathf.Sin(heading) + Vector3.up * Mathf.Cos(heading);
                return Vector3.LerpUnclamped(origin, Center, t * (1.8f - .8f * t));
            }

            // The initial impulse slows to the drift speed instead of stopping at the edge.
            float u = Mathf.Min(1f, (time - Release) / (bend - Release));
            float coast = radius * rate * (bend - Release);
            float distance = length * u + (length - coast) * u * (1f - u);
            float angle = tilt + rate * Mathf.Max(0f, time - bend);
            float sin = Mathf.Sin(angle), cos = Mathf.Cos(angle);
            float dx = distance * Mathf.Sin(tilt) + radius * (Mathf.Cos(tilt) - cos);
            float dy = distance * Mathf.Cos(tilt) + radius * (sin - Mathf.Sin(tilt));
            forward = radial * sin + Vector3.up * cos;
            var point = Center + radial * dx + Vector3.up * dy;
            if (angle <= Mathf.PI) return point;

            // Once vertical, continue the arc in the lane's plane instead of folding inward.
            forward = -lane * sin + Vector3.up * cos;
            return point + (radial + lane) * (radius * (1f + cos));
        }
    }

    // Reset target tracking before reusing a pooled projectile.
    internal sealed class PartFlight
    {
        const float HomingDegreesPerSecond = 100f;
        internal const float FireworkTurn = 240f;
        internal const float OrbitRadius = 6.6f;
        BattleEnemy locked;
        float seekIn;

        Vector3 splitStart, splitEnd;
        float splitHeight, splitProgress, splitDuration;

        internal static Vector3 SplitPoint(Vector3 start, Vector3 end, float height, float t) =>
            Vector3.Lerp(start, end, t) + Vector3.up * (4f * height * t * (1f - t));

        internal void BeginSplit(Vector3 start, Vector3 end, float height, float duration)
        {
            splitStart = start;
            splitEnd = end;
            splitHeight = height;
            splitDuration = duration;
            splitProgress = 0f;
        }

        public void Reset(BattleEnemy initialTarget = null)
        {
            locked = initialTarget;
            seekIn = 0f;
            splitDuration = 0f;
        }

        internal static Vector3 TurnTowards(Vector3 forward, Vector3 desired, float dt, float degreesPerSecond = HomingDegreesPerSecond)
        {
            if (desired.sqrMagnitude < 1e-10f) return forward;
            return Vector3.RotateTowards(forward, desired.normalized, degreesPerSecond * Mathf.Deg2Rad * dt, 0f);
        }

        internal static Vector3 SummonOrbitOffset(Vector3 radial, Vector3 fallback, float travel) =>
            OrbitOffset(radial, fallback, travel, OrbitRadius * .5f);

        static Vector3 OrbitOffset(Vector3 radial, Vector3 fallback, float travel, float radius)
        {
            radial.y = 0f;
            if (radial.sqrMagnitude < .00001f) radial = fallback;
            return Quaternion.AngleAxis(travel / radius * Mathf.Rad2Deg, Vector3.up) * radial.normalized * radius;
        }

        Vector3 SteerFirework(BattleSession game, Vector3 point, Vector3 forward, float radius, float dt)
        {
            if (locked && (!locked.isActiveAndEnabled || locked.IsDead || locked.Hp <= 0f ||
                (locked.Aim - point).sqrMagnitude > radius * radius)) locked = null;
            seekIn -= dt;
            if (!locked && seekIn <= 0f)
            {
                locked = game.Combat.Nearest(point, radius);
                // OverlapSphere can return a collider whose centre is beyond the search radius.
                if (locked && (locked.Aim - point).sqrMagnitude > radius * radius) locked = null;
                seekIn = locked ? 0f : .12f;
            }
            if (locked) return TurnTowards(forward, locked.Aim - point, dt, FireworkTurn);

            // Circle at altitude between searches instead of flying out of the arena.
            var horizontal = new Vector3(forward.x, 0f, forward.z);
            if (horizontal.sqrMagnitude < .00001f) horizontal = Vector3.forward;
            return TurnTowards(forward, Quaternion.AngleAxis(120f * dt, Vector3.up) * horizontal, dt, FireworkTurn);
        }

        public Vector3 Step(BattleSession game, Shot shot, Vector3 point, Vector3 forward, float speed, float dt)
        {
            // Only this flight uses the split arc. Returns retain the core's trajectory.
            if (splitDuration > 0f)
            {
                if (locked && locked.isActiveAndEnabled && !locked.IsDead &&
                    (locked.Aim - splitStart).sqrMagnitude <= 36f) splitEnd = locked.Aim;
                splitProgress = Mathf.Min(1f, splitProgress + dt / splitDuration);
                return SplitPoint(splitStart, splitEnd, splitHeight, splitProgress) - point;
            }
            switch (shot.Trajectory)
            {
                case Part.Homing:
                    if (shot.Kind == Part.Fireworks)
                        return SteerFirework(game, point, forward, shot.SeekRadius, dt) * (speed * dt);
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
                    Vector3 goal = centre + OrbitOffset(point - centre, game.transform.forward, shot.OrbitSpeed * dt, OrbitRadius);
                    return Vector3.MoveTowards(point, goal, Mathf.Max(speed, shot.OrbitSpeed) * dt) - point;
            }
            return forward * speed * dt;
        }
    }
}
