using UnityEngine;

namespace S.Player
{
    // Keep Arm/Hand as authored. Elbow drives the forearm and carries the
    // sampled hand pose, so existing animation paths do not have to change.
    internal sealed class TavernArm
    {
        internal readonly Transform Shoulder, Elbow, Hand;
        readonly Transform body;
        readonly float side, reach;
        readonly Vector3 relaxed, down;
        float bend, speed, wrist, wristRate;
        Joint shoulderFollow, elbowFollow;
        Vector3 socket, socketRate;
        bool started;

        // Integrate rotation in the parent frame. The arm rides the chest at once,
        // but its swing and the forearm's follow-through have separate inertia.
        struct Joint
        {
            Quaternion rotation;
            Vector3 rate;

            internal Quaternion Track(Quaternion target, float dt, float frequency, bool reset)
            {
                if (reset)
                {
                    rate = Vector3.zero;
                    return rotation = target;
                }
                int steps = Mathf.Max(1, Mathf.CeilToInt(dt * 120));
                float h = dt / steps;
                for (int i = 0; i < steps; ++i)
                {
                    var error = target * Quaternion.Inverse(rotation);
                    if (error.w < 0) error = new Quaternion(-error.x, -error.y, -error.z, -error.w);
                    var axis = new Vector3(error.x, error.y, error.z);
                    float size = axis.magnitude;
                    float radians = 2 * Mathf.Atan2(size, error.w);
                    var torque = axis * (radians / Mathf.Max(.000001f, size));
                    rate += (torque * (frequency * frequency) - rate * (1.82f * frequency)) * h;
                    // Limit peak velocity smoothly, without clipping at the contact frame.
                    float step = rate.magnitude;
                    if (step < .00001f) continue;
                    float angle = step / Mathf.Sqrt(1 + step * step / 32f);
                    rotation = Quaternion.AngleAxis(angle * Mathf.Rad2Deg * h, rate / step) * rotation;
                }
                return rotation;
            }
        }

        internal TavernArm(Transform model, Transform arm, Transform hand, TavernRole role, float side)
        {
            body = model;
            Shoulder = arm;
            Hand = hand;
            this.side = side;
            float fraction = role switch
            {
                TavernRole.Cloud or TavernRole.Blossom => .57f,
                TavernRole.Longarm => .65f,
                TavernRole.Strongman => .71f,
                TavernRole.Qingci => .93f,
                _ => .83f
            };
            reach = role switch
            {
                TavernRole.Cloud => 1.22f,
                TavernRole.LiMao or TavernRole.DouKui => 1.54f,
                _ => 1.30f
            };
            Elbow = new GameObject(side < 0 ? "Elbow.L" : "Elbow.R").transform;
            Elbow.SetParent(arm, false);
            Elbow.localPosition = hand.localPosition * fraction;

            var chest = arm.parent;
            relaxed = chest.InverseTransformPoint(model.TransformPoint(side * .207f, .269f, .012f));
            down = chest.InverseTransformVector(model.TransformVector(side * .39f, -1, .10f));
        }

        internal void Relax(float sway, float breath)
        {
            // Cloud was exported with one arm pointing up. Anchor the relaxed
            // pose in chest space, so a bow still carries both shoulders along.
            Shoulder.localPosition = relaxed;
            var axis = Shoulder.localRotation * Hand.localPosition;
            var aim = down + Shoulder.parent.InverseTransformVector(
                body.TransformVector(side * .06f * sway, 0, .12f * breath));
            Shoulder.localRotation = Quaternion.FromToRotation(axis, aim) * Shoulder.localRotation;
        }

        internal float Pose(float dt, float flex, float contact, Vector3 target, float wave, float liftPlane, float gait)
        {
            int steps = Mathf.Max(1, Mathf.CeilToInt(dt * 120));
            float h = dt / steps;
            for (int k = 0; k < steps; k++)
            {
                QingciElasticMotion.Spring(ref bend, ref speed, flex, 17, .77f, h);
                QingciElasticMotion.Spring(ref wrist, ref wristRate, wave, 16, .75f, h);
            }

            var arm = Hand.position - Shoulder.position;
            var axis = arm.normalized;
            var toward = body.forward * (1 - .65f * liftPlane) - side * body.right * (.32f + .32f * liftPlane)
                + body.up * (.28f + 1.6f * liftPlane);
            // Fade out of the singularity instead of flipping the flex axis.
            var normal = Vector3.Cross(axis, toward);
            float strength = Mathf.SmoothStep(0, 1, normal.magnitude / .32f);
            var curl = Quaternion.AngleAxis(Mathf.Clamp(bend, -10, 82) * strength, normal.normalized);
            if (contact > 0)
            {
                // Solve the full reach first. Blending a partly translated socket into
                // the solve would straighten the elbow and suddenly fold it at the rim.
                float upper = Vector3.Distance(Shoulder.position, Elbow.position);
                float lower = (arm * reach - (Elbow.position - Shoulder.position)).magnitude;
                var to = target - Shoulder.position;
                float length = upper + lower;
                float slide = Mathf.Clamp(to.magnitude - .84f * length, 0, length * .88f);
                var along = to.normalized;
                float d = Mathf.Clamp(to.magnitude - slide, Mathf.Abs(upper - lower) + .001f, length * .98f);
                var pole = body.right * side + .72f * body.forward - .23f * body.up;
                var outwards = Vector3.ProjectOnPlane(pole, along).normalized;
                float x = (upper * upper - lower * lower + d * d) / (2 * d);
                var elbow = along * x + outwards * Mathf.Sqrt(Mathf.Max(0, upper * upper - x * x));
                var turn = Quaternion.FromToRotation(axis, elbow);
                var fold = Quaternion.FromToRotation(elbow, along * d - elbow);
                // A curved approach clears the cheek. The hand follows a beat later.
                Shoulder.position += along * (slide * contact) + body.forward * (length * .26f * contact * (1 - contact));
                Shoulder.rotation = Quaternion.Slerp(Quaternion.identity, turn, contact) * Shoulder.rotation;
                curl = Quaternion.Slerp(curl, fold, contact);
            }

            var origin = Shoulder.localPosition;
            var upperPose = Shoulder.localRotation;
            var lowerPose = Quaternion.Inverse(Shoulder.rotation) * curl * Shoulder.rotation;
            if (!started) socket = origin;
            for (int i = 0; i < steps; ++i)
                QingciElasticMotion.Spring(ref socket, ref socketRate, origin, 19, .91f, h);
            var upperRotation = shoulderFollow.Track(upperPose, dt, 17 + gait * 15, !started);
            var lowerRotation = elbowFollow.Track(lowerPose, dt, 15 + gait * 12, !started);
            started = true;
            Shoulder.SetLocalPositionAndRotation(socket, upperRotation);
            Elbow.localRotation = lowerRotation;
            // Bend around the actual pivot in shoulder space, including non-uniform
            // squash from Bounce. No change to the sampled forearm length.
            var pivot = Elbow.localPosition;
            var palm = pivot + lowerRotation * (Hand.localPosition - pivot);
            Hand.SetLocalPositionAndRotation(palm, lowerRotation * Hand.localRotation);
            Hand.rotation = Quaternion.AngleAxis(wrist, body.forward) * Hand.rotation;
            float lift = 1 + Vector3.Dot((Elbow.position - Shoulder.position).normalized, body.up);
            return Mathf.Clamp01(.10f + .63f * lift + .006f * Mathf.Abs(bend) + .20f * contact);
        }

        internal void Dispose()
        {
            if (Elbow) Object.Destroy(Elbow.gameObject);
        }
    }
}
