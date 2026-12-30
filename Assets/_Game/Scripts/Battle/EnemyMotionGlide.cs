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
                        j.Bend(new Vector3(23f * lead.power, -beat * 6f, sway * beat) + HitReaction.Tilt(push) * 14f,
                            31f, 26f, dt, fresh);
                        break;
                    case Part.NeckHigh:
                        j.Bend(new Vector3(16f * lead.power, 5f * tipBeat, -sway * tipBeat)
                            + .24f * look + HitReaction.Tilt(push) * 10f, 27f, 23f, dt, fresh);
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

        Vector3 landingNormal, landingCarry;

        // Vertical distance from the actor pivot to the lowest moving wing, tail
        // or body point, measured along the captured ground plane.
        float FlightSupport(Transform part = null)
        {
            var pivot = model.position;
            float low = float.PositiveInfinity;
            foreach (var sole in spec.soles)
            {
                if (part != null && skinBones[sole.bone] != part) continue;
                low = Mathf.Min(low, Vector3.Dot(sole.LowestPoint(skinBones, landingNormal) - pivot, landingNormal));
            }
            if (float.IsPositiveInfinity(low)) return (part ? part : bounce).position.y - pivot.y;
            return low / landingNormal.y;
        }

        float upperFloor, lowerFloor;

        // Quadratic fall with continuous velocity into a short braking interval.
        static float Descent(float time, float touch, float brake = .82f)
        {
            float p = Mathf.Clamp01(time / touch);
            return p < brake ? p * p / brake : 1f - (1f - p) * (1f - p) / (1f - brake);
        }

        // Evaluate from the interrupted pose on the compression clock, including
        // when a skipped frame takes us straight to the rupture snapshot.
        void Land(float time)
        {
            float touch = BurstTime;
            float fall = Descent(time, touch, moons ? .72f : .82f);
            float t = time - touch;
            float impact = Ease(-.065f, 0f, t);
            float dive = Ease(.02f, touch - .065f, time) * (1f - impact);
            float stretch = (.052f * dive - .21f * impact) * (moons ? .54f : ray ? 1f : .69f);
            float width = 1f / Mathf.Sqrt(1f + stretch);
            bounce.localScale = Vector3.Scale(bounce.localScale, new Vector3(width, 1f + stretch, width));

            // Preserve a little planar momentum without moving the gameplay root.
            float coast = Mathf.Clamp01(time / (touch + .036f));
            bounce.position += model.TransformDirection(landingCarry) * (coast * (2f - coast));
            float floor = Mathf.Lerp(previousFloor, deathGround, fall);
            if (moons)
            {
                // Sink to the centre of the ghost without tilting its face.
                float centre = Vector3.Dot(core.bone.position - model.position, landingNormal) / landingNormal.y;
                float support = Mathf.Lerp(FlightSupport(core.bone), centre, impact);
                bounce.position += Vector3.up * (floor - support);
                SettleCrescents(time);
                return;
            }

            bounce.rotation = Quaternion.Slerp(Quaternion.identity,
                Quaternion.FromToRotation(Vector3.up, landingNormal), fall) * bounce.rotation;
            if (ray)
            {
                FoldRay(t, Ease(0f, .19f, time), dive, impact);
                bounce.position += Vector3.up * (floor - FlightSupport());
                return;
            }

            FoldBee(time, impact);
            // Do not let a swinging needle or a low wing steer the centre of mass
            // in midair. Blend in the moving contact constraint as the bee lands.
            bounce.position += Vector3.up * ((deathGround - FlightSupport()) * fall);
        }

        void SettleCrescents(float time)
        {
            // Bind-space face normals of the two curved, differently canted
            // meshes. Rotate each flat against the slope, independent of Core.
            foreach (var j in joints)
            {
                if (j.part != Part.Upper && j.part != Part.Lower) continue;
                bool upper = j.part == Part.Upper;
                var face = upper ? new Vector3(-.29f, .08f, .96f) : new Vector3(-.56f, -.37f, .74f);
                var parent = j.bone.parent;
                var from = j.previous.rotation * (Quaternion.Inverse(j.origin.rotation) * face);
                var to = parent.localToWorldMatrix.transpose.MultiplyVector(landingNormal);
                float tip = Ease(upper ? .062f : .035f, BurstTime, time);
                var tilt = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(from, to), tip);
                j.bone.localRotation = tilt * j.previous.rotation;

                float spread = Ease(.035f, BurstTime, time);
                float size = height * model.lossyScale.y * bounce.localScale.x / previousScale.x;
                j.bone.position += model.right * ((upper ? .22f : -.24f) * size * spread);
                float fall = Descent(time, BurstTime, upper ? .82f : .75f);
                float floor = Mathf.Lerp(upper ? upperFloor : lowerFloor, deathGround, fall);
                j.bone.position += Vector3.up * (floor - FlightSupport(j.bone));
            }
        }

        void FoldBee(float time, float impact)
        {
            // The abdomen swings back during the fall, before the needle can
            // become a pivot. The head nods into contact as the wings fold.
            float tuck = Ease(.052f, .307f, time);
            float tilt = Ease(.045f, .28f, time);
            float roll = 6f * tilt - 6f * impact;
            foreach (var j in joints)
            {
                Vector3 bend;
                float lag = (j.rear ? .021f : 0f) + (j.part == Part.Spar ? .033f : 0f);
                switch (j.part)
                {
                    case Part.Core:
                        bend = new Vector3(22f * tilt + 1f * impact, 0, roll);
                        break;
                    case Part.Head:
                        bend = Vector3.right * (6f * impact);
                        break;
                    case Part.Tail:
                        bend = Vector3.right * (74f * tuck + 1f * impact);
                        break;
                    case Part.Sting:
                        bend = Vector3.right * (49f * Ease(.105f, .30f, time));
                        break;
                    case Part.Wing:
                    case Part.Spar:
                        float u = time - lag;
                        float flutter = Mathf.Sin(34f * u) * (1f - Ease(0f, .25f, u));
                        float sweep = Ease(.17f, .30f, u);
                        float angle = j.part == Part.Wing
                            ? 9f * flutter + 10f - 40f * sweep
                            : 7f * flutter + 6f - 16f * sweep;
                        bend = new Vector3(0, j.side * (j.part == Part.Wing ? 3f + 4f * sweep : 0f),
                            j.side * angle - roll * .36f);
                        break;
                    default: continue;
                }
                j.Turn(bend);
                j.bone.localRotation = Quaternion.Slerp(j.previous.rotation, j.bone.localRotation,
                    Ease(0f, .138f + lag, time));
            }
        }

        void FoldRay(float t, float blend, float dive, float impact)
        {
            foreach (var j in joints)
            {
                float lag = j.part == Part.Tip || j.part == Part.Whip ? .031f : j.part == Part.Sting ? .055f : 0f;
                float trail = 1f - Ease(-.092f + lag, -.023f + lag, t);
                Vector3 bend;
                switch (j.part)
                {
                    case Part.Core:
                        bend = Vector3.right * (9f * dive + 3f * impact);
                        break;
                    case Part.Wing:
                        bend = new Vector3(0, j.side * 9f * trail, j.side * (19f * trail + 3f));
                        break;
                    case Part.Tip:
                        bend = Vector3.forward * (j.side * 15f * trail);
                        break;
                    case Part.Tail:
                    case Part.Whip:
                    case Part.Sting:
                        float settle = j.part == Part.Tail ? -11f : -5f;
                        bend = Vector3.right * (12f * trail + settle * (1f - trail));
                        break;
                    default: continue;
                }
                j.Turn(bend);
                j.bone.localRotation = Quaternion.Slerp(j.previous.rotation, j.bone.localRotation, blend);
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
