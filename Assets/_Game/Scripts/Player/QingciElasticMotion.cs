using System;
using S.Core;
using S.Battle;
using UnityEngine;

namespace S.Player
{
    [Serializable]
    internal sealed class ElasticMotionSettings
    {
        [Tooltip("Apply the procedural layer only while the full body is visible.")]
        public bool enabled = true;
        public bool directionalSteps = true;
        public bool armPose = true;
        public bool rollEnabled = true;
        [Range(0f, 16f)] public float leanDegrees = 7f;
        [Tooltip("Body squash and stretch on strides, changes of speed, jumps and impacts.")]
        [Range(0f, 1.4f)] public float elasticity = 1f;
        [Range(0f, 1.5f)] public float hornFollow = 1f;
        [Tooltip("Multiplier on the forward travel of a foot in RunGrip1H.")]
        [Range(.7f, 1.6f)] public float stride = 1.2f;
        [Range(0f, 1f)] public float terrainFollow = .8f;
        [Tooltip("Downward angle of the short right arm in the relaxed third-person pose.")]
        [Range(0f, 32f)] public float carryDrop = 15f;
        [Tooltip("Third-person prop offset relative to the authored palm anchor.")]
        [Range(.5f, 1f)] public float palmDepth = .68f;
        [Tooltip("Third-person contact adjustment in the carry pose, in model units.")]
        public Vector3 palmInset = new Vector3(-.050f, .014f, -.012f);
        [Range(0f, 1.5f)] public float freeArmSwing = 1f;
        [Range(0f, 40f)] public float relaxedPitch = 23f;
        [Range(0f, 1.5f)] public float rollSoftness = 1f;
        [Range(1f, 2.2f)] public float rollSpin = 1.55f;
    }

    // Post-process the authored Generic pose. All offsets are in model space,
    // independent of the FBX's rotated Rig and of the direction of the camera.
    internal sealed class QingciElasticMotion
    {
        readonly Transform model, bounce, chest, arm, hand, freeArm;
        readonly Transform[] bones;
        readonly Pose[] sampled;
        readonly MeshCollider terrain;
        readonly ElasticMotionSettings settings;
        readonly bool armed;
        Foot left, right;
        readonly Horn leftHorn, rightHorn;
        Vector3 stepDirection;
        float turnWeight, carryPitch, carryRate, moving;
        Vector3 sampledScale, previousVelocity, lean, leanRate, trail, trailRate;
        float stretch, stretchRate, yaw, twist, twistRate, air, offGround, fallSpeed, turnPhase;
        bool active, applied, airborne;
        // Reuse the same velocity impulses and turn lag for visitor rigs.
        internal Vector3 Inertia { get; private set; }
        public bool PosingArms => applied && armed && settings.armPose;
        // Retargeted soles need the same smoothed ground samples in model units.
        internal Vector2 FloorOffsets => applied && settings.directionalSteps
            ? new Vector2(left.floor, right.floor) / model.lossyScale.y : Vector2.zero;
        public Quaternion CarryRotation { get; private set; } = Quaternion.identity;

        struct Foot
        {
            public Transform leg, foot;
            public float floor;
            public Vector3 plant, correction;
            public bool planted;
        }

        readonly struct Horn
        {
            public readonly Transform root, bend, tip;
            public Horn(Transform head, string side)
            {
                root = head.Find("Horn." + side);
                bend = root ? root.Find("Horn.Bend." + side) : null;
                tip = bend ? bend.Find("Horn.Tip." + side) : null;
            }
        }

        public QingciElasticMotion(Transform model, Transform hand, MeshCollider terrain, ElasticMotionSettings settings, bool armed = true)
        {
            this.model = model;
            this.hand = hand;
            this.terrain = terrain;
            this.settings = settings;
            this.armed = armed;
            arm = hand.parent;
            bounce = model.Find("Rig/Root/Bounce");
            var hips = bounce.Find("Hips");
            chest = hips.Find("Chest");
            freeArm = chest.Find("Arm.L");
            var head = chest.Find("Head");
            leftHorn = new Horn(head, "L");
            rightHorn = new Horn(head, "R");
            left = new Foot { leg = hips.Find("Leg.L"), foot = hips.Find("Leg.L/Foot.L") };
            right = new Foot { leg = hips.Find("Leg.R"), foot = hips.Find("Leg.R/Foot.R") };
            bones = new[] { bounce, chest, arm, hand, left.leg, left.foot, right.leg, right.foot,
                leftHorn.root, leftHorn.bend, leftHorn.tip, rightHorn.root, rightHorn.bend, rightHorn.tip, freeArm };
            sampled = new Pose[bones.Length];
        }

