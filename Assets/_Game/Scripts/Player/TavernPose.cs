using UnityEngine;

namespace S.Player
{
    // Set a base shoulder direction before applying elbow and wrist motion.
    internal sealed class TavernPose
    {
        readonly Transform body;
        readonly Arm left, right;
        readonly TavernPerformance performance;
        readonly bool visitor;
        internal void Dispose() => performance?.Dispose();
        internal TavernPerformance Performance => performance;
        readonly Transform chest, leftFoot, rightFoot;
        float swing, airborne, breathTime;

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

        internal TavernPose(Transform body, string character = null, Transform npcBounce = null,
            TavernRole npcRole = default, TavernProps props = null)
        {
            this.body = body;
            breathTime = Time.time;
            visitor = npcBounce;
            if (visitor)
            {
                performance = new TavernPerformance(body, npcBounce, npcRole, props);
                leftFoot = npcBounce.Find("Hips/Leg.L/Foot.L");
                rightFoot = npcBounce.Find("Hips/Leg.R/Foot.R");
                return;
            }
            var hips = body.Find("Rig/Root/Bounce/Hips");
            if (System.Enum.TryParse(character, out TavernRole role))
            {
                performance = new TavernPerformance(body, hips.parent, role);
            }
            chest = hips.Find("Chest");
            left = new Arm(chest, "L", -1f);
            right = new Arm(chest, "R", 1f);
            leftFoot = hips.Find("Leg.L/Foot.L");
            rightFoot = hips.Find("Leg.R/Foot.R");
        }

        internal void Restore() => performance?.Restore();

        internal void ResetForSpawn() => swing = airborne = 0f;

        internal void Step(float dt, float runWeight, bool grounded, float greetingTime, Vector3 inertia)
        {
            // Opposite arm and foot advance together, including interrupted strides.
            float phase = leftFoot && rightFoot
                ? body.InverseTransformVector(leftFoot.position - rightFoot.position).z : 0f;
            airborne = Mathf.MoveTowards(airborne, grounded ? 0f : 1f, dt * 9f);
            float target = Mathf.Clamp(phase / .11f, -1f, 1f) * runWeight * (1f - airborne);
            swing = Mathf.Lerp(swing, target, 1f - Mathf.Exp(-22f * dt));
            if (visitor)
            {
                performance.ApplyPose(swing, inertia);
                return;
            }
            // Nod above the hips so the greeting never displaces the planted feet.
            if (greetingTime > 0f && greetingTime < .54f)
            {
                float nod = Mathf.Sin(greetingTime / .54f * Mathf.PI);
                chest.rotation = Quaternion.AngleAxis(6f * nod, body.right) * chest.rotation;
            }
            float stride = swing * 31f;
            breathTime += dt;
            float breath = Mathf.Sin(breathTime * 2.65f);
            float greet = Mathf.SmoothStep(0f, 1f, greetingTime / .32f)
                        * Mathf.SmoothStep(1f, 0f, (greetingTime - 1.12f) / .36f);
            float wave = Mathf.Sin((greetingTime - .32f) * 15f);
            left.Pose(body, breath, stride, airborne, 0f, 0f);
            right.Pose(body, breath, stride, airborne, greet, wave);
            performance?.ApplyPose(0f);
        }
    }
}
