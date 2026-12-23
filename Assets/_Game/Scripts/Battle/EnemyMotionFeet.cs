using S.Player;
using UnityEngine;

namespace S.Battle
{
    internal sealed partial class EnemyMotion
    {
        const float SoleClearance = .003f;
        readonly Transform[] skinBones;
        readonly Foot[] feet;
        readonly MeshCollider terrain;
        readonly float footprint;
        Pose levelPose;
        bool onSurface;
        Plane patch;
        Vector3 patchCentre;
        float relief;

        // The ankle and knee keep their original sockets. A two-link leg
        // folds in its bind plane while the paw follows the planted goal.
        sealed class Foot
        {
            readonly Joint leg, knee, ankle;
            readonly Vector3 hinge;
            readonly float restBend;
            float tuck, tuckRate;
            readonly Vector3 axis, outwards, forward, lateral;
            readonly bool left;
            readonly float delay, length, swingLimit;
            bool planted;
            Vector3 anchor, correction, swingDirection, swingRate;
            int soleIndex = -1;
            Vector2 lever;
            float elevation, liftRate;

            internal Foot(Joint ankle, bool tripod, bool pincer)
            {
                this.ankle = ankle;
                knee = ankle.parent.part == Part.Knee ? ankle.parent : null;
                leg = knee != null ? knee.parent : ankle.parent;
                var inverse = Quaternion.Inverse(leg.parent.origin.rotation);
                axis = inverse * (ankle.origin.position - leg.origin.position).normalized;
                if (knee != null)
                {
                    var upperAxis = inverse * (knee.origin.position - leg.origin.position).normalized;
                    hinge = Vector3.Cross(axis, upperAxis).normalized;
                    restBend = Vector3.Angle(axis, upperAxis);
                }
                forward = Quaternion.Inverse(leg.parent.origin.rotation) * Vector3.forward;
                lateral = Quaternion.Inverse(leg.parent.origin.rotation) * Vector3.right * ankle.side;
                length = Vector3.Distance(ankle.origin.position, leg.origin.position);
                outwards = Vector3.ProjectOnPlane(ankle.origin.position, Vector3.up).normalized;
                swingLimit = pincer ? 25f : tripod ? 31f : 26f;
                left = ankle.side < 0;
                if (tripod)
                {
                    // One foot every third of a cycle. The source right foot is
                    // already half a cycle behind the left.
                    left = ankle.centre || left;
                    delay = ankle.centre ? 0f : left ? 1f / 3f : 1f / 6f;
                }
                else if (pincer)
                {
                    // The middle leg supports the opposite front and rear legs.
                    if (ankle.middle) left = !left;
                    delay = ankle.rear ? .042f : ankle.middle ? .019f : 0f;
                }
                else delay = left ? 0f : .5f;
            }

            // The support footprint is fixed in the bind pose. Precompute the
            // least-squares pitch and roll contribution of each sole once.
            internal static void BindStance(Foot[] feet, EnemySole[] soles, Transform[] bones)
            {
                var centre = Vector3.zero;
                foreach (var f in feet)
                {
                    for (int i = 0; i < soles.Length; ++i)
                        if (bones[soles[i].bone] == f.ankle.bone) f.soleIndex = i;
                    if (f.soleIndex < 0) return;
                    centre += soles[f.soleIndex].centre;
                }
                centre /= feet.Length;
                float xx = 0f, xz = 0f, zz = 0f;
                foreach (var f in feet)
                {
                    var p = soles[f.soleIndex].centre - centre;
                    xx += p.x * p.x;
                    xz += p.x * p.z;
                    zz += p.z * p.z;
                }
                float area = xx * zz - xz * xz;
                if (area <= 1e-9f) return;
                foreach (var f in feet)
                {
                    var p = soles[f.soleIndex].centre - centre;
                    f.lever = new Vector2(p.z * xx - p.x * xz, p.z * xz - p.x * zz) / area;
                }
            }

            internal Vector2 Tilt(EnemyMotion m, float pivot, float scale)
            {
                if (soleIndex < 0) return Vector2.zero;
                float sole = m.spec.soles[soleIndex].LowestY(m.skinBones);
                return lever * ((sole - pivot) / scale - elevation);
            }

            internal void Reset()
            {
                planted = false;
                anchor = correction = swingRate = Vector3.zero;
                swingDirection = axis;
                elevation = liftRate = tuck = tuckRate = 0f;
            }

