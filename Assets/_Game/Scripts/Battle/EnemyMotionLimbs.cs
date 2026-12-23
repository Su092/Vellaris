using S.Player;
using UnityEngine;

namespace S.Battle
{
    internal sealed partial class EnemyMotion
    {
        // A short power stroke and a longer folded recovery. The distal wing changes
        // direction after the shoulder. The vertical drift is integrated in metres.
        static float Stroke(float phase) => 1f - 2f * Ease(.025f, .38f, phase) + 2f * Ease(.41f, 1f, phase);

        void Fly(float dt, Gesture g, float cyclesPerSecond)
        {
            // A hover still needs lift. Only the propulsive part follows travel.
            float rate = 2.25f + .188f * cyclesPerSecond + 1.1f * g.load - 1.11f * g.strike;
            flightPhase += dt * flapRate * rate;
            if (flightPhase >= 1f)
            {
                flightPhase = Mathf.Repeat(flightPhase, 1f);
                flapRate = Range(.89f, 1.1f);
            }
            beat = Stroke(flightPhase);
            tipBeat = Stroke(Mathf.Repeat(flightPhase - .115f, 1f));
            float y = FlightHeight;
            int count = Mathf.CeilToInt(dt * 120f);
            // Two slow waves move the whole actor relative to the terrain. Keep
            // their phase through turns and stops, yielding to the attack dive.
            float travel = pose.Run;
            float amplitude = Mathf.Lerp(.047f, .073f, travel);
            float driftWeight = 1f - .8f * Mathf.Clamp01(g.load + g.strike + g.flinch);
            float lift = .074f * g.load - .049f * g.strike - beat * .023f;
            for (int n = 0; n < count; ++n)
            {
                float h = dt / count;
                hoverPhase = Mathf.Repeat(hoverPhase + h * (.53f + .14f * travel), 1f);
                driftPhase = Mathf.Repeat(driftPhase + h * .23f, 1f);
                float hover = amplitude * Mathf.Sin(2f * Mathf.PI * hoverPhase)
                    + .016f * Mathf.Sin(2f * Mathf.PI * driftPhase);
                QingciElasticMotion.Spring(ref y, ref flightRate, lift + hover * driftWeight, 10.5f, .72f, h);
            }
            FlightHeight = Mathf.Clamp(y, -.15f, .15f);
        }

        // A swimming stroke opens slowly and closes quickly. The same pulse
        // travels down each arm, with the trailing pair slightly behind.
        static float Paddle(float phase)
        {
            float p = Mathf.Repeat(phase, 1f);
            return 2f * (Ease(0f, .63f, p) - Ease(.63f, .94f, p)) - 1f;
        }

        void Swim(float dt, float speed, bool attack, Gesture g)
        {
            float baseGain = dying ? .38f : attack ? .68f : .33f + .29f * g.flinch;
            float amount = Mathf.Lerp(baseGain, 1f, Ease(.02f, 1f, speed));
            swimGain = Mathf.MoveTowards(swimGain, amount, dt * 3.6f);
            float rate = (attack ? .86f : .366f) + .522f * speed * cyclesPerMeter
                + .46f * g.strike + .31f * g.flinch;
            swimPhase = Mathf.Repeat(swimPhase + dt * rate * flapRate, 1f);
            swimPulse = Paddle(swimPhase + .08f) * swimGain;
        }

        float ArmWave(Joint root, float lag)
        {
            float delay = root.outer ? 0f : root.rear ? .14f : .075f;
            return Paddle(swimPhase - delay - lag + root.side * .018f) * swimGain;
        }

        // Each chain samples one travelling wave. The roots anticipate the
        // attack, the midsections sweep through impact and the tips trail it.
        void Arm(Joint j, float dt, Gesture lead, Gesture impact, Vector3 lag, float fold = 0f)
        {
            int link = j.part == Part.Tendril ? 0 : j.part == Part.Curl ? 1 : 2;
            Joint root = link == 0 ? j : link == 1 ? j.parent : j.parent.parent;
            float side = root.side;
            float reach = root.outer ? 1f : root.rear ? .29f : .46f;
            float wave = ArmWave(root, link == 0 ? 0f : link == 1 ? .105f : .235f);
            // Let the outer two arms uncurl on slightly different beats.
            float whip = root.outer ? (root.side == lungeSide ? 1f : .84f) : 0f;
            float open = root.outer ? 9f : root.rear ? 4f : 3f;
            float flinch = impact.flinch;
            Vector3 target;
            if (link == 0)
            {
                float trail = (root.rear ? 17f : root.outer ? 13f : 8f) * swimGain;
                float scoop = 13f * lead.load - (36f + 8f * whip) * lead.strike + 7f * lead.recoil;
                target = new Vector3(trail - wave * (root.outer ? 12f : 7f)
                        + reach * scoop - 11f * flinch + 8f * fold,
                    side * (wave * 2f + reach * (6f * lead.load - 9f * lead.strike)),
                    side * (open * (swimGain * .78f + wave) + reach *
                        (18f * lead.load + 6f * lead.strike + 9f * flinch - 15f * fold)));
                j.Bend(target + lag * .33f, root.outer ? 23f : 17f, 54f, dt, fresh);
            }
            else if (link == 1)
            {
                target = new Vector3(-wave * 10f + reach * (6f * impact.load - 20f * impact.strike)
                        + 9f * flinch - 10f * fold, 0f,
                    side * (wave * (root.outer ? 11f : 5f) - reach *
                        (10f * impact.load + 9f * impact.strike + 17f * fold)));
                j.Bend(target + j.parent.angle * .16f + lag * .16f, 20f, 35f, dt, fresh);
            }
            else
            {
                target = new Vector3(-wave * 13f + reach * (18f * lead.strike - 21f * impact.recoil - 21f * whip * impact.load)
                        - 7f * flinch + 16f * fold, 0f,
                    side * (wave * 10f + reach * (-13f * impact.load - 15f * impact.strike - 9f * fold)));
                j.Bend(target + j.parent.angle * .21f + lag * .18f, 19f, 34f, dt, fresh);
            }
        }

