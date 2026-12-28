using UnityEngine;
using static UnityEngine.Mathf;

namespace S.Player
{
    internal enum TavernRole
    {
        // These values are serialized in the room. Playable names match PlayerRoster IDs.
        Longarm = 0, Cloud = 1, Firefly = 2, Ink = 3, Sprout = 4, Stag = 5, Chef = 6,
        Unicorn = 7, Elder = 8, Lantern = 9, Cap = 10, Blossom = 11, Strongman = 12,
        Qingci = 13, DouKui = 14, LiMao = 15, SanYe = 16, ShuangJiao = 17
    }

    // Samples gestures between the locomotion mixer and elastic solve. Limb offsets use the final rig.
    internal sealed partial class TavernPerformance
    {
        enum Act
        {
            Stretch, Pendulum, Bow, Wave, Conduct, Sniff, TailChase, Peek, Hide, Hop, Listen,
            Sneeze, Mix, Serve, Doze, Polish, Braid, Overlook, Float, Twirl, Bloom, Flex, Stamp,
            Balance, Salute, Brim, Breeze, Charge, Read, Sip, Warm, Toast, Offer,
            Dangle, Recline, SeatNap, SeatStretch, SeatLook, SeatWave, SeatNod,
            Knuckles, Flourish, TailDive, Cover, Bud, Antlers, Sleeves, HornDip, Comb, Drift,
            Ear, Petals, Curl, HornBalance, Inspect, Encore, Leaf, Windup, Ripple, Track, Twitch, Pounce
        }

        static Act[] Repertoire(TavernRole role, bool items) => role switch
        {
            TavernRole.Longarm => new[] { Act.Pendulum, Act.Knuckles, Act.Wave, Act.Bow },
            TavernRole.Cloud => new[] { items ? Act.Conduct : Act.Flourish, Act.Bow, Act.Brim, Act.Wave },
            TavernRole.Firefly => new[] { Act.Ripple, Act.TailChase, Act.Twitch, Act.TailDive, Act.Track, Act.Hop, Act.Listen, Act.Pounce },
            TavernRole.Ink => new[] { Act.Hide, Act.Peek, Act.Doze, Act.Cover },
            TavernRole.Sprout => new[] { Act.Hop, Act.Sneeze, Act.Bloom, Act.Bud },
            TavernRole.Stag => new[] { Act.Listen, Act.Bow, Act.Sniff, Act.Antlers },
            TavernRole.Chef when !items => new[] { Act.Stretch, Act.Listen, Act.Sniff, Act.Bow, Act.Sleeves },
            TavernRole.Chef => new[] { Act.Mix, Act.Offer, Act.Sniff, Act.Wave, Act.Serve },
            TavernRole.Unicorn => new[] { Act.Doze, Act.Polish, items ? Act.Sip : Act.Listen, Act.HornDip, Act.Sneeze },
            TavernRole.Elder => new[] { Act.Overlook, Act.Braid, items ? Act.Read : Act.Comb, Act.Bow, Act.Doze },
            TavernRole.Lantern => new[] { Act.Float, Act.Twirl, Act.Peek, Act.Drift },
            TavernRole.Cap => new[] { Act.Brim, Act.Peek, Act.Ear, Act.Wave },
            TavernRole.Blossom => new[] { Act.Bloom, Act.Breeze, Act.Petals, Act.Bow },
            TavernRole.Strongman => new[] { Act.Flex, Act.Stamp, Act.Curl, Act.Stretch },
            TavernRole.Qingci => new[] { Act.HornBalance, Act.Charge, Act.Stretch, Act.Listen, Act.Wave },
            TavernRole.DouKui => new[] { Act.Salute, Act.Stamp, Act.Brim, Act.Flex, Act.Inspect },
            TavernRole.LiMao => new[] { Act.Brim, Act.Bow, Act.Encore, items ? Act.Serve : Act.Listen, Act.Stretch },
            TavernRole.SanYe => new[] { Act.Breeze, Act.Hop, Act.Bloom, Act.Leaf, Act.Balance },
            TavernRole.ShuangJiao => new[] { Act.Charge, Act.Windup, Act.Stamp, Act.Listen, Act.Flex },
            _ => throw new System.ArgumentOutOfRangeException(nameof(role))
        };