            internal void Place(EnemyMotion m, float dt, Gesture g)
            {
                var model = m.model;
                var hip = leg.bone;
                hip.SetLocalPositionAndRotation(leg.rest.position, leg.rest.rotation);
                if (knee != null) knee.bone.localRotation = knee.rest.rotation;
                Vector3 step;
                if (m.feet.Length == 4)
                {
                    // Walk: roughly 60% stance and 40% swing. The next paw
                    // takes off before this paw lands. Trot: diagonal support.
                    // Broad toes roll off later than narrow ones. Phase the
                    // ankle targets so that the visible toe clearances alternate.
                    float spacing = m.spec.boss ? .224f : .265f;
                    float lead = ankle.rear ? 0f : Mathf.Lerp(spacing, .5f, m.trot);
                    float p = Mathf.Repeat(m.pose.StridePhase - delay - lead, 1f);
                    float swingTime = Mathf.Lerp(ankle.rear ? .415f : .39f, .485f, m.trot);
                    float u = Mathf.Clamp01(p / swingTime);
                    float arc = 4f * u * (1f - u);
                    float stroke = p < swingTime ? Ease(0f, 1f, u) : (1f - p) / (1f - swingTime);
                    step = m.strideDirection * ((stroke * 2f - 1f) * (ankle.rear ? .059f : .065f));
                    step.y = .067f * arc * (1.13f - .26f * u);
                }
                else step = m.pose.Step(left, m.feet.Length == 2 ? 0f : delay);
                float gait = (1f - Mathf.Clamp01(g.load + g.strike + g.flinch)) * m.pose.Run;
                float lift = (m.feet.Length == 4 ? Mathf.Clamp01(step.y / .067f) : Ease(.008f, .064f, step.y)) * gait;
                var offset = new Vector3(step.x * 5.6f, 0, step.z * 6.6f) * gait;
                if (knee != null)
                {
                    // Move the paw forward under a folding knee instead of
                    // throwing the whole straight leg sideways to clear the floor.
                    // The new guard has long, broad forepaws and very short hind legs.
                    // Reduce their overlap while letting the hind pair follow through.
                    if (m.spec.boss) offset *= ankle.rear ? .93f : .76f;
                    offset *= m.plated ? .78f : m.tripod ? .88f : 1f;
                    offset += (outwards * .048f + Vector3.up * .09f) * lift;
                }
                else offset += (outwards * (m.feet.Length == 4 ? .17f : .31f) + Vector3.up * .32f) * lift;
                if (!ankle.rear && !ankle.middle)
                {
                    float lead = ankle.side == m.lungeSide ? 1f : .52f;
                    offset.z += .39f * lead * g.strike;
                    offset.y += .28f * lead * g.load;
                }
                var floor = m.onSurface ? Vector2.zero : m.pose.Floor;
                float slope = ankle.centre ? (floor.x + floor.y) * .5f : ankle.side < 0 ? floor.x : floor.y;
                if (m.feet.Length >= 3) slope -= (floor.x + floor.y) * .5f;
                float clearance = slope * m.height + lift * Mathf.Min(.28f * length, (m.plated ? .036f : .043f) * m.height);
                var rest = model.TransformPoint(ankle.origin.position);
                var carried = hip.parent.TransformPoint(leg.rest.position + axis * length);
                var world = Vector3.Lerp(carried, rest, .32f) +
                    model.TransformVector(offset * length + Vector3.up * (slope * m.height));
                bool contact = lift < .24f && gait > .5f;
                var goal = QingciElasticMotion.Plant(world, contact, lift, 1f - Mathf.Exp(-18f * dt),
                    length * .135f * model.lossyScale.y, ref planted, ref anchor, ref correction);

                // Solve in the parent's frame so non-uniform squash never stretches
                // the shin. Release the plant at the swing limit, even on hard turns.
                var direction = hip.parent.InverseTransformPoint(goal) - leg.rest.position;
                if (m.feet.Length >= 3)
                {
                    // A splayed leg can reach a planted point by pivoting around
                    // the vertical, with no change of length. Use the remaining
                    // arc to clear the ground on the return stroke.
                    var up = hip.parent.InverseTransformDirection(Vector3.up);
                    float drop = ((hip.position.y - m.bounce.position.y) / m.bounce.lossyScale.y
                        - ankle.origin.position.y - slope * m.height) / length;
                    drop = Mathf.Clamp(drop - lift * (knee != null ? .045f : .235f), .28f, 1f);
                    var flat = Vector3.ProjectOnPlane(direction.normalized, up);
                    float radius = Mathf.Sqrt(1f - drop * drop);
                    var arc = flat * Mathf.Min(1.8f, radius / Mathf.Max(.001f, flat.magnitude)) - up * drop;
                    float strength = Mathf.Lerp(.39f, .96f, 1f - Ease(.79f, .998f, drop));
                    direction = Vector3.Lerp(direction.normalized, arc, strength * (1f - Mathf.Abs(g.power)));
                }
                // Filter the direction and the intended clearance together so a
                // plant release cannot snap the foot or rock the body for one frame.
                direction.Normalize();
                if (m.spec.boss)
                {
                    // A sideways sprint must not fold the wide forepaws inward
                    // under the chest. Keep their outward reach unrestricted.
                    float across = Vector3.Dot(axis - direction, lateral);
                    if (across > 0f)
                    {
                        const float room = .155f;
                        float inward = across * room / Mathf.Sqrt(across * across + room * room);
                        direction = (direction + lateral * (across - inward)).normalized;
                    }
                }
                if (m.pincer || m.spec.boss)
                {
                    // Adjacent rows overlap in a tight turn if each chases its
                    // entire plant. Ease only the travel towards another foot.
                    float inward = Vector3.Dot(direction - axis, forward);
                    if (ankle.middle || (ankle.rear ? inward > 0f : inward < 0f))
                    {
                        float room = m.pincer ? .19f : .16f;
                        float travel = inward * room / Mathf.Sqrt(room * room + inward * inward);
                        direction = (direction + forward * (travel - inward)).normalized;
                    }
                }
                int count = Mathf.CeilToInt(dt * 120f);
                float frequency = m.tripod ? 33f : 42f;
                float fold = knee == null ? 0f : lift * (m.pincer ? .14f : m.spec.boss ? .12f : .16f)
                    + .035f * g.load + .028f * g.flinch;
                for (int i = 0; i < count; ++i)
                {
                    float h = dt / count;
                    QingciElasticMotion.Spring(ref swingDirection, ref swingRate, direction, frequency, .78f, h);
                    if (knee != null)
                        QingciElasticMotion.Spring(ref tuck, ref tuckRate, fold, frequency, .82f, h);
                    QingciElasticMotion.Spring(ref elevation, ref liftRate, clearance, frequency, .78f, h);
                }
                var swing = Quaternion.RotateTowards(Quaternion.identity,
                    Quaternion.FromToRotation(axis, swingDirection), swingLimit);
                if (knee == null) hip.localRotation = swing * leg.rest.rotation;
                else
                {
                    // Both segments have equal length. Their opposite rotations
                    // reduce reach by cos(bend) without ever stretching a bone.
                    float bend = Mathf.Acos(Mathf.Cos(restBend * Mathf.Deg2Rad) *
                        (1f - Mathf.Clamp(tuck, 0f, .20f))) * Mathf.Rad2Deg;
                    var flex = Quaternion.AngleAxis(bend - restBend, hinge);
                    hip.localRotation = swing * flex * leg.rest.rotation;
                    knee.bone.localRotation = Quaternion.Inverse(leg.rest.rotation) *
                        Quaternion.Inverse(flex * flex) * leg.rest.rotation * knee.rest.rotation;
                }
                float roll = lift * (m.plated ? .32f : m.spec.boss ? .38f : 1f);
                var toe = Quaternion.Euler(-step.z * 190f * roll, 0, -step.x * 140f * roll);
                var target = Quaternion.Inverse(ankle.bone.parent.rotation) * model.rotation * toe * ankle.origin.rotation;
                ankle.bone.SetLocalPositionAndRotation(ankle.rest.position,
                    Quaternion.RotateTowards(ankle.rest.rotation, target, 24f));
            }
        }

