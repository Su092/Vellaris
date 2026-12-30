using System;
using S.Player;
using UnityEngine;
using Ornament = S.Player.QingciRetarget.Ornament;

namespace S.Battle
{
    // The same Qingci idle/run mixer and elastic pose drive characters and enemies.
    // The enemy's live joints are retargeted from that pose. Clip time is only a combat
    // marker, never the gait clock. The death clip marks when the body disappears.
    internal sealed partial class EnemyMotion : IDisposable
    {
        enum Part
        {
            Core, Ring, Leg, Knee, Foot, Crown, Fin, Cap, Tendril, Curl, Tip, Wing, Spar, Head, Tail, Sting,
            Arm, Claw, Crest, Pad, Dome, NeckLow, NeckHigh, Skirt, Plate, Helm, Guard, Horn, Whip, Upper, Lower
        }

        sealed class Joint
        {
            public readonly Transform bone;
            public readonly Part part;
            public readonly float side;
            public readonly bool rear, middle, centre, outer;
            public readonly Pose rest, origin;
            public readonly Joint parent;
            readonly Quaternion toParent, fromJoint;
            public Vector3 angle, rate;
            public Pose previous;
            public Vector3 previousScale;

            public Joint(Transform t, Transform model, Joint parent)
            {
                bone = t;
                this.parent = parent;
                rest = new Pose(t.localPosition, t.localRotation);
                origin = new Pose(model.InverseTransformPoint(t.position), Quaternion.Inverse(model.rotation) * t.rotation);
                toParent = Quaternion.Inverse(t.parent.rotation) * model.rotation;
                fromJoint = Quaternion.Inverse(toParent) * rest.rotation;
                string name = t.name;
                int dot = name.IndexOf('.');
                part = (Part)Enum.Parse(typeof(Part), dot < 0 ? name : name.Substring(0, dot));
                centre = name.EndsWith(".Center", StringComparison.Ordinal);
                side = centre ? 0 : name.EndsWith(".L", StringComparison.Ordinal) ? -1 : 1;
                rear = name.Contains("Rear");
                middle = name.Contains("Mid");
                outer = name.Contains("Outer");
            }

            public void Turn(Vector3 degrees) =>
                bone.localRotation = toParent * Quaternion.Euler(degrees) * fromJoint;

            public void Shift(Vector3 offset) => bone.localPosition = rest.position + toParent * offset;

            public void Bend(Vector3 target, float frequency, float limit, float dt, bool reset)
            {
                Ornament.Follow(ref angle, ref rate, target, frequency, limit, dt, reset);
                bone.localRotation = toParent * Ornament.Rotation(angle, limit) * fromJoint;
            }
        }

        readonly EnemySpec spec;
        readonly Transform model, bounce;
        readonly Vector3 baseScale;
        readonly Pose restBounce;
        readonly Joint[] joints;
        readonly Joint core, ring;
        readonly SkinnedMeshRenderer skin;
        readonly EnemyCharacterPose pose;
        readonly MoonFlow moonFlow;
        readonly float height, flex;
        readonly bool flying, floating, soft, pincer, plated, neck, tripod, hasFins, ray, moons, cobra;

        System.Random noise;
        float cyclesPerMeter, moodTime, weight, weightRate;
        float flightPhase, flapRate, flightRate, hoverPhase, driftPhase;
        Vector3 gaze, gazeVelocity, interest, upper, upperVelocity;
        float beat, tipBeat, lungeSide, trot, swimPhase, swimPulse, swimGain;
        bool looking, fresh, hitImpulse, dying, wasShot;
        Pose previousBounce;
        Vector3 previousScale;
        float previousFloor, deathGround;
        Vector3 strideDirection, push, killingBlow;
        HitReaction reaction;

        internal float FlightHeight { get; private set; }
        internal BossMotion BossPose { get; private set; }
        internal BossAction Action;
        internal float ActionAge;
        internal bool Enraged;
        internal Vector3 Muzzle => ring != null ? ring.bone.position : core.bone.position;