        internal void ResetForSpawn()
        {
            Restore();
            active = false;
        }

        // Restore even constant/unkeyed channels before Playables samples again.
        public void Restore()
        {
            if (!applied) return;
            for (int i = 0; i < bones.Length; ++i)
                if (bones[i]) bones[i].SetLocalPositionAndRotation(sampled[i].position, sampled[i].rotation);
            bounce.localScale = sampledScale;
            applied = false;
            Inertia = Vector3.zero;
        }

        public void Apply(float dt, Vector3 velocity, bool grounded, bool hit, bool visible, Quaternion viewRotation, float readyWeight,
            float gestureExtension = 0f, bool onSofa = false)
        {
            if (!visible || !settings.enabled || dt <= 0f || !left.foot || !right.foot)
            {
                active = false;
                return;
            }
            for (int i = 0; i < bones.Length; ++i)
                if (bones[i]) sampled[i] = new Pose(bones[i].localPosition, bones[i].localRotation);
            sampledScale = bounce.localScale;
            applied = true;

            float pitch = Mathf.DeltaAngle(0f, viewRotation.eulerAngles.x);
            float heading = model.eulerAngles.y;
            var planar = Vector3.ClampMagnitude(new Vector3(velocity.x, 0, velocity.z) / PlayerDef.WalkSpeed, 1.5f);
            if (!active || dt > .2f)
            {
                active = true;
                previousVelocity = planar;
                stepDirection = Vector3.ClampMagnitude(planar / .9f, 1f);
                turnWeight = carryRate = 0f;
                carryPitch = pitch;
                moving = Mathf.Clamp01(planar.magnitude);
                yaw = heading;
                lean = leanRate = trail = trailRate = Vector3.zero;
                stretch = stretchRate = twist = twistRate = offGround = fallSpeed = turnPhase = 0f;
                airborne = !grounded && Mathf.Abs(velocity.y) > 1f;
                air = airborne ? 1f : 0f;
                left.planted = right.planted = false;
                left.floor = right.floor = 0f;
                left.correction = right.correction = Vector3.zero;
            }

            float turn = Mathf.Clamp(Mathf.DeltaAngle(yaw, heading) / dt, -540f, 540f);
            yaw = heading;
            dt = Mathf.Min(dt, .08f);
            float speed = planar.magnitude;
            float gait = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.03f, .72f, speed));
            float pivot = Mathf.InverseLerp(20f, 210f, Mathf.Abs(turn)) * (1f - gait);
            turnPhase = Mathf.Repeat(turnPhase + Mathf.Abs(turn) * dt * Mathf.PI / 55f, 2f * Mathf.PI);
            var change = Vector3.ClampMagnitude(planar - previousVelocity, 1.8f);
            previousVelocity = planar;
            offGround = grounded ? 0f : offGround + dt;
            bool flying = !grounded && (velocity.y > 1f || offGround > .065f || airborne);
            if (flying && !airborne && velocity.y > 1f) stretchRate += 6.5f;
            if (!flying && airborne) stretchRate -= Mathf.Min(9f, fallSpeed * 1.25f);
            fallSpeed = flying ? Mathf.Max(fallSpeed, -velocity.y) : 0f;
            airborne = flying;
            air = Mathf.MoveTowards(air, flying ? 1f : 0f, dt * 10f);

            // Velocity impulses leave the upper body behind on a start and carry
            // it forward on a stop. Keep the spring state through rapid reversals.
            leanRate -= change * 18f;
            if (!flying) stretchRate -= change.magnitude * 2.6f;
            if (hit)
            {
                stretchRate -= 4f;
                leanRate.z -= 19f;
            }
            stretchRate = Mathf.Clamp(stretchRate, -10f, 8f);
            var target = planar * (1f - air * .55f);
            float extension = air * Mathf.Clamp(velocity.y * .012f, -.045f, .09f) + gestureExtension;
            int steps = Mathf.CeilToInt(dt * 120f);
            float h = dt / steps;
            for (int i = 0; i < steps; ++i)
            {
                Spring(ref lean, ref leanRate, target, 19f, .64f, h);
                Spring(ref trail, ref trailRate, lean, 13f, .48f, h);
                Spring(ref stretch, ref stretchRate, extension, 24f, .43f, h);
                Spring(ref carryPitch, ref carryRate, pitch, 28f, .92f, h);
                Spring(ref twist, ref twistRate, -turn * .026f, 20f, .72f, h);
            }

