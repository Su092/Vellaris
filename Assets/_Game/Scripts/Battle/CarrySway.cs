using UnityEngine;

namespace S.Battle
{
    // Additive shoulder rotations, evaluated on the visible rig after retargeting.
    // The left-hand constraint runs last for weapons with a second grip.
    internal sealed class CarrySway
    {
        readonly Transform left, right;
        Quaternion leftPose, rightPose;
        bool applied;

        internal CarrySway(Transform model)
        {
            var chest = model.Find("Rig/Root/Bounce/Hips/Chest");
            left = chest.Find("Arm.L");
            right = chest.Find("Arm.R");
        }

        internal void Restore()
        {
            if (!applied) return;
            left.localRotation = leftPose;
            right.localRotation = rightPose;
            applied = false;
        }

        internal Quaternion Apply(Quaternion basis, float time, float stride, float lateral, float weight, bool fullBody, float lowered)
        {
            if (weight <= 0f && lowered <= 0f) return Quaternion.identity;
            leftPose = left.localRotation;
            rightPose = right.localRotation;
            applied = true;
            float breath = Mathf.Sin(time * 2.35f);
            float drift = Mathf.Sin(time * 1.51f + .6f);
            float lift = 1.55f * breath + .45f * Mathf.Sin(time * 4.7f - .5f);
            float swing = fullBody ? 8f : 3.8f;
            float gain = weight * (fullBody ? 1f : .56f);
            var held = Quaternion.Euler(
                weight * swing * stride + gain * lift,
                gain * (1.6f * drift + 3.2f * lateral + 2f * stride),
                gain * (1.3f * breath - 2.6f * stride));
            // Turn the arm and its grip together around the shoulder, including retargeted rigs.
            if (lowered > 0f)
                held = Quaternion.Euler((fullBody ? 32f : 14f) * lowered,
                    8f * lowered, (fullBody ? -22f : -6f) * lowered) * held;
            var free = Quaternion.Euler(
                gain * (-12f * stride + 1.65f * Mathf.Sin(time * 2.35f - .53f)),
                gain * (-1.4f * drift - 3f * lateral),
                gain * (-1.9f * breath + 2.7f * stride));
            var inverse = Quaternion.Inverse(basis);
            left.rotation = basis * free * inverse * left.rotation;
            var delta = basis * held * inverse;
            right.rotation = delta * right.rotation;
            return delta;
        }
    }
}