        readonly Transform body, bounce, chest, head, left, right, tail, tip;
        readonly Transform leftPalm, rightPalm, brim;
        readonly TavernArm leftArm, rightArm;
        readonly TavernSkin[] skins;
        readonly TavernFirefly firefly;
        readonly TavernDetails details;
        readonly TavernClearance clearance;
        readonly Matrix4x4 goalSpace;
        Vector3 drag, dragRate;
        readonly Vector3 brimPoint;
        float frameTime, wrist, flexL, flexR, contact, leftContact, liftPlane;
        Vector3 handGoal, leftGoal;
        readonly Quaternion leftBind, rightBind;
        readonly Transform[] joints;
        readonly Pose[] sampled;
        readonly System.Random random;
        Act[] acts;
        readonly TavernRole role;
        readonly float tempo;
        Vector3 torso, torsoV, glance, glanceV, arms, armsV, follow, followV;
        float time, elapsed, duration, rest, rise, riseV;
        float w, beat, pulse, breath, sway, footSwing, pace, stepLift, stepRate;
        internal float Attention, Focus;
        internal float Extension { get; private set; }
        internal bool OnSofa => seated || Transition;
        internal bool Transition { get; private set; }
        float sit, crouch, flight;
        readonly Act[] standing;
        Act[] sitting;
        int index;
        bool applied;
        internal float Spell { get; private set; }

        // Crossing the inner radius queues one response. Re-arm only beyond the outer radius.
        const float Near = 1.95f, Far = 2.6f;
        bool inside, pending, responding, talking, seated;
        int greetings;
        Act current;
        TavernProps props;
        Transform book, cup;
        readonly Transform legL, legR, footL, footR;
        internal bool Busy => duration > 0 || pending;
        internal bool Greeting => responding && duration > 0;
        internal bool Walking { get; set; }

        internal void Observe(float distance, bool speaking = false)
        {
            talking = speaking;
            if (distance > Far) inside = pending = false;
            else if (!inside && distance < Near)
            {
                inside = true;
                pending = !responding;
            }
            if (talking) pending = false;
        }

        internal void SetGuest(bool onSofa, TavernProps items)
        {
            props = items;
            seated = onSofa;
            sit = seated ? 1 : 0;
            if (!seated) return;
            sitting ??= items != null
                ? new[] { Act.Read, Act.SeatNap, Act.Sip, Act.Dangle, Act.Warm, Act.Recline }
                : new[] { Act.Dangle, Act.SeatLook, Act.Recline, Act.SeatStretch, Act.SeatNap };
            acts = sitting;
            index = random.Next(acts.Length);
        }

        internal void SeatMotion(float weight, float compression, float airborne, bool changing)
        {
            sit = weight;
            crouch = compression;
            flight = airborne;
            Transition = changing;
            if (changing || seated == (weight > .5f)) return;
            seated = !seated;
            acts = seated ? sitting : standing;
            index = random.Next(acts.Length);
            rest = .52f;
        }

        Act GreetingAct()
        {
            bool first = (greetings++ & 1) == 0;
            if (seated) return first ? (props != null ? Act.Toast : Act.SeatNod) : Act.SeatWave;
            return role switch
            {
                TavernRole.Longarm => first ? Act.Wave : Act.Knuckles,
                TavernRole.Cloud => first ? Act.Brim : Act.Flourish,
                TavernRole.Firefly => first ? Act.TailDive : Act.Hop,
                TavernRole.Ink => first ? Act.Cover : Act.Peek,
                TavernRole.Sprout => first ? Act.Bud : Act.Bloom,
                TavernRole.Stag => first ? Act.Antlers : Act.Bow,
                TavernRole.Chef => first ? (props != null ? Act.Offer : Act.Sleeves) : Act.Wave,
                TavernRole.Unicorn => first ? (props != null ? Act.Toast : Act.HornDip) : Act.Peek,
                TavernRole.Elder => first ? Act.Bow : Act.Comb,
                TavernRole.Lantern => first ? Act.Drift : Act.Peek,
                TavernRole.Cap => first ? Act.Ear : Act.Brim,
                TavernRole.Blossom => first ? Act.Petals : Act.Bow,
                TavernRole.Strongman => first ? Act.Salute : Act.Curl,
                TavernRole.Qingci => first ? Act.Wave : Act.HornBalance,
                TavernRole.DouKui => first ? Act.Inspect : Act.Salute,
                TavernRole.LiMao => first ? Act.Brim : Act.Encore,
                TavernRole.SanYe => first ? Act.Hop : Act.Leaf,
                TavernRole.ShuangJiao => first ? Act.Windup : Act.Flex,
                _ => Act.Wave
            };
        }

