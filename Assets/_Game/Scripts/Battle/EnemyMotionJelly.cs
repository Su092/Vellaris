using S.Player;
using UnityEngine;

namespace S.Battle
{
    internal sealed partial class EnemyMotion
    {
        // A travelling compression wave. The skirt stays on the surface and
        // the dome follows after the broad leading edge has spread out.
        struct Jelly
        {
            public float phase, amount, amountRate, strain, strainRate, crown, crownRate;
            public Vector3 momentum, rate;
        }

        Jelly jelly;

        void JellyBody(float dt, Gesture g, Vector3 velocity, float cyclesPerSecond)
        {
            var drive = Vector3.ClampMagnitude(velocity / 1.68f, 1.2f);
            var worldDrive = model.TransformDirection(drive);
            float moving = Ease(.08f, .9f, drive.magnitude);
            float breath = (pose.Chest.x - 2.2f) * .021f * (1f - pose.Run);
            int count = Mathf.CeilToInt(dt * 120f);
            for (int i = 0; i < count; ++i)
            {
                float h = dt / count;
                QingciElasticMotion.Spring(ref jelly.momentum, ref jelly.rate, worldDrive, 14f, .56f, h);
                QingciElasticMotion.Spring(ref jelly.amount, ref jelly.amountRate, moving, 19f, .74f, h);
                jelly.phase = Mathf.Repeat(jelly.phase + h * cyclesPerSecond * (2f * Mathf.PI), 2f * Mathf.PI);
                float target = breath - jelly.amount * (.116f + .133f * Mathf.Sin(jelly.phase));
                QingciElasticMotion.Spring(ref jelly.strain, ref jelly.strainRate, target, 24f, .57f, h);
                QingciElasticMotion.Spring(ref jelly.crown, ref jelly.crownRate, jelly.strain, 17f, .61f, h);
            }
            float surge = jelly.amount * Mathf.Cos(jelly.phase);
            var heading = model.InverseTransformDirection(jelly.momentum).normalized;
            float impulse = (pose.Scale - 1f) * Mathf.Lerp(1.14f, .28f, pose.Run);
            float strain = jelly.strain + impulse - .26f * g.load - .16f * g.flinch;
            float vertical = Mathf.Clamp(1f + strain + .26f * g.strike, .63f, 1.34f);
            float stretch = 1f + .11f * jelly.amount + .16f * Mathf.Sin(jelly.phase - .19f) * jelly.amount;
            float side = (1f + .19f * g.strike) / Mathf.Sqrt(vertical * stretch);
            float width = side * Mathf.Lerp(1f, stretch, heading.x * heading.x);
            float depth = side * side * stretch / width;
            bounce.localScale = Vector3.Scale(baseScale, new Vector3(width, vertical, depth));
            var lag = Vector3.ClampMagnitude(model.InverseTransformDirection(jelly.momentum - worldDrive), 1f);
            var shift = lag * .046f - heading * (.048f * surge) + push * .04f;
            shift.x += weight * .023f;
            shift.y = 0f;
            bounce.position = model.TransformPoint(shift * height);

            var lean = new Vector3(lag.z, 0, -lag.x);
            var balance = pose.Hips * .4f + pose.Chest * .52f + gaze * .37f + lean * 8f;
            balance.x += drive.z * (3.2f + 4.1f * surge) + 9f * g.power;
            balance.z -= weight * 4.3f + drive.x * 3.2f;
            balance += HitReaction.Tilt(push) * 15f;
            var tilt = new Vector3(balance.x, 0, balance.z) * .94f;
            balance -= tilt;
            core.Turn(balance);
            float follow = Mathf.Clamp(jelly.crown - jelly.strain, -.4f, .4f);
            float spread = Mathf.Clamp(-strain * .19f, -.082f, .086f);
            foreach (var j in joints)
            {
                if (j.part == Part.Dome)
                {
                    // Carry the eyes with the late-moving crown, even when a turn
                    // or a sudden stop sends the top past the base.
                    j.Shift((push * .06f + lag * .044f + heading * (.042f * surge) + Vector3.up * (.16f * follow)) * height);
                    j.Bend(gaze * .58f + pose.Head * .59f + lean * 10f + tilt * .68f +
                        Vector3.right * (follow * 23f + 8f * g.power), 17f, 21f, dt, fresh);
                }
                else if (j.part == Part.Pad)
                {
                    var radial = Vector3.ProjectOnPlane(j.origin.position, Vector3.up).normalized;
                    float load = Vector3.Dot(radial, lag);
                    float along = Vector3.Dot(radial, heading);
                    float wave = Mathf.Sin(jelly.phase + along * 1.34f) * jelly.amount;
                    j.Shift((radial * (spread + .021f * load) + heading * (.063f * wave)) * height);
                    j.Bend(Vector3.Cross(Vector3.up, radial) * (spread * 102f) - balance * .65f,
                        26f, 15f, dt, fresh);
                }
            }
        }
    }
}
