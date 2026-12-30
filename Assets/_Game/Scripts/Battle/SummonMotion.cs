using S.Core;
using S.Player;
using UnityEngine;

namespace S.Battle
{
    // Sample the same player clips and elastic pose as EnemyMotion. Only the visual
    // children move here. Collision, damage, targeting and attack clocks stay on the agent.
    internal sealed class SummonMotion
    {
        internal const float PlaybackRate = .5f;
        readonly Transform root, body, shell;
        readonly Transform[] joints;
        readonly Transform shellTail;
        readonly SkinnedMeshRenderer spines;
        readonly Vector3[] rest;
        readonly EnemyCharacterPose pose;
        readonly Part kind;
        readonly float seed, cadence, entry;
        HitReaction reaction;
        Vector3 follow, followRate;
        float age, yaw, bank, bankRate, side, look, lookRate, glanceIn, glance;
        float release = 10f, hit = 10f, swim, dash, fill, pulse, pulseRate;
        bool returning, disposed;

        internal SummonMotion(BattleSession session, Transform root, Transform models, Part kind, int id, int variant)
        {
            this.root = root;
            this.kind = kind;
            entry = variant;
            seed = Mathf.Repeat(id * .618034f, 1f);
            cadence = Mathf.Lerp(.92f, 1.08f, seed);
            side = seed < .5f ? -1f : 1f;
            glanceIn = .31f + seed;
            swim = seed * 2f * Mathf.PI;
            yaw = root.eulerAngles.y;
            string name = kind == Part.RamCore ? "Ram" : kind == Part.MushroomCore ? "Mushroom" : "PufferRest";
            body = Object.Instantiate(models.Find(name), root, false);
            joints = body.GetComponent<SkinnedMeshRenderer>().bones;
            rest = System.Array.ConvertAll(joints, bone => bone.localPosition);
            if (kind == Part.PufferCore)
            {
                shell = Object.Instantiate(models.Find("PufferInflated"), root, false);
                spines = shell.GetComponent<SkinnedMeshRenderer>();
                shellTail = spines.bones[1];
            }
            float height = kind == Part.RamCore ? .49f : kind == Part.MushroomCore ? .42f : .36f;
            pose = new EnemyCharacterPose(root, session.GetComponent<BattlePlayerView>().MotionSource, session.ground, height);
            pose.Reset(seed, Mathf.Repeat(id * .41421f, 1f), cadence);
            Sample(0, Vector3.zero, 0, 1, false, false, 0);
        }

        internal void Dispose()
        {
            if (disposed) return;
            disposed = true;
            pose.Dispose();
        }

        internal void Hit(Vector3 direction)
        {
            hit = 0f;
            reaction.Strike(direction);
        }
        internal void Attack()
        {
            release = 0f;
            side = -side;
        }