        void Advance(float dt, bool idle)
        {
            if (!idle || Walking || Transition)
            {
                duration = elapsed = 0;
                responding = false;
                rest = .65f;
                return;
            }
            if (duration > 0)
            {
                elapsed += dt;
                if (elapsed < duration) return;
                duration = elapsed = 0;
                responding = false;
                rest = Range(1.1f, 2.65f);
            }
            if (talking) return;
            rest -= dt;
            if (pending)
            {
                current = GreetingAct();
                pending = false;
                responding = true;
            }
            else
            {
                if (rest > 0) return;
                index = (index + 1) % acts.Length;
                current = acts[index];
            }
            duration = current switch
            {
                Act.Read => 4.8f,
                Act.Ripple or Act.Track => 3.32f,
                Act.Pounce => 2.68f,
                Act.Twitch => 2.32f,
                Act.Sip or Act.Warm or Act.Doze or Act.SeatNap or Act.Recline or Act.Dangle or Act.Mix or Act.Pendulum => 3.05f,
                Act.Hop => 1.52f,
                Act.Sneeze or Act.Stamp => 1.93f,
                Act.Brim or Act.Encore or Act.Polish or Act.Inspect => 2.78f,
                Act.Sleeves or Act.Curl or Act.Comb or Act.Cover or Act.Petals => 3.15f,
                Act.Leaf or Act.Bud or Act.TailDive or Act.HornDip or Act.Windup => 2.43f,
                Act.Wave or Act.SeatWave or Act.Salute or Act.Flourish => 2.52f,
                _ => Range(1.85f, 2.55f)
            };
        }

        public TavernPerformance(Transform model, Transform root, TavernRole role, TavernProps props = null)
        {
            body = model;
            this.props = props;
            bounce = root;
            this.role = role;
            chest = root.Find("Hips/Chest");
            head = chest.Find("Head");
            left = chest.Find("Arm.L");
            right = chest.Find("Arm.R");
            if (left) leftBind = left.localRotation;
            if (right) rightBind = right.localRotation;
            leftPalm = left ? left.Find("Hand.L") : null;
            rightPalm = right ? right.Find("Hand.R") : null;
            SkinnedMeshRenderer near = null;
            if (leftPalm && rightPalm)
            {
                leftArm = new TavernArm(model, left, leftPalm, role, -1);
                rightArm = new TavernArm(model, right, rightPalm, role, 1);
                var renderers = model.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                skins = new TavernSkin[renderers.Length];
                for (int i = 0; i < renderers.Length; ++i)
                {
                    skins[i] = new TavernSkin(renderers[i], role, leftArm, rightArm);
                    if (!near || renderers[i].sharedMesh.vertexCount > near.sharedMesh.vertexCount) near = renderers[i];
                }
                brim = head.Find("Hat") ?? head.Find("Helmet") ?? head;
                var rim = role switch
                {
                    TavernRole.Cloud => new Vector3(.112f, .48f, .121f),
                    TavernRole.LiMao => new Vector3(-.348f, .586f, .224f),
                    TavernRole.DouKui => new Vector3(.364f, .615f, .228f),
                    _ => new Vector3(.219f, .499f, .256f)
                };
                brimPoint = brim.InverseTransformPoint(model.TransformPoint(rim));
            }
            details = new TavernDetails(model, head, role);
            if (details.Rim)
            {
                brimPoint = details.Rim.InverseTransformPoint(brim.TransformPoint(brimPoint));
                brim = details.Rim;
            }
            if (near && near.sharedMesh.isReadable)
                clearance = new TavernClearance(model, near, role, leftArm, rightArm);
            goalSpace = head.worldToLocalMatrix * body.localToWorldMatrix;
            legL = root.Find("Hips/Leg.L");
            legR = root.Find("Hips/Leg.R");
            tail = head.Find("Tail");
            if (tail) tip = tail.Find("Tail.Tip");
            if (role == TavernRole.Firefly && tail && tip) firefly = new TavernFirefly(model, head, tail, tip);
            footL = legL ? legL.Find("Foot.L") : null;
            footR = legR ? legR.Find("Foot.R") : null;
            joints = new[] { bounce, chest, head, left, right, tail, tip, legL, legR, footL, footR,
                leftPalm, rightPalm, leftArm?.Elbow, rightArm?.Elbow };
            sampled = new Pose[joints.Length];
            random = new System.Random(System.Environment.TickCount ^ ((int)role + 1) * 7919);
            acts = standing = Repertoire(role, props != null);
            tempo = role switch
            {
                TavernRole.Sprout or TavernRole.Firefly or TavernRole.SanYe => 1.13f,
                TavernRole.Elder or TavernRole.Unicorn or TavernRole.Strongman => .82f,
                _ => 1f
            };
            time = Range(0, 20);
            index = random.Next(acts.Length);
            rest = Range(.5f, 2.3f);
        }