        internal EnemyMotion(Transform model, EnemySpec spec, float height, QingciMotionSource source, MeshCollider ground)
        {
            this.model = model;
            this.spec = spec;
            this.height = height;
            terrain = ground;
            bounce = model.Find("Rig/Root/Bounce");
            baseScale = bounce.localScale;
            restBounce = new Pose(bounce.localPosition, bounce.localRotation);
            skin = model.Find("Body").GetComponent<SkinnedMeshRenderer>();
            var children = bounce.Find("Core").GetComponentsInChildren<Transform>();
            joints = new Joint[children.Length];
            int count = 0;
            for (int i = 0; i < children.Length; i++)
            {
                Joint parent = null;
                for (int k = i - 1; k >= 0; k--)
                    if (joints[k].bone == children[i].parent) { parent = joints[k]; break; }
                var j = joints[i] = new Joint(children[i], model, parent);
                switch (j.part)
                {
                    case Part.Ring: ring = j; break;
                    case Part.Fin: hasFins = true; break;
                    case Part.Whip: ray = true; break;
                    case Part.Upper: moons = flying = true; break;
                    case Part.Tip: cobra |= j.parent.part == Part.Tail; break;
                    case Part.Wing: flying = true; break;
                    case Part.Cap: floating = true; break;
                    case Part.Dome: soft = true; break;
                    case Part.Arm: pincer = true; break;
                    case Part.Plate: plated = true; break;
                    case Part.NeckLow: neck = true; break;
                    case Part.Foot: count++; break;
                }
            }
            if (moons) moonFlow = new MoonFlow(skin);
            if (spec.boss) BossPose = new BossMotion(model, cobra);
            core = joints[0];
            tripod = count == 3;
            feet = new Foot[count];
            count = 0;
            foreach (var j in joints)
                if (j.part == Part.Foot) feet[count++] = new Foot(j, tripod, pincer);
            skinBones = skin.bones;
            spec.soles ??= EnemySole.Build(model, skin, height, flying);
            if (feet.Length >= 3) Foot.BindStance(feet, spec.soles, skinBones);
            foreach (var sole in spec.soles)
                footprint = Mathf.Max(footprint, Vector3.ProjectOnPlane(sole.centre, Vector3.up).magnitude);
            flex = spec.boss ? .60f : plated ? .8f : floating ? .88f : 1f;
            pose = new EnemyCharacterPose(model, source, ground, height);
        }

        float Range(float lo, float hi) => Mathf.Lerp(lo, hi, (float)noise.NextDouble());

#if UNITY_EDITOR
        // Standalone review tools have no BattleEnemy to supply the spawn row.
        internal void Reset(int seed) => Reset(seed, S.Core.Balance.GameDataCatalog.Current.GetEnemyStats(
            spec.model.name, (S.Core.Balance.EnemyArchetypeRole)spec.role, spec.elite, spec.boss).CycleMeters);
#endif

        internal void Reset(int seed, float cycleMeters)
        {
            if (!(cycleMeters > 0f) || !float.IsFinite(cycleMeters))
                throw new ArgumentOutOfRangeException(nameof(cycleMeters));
            Action = BossAction.None;
            Enraged = false;
            noise = new System.Random(seed);
            float tempo = Range(.92f, 1.08f);
            // Hovering creatures already vary each stroke via flapRate.
            cyclesPerMeter = (floating || flying ? 1f : tempo) / cycleMeters;
            strideDirection = Vector3.forward;
            reaction = default;
            push = killingBlow = Vector3.zero;
            trot = swimGain = swimPulse = 0f;
            pose.Reset(Range(0, 1), Range(0, 1), Range(.84f, 1.13f));
            moodTime = Range(.13f, 1.02f);
            hoverPhase = Range(0f, 1f);
            flightPhase = swimPhase = Range(0f, 1f);
            driftPhase = flightPhase;
            moonFlow?.Reset(flightPhase);
            flapRate = Range(.9f, 1.06f);
            lungeSide = noise.Next(2) == 0 ? -1 : 1;
            landingCarry = Vector3.zero;
            FlightHeight = flightRate = weight = weightRate = 0f;
            upper = upperVelocity = gaze = gazeVelocity = interest = Vector3.zero;
            looking = hitImpulse = dying = wasShot = onSurface = false;
            jelly = default;
            patch = default;
            relief = 0f;
            fresh = true;
            skin.enabled = true;
            foreach (var j in joints) j.angle = j.rate = Vector3.zero;
            foreach (var foot in feet) foot.Reset();
            Neutral();
        }