            Quaternion gripRotation = hand.rotation;
            Vector3 l = model.InverseTransformPoint(left.foot.position);
            Vector3 r = model.InverseTransformPoint(right.foot.position);
            // Use the clip's own compression phase so changes of pace never restart a bounce.
            // Fade the extra stride motion in flight and bound the combined height on impact.
            float stridePulse = (sampledScale.y - 1f) * .5f * (1f - air);
            float deformation = (1.18f * stretch + stridePulse) * settings.elasticity;
            float height = Mathf.Clamp(sampledScale.y * (1f + deformation), .75f, 1.19f);
            float vertical = height / sampledScale.y;
            float width = 1f / Mathf.Sqrt(vertical);
            bounce.localScale = Vector3.Scale(sampledScale, new Vector3(width, vertical, width));
            var tilt = Vector3.ClampMagnitude(lean, 1.55f) * settings.leanDegrees;
            // Let the upper body share the look motion, especially at steep pitch.
            float look = Mathf.Clamp(carryPitch * .24f, -13f, 11f);
            Rotate(chest, new Vector3(tilt.z + look, twist, -tilt.x));
            var lag = Vector3.ClampMagnitude(trail - lean, 1.3f) * (settings.hornFollow * 7f);
            Inertia = new Vector3(lag.z, twist * .48f, -lag.x);
            Sway(leftHorn, lag, -1f);
            Sway(rightHorn, lag, 1f);