        float Range(float a, float b) => Lerp(a, b, (float)random.NextDouble());

        internal void Dispose()
        {
            details.Dispose();
            firefly?.Dispose();
            if (skins == null) return;
            foreach (var skin in skins) skin.Dispose();
            leftArm.Dispose();
            rightArm.Dispose();
        }

        public void Restore()
        {
            if (!applied || !bounce) return;
            details.Restore();
            for (int i = 0; i < joints.Length; ++i)
                if (joints[i]) joints[i].SetLocalPositionAndRotation(sampled[i].position, sampled[i].rotation);
            applied = false;
        }

        void Rotate(Transform bone, Vector3 angles)
        {
            if (bone) bone.rotation = body.rotation * Quaternion.Euler(angles) * Quaternion.Inverse(body.rotation) * bone.rotation;
        }

        // The hanging palms are level with the feet at rest. Reduce the reach on the low side.
        void SupportPalm(Transform arm, Transform palm)
        {
            float floor = body.position.y + .227f * bounce.localScale.y;
            float below = floor - palm.position.y;
            if (below > 0) arm.position += Vector3.up * below;
        }

        // The short legs share the belly skin. Keep the thigh swing shallow,
        // bringing the toes forward with the ankle instead of twisting the pelvis.
        void SitLeg(Transform leg, Transform foot, float kick)
        {
            leg.position += body.TransformVector(new Vector3(0, .0016f * Max(0, -kick), .028f) * sit);
            Rotate(leg, new Vector3(kick * .65f * sit, 0, 0));
            Rotate(foot, new Vector3((-12 + .6f * kick) * sit, 0, 0));
        }

        void LongSwing(Transform arm, float side, float angle, float forward)
        {
            // The continuous shoulder skin joins the torso below the joint.
            // Swing about the fold, so the inner seam does not travel with the wrist.
            var hinge = body.TransformPoint(new Vector3(.307f * side, .6f, .035f));
            var delta = body.rotation * Quaternion.Euler(forward * .54f, 0, angle * side * .61f)
                * Quaternion.Inverse(body.rotation);
            arm.SetPositionAndRotation(hinge + delta * (arm.position - hinge), delta * arm.rotation);
        }

        void Reach(Transform arm, Transform palm, Vector3 point, float blend)
        {
            if (!arm || !palm) return;
            var bind = arm == left ? leftBind : rightBind;
            var toward = arm.parent.InverseTransformVector(point - arm.position);
            var axis = bind * palm.localPosition;
            if (role == TavernRole.Qingci)
                toward.x = (arm == left ? -1 : 1) * .34f * toward.z;
            var aim = Quaternion.FromToRotation(axis, toward);
            // Always aim from bind pose. Swinging a second time from the raised
            // arm introduces a large axial twist on the round shoulder.
            arm.localRotation = Quaternion.Slerp(arm.localRotation, aim * bind, blend);
            // Allow a small shoulder follow on the grip.
            if (role == TavernRole.Qingci)
            {
                // The arms and torso share vertices. Translate along the front of
                // the body, avoiding a fold from pulling the shoulder across it.
                var delta = body.InverseTransformVector(point - palm.position);
                delta.y = Mathf.Clamp(delta.y, -.055f, .008f);
                delta.z = Mathf.Clamp(delta.z, 0, .086f);
                delta.x = Mathf.Clamp(delta.x, -.075f, .075f);
                arm.position += body.TransformVector(delta) * blend;
            }
            else arm.position += Vector3.ClampMagnitude(point - palm.position, .169f) * blend;
        }