        public void Dispose() => pose.Dispose();

        internal void Hit() => hitImpulse = true;

        internal void React(Vector3 direction, DamageKind kind, bool armored, bool lethal = false)
        {
            float strength = kind switch
            {
                DamageKind.Critical or DamageKind.Blast or DamageKind.Collision => 1.22f,
                DamageKind.Gravity or DamageKind.Trail or DamageKind.Magnet => .48f,
                _ => 1f
            };
            strength *= armored ? .22f : spec.boss ? .65f : spec.elite ? .85f : 1f;
            if (lethal)
                killingBlow = HitReaction.Planar(direction) * strength;
            else
                reaction.Strike(direction, strength);
        }

        void Neutral()
        {
            // Root carries the FBX axis conversion. The local rest rotation of Bounce cancels it.
            bounce.SetLocalPositionAndRotation(restBounce.position, restBounce.rotation);
            bounce.localScale = baseScale;
            foreach (var j in joints)
            {
                j.bone.SetLocalPositionAndRotation(j.rest.position, j.rest.rotation);
                j.bone.localScale = Vector3.one;
            }
        }

        // Crown and fins share skin weights with the rim. Carry their pivots
        // around the aperture, leaving the legs in Core's unscaled space.
        void AimRing(float phase)
        {
            float scale = RingScale(phase, spec.impactTime);
            float charge = (1f - scale) / .365f;
            float angle = (hasFins ? 11.5f : -10f) * charge;
            var turn = Quaternion.AngleAxis(angle, Vector3.forward);
            var settle = Vector3.down * (.119f * height * charge);
            foreach (var j in joints)
            {
                if (j.part != Part.Ring && j.part != Part.Crown && j.part != Part.Fin) continue;
                var radius = j.origin.position - ring.origin.position;
                j.Shift(turn * (scale * radius) - radius + settle);
                j.Turn(Vector3.forward * angle);
                j.bone.localScale = Vector3.one * scale;
            }
        }

        internal static float RingScale(float phase, float release)
        {
            if (phase <= release)
            {
                float t = Mathf.Clamp01(phase / release);
                return Mathf.Lerp(1f, .635f, Ease(0f, .957f, t * (.52f + .48f * t)));
            }
            float u = Mathf.InverseLerp(release, 1f, phase);
            float t2 = u * .585f;
            const float decay = 24f * .43f, oscillation = 21.667f;
            float response = Mathf.Exp(-decay * t2) * (Mathf.Cos(oscillation * t2)
                + decay / oscillation * Mathf.Sin(oscillation * t2));
            return 1f - .365f * response * (1f - Ease(.62f, 1f, u));
        }

        static float Ease(float start, float end, float t) =>
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(start, end, t));