            var direction = Vector3.ClampMagnitude(planar / .9f, 1f);
            float blend = 1f - Mathf.Exp(-dt * 20f);
            stepDirection = Vector3.Lerp(stepDirection, direction, blend);
            turnWeight = Mathf.Lerp(turnWeight, pivot, blend);
            moving = Mathf.Lerp(moving, Mathf.Min(speed, 1.45f), blend);
            if (PosingArms) PoseArms(viewRotation, gripRotation, l.z, readyWeight);
            if (!settings.directionalSteps) return;
            // A cushion is above the floor. Do not plant the feet on its box collider.
            if (onSofa)
            {
                left.floor = right.floor = 0;
                left.planted = right.planted = false;
                left.correction = right.correction = Vector3.zero;
                return;
            }
            Step(ref left, l, -1f, gait, grounded, blend);
            Step(ref right, r, 1f, gait, grounded, blend);
        }

        void PoseArms(Quaternion viewRotation, Quaternion sampledWrist, float leftFootZ, float readyWeight)
        {
            // The original 18-frame gait has ~0.054 model units of forward foot travel
            // on each side of centre. Reuse its phase even on interrupted strides.
            float phase = Mathf.Clamp(leftFootZ / .054f, -1f, 1f) * (1f - air);
            float sprint = Mathf.InverseLerp(1f, 1.45f, moving);
            float swing = phase * stepDirection.z;
            // Rest the prop below the cheek and move wrist and prop together.
            float rest = 1f - Mathf.SmoothStep(0f, 1f, readyWeight);
            float relaxed = rest * (1f - Mathf.SmoothStep(0f, 1f, Mathf.Abs(carryPitch) / 68f));
            float dip = relaxed * (settings.relaxedPitch + 2.8f * swing - 8f * air);
            CarryRotation = viewRotation * Quaternion.Euler(dip, 9f * relaxed, -6f * relaxed);
            float drop = settings.carryDrop + 6f * rest - 9f * readyWeight - 5f * air + 5f * swing;
            float pitch = Mathf.Clamp(carryPitch * .82f, -60f, 45f);
            float reach = 32f + 10f * rest + 4f * swing + 3f * stepDirection.x;
            Vector3 direction = Quaternion.Euler(pitch, 0f, 0f)
                * (Quaternion.Euler(drop, reach, 0f) * Vector3.forward);
            // No elbow on this rig. Swing the single arm in its parent's unscaled
            // space, keeping both joint translations exactly as sampled.
            var local = chest.InverseTransformVector(model.TransformDirection(direction));
            var sampledAxis = arm.localRotation * Vector3.Scale(arm.localScale, hand.localPosition);
            arm.localRotation = Quaternion.FromToRotation(sampledAxis, local) * arm.localRotation;
            hand.rotation = CarryRotation * Quaternion.Inverse(model.rotation) * sampledWrist;

            float pendulum = settings.freeArmSwing * (14f * swing + phase * 5f * stepDirection.x);
            float relax = 19f + 9f * Mathf.Clamp01(moving) - 24f * air;
            Rotate(freeArm, new Vector3(0f, 6f - pendulum - 8f * sprint,
                relax - 5f * Mathf.Abs(stepDirection.x) - 4f * swing));
        }

        void Step(ref Foot part, Vector3 source, float side, float gait, bool grounded, float blend)
        {
            // Redirect the existing alternating stride without resetting its phase.
            // Qingci has a single short leg segment per foot. Limit the correction
            // rather than extending the leg to chase a world-space contact.
            var target = source;
            target.z = 0f;
            target += stepDirection * (source.z * settings.stride);
            float lift = Mathf.InverseLerp(.067f, .12f, source.y);
            target.y += lift * .014f * gait;
            target.y += Mathf.Max(0f, side * Mathf.Sin(turnPhase)) * turnWeight * .048f;
            var tucked = new Vector3(side * .218f, .152f + side * .022f, -side * .04f);
            target = Vector3.Lerp(target, tucked, air);
            var world = model.TransformPoint(target);
            float offset = 0f;
            if (grounded && settings.terrainFollow > 0f)
            {
                var ray = new Ray(new Vector3(world.x, model.position.y + .25f, world.z), Vector3.down);
                // Include walkable prop surfaces, ignoring walls and triggers.
                if ((Physics.Raycast(ray, out var ground, .52f, BattleSession.MapMask, QueryTriggerInteraction.Ignore)
                     && ground.normal.y >= .7f) || (terrain && terrain.Raycast(ray, out ground, .52f)))
                    offset = Mathf.Clamp(ground.point.y - model.position.y, -.085f, .085f) * settings.terrainFollow;
            }
            part.floor = Mathf.Lerp(part.floor, offset, blend);
            world.y += part.floor;
            bool contact = grounded && air < .05f && lift < .24f && gait > .5f;
            Vector3 corrected = Plant(world, contact, lift, blend, .045f,
                ref part.planted, ref part.plant, ref part.correction);
            PlaceFoot(part.leg, part.foot, corrected, part.foot.rotation, .19f);
        }

        internal static Vector3 Plant(Vector3 world, bool contact, float lift, float blend, float reach,
            ref bool planted, ref Vector3 anchor, ref Vector3 correction)
        {
            if (contact && !planted) anchor = world;
            planted = contact;
            Vector3 target = Vector3.zero;
            if (contact)
            {
                var slip = Vector3.ProjectOnPlane(anchor - world, Vector3.up);
                target = Vector3.ClampMagnitude(slip, reach) * (1f - lift / .24f);
            }
            correction = Vector3.Lerp(correction, target, blend * (2f - blend));
            return world + correction;
        }

        internal static void PlaceFoot(Transform leg, Transform foot, Vector3 goal, Quaternion rotation, float reach)
        {
            var delta = Vector3.ClampMagnitude(goal - foot.position, reach);
            var destination = foot.position + delta;
            leg.position += delta * .52f;
            var axis = foot.position - leg.position;
            var swing = Quaternion.FromToRotation(axis, axis + delta * .48f);
            leg.rotation = Quaternion.RotateTowards(Quaternion.identity, swing, 30f) * leg.rotation;
            foot.SetPositionAndRotation(destination, rotation);
        }

        void Sway(Horn horn, Vector3 lag, float side)
        {
            float flick = Mathf.Clamp(stretchRate, -4f, 4f) * settings.hornFollow;
            var angles = new Vector3(lag.z, twist * .28f * settings.hornFollow, -lag.x + side * flick);
            Rotate(horn.root, angles * .45f);
            Rotate(horn.bend, angles * .8f);
            Rotate(horn.tip, angles);
        }

        void Rotate(Transform joint, Vector3 angles)
        {
            if (joint) joint.rotation = model.rotation * Quaternion.Euler(angles)
                * Quaternion.Inverse(model.rotation) * joint.rotation;
        }

        internal static void Spring(ref float x, ref float v, float target, float w, float damping, float dt)
        {
            v += ((target - x) * w * w - 2f * damping * w * v) * dt;
            x += v * dt;
        }

        internal static void Spring(ref Vector3 x, ref Vector3 v, Vector3 target, float w, float damping, float dt)
        {
            v += ((target - x) * w * w - 2f * damping * w * v) * dt;
            x += v * dt;
        }
    }
}