        void Hold(float w, float beat, float pulse)
        {
            bool reading = current == Act.Read;
            bool carrying = reading || current == Act.Sip || current == Act.Toast || current == Act.Offer || current == Act.Warm;
            bool show = carrying && w > .002f && props != null;
            if (book && book.gameObject.activeSelf != (show && reading)) book.gameObject.SetActive(show && reading);
            if (cup && cup.gameObject.activeSelf != (show && !reading)) cup.gameObject.SetActive(show && !reading);
            if (!show) return;

            bool tankard = role == TavernRole.Chef || role == TavernRole.Unicorn;
            ref Transform item = ref (reading ? ref book : ref cup);
            if (!item) item = props.Create(body, reading, tankard);
            if (!item) return;
            float height = body.InverseTransformPoint(head.position).y;
            float size = reading ? 1.04f : tankard ? .82f : role == TavernRole.Qingci ? 1.16f : 1.08f;
            float depth = role switch
            {
                TavernRole.Unicorn => .325f,
                TavernRole.Qingci => .296f,
                TavernRole.SanYe => .313f,
                TavernRole.ShuangJiao => .363f,
                TavernRole.Chef => .37f,
                TavernRole.Elder => .398f,
                _ => .37f
            };
            // The head joint is at the eye line for Qingci, at the neck on the taller rigs.
            float below = role switch
            {
                TavernRole.Unicorn => .205f,
                TavernRole.Qingci => .146f,
                TavernRole.SanYe or TavernRole.Elder => .104f,
                _ => .062f
            };
            float x = 0, y = height - below, pitch = 0, roll = 0;
            switch (current)
            {
                case Act.Read:
                    pitch = -36 + 5 * beat; roll = -3 * beat;
                    depth += .02f; break;
                case Act.Warm:
                    y -= .035f; x = .035f * beat; break;
                case Act.Sip:
                    y += .095f * pulse; pitch = -26 * pulse; depth -= .032f * pulse; break;
                case Act.Toast:
                    x = .28f; y += .155f + .06f * pulse; roll = 9 * beat; depth -= .09f; break;
                case Act.Offer:
                    x = .148f * pulse; y = .638f + .018f * beat; depth += .05f * pulse; break;
            }
            // Qingci's continuous belly has very little shoulder travel.
            // Carry the cup by its handle instead of pinching both arms inward.
            bool handle = role == TavernRole.Qingci && !reading;
            if (handle && current != Act.Toast)
            {
                x += .156f;
                depth = .334f;
                roll += 6 * pulse;
            }
            float blend = SmoothStep(0, 1, w / .64f);
            item.localScale = Vector3.one * (size * blend);
            item.SetLocalPositionAndRotation(new Vector3(x, y - .16f * (1 - w), depth),
                Quaternion.Euler(pitch * w, 0, roll * w));
            float grip = reading ? .269f : tankard ? .119f : .095f;
            float gripY = reading ? -.031f : .015f;
            if (role == TavernRole.Qingci && !reading)
            {
                grip = .105f;
                gripY = .034f;
            }
            float gripZ = reading ? -.077f : -.036f;
            if (!handle && current != Act.Toast)
                Reach(left, leftPalm, item.TransformPoint(-grip, gripY, gripZ), w);
            Reach(right, rightPalm, item.TransformPoint(grip, gripY, gripZ), w);
        }