        void Appendages(float dt, Gesture g, Gesture impact)
        {
            var lag = upper - core.angle;
            var look = gaze * .59f + pose.Head;
            float compression = (1f - pose.Scale) * 65f;
            foreach (var j in joints)
            {
                float side = j.side;
                var limb = side < 0f ? pose.Left : pose.Right;
                float lead = side == lungeSide ? 1f : .68f;
                var drag = lag + limb.sway;
                switch (j.part)
                {
                    case Part.Crown:
                        j.Bend(look * .38f + drag * 1.3f + limb.bend, 19f, 17f, dt, fresh);
                        break;
                    case Part.Fin:
                        j.Bend(drag + limb.tip + new Vector3(limb.arm * 14f, side * compression, side * 9f * g.flinch),
                            22f, 23f, dt, fresh);
                        break;
                    case Part.Cap:
                        j.Bend(look * .94f + drag * .61f + Vector3.right * (9f * g.power), 21f, 21f, dt, fresh);
                        break;
                    case Part.Tendril:
                    case Part.Curl:
                    case Part.Tip:
                        Arm(j, dt, g, impact, lag);
                        break;
                    case Part.Wing:
                        float flap = j.rear ? tipBeat * 26f - 8f : beat * 35f + 4f;
                        j.Bend(new Vector3(.2f * flap + 8f * g.load,
                            side * (8f * pose.Run + 27f * g.strike),
                            side * (flap * (1f - .71f * g.strike) + 15f * g.strike) - core.angle.z * .51f)
                            + limb.sway, 48f, 53f, dt, fresh);
                        break;
                    case Part.Spar:
                        float tip = j.rear ? Stroke(Mathf.Repeat(flightPhase - .21f, 1f)) : tipBeat;
                        j.Bend(new Vector3(-tip * 8f, 0, side * (tip * 14f - 11f * g.strike)) + limb.tip,
                            43f, 25f, dt, fresh);
                        break;
                    case Part.Tail:
                        j.Bend(drag + new Vector3(9f * pose.Run - 64f * g.power, 0, weight * 8f), 26f, 67f, dt, fresh);
                        break;
                    case Part.Sting:
                        // The needle points forwards already at bind. Counter the
                        // abdomen's curl to keep its tip clear of the face on impact.
                        j.Bend(-j.parent.angle * .28f + limb.tip * .73f + Vector3.right * (4f * g.strike),
                            25f, 26f, dt, fresh);
                        break;
                    case Part.Arm:
                        j.Bend(drag + new Vector3(-limb.arm * 26f - lead * 24f * g.load + 8f * g.strike,
                            side * (27f * g.load - 39f * lead * g.strike), side * (7f * g.flinch + weight * 6f)),
                            lead == 1f ? 31f : 24f, 45f, dt, fresh);
                        break;
                    case Part.Claw:
                        j.Bend(j.parent.angle * .36f + limb.bend + new Vector3(4f * g.strike,
                            -side * (23f * g.strike - 13f * g.load), side * 9f * g.power), 26f, 31f, dt, fresh);
                        break;
                    case Part.Crest:
                        j.Bend(drag + look * .73f + limb.tip, 16f, 24f, dt, fresh);
                        break;
                    case Part.NeckLow:
                        j.Bend(look * .23f + drag * .64f + new Vector3(16f * g.power, 0f, weight * 5f),
                            26f, 22f, dt, fresh);
                        break;
                    case Part.NeckHigh:
                        j.Bend(look * .37f + lag + limb.bend * .95f + new Vector3(15f * g.power, 0f, -weight * 3f),
                            21f, 23f, dt, fresh);
                        break;
                    case Part.Head:
                        j.Bend(look * (neck ? .47f : 1f) + drag * .57f + limb.tip * .72f
                            + Vector3.right * (neck ? 9f * g.power : -12f * g.strike), 20f, 24f, dt, fresh);
                        break;
                    case Part.Skirt:
                        j.Bend(drag + limb.bend * 1.4f + new Vector3(21f * limb.arm,
                            -side * 14f * g.power, side * (17f * g.load + compression)), 17f, 31f, dt, fresh);
                        break;
                    case Part.Plate:
                        j.Bend(lag * .73f + look * .58f + new Vector3(g.power * 10f, 0, compression), 22f, 15f, dt, fresh);
                        break;
                    case Part.Helm:
                        j.Bend(look * .56f + drag * .39f + Vector3.right * (9f * g.power), 26f, 18f, dt, fresh);
                        break;
                    case Part.Guard:
                        j.Bend(lag + new Vector3(-lead * 10f * g.load + limb.arm * 5f,
                            side * (9f * g.load - 5f * g.strike), side * (6f * g.load + .48f * compression)), 20f, 14f, dt, fresh);
                        break;
                    case Part.Horn:
                        j.Bend(limb.tip * .28f + lag * .4f + Vector3.right * (5f * g.power), 28f, 7f, dt, fresh);
                        break;
                }
            }
        }
    }
}
