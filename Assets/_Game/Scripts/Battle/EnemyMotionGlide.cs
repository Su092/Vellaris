using S.Player;
using UnityEngine;

namespace S.Battle
{
    internal sealed partial class EnemyMotion
    {
        // Travel drives the propulsive wave. Breathing and hovering continue at rest.
        void Glide(float dt, Gesture g, float cycles)
        {
            float rate = cobra ? .23f + .79f * cycles :
                ray ? .65f + .63f * cycles : .37f + .065f * cycles;
            flightPhase = Mathf.Repeat(flightPhase + dt * flapRate * rate, 1f);
            float phase = flightPhase * (2f * Mathf.PI);
            beat = Mathf.Sin(phase);
            tipBeat = Mathf.Sin(phase - 1.12f);
            if (cobra) return;

            float y = FlightHeight;
            int steps = Mathf.CeilToInt(dt * 120f);
            for (int i = 0; i < steps; i++)
            {
                float h = dt / steps;
                hoverPhase = Mathf.Repeat(hoverPhase + h * (ray ? .48f : .61f), 1f);
                float drift = (ray ? .07f : .031f) * Mathf.Sin(2f * Mathf.PI * hoverPhase);
                float target = ray ? drift - .046f * beat + .09f * g.load - .14f * g.strike
                    : drift + .013f * g.load - .018f * g.strike;
                QingciElasticMotion.Spring(ref y, ref flightRate, target, 13f, .78f, h);
            }
            FlightHeight = Mathf.Clamp(y, -.2f, .18f);
        }

        void Serpent(float dt, Gesture lead, Gesture g)
        {
            float sway = (3f + 6f * pose.Run) * (1f - g.strike);
            var look = gaze + pose.Head * .56f;
            foreach (var j in joints)
            {
                switch (j.part)
                {
                    case Part.NeckLow:
                        j.Bend(new Vector3(23f * lead.power, -beat * 6f, sway * beat),
                            31f, 26f, dt, fresh);
                        break;
                    case Part.NeckHigh:
                        j.Bend(new Vector3(16f * lead.power, 5f * tipBeat, -sway * tipBeat)
                            + .24f * look, 27f, 23f, dt, fresh);
                        break;
                    case Part.Head:
                        // Counter-rotate the wide hood to keep the eyes on the target.
                        j.Bend(.58f * look + new Vector3(-19f * g.power, -4f * tipBeat,
                            .48f * sway * (tipBeat - beat)), 30f, 25f, dt, fresh);
                        break;
                    case Part.Tail:
                        j.Bend(Vector3.up * (tipBeat * 17f - 12f * lungeSide * g.load), 21f, 30f, dt, fresh);
                        break;
                    case Part.Tip:
                        j.Bend(new Vector3(13f * g.load + 6f * g.flinch,
                            -beat * 18f + 11f * lungeSide * g.strike, 0), 17f, 31f, dt, fresh);
                        break;
                }
            }
        }

        void RayFins(float dt, Gesture lead, Gesture g)
        {
            float lift = (15f + 10f * pose.Run) * (1f - .64f * g.strike);
            float wave = Mathf.Sin(flightPhase * (2f * Mathf.PI) - 2.1f);
            foreach (var j in joints)
            {
                float side = j.side;
                switch (j.part)
                {
                    case Part.Wing:
                        j.Bend(new Vector3(4f * tipBeat, side * (18f * g.strike - 6f * g.load),
                            side * (lift * beat + 12f * lead.load - 10f * lead.strike) - .4f * core.angle.z),
                            39f, 38f, dt, fresh);
                        break;
                    case Part.Tip:
                        j.Bend(new Vector3(-6f * wave, side * 9f * g.strike,
                            side * (.78f * lift * tipBeat + 12f * g.strike - 14f * g.flinch)),
                            32f, 31f, dt, fresh);
                        break;
                    case Part.Tail:
                        j.Bend(new Vector3(8f * beat + 20f * lead.load - 12f * g.strike,
                            9f * tipBeat, 0), 24f, 28f, dt, fresh);
                        break;
                    case Part.Whip:
                        j.Bend(new Vector3(11f * tipBeat + 17f * lead.load - 16f * g.strike,
                            14f * wave, 0), 22f, 31f, dt, fresh);
                        break;
                    case Part.Sting:
                        j.Bend(new Vector3(12f * wave + 18f * g.load - 17f * g.strike,
                            -12f * beat, 0), 19f, 30f, dt, fresh);
                        break;
                }
            }
        }

        void DriftMoons()
        {
            // Keep the two crescents on their original sides, even on impact.
            // Their offsets are always relative to bind, never accumulated.
            foreach (var j in joints)
            {
                if (j.part != Part.Upper && j.part != Part.Lower) continue;
                float lift = j.part == Part.Upper ? beat : tipBeat;
                float sway = j.part == Part.Upper ? tipBeat : -beat;
                j.Shift(height * new Vector3(.009f * sway, .016f * lift, .006f * lift));
            }
        }
    }
}