        // Timing is in seconds. The hit always lands at the gameplay marker, but the
        // preparatory weight shift, quick extension and follow-through vary by anatomy.
        readonly struct Gesture
        {
            public readonly float load, strike, recoil, flinch, power;
            public Gesture(EnemyMotion m, AnimationClip clip, float t)
            {
                load = strike = recoil = flinch = 0f;
                if (clip == m.spec.hit)
                    flinch = Ease(0, .065f, t) * (1f - Ease(.083f, clip.length * .78f, t));
                if (clip == m.spec.attack)
                {
                    float release = m.spec.impactTime * clip.length;
                    float snap = m.spec.boss ? .194f : m.neck ? .132f : m.flying ? .154f : .116f;
                    float settle = m.spec.boss || m.plated ? .38f : m.pincer ? .29f : .235f;
                    float lead = release - snap;
                    load = Ease(0f, lead * (m.soft ? .97f : .79f), t) * (1f - Ease(lead, release, t));
                    strike = Ease(lead, release, t) * (1f - Ease(release + .052f, release + settle, t));
                    recoil = Ease(release + .05f, release + settle, t) *
                        (1f - Ease(release + settle, clip.length - .025f, t));
                }
                power = strike - .72f * load - .21f * recoil;
            }
        }

        void Attend(float dt, Vector3 aim, float relax)
        {
            // Short looks are separated by rests. A change of target or attack recentres
            // the head; left/right weight transfer has its own, slower response.
            moodTime -= dt;
            if (moodTime <= 0f)
            {
                looking = !looking;
                interest = looking ? new Vector3(Range(-5f, 4f), Range(-15f, 15f), Range(-6f, 6f)) : Vector3.zero;
                moodTime = looking ? Range(.38f, 1.08f) : Range(.62f, 2.16f);
            }
            float yaw = aim.sqrMagnitude < .0001f ? 0 : Mathf.Atan2(aim.x, aim.z) * Mathf.Rad2Deg;
            float pitch = -Mathf.Asin(Mathf.Clamp(aim.y, -1f, 1f)) * Mathf.Rad2Deg;
            var target = new Vector3(Mathf.Clamp(pitch, -15f, 14f), Mathf.Clamp(yaw, -19f, 19f), 0);
            Ornament.Follow(ref gaze, ref gazeVelocity, target + interest * relax, 17f, 24f, dt, fresh);
            float shift = (interest.y * .052f + interest.z * .07f) * relax;
            int steps = Mathf.CeilToInt(dt * 120f);
            for (int n = 0; n < steps; n++)
                QingciElasticMotion.Spring(ref weight, ref weightRate, shift, 8f, .73f, dt / steps);
        }

        // The motor already measured the surface below the body. Keep the gait
        // in a level frame, then orient its complete footprint as a unit. Restore
        // that frame before the next solve or the blend into the death clip.
        internal void Sample(AnimationClip clip, float time, float dt, Vector3 localVelocity, Vector3 aim,
            Plane surface = default)
        {
            if (onSurface) bounce.SetLocalPositionAndRotation(levelPose.position, levelPose.rotation);
            onSurface = (cobra || soft || feet.Length >= 3) && surface.normal.y > .7f;
            if (clip == spec.death && !dying)
            {
                landingNormal = surface.normal.y > .7f ? surface.normal : Vector3.up;
                deathGround = onSurface ? 0f : surface.normal.y > .7f
                    ? -surface.GetDistanceToPoint(model.position) / surface.normal.y
                    : flying ? -spec.hoverHeight - FlightHeight : 0f;
            }
            Evaluate(clip, time, dt, localVelocity, aim);
            if (!onSurface) return;
            levelPose = new Pose(bounce.localPosition, bounce.localRotation);
            AlignToSurface(surface);
        }

