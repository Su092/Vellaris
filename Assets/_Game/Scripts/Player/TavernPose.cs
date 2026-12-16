using UnityEngine;

namespace S.Player
{
    // The five rigs have different resting axes and one short arm bone per side.
    // Pose the visible skeleton after retargeting, without moving the wrist joint.
    internal sealed class TavernPose
    {
        readonly Transform body;
        readonly Arm left, right;
        readonly Leg leftLeg, rightLeg;
        float swing, airborne;

        sealed class Arm
        {
            readonly Transform arm, hand;
            readonly Quaternion shoulderRest, wristRest;
            readonly float side;

            internal Arm(Transform chest, string suffix, float side)
            {
                this.side = side;
                arm = chest.Find("Arm." + suffix);
                hand = arm.Find("Hand." + suffix);
                shoulderRest = arm.localRotation;
                wristRest = hand.localRotation;
            }

            internal void Pose(Transform body, float breath, float stride, float air, float greet, float wave)
            {
                float spread = 21f + 2f * breath + 18f * air;
                float forward = 3f + 2.5f * breath + side * stride - 10f * air;
                spread = Mathf.Lerp(spread, 132f + 17f * wave, greet);
                forward = Mathf.Lerp(forward, 20f, greet);
                var direction = Quaternion.AngleAxis(side * spread, Vector3.forward) * Vector3.down;
                direction.z = Mathf.Sin(forward * Mathf.Deg2Rad);
                var aim = arm.parent.InverseTransformVector(body.TransformDirection(direction));
                arm.localRotation = Quaternion.FromToRotation(shoulderRest * hand.localPosition, aim) * shoulderRest;
                hand.localRotation = wristRest * Quaternion.Euler(-.16f * stride * side,
                    0, greet * (12f + 23f * wave));
            }
        }

        sealed class Leg
        {
            readonly Transform leg;
            readonly Quaternion rest, ankle;
            readonly Vector3 origin;
            internal Transform Foot { get; }

            internal Leg(Transform hips, string side)
            {
                leg = hips.Find("Leg." + side);
                Foot = leg.Find("Foot." + side);
                origin = leg.localPosition;
                rest = leg.localRotation;
                ankle = Foot.localRotation;
            }

            internal void Step(Transform body, float stride, float lift)
            {
                // Pivot about the hip and counter-rotate the broad sole during stance.
                var axis = leg.parent.InverseTransformDirection(body.right);
                var swing = Quaternion.AngleAxis(-26f * stride, axis);
                leg.localRotation = swing * rest;
                leg.localPosition = origin + leg.parent.InverseTransformVector(body.up * (.034f * Mathf.Max(0f, lift)));
                Foot.localRotation = Quaternion.Inverse(leg.localRotation) * rest * ankle;
            }
        }

        internal TavernPose(Transform body)
        {
            this.body = body;
            var hips = body.Find("Rig/Root/Bounce/Hips");
            var chest = hips.Find("Chest");
            left = new Arm(chest, "L", -1f);
            right = new Arm(chest, "R", 1f);
            leftLeg = new Leg(hips, "L");
            rightLeg = new Leg(hips, "R");
        }

        internal void PlayerStep(float dt, float runWeight, bool grounded)
        {
            // Opposite arm and foot advance together, including interrupted strides.
            float phase = body.InverseTransformVector(leftLeg.Foot.position - rightLeg.Foot.position).z;
            airborne = Mathf.MoveTowards(airborne, grounded ? 0f : 1f, dt * 9f);
            float target = Mathf.Clamp(phase / .11f, -1f, 1f) * runWeight * (1f - airborne);
            swing = Mathf.Lerp(swing, target, 1f - Mathf.Exp(-22f * dt));
            Arms(Time.time, swing * 31f, airborne, 0f);
        }

        internal void GuestStep(float time, float phase, float speed, float greetingTime)
        {
            float gait = Mathf.Clamp01(speed / .5f);
            float stride = Mathf.Sin(phase) * gait;
            float lift = Mathf.Cos(phase) * gait;
            float nod = Mathf.Sin(Mathf.Clamp01(greetingTime / .54f) * Mathf.PI);
            body.localPosition = new Vector3(.014f * stride, .012f * Mathf.Abs(lift), 0);
            body.localRotation = Quaternion.Euler(3f * gait + 6f * nod, 4f * stride, -3f * stride);
            leftLeg.Step(body, stride, lift);
            rightLeg.Step(body, -stride, -lift);
            Arms(time, 25f * stride, 0f, greetingTime);
        }

        void Arms(float time, float stride, float air, float greetingTime)
        {
            float breath = Mathf.Sin(time * 2.65f);
            float greet = Mathf.SmoothStep(0f, 1f, greetingTime / .32f)
                        * Mathf.SmoothStep(1f, 0f, (greetingTime - 1.12f) / .36f);
            float wave = Mathf.Sin((greetingTime - .32f) * 15f);
            left.Pose(body, breath, stride, air, 0f, 0f);
            right.Pose(body, breath, stride, air, greet, wave);
        }
    }
}