        internal void Sample(float dt, bool idle, float runWeight)
        {
            frameTime = dt = Min(.08f, dt);
            pace = runWeight;
            idle &= pace < .03f;
            time += dt * tempo;
            Advance(dt * tempo, idle);
            float t = duration > 0 ? Clamp01(elapsed / duration) : 0;
            // A soft start, a readable hold, then an unhurried return.
            w = Window(t, 0, .295f, .61f, 1);
            float swing = Sin(2 * PI * t), quick = Sin(6 * PI * t);
            beat = Sin(4 * PI * t);
            breath = Sin(time * 2.74f);
            pulse = Window(t, .12f, .40f, .49f, .83f);
            float dip = Accent(t, .02f, .195f, .34f) + .76f * Accent(t, .53f, .655f, .89f);
            float pitch = 0, yaw = 0, tilt = 0, nod = 0, look = 0, cock = 0;
            float l = 0, r = 0, reach = 0, height = 0, hop = 0, toe = 0;
            Spell = footSwing = 0;
            switch (current)
            {
                case Act.Dangle:
                    footSwing = 8 * quick * w; pitch = 6; nod = 12; tilt = 4 * quick; l = r = 12; break;
                case Act.SeatLook:
                    yaw = 13 * swing; look = 18 * swing; cock = 7 * beat; reach = 19; break;
                case Act.Recline:
                    pitch = -10; nod = -5 + 4 * beat; height = -.05f; l = r = 18; break;
                case Act.SeatStretch:
                    pitch = -6; nod = -8; l = 65 * pulse; r = 51 * pulse; tilt = -6 * swing; height = .054f; break;
                case Act.SeatNap:
                    pitch = 9; nod = 12 + 6 * beat; cock = -8; height = -.062f; reach = 20; break;
                case Act.SeatNod:
                    pitch = 9 * pulse; nod = 9 * pulse; cock = 4; reach = 16; break;
                case Act.SeatWave:
                    pitch = 5; r = 85 + 15 * quick; cock = -5; footSwing = 4 * beat * w; break;
                case Act.Read: pitch = 5; nod = 15 + 3 * beat; look = 12 * beat; reach = 64; break;
                case Act.Warm: nod = 12; pitch = 6; reach = 66; height = -.032f + .016f * beat; break;
                case Act.Sip: nod = 12 - 21 * pulse; pitch = 4 - 7 * pulse; reach = 76; break;
                case Act.Toast: cock = -7; r = 58; nod = 7 * pulse; height = .04f; break;
                case Act.Offer: pitch = 5 * pulse; nod = -8; reach = 84; height = .04f; break;
                case Act.Pendulum: tilt = 6 * beat; l = 23 + 19 * beat; r = 23 - 19 * beat; yaw = 9 * beat; break;
                case Act.Stretch: pitch = -7; nod = -8; l = 76 + 14 * swing; r = 77 - 12 * swing; height = .073f; break;
                case Act.Bow: pitch = 15 * Window(t, .05f, .39f, .53f, .86f); nod = 10 * pulse; l = 8; r = 14; height = -.052f * pulse; break;
                case Act.Wave: tilt = 6; cock = -8; break;
                case Act.Conduct:
                    look = 23; nod = -13; l = 23 + 17 * quick; r = 103 + 22 * beat;
                    height = .044f * beat; Spell = w * (.68f + .32f * beat); break;
                case Act.Sniff: pitch = 9; nod = 5 + 7 * quick; reach = 34; height = .03f * quick; break;
                case Act.TailChase: yaw = 15 * beat; look = 19 * beat; cock = 9 * swing; height = -.04f; break;
                case Act.Hide: pitch = 6; nod = 10; reach = 65; height = -.1f; break;
                case Act.Hop: float air = Clamp01((t - .23f) / .37f);
                    hop = .10f * 4 * air * (1 - air); height = .069f * pulse - .096f * dip;
                    l = 56 * pulse; r = 41 * pulse; break;
                case Act.Listen: cock = 12 * swing; look = 25 * swing; pitch = -4; break;
                case Act.Sneeze: pitch = 18 * Accent(t, .35f, .52f, .79f) - 8; nod = -11 * swing; height = .074f * swing; l = r = 42 * pulse; break;
                case Act.Mix: reach = 69 + 9 * quick; l = 9; r = -6 + 19 * beat; yaw = 8 * quick; nod = 10; pitch = 6; break;
                case Act.Serve: reach = 78; l = 16; r = 28; pitch = 8; nod = -7; height = .04f; break;
                case Act.Doze: pitch = 7; nod = 11 + 4 * beat; cock = -6; height = -.07f + .021f * beat; break;
                case Act.Polish: nod = 9; r = 93 + 12 * quick; tilt = 6; look = 13; break;
                case Act.Braid: reach = 53; l = 14 * quick; r = -l; nod = 8; yaw = 6 * beat; break;
                case Act.Overlook: pitch = 9; look = 24 * swing; nod = 12; height = .043f; break;
                case Act.Float: hop = .092f * pulse; tilt = 8 * swing; l = r = 29; height = .055f * beat; break;
                case Act.Twirl: yaw = 26 * swing; look = 16 * beat; l = 52 + 22 * swing; r = 52 - 22 * swing; break;
                case Act.Bloom: pitch = -6; l = r = 84 * pulse; height = .09f * pulse - .07f * dip; nod = -9; break;
                case Act.Flex: l = r = 72 + 9 * quick; pitch = -5; height = -.054f; look = 14 * swing; break;
                case Act.Stamp:
                    toe = Accent(t, .075f, .30f, .46f);
                    height = .033f * toe - .072f * Accent(t, .37f, .51f, .77f);
                    tilt = 6 * swing; l = 29 * pulse; r = 17; nod = 6 * beat; break;
                case Act.Balance: l = 70 + 13 * beat; r = 70 - 13 * beat; tilt = 8 * swing; cock = -10 * swing; break;
                case Act.Salute: r = 115; l = 8; pitch = -5; nod = 10 * pulse; height = .056f; break;
                case Act.Brim: r = 49; tilt = 3; nod = 12 * pulse; look = 7; break;
                case Act.Breeze: tilt = 9 * beat; cock = 12 * swing; l = 28 + 21 * beat; r = 28 - 21 * beat; break;
                case Act.Charge: pitch = 12; nod = 9; yaw = 9 * beat; l = r = 20; height = -.082f; break;
            }

            if (role == TavernRole.Qingci && (current == Act.Sip || current == Act.Warm))
                reach = 12;
            CharacterGesture(t, swing, quick, ref pitch, ref yaw, ref tilt, ref nod, ref look, ref cock,
                ref l, ref r, ref reach, ref height, ref hop);
            // Lead with the eyes and the weight shift. The arms arrive after the turn.
            float prepare = Accent(t, 0, .105f, .255f);
            float settle = Accent(t, .72f, .865f, 1);
            float load = Min(1, (Abs(l) + Abs(r) + Abs(reach)) / 95);
            float quiet = 1 - pace;
            sway = Sin(time * 1.83f) * quiet;
            var lean = new Vector3(pitch, yaw, tilt) * w + new Vector3(10 * crouch - 5 * flight + (prepare * 3 - settle * 1.7f) * load,
                Focus * quiet, 1.6f * sway + (l - r) * .021f * w);
            var headTurn = new Vector3(nod * w, look * Window(t, 0, .2f, .58f, .93f), cock * w) + new Vector3(1.6f * breath * quiet - 7 * flight, Attention * quiet + 3 * sway, 0);
            var liftArms = w * new Vector3(l, r, reach) + new Vector3(38 * flight, 38 * flight, 14 * crouch + 19 * sit);
            Extension = height * w + .009f * breath * quiet - .087f * crouch - .04f * sit
                - (.033f * prepare + .014f * settle) * load;
            int steps = Max(1, CeilToInt(dt * 120));
            for (int i = 0; i < steps; i++)
            {
                float h = dt / steps;
                QingciElasticMotion.Spring(ref torso, ref torsoV, lean, 16, .76f, h);
                QingciElasticMotion.Spring(ref glance, ref glanceV, headTurn, 20, .8f, h);
                QingciElasticMotion.Spring(ref follow, ref followV, torso, 11, .53f, h);
                QingciElasticMotion.Spring(ref arms, ref armsV, liftArms, 18, .8f, h);
                QingciElasticMotion.Spring(ref stepLift, ref stepRate, toe * w, 31, .83f, h);
                QingciElasticMotion.Spring(ref rise, ref riseV, hop * w, 32, .66f, h);
            }
        }