        void Evaluate(AnimationClip clip, float time, float dt, Vector3 localVelocity, Vector3 aim)
        {
            if (clip == spec.death)
            {
                Death(time, Mathf.Min(dt, .14f));
                return;
            }
            bool walk = clip == spec.walk;
            // A newly spawned or recycled model is in its bind pose until the first tick.
            if (fresh && walk && dt <= 0f && Action == BossAction.None) return;
            bool shot = clip == spec.attack && spec.role == EnemyRole.Ranged;
            if (clip == spec.attack && time == 0f)
                lungeSide = Mathf.Abs(weight) > .19f ? Mathf.Sign(weight) : -lungeSide;
            float h = Mathf.Min(.14f, dt);
            push = reaction.Sample(model, dt);
            var g = new Gesture(this, clip, time);
            float relax = walk ? 1f - .88f * pose.Run : 0f;
            Attend(h, aim, relax);
            // Only planar travel advances gait. Status, strafing and collision slowdown
            // are already in the motor velocity. Never scale the combat or spring clock.
            // Charge drives its own four-beat gait at the dash cadence.
            var travel = walk && Action != BossAction.Charge ? Vector3.ProjectOnPlane(localVelocity, Vector3.up) : Vector3.zero;
            if (flying && !ray && dt > 0f)
                landingCarry = Vector3.ClampMagnitude(Vector3.ProjectOnPlane(localVelocity, Vector3.up) * .14f,
                    height * model.lossyScale.y * (moons ? .11f : .25f));
            float speed = travel.magnitude;
            float cycles = speed * cyclesPerMeter;
            pose.Advance(dt, travel, flying ? .32f * cycles : cycles, gaze.x, hitImpulse);
            if (dt > 0f) hitImpulse = false;
            if (shot)
            {
                Neutral();
                AimRing(time / clip.length);
                // Keep the launch socket on the authored path at release.
                float release = spec.impactTime * clip.length;
                core.Turn(HitReaction.Tilt(push) * (6f * Ease(0f, .09f, Mathf.Abs(time - release))));
                wasShot = true;
                foreach (var foot in feet) foot.Reset();
                fresh = true;
                return;
            }

            if (wasShot)
            {
                wasShot = false;
                Neutral();
            }
            if (feet.Length == 4)
            {
                // Keep the stride clock continuous when changing gait. The fore
                // feet progressively move closer in time to the opposite hind feet.
                trot = Mathf.MoveTowards(trot, Ease(2.05f, 4.15f, speed), h * 3.5f);
                if (travel.sqrMagnitude > .001f)
                    strideDirection = Vector3.Lerp(strideDirection, travel.normalized, fresh ? 1f : 1f - Mathf.Exp(-16f * h));
            }
            if (floating) Swim(h, speed, clip == spec.attack, g);
            if (soft)
            {
                JellyBody(h, g, travel, cycles);
                Ground(g);
                fresh = false;
                return;
            }
            if (ray || moons || cobra) Glide(h, g, cycles);
            else if (flying) Fly(h, g, cycles);
            Body(h, g);
            // A long kinematic chain takes several frames to transmit a strike. Drive
            // its root early so the claw or tip arrives with the gameplay impact.
            float lead = floating ? .055f : pincer ? .077f : neck ? .066f : flying ? .067f : spec.boss ? .052f : 0f;
            var reach = clip == spec.attack && lead > 0f
                ? new Gesture(this, clip, Mathf.Min(clip.length, time + lead * Ease(0f, .19f, time))) : g;
            if (cobra) Serpent(h, reach, g);
            else if (ray) RayFins(h, reach, g);
            else if (moons)
            {
                moonFlow.Advance(h, pose.Run, g.strike, g.flinch);
                DriftMoons();
            }
            else Appendages(h, reach, g);
            foreach (var foot in feet) foot.Place(this, h, g);
            if (feet.Length >= 3) BalanceFeet(g);
            if (BossPose != null && (Action != BossAction.None || Enraged))
            {
                BossPose.Apply(Action, ActionAge, Enraged);
                Ground(g);
                bounce.position += model.TransformVector(new Vector3(0, BossPose.Lift, BossPose.Offset));
            }
            else if (!flying) Ground(g);
            fresh = false;
        }