        // Level the supporting feet together after the individual reach limits
        // have been applied. Subtract the intended lift so the swing survives.
        void BalanceFeet(Gesture g)
        {
            var tilt = Vector2.zero;
            float pivot = bounce.position.y, scale = bounce.lossyScale.y;
            foreach (var foot in feet) tilt += foot.Tilt(this, pivot, scale);
            float hold = 1f - Mathf.Clamp01(g.load + g.strike + g.flinch);
            tilt = Vector2.ClampMagnitude(tilt * Mathf.Rad2Deg, 7f) * (.93f * hold);
            core.angle += new Vector3(tilt.x, 0, tilt.y);
            core.Turn(core.angle);
        }

        void Ground(Gesture g)
        {
            if (spec.soles.Length == 0) return;
            float floor = float.PositiveInfinity;
            foreach (var sole in spec.soles) floor = Mathf.Min(floor, sole.LowestY(skinBones));
            float clearance = floor - model.position.y;
            float unit = height * model.lossyScale.y;
            var floorOffsets = onSurface ? Vector2.zero : pose.Floor;
            float slope = soft ? (floorOffsets.x + floorOffsets.y) * .5f : Mathf.Min(floorOffsets.x, floorOffsets.y);
            float contact = Mathf.Min(0f, slope) * unit;
            float target;
            if (soft || cobra) target = contact;
            else if (floating) target = Mathf.Clamp(clearance, 0f, (.15f + .055f * g.flinch) * unit);
            else if (feet.Length >= 3) target = contact;
            else target = Mathf.Clamp(clearance, contact, 0f);
            float correction = target - clearance;
            if (Mathf.Abs(correction) > .0001f) bounce.position += Vector3.up * correction;
        }