        // Delayed angular response from both the locomotion solver and the
        // gesture. Let the spring coast through a change of action or a stop.
        void FollowMotion(Vector3 inertia)
        {
            float rate = role switch
            {
                TavernRole.Lantern or TavernRole.Cloud => 10,
                TavernRole.Strongman or TavernRole.Elder or TavernRole.Unicorn => 12,
                TavernRole.Cap or TavernRole.Sprout => 18,
                _ => 15
            };
            // Station paths are short, with gentle acceleration compared to
            // a player's run. Amplify the start and stop before limiting them.
            var goal = 2.25f * inertia + .43f * (follow - torso) - .034f * torsoV - .016f * glanceV;
            goal = Vector3.ClampMagnitude(goal, 12);
            int steps = Max(1, CeilToInt(frameTime * 120));
            for (int i = 0; i < steps; ++i)
                QingciElasticMotion.Spring(ref drag, ref dragRate, goal, rate, .62f, frameTime / steps);
        }

        internal void ApplyPose(float stride, Vector3 inertia = default)
        {
            for (int i = 0; i < joints.Length; ++i)
                if (joints[i]) sampled[i] = new Pose(joints[i].localPosition, joints[i].localRotation);
            applied = true;
            if (firefly == null) bounce.position += Vector3.up * Max(0, rise);
            var leanPose = torso;
            var headPose = glance + (follow - torso) * .42f;
            if (role <= TavernRole.Strongman)
            {
                FollowMotion(inertia);
                // Shift above the hips only. Feet, collision and station stay put.
                float scale = Clamp(head.localPosition.y + chest.localPosition.y, .08f, .46f);
                chest.position += body.TransformVector(new Vector3(-drag.z, 0, drag.x) * (.0045f * scale));
                leanPose += .24f * drag;
                headPose += .42f * drag;
            }
            if (firefly != null)
            {
                leanPose.x *= .78f;
                headPose.x *= .72f;
            }
            if (role == TavernRole.Lantern) bounce.position += Vector3.up * (.076f + .011f * sway);
            if (role == TavernRole.Blossom) bounce.position += Vector3.up * (.024f * pace);
            if (stepLift > .0001f && legR && footR)
            {
                legR.position += body.TransformVector(new Vector3(0, .025f, .012f) * stepLift);
                Rotate(legR, new Vector3(-7 * stepLift, 0, 0));
                Rotate(footR, new Vector3(9 * stepLift, 0, 0));
            }
            if (sit > 0)
            {
                // Settle back on the cushion while the feet stay ahead of the belly.
                // Rotate the lower belly and both thighs together so the centre seam
                // follows the pelvis. The chest compensates to keep the face upright.
                bounce.RotateAround(body.TransformPoint(0, .29f, 0), body.right, -26 * sit);
                bounce.position -= (body.forward * .06f + Vector3.up * .046f) * sit;
                leanPose.x += 12 * sit;
                headPose.x += 7 * sit;
                float kick = 2.5f * Sin(time * 2.25f) + footSwing;
                SitLeg(legL, footL, kick);
                SitLeg(legR, footR, -kick);
            }
            Rotate(chest, leanPose);
            if (role == TavernRole.Longarm) headPose *= .38f;
            if (role == TavernRole.Stag) headPose *= .74f;
            Rotate(head, headPose);
            details.Apply(frameTime, Max(contact, leftContact));
            if (role == TavernRole.DouKui)
            {
                // Leave a gap below the visor when the sitter folds forward.
                var drop = body.TransformVector(Vector3.down * (.011f + .026f * sit));
                left.position += drop;
                right.position += drop;
            }
            if (role == TavernRole.Cloud)
            {
                leftArm.Relax(sway, breath);
                rightArm.Relax(-sway, -breath);
            }
            // Counter-rotate hanging arms. Opposite shoulders travel in
            // opposite directions in a turn. Release the arm used for IK.
            float lagL = (drag.x - drag.y) * (1 - leftContact);
            float lagR = (drag.x + drag.y) * (1 - contact);
            if (role == TavernRole.Longarm)
            {
                LongSwing(left, -1, arms.x - drag.z, -arms.z - stride * 22 + lagL);
                LongSwing(right, 1, arms.y + drag.z, -arms.z + stride * 22 + lagR);
            }
            else
            {
                Rotate(left, new Vector3(-arms.z - stride * 22 + lagL, 0, -arms.x + drag.z * (1 - leftContact)));
                Rotate(right, new Vector3(-arms.z + stride * 22 + lagR, 0, arms.y + drag.z * (1 - contact)));
            }
            if (skins != null)
            {
                var goal = handGoal == Vector3.zero ? brim.TransformPoint(brimPoint) : head.TransformPoint(goalSpace.MultiplyPoint3x4(handGoal));
                var leftTarget = leftGoal == Vector3.zero ? goal : head.TransformPoint(goalSpace.MultiplyPoint3x4(leftGoal));
                float a = leftArm.Pose(frameTime, flexL + 10 * stride, leftContact, leftTarget, 0, liftPlane, pace);
                float b = rightArm.Pose(frameTime, flexR - 10 * stride, contact, goal, wrist, liftPlane, pace);
                clearance?.Apply(leftArm, rightArm, leftContact, contact, frameTime);
                foreach (var skin in skins) skin.Round(a, b);
            }
            if (props != null) Hold(w, beat, pulse);
            if (role == TavernRole.Longarm)
            {
                SupportPalm(left, leftPalm);
                SupportPalm(right, rightPalm);
            }
            if (firefly != null)
            {
                float wag = 5 + (current == Act.TailDive ? w * 15 : current == Act.TailChase ? w * 12 : 0);
                firefly.Pose(frameTime, time, pace, wag, rise, bounce);
            }
        }
    }
}