        void Body(float dt, Gesture g)
        {
            float breath = (pose.Chest.x - 2.2f) * (1f - pose.Run);
            float squash = (pose.Scale - 1f) * flex + .009f * breath * flex
                - g.load * (spec.boss ? .058f : .105f)
                + g.strike * (spec.boss ? -.105f : .082f)
                - .045f * g.recoil - .115f * g.flinch;
            if (moons) squash *= .52f;
            float vertical = Mathf.Clamp(1f + squash, .71f, 1.26f);
            float width = 1f / Mathf.Sqrt(vertical);
            bounce.localScale = Vector3.Scale(baseScale, new Vector3(width, vertical, width));
            // Shift towards the supporting side using actual foot elevation, including
            // the short corrective step on a turn. Broad stances need less roll.
            float support = Mathf.Clamp((pose.Right.step.y - pose.Left.step.y) * 15f, -1f, 1f);
            support *= (feet.Length == 2 ? 1f : tripod ? .79f : feet.Length > 0 ? .47f : .24f) *
                (1f - Mathf.Clamp01(g.load + g.strike + g.flinch));
            if (feet.Length == 4)
            {
                // Weight flows off the hind leg as the same-side foreleg starts its swing.
                float phase = pose.StridePhase * (2f * Mathf.PI);
                support = -Mathf.Sin(phase) * (1f - trot) * pose.Run * .53f;
            }
            var shift = new Vector3(1.43f * pose.Offset.x - support * .022f + weight * .031f, 0, 0);
            shift.z = (spec.boss ? .148f : .114f) * g.power - .021f * g.load;
            shift.x += lungeSide * (.032f * g.load - .018f * g.strike);
            if (feet.Length >= 3)
            {
                if (feet.Length == 4) shift.x = weight * .022f - support * .034f;
                shift.x *= .74f;
                shift.z *= .62f;
            }
            if (floating)
            {
                shift.x *= .42f;
                shift.y = .064f + .13f * pose.Offset.y + breath * .009f - .057f * g.strike - swimPulse * .031f;
                shift.z -= swimPulse * .024f;
            }
            else if (cobra)
            {
                shift.x = .034f * beat + weight * .014f;
                shift.y = 0f;
                shift.z *= .45f;
            }
            else if (moons)
            {
                // Only the actor facing the target can turn the model.
                shift = new Vector3(.011f * tipBeat, -.012f * g.strike, .037f * g.power) + .09f * push;
                bounce.position = model.TransformPoint(shift * height);
                return;
            }
            else if (ray)
            {
                shift.y = -.13f * g.strike;
                shift.z += .40f * g.power;
            }
            else if (flying) shift.y = beat * .045f - g.strike * .196f;
            else shift.y = Mathf.Max(0f, pose.Offset.y - .060f * pose.Run) * .72f;
            shift += push * (cobra ? .024f : feet.Length >= 3 ? .045f : flying ? .12f : .078f);
            bounce.position = model.TransformPoint(shift * height);

            // The weight-bearing body leads. The upper joints and ornaments absorb
            // the difference between the current direction and the delayed one.
            var balance = pose.Hips + pose.Chest * (neck ? .43f : .78f);
            balance.y += gaze.y * .36f;
            balance.z += support * 3.7f - weight * 4.9f + gaze.z * .56f;
            balance.x += (spec.boss ? 18f : flying ? 20f : neck ? 9f : 13f) * g.power;
            balance.y += lungeSide * (9f * g.load - 4f * g.strike);
            balance.z += lungeSide * 3f * g.load;
            if (feet.Length >= 3)
            {
                // The character can lean over a single hip. On a wide stance
                // carry the lean in the upper body; avoid lifting the rear row.
                float action = Mathf.Clamp01(g.load + g.strike + g.flinch);
                balance.x *= Mathf.Lerp(plated ? .073f : .13f, .65f, action);
                balance.z *= Mathf.Lerp(plated ? .23f : .37f, .61f, action);
                balance.y *= Mathf.Lerp(.72f, 1f, action);
            }
            if (floating)
            {
                balance *= Mathf.Lerp(.38f, .85f, Mathf.Clamp01(g.strike + g.flinch));
                balance.x += 3.4f * swimPulse;
            }
            // Keep the coiled base on its support plane. Pitch belongs to the neck.
            if (cobra) balance = new Vector3(0, .68f * balance.y + 8f * beat, 0);
            if (ray)
            {
                balance.x *= .56f;
                balance.z = .6f * balance.z + 3f * tipBeat;
            }
            if (!cobra) balance += HitReaction.Tilt(push) * (feet.Length >= 3 ? 8f : 14f);
            Ornament.Follow(ref upper, ref upperVelocity, balance, spec.boss ? 15f : 19f, 35f, dt, fresh);
            core.Turn(balance);
            core.angle = balance;
        }