        static float Ease(float a, float b, float t) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, t));
        static Vector3 Volume(float y)
        {
            float h = Mathf.Clamp(y, .71f, 1.26f);
            float w = 1f / Mathf.Sqrt(h);
            return new Vector3(w, h, w);
        }

        // Fixed spring substeps match QingciElasticMotion, even on slow frames.
        static void Spring(ref float x, ref float v, float target, float speed, float damping, float dt)
        {
            int n = Mathf.CeilToInt(dt * 120f);
            for (int i = 0; i < n; ++i)
                QingciElasticMotion.Spring(ref x, ref v, target, speed, damping, dt / n);
        }

        internal void Sample(float dt, Vector3 step, float windup, float attackIn, bool charging, bool aiming, float stacks,
            float charge = 0f, float exhausted = 0f)
        {
            // Measure velocity and turn rate in game seconds. Only advance the
            // character clips, gestures and springs in animation seconds.
            float gameDt = dt;
            dt *= PlaybackRate;
            age += dt;
            var local = root.InverseTransformDirection(new Vector3(step.x, 0, step.z));
            var velocity = gameDt > 0 ? Vector3.ClampMagnitude(local / gameDt, 4.6f) : Vector3.zero;
            float h = Mathf.Min(dt, .12f);
            float turn = gameDt > 0 ? Mathf.Clamp(Mathf.DeltaAngle(yaw, root.eulerAngles.y) / gameDt, -480f, 480f) : 0;
            yaw = root.eulerAngles.y;
            float cycle = kind == Part.RamCore ? 1.14f : kind == Part.MushroomCore ? .99f : 1.65f;
            pose.Advance(dt, velocity, velocity.magnitude * cadence / cycle, 0, hit == 0);
            Spring(ref bank, ref bankRate, -turn * .023f, 20f, .72f, h);
            glanceIn -= dt;
            if (glanceIn <= 0)
            {
                returning = !returning;
                float r = Mathf.Sin(3.71f * age + seed * 23f);
                glance = returning ? 13f * r : 0f;
                glanceIn = returning ? .62f + .24f * r : 1.48f + .56f * r;
            }
            Spring(ref look, ref lookRate, aiming ? 0f : glance * (1 - pose.Run), 17f, .71f, h);

            // Contact is frame zero of the release. The rebound travels through the
            // soft parts after the main body has already changed direction.
            var push = reaction.Sample(root, dt);
            float flinch = Ease(0f, .055f, hit) * (1 - Ease(.074f, .235f, hit));
            float strike = 1 - Ease(.04f, .205f, release);
            float rebound = Ease(.043f, .19f, release) * (1 - Ease(.19f, .39f, release));
            float breath = (pose.Chest.x - 2.2f) * (1 - pose.Run);
            float bounce = Mathf.Clamp((pose.Scale - 1) * .82f + .009f * breath, -.13f, .13f);
            float appear = .36f + .64f * Ease(0, .145f, age) + .096f * Ease(.05f, .15f, age) * (1 - Ease(.15f, .30f, age));
            float landing = Ease(.05f, .17f, age) * (1 - Ease(.17f, .32f, age));
            bounce -= (.125f + entry * .058f) * landing + .105f * flinch;
            appear += .064f * entry * landing;
            var balance = pose.Hips + pose.Chest * .72f;
            float phase = pose.StridePhase * Mathf.PI * 2;
            if (kind == Part.RamCore)
            {
                dash = Mathf.MoveTowards(dash, charging ? 1f : 0f, h * (charging ? 17f : 7f));
                // Anticipate the next contact early, without changing the AI windup.
                float lead = windup > 0f ? windup : aiming && !charging && charge <= 0f && exhausted <= 0f
                    && attackIn > SummonAgent.Windup ? attackIn : 0f;
                Ram(h, Mathf.Min(SummonAgent.Windup, lead * PlaybackRate), appear, balance, bounce, push, strike, rebound, phase, charging, charge, exhausted);
            }
            else if (kind == Part.MushroomCore)
            {
                attackIn *= PlaybackRate;
                float load = aiming && attackIn > 0 ? Ease(.255f, .062f, attackIn) * Ease(0, .064f, attackIn) : 0;
                Mushroom(h, load, appear, balance, bounce, push, strike, rebound, phase);
            }
            else
            {
                // Swelling represents stack count and must still reach the final
                // form before the combat explosion. Swimming and pulses use half time.
                fill = Mathf.MoveTowards(fill, stacks, gameDt * 1.5f);
                Fish(h, appear, balance, bounce, push, strike, rebound);
            }
            release += dt;
            hit += dt;
        }

        void Follow(Vector3 target, float dt, float speed)
        {
            int n = Mathf.CeilToInt(dt * 120f);
            for (int i = 0; i < n; i++)
                QingciElasticMotion.Spring(ref follow, ref followRate, target, speed, .55f, dt / n);
            joints[1].localRotation = Quaternion.Euler(Vector3.ClampMagnitude(follow, 34f));
        }

        void Foot(int index, bool left, float delay, float weight, float lift)
        {
            var step = pose.Step(left, delay);
            var travel = Vector3.ClampMagnitude(new Vector3(step.x, 0, step.z), .093f);
            var offset = travel * (.43f * weight);
            offset.y = weight * Mathf.Clamp(step.y * .58f, 0, .044f) + lift;
            joints[index].localPosition = rest[index] + offset;
            joints[index].localRotation = Quaternion.Euler(-155f * offset.z, 0, 100f * offset.x);
        }

        static float Pulse(float start, float peak, float end, float t) =>
            Ease(start, peak, t) * (1f - Ease(peak, end, t));

        // Shape changes preserve volume. The growth curve still reaches double
        // size at takeoff, even when a render frame skips over a pose.
        static float RamSpring(float charge, float dash, bool rushing, float restTime)
        {
            if (rushing)
                return -.065f * (1f - Ease(0f, .68f, dash)) + .026f * Pulse(.32f, .76f, 1f, dash);
            // Settle once, take a breath, then load the hind legs.
            if (charge > 0f)
                return -.068f * Pulse(0f, .16f, .42f, charge)
                    + .028f * Pulse(.16f, .39f, .65f, charge)
                    - .065f * Ease(.56f, .96f, charge);

            // Catch the weight on the forelegs, rebound, then settle into a pant.
            return -.16f * Pulse(0f, .125f, .32f, restTime)
                + .24f * Pulse(.125f, .32f, .51f, restTime)
                - .122f * Pulse(.32f, .51f, .70f, restTime)
                + .082f * Pulse(.51f, .70f, .91f, restTime)
                - .046f * Pulse(.70f, .91f, 1.15f, restTime);
        }

        void Ram(float dt, float windup, float appear, Vector3 balance, float bounce,
            Vector3 push, float strike, float rebound, float phase, bool rushing, float charge, float exhausted)
        {
            float elapsed = SummonAgent.Windup - windup;
            float set = Ease(0, .055f, elapsed) * (1 - Ease(.055f, .135f, elapsed));
            float rear = Ease(.032f, .204f, elapsed) * (1 - Ease(.22f, SummonAgent.Windup, elapsed));
            float restTime = SummonAgent.Exhaustion - exhausted;
            float tired = Ease(0, .3f, restTime) * Ease(0, .32f, exhausted);
            float pant = tired * Ease(.74f, .95f, restTime) * Mathf.Sin(12f * (restTime - .92f));
            float flex = RamSpring(charge, dash, rushing, restTime);
            float load = Ease(0, 1, charge);
            float swell = rushing ? 1f : load;
            if (exhausted > 0f)
                swell = 1f - Ease(.035f, .235f, restTime)
                    - .075f * Pulse(.13f, .235f, .36f, restTime)
                    + .055f * Pulse(.235f, .36f, .5f, restTime);
            float plant = (rushing ? 1f : Ease(0f, .22f, charge)) * (1f - dash);
            float crouch = (rushing ? 1f : Ease(.28f, .95f, charge)) * (1f - dash);
            float brace = 1 - dash;
            appear *= 1f + swell;
            float pitch = -42f * rear + 6f * set + 5f * strike - 4f * rebound + 10f * dash + 8f * push.z;
            pitch += Mathf.Clamp(balance.x * .17f, -3f, 4f) + 1.6f * crouch + 9f * tired + 2.5f * pant - (32f - 14f * plant) * flex;
            float tilt = entry * 13f * (1f - Ease(.09f, .46f, age)) + bank * .41f + Mathf.Sin(phase) * pose.Run * 3f + 3f * side * rear - 8f * push.x;
            var rotation = Quaternion.Euler(pitch, balance.y * .42f + 3f * side * rear, tilt);
            var scale = Volume(1 + bounce - .13f * set + .087f * rear - .21f * strike + .07f * rebound - .105f * dash
                - .105f * crouch - .14f * tired + .055f * pant + flex);
            body.localScale = scale * appear;
            body.localRotation = rotation;
            // Raise the forequarters about the hind hooves, then catch the slam
            // on the front pair. Both pivots come from the original mesh soles.
            var hind = new Vector3(0, -.188f, -.363f);
            var front = new Vector3(0, -.201f, .093f);
            var backFoot = rotation * Vector3.Scale(scale, hind);
            var frontFoot = rotation * Vector3.Scale(scale, front);
            float sole = Mathf.Min(backFoot.y, frontFoot.y) - .09f * Mathf.Abs((rotation * Vector3.right).y);
            float rise = Mathf.Max(0, pose.Offset.y - .041f * pose.Run) * .4f;
            var shift = new Vector3(pose.Offset.x * .35f, -sole + rise * brace, rear * (hind.z - backFoot.z)
                + .057f * strike - .021f * rebound - .085f * crouch + .20f * flex
                + .11f * Pulse(0f, .12f, .32f, restTime) - .045f * Pulse(.12f, .32f, .51f, restTime));
            shift += .035f * push;
            body.localPosition = shift * appear;
            float gait = pose.Run * (1 - rear) * (1 - tired) * (1 - load);
            Foot(2, true, 0, gait, .034f * rear);
            Foot(3, false, 0, gait, .029f * rear);
            Foot(4, false, .10f, gait, 0);
            Foot(5, true, .10f, gait, 0);
            // Anchor the front hooves as the body grows and shifts back.
            if (plant > 0f)
            {
                var inverse = Quaternion.Inverse(rotation);
                float reach = Mathf.Clamp(front.z / appear - frontFoot.z - shift.z, -.06f, .06f);
                var fore = inverse * new Vector3(0, sole - frontFoot.y, reach);
                var hindDrop = inverse * Vector3.up * Mathf.Clamp(sole - backFoot.y, -.04f, 0f);
                var weight = new Vector3(plant / scale.x, plant / scale.y, plant / scale.z);
                joints[2].localPosition += Vector3.Scale(fore, weight);
                joints[3].localPosition += Vector3.Scale(fore, weight);
                joints[4].localPosition += Vector3.Scale(hindDrop, weight);
                joints[5].localPosition += Vector3.Scale(hindDrop, weight);
            }
            Follow(new Vector3(-pitch * .29f + 13f * dash + 18f * crouch + 17f * tired + 4f * pant - 46f * flex + 8f * strike + 7f * push.z,
                look + pose.Head.y * .42f + bank * .48f, -tilt * .65f), dt, 27f);
        }

        void Mushroom(float dt, float load, float appear, Vector3 balance, float bounce,
            Vector3 push, float strike, float rebound, float phase)
        {
            float sway = Mathf.Sin(phase) * pose.Run;
            float step = Mathf.Abs(sway);
            float rise = .079f * step * (1 - .7f * load) + Mathf.Max(0, pose.Offset.y) * .25f;
            float impulse = strike - .72f * load - .24f * rebound;
            float roll = entry * 16f * (1f - Ease(.08f, .48f, age)) - 6f * sway + bank * .56f - 10f * push.x;
            float pitch = Mathf.Clamp(balance.x * .54f, -10, 10) + 10f * impulse + 10f * push.z;
            var turn = Quaternion.Euler(pitch, balance.y * .42f, roll);
            var scale = Volume(1 + bounce + .07f * step - .205f * load + .152f * strike - .074f * rebound);
            body.localScale = scale * appear;
            body.localRotation = turn;
            var pivot = new Vector3(0, -.174f, 0);
            body.localPosition = (new Vector3(.018f * sway, rise, .023f * impulse) - turn * Vector3.Scale(pivot, scale)) * appear;
            Foot(2, true, 0, pose.Run * .62f, 0);
            Foot(3, false, 0, pose.Run * .62f, 0);
            Follow(new Vector3(12f * impulse - .52f * pitch + 11f * push.z,
                look + bank * .8f + 4f * load * side, -roll * .82f + pose.Head.z * .51f), dt, 23f);
            joints[1].localScale = Volume(1 - .095f * load + .09f * strike - .045f * rebound);
        }

        void Fish(float dt, float appear, Vector3 balance, float bounce,
            Vector3 push, float strike, float rebound)
        {
            // Swap at the squeeze, with matching body radii. Only one face is
            // visible. The new skin shares the tail phase, then extends its spines.
            float swell = Ease(0, 1, fill);
            float tense = Ease(.76f, 1f, fill);
            float gain = pose.Run;
            swim = Mathf.Repeat(swim + dt * cadence * (5.3f + 9.8f * gain + tense * 6f), 4 * Mathf.PI);
            float beat = Mathf.Sin(swim);
            float thrust = strike - .35f * rebound;
            Spring(ref pulse, ref pulseRate, thrust, 29f, .48f, dt);
            float quiver = tense * Mathf.Sin(40f * age);
            float pitch = 5f * Mathf.Sin(swim * .5f + seed) + balance.x * .28f + 8f * pulse + 10f * push.z;
            var rot = Quaternion.Euler(pitch, look + beat * (3 + gain * 5) + bank * .43f,
                entry * 17f * (1f - Ease(.1f, .58f, age)) + 6f * beat + bank * .87f - 10f * push.x + 4f * quiver);
            var pos = new Vector3(.028f * beat, .61f + .063f * Mathf.Sin(age * 4f * cadence + seed * 6f)
                + .019f * beat - .045f * pulse, .069f * pulse) + .038f * push;
            var scale = Volume(1 + bounce * .62f - .092f * pulse + .034f * quiver)
                * (appear * (1 + .073f * pulse + .025f * quiver));
            float squeeze = Ease(.46f, .52f, fill) * (1 - Ease(.52f, .60f, fill));
            scale = Vector3.Scale(scale, Volume(1 - .125f * squeeze));
            bool large = fill >= .52f;
            float roundScale = Mathf.Lerp(.24f, 1f, swell);
            body.localPosition = pos;
            shell.localPosition = pos + rot * Vector3.forward * (.052f * (1 - Ease(.52f, .75f, fill)));
            body.localRotation = shell.localRotation = rot;
            body.localScale = scale * (1 + 1.18f * swell);
            shell.localScale = scale * roundScale;
            spines.SetBlendShapeWeight(0, 100f * (1 - Ease(.52f, .87f, fill)));
            float tail = Mathf.Sin(swim - .93f) * (18f + 13f * gain) + .86f * bank;
            var wag = Quaternion.Euler(beat * 7f, tail, -6f * beat);
            joints[1].localRotation = shellTail.localRotation = wag;
            joints[1].localScale = new Vector3(1, 1, 1 - .62f * Ease(.22f, .52f, fill));
            if (body.gameObject.activeSelf == large) body.gameObject.SetActive(!large);
            if (shell.gameObject.activeSelf != large) shell.gameObject.SetActive(large);
        }
    }
}