        void AlignToSurface(Plane surface)
        {
            var pivot = model.position;
            surface = TerrainPatch(pivot, surface);
            float y = Mathf.Clamp(-surface.GetDistanceToPoint(pivot) / surface.normal.y, -.10f, .10f);
            var tilt = Quaternion.FromToRotation(Vector3.up, surface.normal);
            var offset = tilt * (bounce.position - pivot);
            bounce.SetPositionAndRotation(pivot + offset + Vector3.up * (y + SoleClearance), tilt * bounce.rotation);
            if (!dying && (relief > .0006f || (spec.boss && terrain && surface.normal.y < .999f)))
                SettleOnSeam(surface);
        }

        // A wide stance may straddle two triangles. Estimate the slope across
        // the footprint so changes of triangle do not snap the entire rig.
        Plane TerrainPatch(Vector3 pivot, Plane centre)
        {
            if (!terrain || footprint <= .001f) return centre;
            if (patch.normal.y > 0f && (pivot - patchCentre).sqrMagnitude < .0004f) return patch;
            float r = footprint * model.lossyScale.y;
            float span = .26f + .65f * r;
            bool Height(Vector3 axis, out float y)
            {
                var ray = new Ray(pivot + r * axis + span * Vector3.up, Vector3.down);
                bool found = terrain.Raycast(ray, out var hit, 2f * span);
                y = hit.point.y;
                return found && hit.normal.y > .7f;
            }
            patchCentre = pivot;
            relief = 0f;
            if (!Height(Vector3.left, out float l) || !Height(Vector3.right, out float rgt) ||
                !Height(Vector3.forward, out float f) || !Height(Vector3.back, out float b))
                return patch = centre;
            var normal = new Vector3(l - rgt, 2f * r, b - f).normalized;
            if (normal.y < .7f) return patch = centre;
            float y0 = pivot.y - centre.GetDistanceToPoint(pivot) / centre.normal.y;
            float across = (l + rgt) * .5f, along = (f + b) * .5f;
            relief = Mathf.Max(Mathf.Abs(across - y0), Mathf.Abs(along - y0));
            pivot.y = Mathf.Max(y0, (across + along) * .5f);
            return patch = new Plane(normal, pivot);
        }

        void SettleOnSeam(Plane surface)
        {
            // At a crest or trough the centre plane alone can put a toe below
            // the next triangle. Correct only the base, preserving airborne legs.
            float gap = float.PositiveInfinity;
            foreach (var sole in spec.soles)
            {
                var p = sole.LowestPoint(skinBones, surface.normal);
                if (surface.GetDistanceToPoint(p) > .065f) continue;
                var ray = new Ray(p + Vector3.up * .2f, Vector3.down);
                if (!terrain.Raycast(ray, out var hit, .45f) || hit.normal.y < .7f) continue;
                gap = Mathf.Min(gap, p.y - hit.point.y);
                if (!spec.boss) continue;
                // A broad paw can span the entire seam even if its centre
                // still rests on the first triangle. Sample its four margins.
                for (int i = 0; i < 4; i++)
                {
                    var axis = i < 2 ? model.right : model.forward;
                    var edge = sole.LowestPoint(skinBones, surface.normal + axis * (i % 2 == 0 ? .19f : -.19f));
                    if ((edge - p).sqrMagnitude < .0001f) continue;
                    var probe = new Ray(edge + Vector3.up * .2f, Vector3.down);
                    if (terrain.Raycast(probe, out var edgeHit, .45f) && edgeHit.normal.y > .7f)
                        gap = Mathf.Min(gap, edge.y - edgeHit.point.y);
                }
            }
            // Leave room for a broad toe that straddles the triangle edge.
            float allowance = Mathf.Min(relief, .012f * footprint * model.lossyScale.y);
            if (gap < float.PositiveInfinity)
                bounce.position += Vector3.up * Mathf.Clamp(SoleClearance + allowance - gap, -.025f, .025f);
        }
    }
}