        internal const float RuptureTime = 16f / 24f;

        // This also marks the last pose captured by the shell effect.
        internal float BurstTime => !flying ? RuptureTime : moons ? .28f : ray ? .29f : .31f;

        void Death(float time, float dt)
        {
            bool landed = flying && time >= BurstTime;
            if (landed) time = BurstTime;
            // Settle the wisps into the support hull during the fall.
            moonFlow?.Apply(1f - Ease(.11f, BurstTime, time), time);
            if (!dying)
            {
                dying = true;
                previousBounce = new Pose(bounce.localPosition, bounce.localRotation);
                previousScale = bounce.localScale;
                previousFloor = flying ? FlightSupport(moons ? core.bone : null) : 0f;
                if (!flying && spec.soles.Length > 0)
                {
                    previousFloor = float.PositiveInfinity;
                    foreach (var sole in spec.soles)
                        previousFloor = Mathf.Min(previousFloor, sole.LowestY(skinBones) - model.position.y);
                }
                foreach (var j in joints)
                {
                    j.previous = new Pose(j.bone.localPosition, j.bone.localRotation);
                    j.previousScale = j.bone.localScale;
                    if (moons && j.part == Part.Upper) upperFloor = FlightSupport(j.bone);
                    if (moons && j.part == Part.Lower) lowerFloor = FlightSupport(j.bone);
                }
            }
            // Reuse the clip's hide key on impact. The pose below stays at the
            // exact contact time even when the renderer skipped past it.
            spec.death.SampleAnimation(model.gameObject, landed ? RuptureTime : time);
            foreach (var j in joints)
            {
                j.bone.SetLocalPositionAndRotation(j.previous.position, j.previous.rotation);
                j.bone.localScale = j.previousScale;
            }
            float compress = flying ? Ease(.055f, BurstTime, time)
                : Ease(0f, S.World.EnemyRupture.CompressionEnd, time);
            float expand = Ease(.515f, RuptureTime, time);
            float scale = 1f - .20f * compress + .40f * expand;
            bounce.SetLocalPositionAndRotation(previousBounce.position * scale, previousBounce.rotation);
            bounce.localScale = previousScale * scale;
            // One-shot kills skip the stun clip. Carry the blow into compression,
            // then return to the original burst position on the death clock.
            float kick = Ease(0f, .065f, time) * (1f - Ease(.09f, Mathf.Min(.32f, BurstTime), time));
            bounce.position += killingBlow * (.115f * height * model.lossyScale.y * kick);
            if (flying)
            {
                Land(time);
                return;
            }
            float floor = Mathf.Lerp(previousFloor, deathGround, Ease(0f, .16f, time));
            if (floating)
            {
                // Keep the wave travelling down the arms while the cap folds.
                // Recompute support because the lowest tip can change mid-stroke.
                Swim(dt, 0f, false, default);
                foreach (var j in joints)
                    if (j.part == Part.Tendril || j.part == Part.Curl || j.part == Part.Tip)
                        Arm(j, dt, default, default, Vector3.zero, compress - 1.55f * expand);
                if (spec.soles.Length > 0)
                {
                    float low = float.PositiveInfinity;
                    foreach (var sole in spec.soles) low = Mathf.Min(low, sole.LowestY(skinBones));
                    bounce.position += Vector3.up * (floor + model.position.y - low);
                }
            }
            else bounce.position += Vector3.up * (floor - previousFloor * scale);
        }
    }
}
