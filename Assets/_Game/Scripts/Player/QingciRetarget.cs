using UnityEngine;

namespace S.Player
{
    // The Generic clips contain absolute joint positions and Qingci-only corrective
    // blend shapes. Only the player needs the reference skin for first person.
    // The visible FBX keeps its own bone lengths, joint offsets and bind axes.
    internal sealed class QingciRetarget
    {
        internal Transform Source { get; }
        readonly Transform bounce, hips, chest, head;
        readonly Transform sourceBounce, sourceHips, sourceChest, sourceHead;
        readonly Limb left, right;
        readonly float stanceWidth;
        readonly bool visitor;
        readonly float motionScale;
        readonly Ornament crown;
        bool resetSway = true;

        internal Vector3 Palm => right.Palm;

        // Enemies and guest characters both need the reference joints without a second skin.
        internal static Transform CreateSource(Transform body, GameObject qingci, bool includeSkin)
        {
            var source = includeSkin ? Object.Instantiate(qingci, body, false).transform
                                 : new GameObject("Qingci motion").transform;
            if (!includeSkin)
            {
                source.SetParent(body, false);
                Object.Instantiate(qingci.transform.Find("Rig"), source, false).name = "Rig";
            }
            source.name = "Qingci motion";
            source.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            source.localScale = Vector3.one;
            return source;
        }

        internal QingciRetarget(Transform body, GameObject qingci, bool includeSkin = false, Transform npcBounce = null)
        {
            Source = CreateSource(body, qingci, includeSkin);
            var rig = Source.Find("Rig");
            sourceBounce = rig.Find("Root/Bounce");
            sourceHips = sourceBounce.Find("Hips");
            sourceChest = sourceHips.Find("Chest");
            sourceHead = sourceChest.Find("Head");
            visitor = npcBounce;
            bounce = visitor ? npcBounce : body.Find("Rig/Root/Bounce");
            hips = bounce.Find("Hips");
            chest = hips.Find("Chest");
            head = chest.Find("Head");
            // Tavern rigs share the upright trunk, but some have neither feet nor hands.
            // Their arms keep their authored rest axes and use the sampled stride in TavernPose.
            if (visitor)
            {
                motionScale = Mathf.Clamp(hips.localPosition.y / .058f, .32f, 1.2f);
                if (hips.Find("Leg.L/Foot.L") && hips.Find("Leg.R/Foot.R"))
                {
                    left = new Limb(this, "L", -1f);
                    right = new Limb(this, "R", 1f);
                    stanceWidth = right.HipX - left.HipX;
                    motionScale = Mathf.Clamp(stanceWidth / .48f, .32f, 1.1f);
                }
                return;
            }
            motionScale = 1f;
            var plume = head.Find("Plume.Center");
            var hat = head.Find("Hat");
            var helmet = head.Find("Helmet");
            if (plume)
                crown = new Ornament(plume, 1.45f, 25f, 13f, new Vector3(65f, 0f, 0f), plume.Find("Plume.Center.Tip"));
            else if (hat)
                crown = new Ornament(hat, .95f, 23f, 9f, new Vector3(28f, 0f, -48f));
            else if (helmet)
                crown = new Ornament(helmet, .42f, 31f, 4f, new Vector3(22f, 0f, 0f));
            left = new Limb(this, "L", -1f);
            right = new Limb(this, "R", 1f);
            stanceWidth = right.HipX - left.HipX;
        }

        internal void Apply(float dt, bool handsOnly = false, Vector2 floor = default)
        {
            hips.localRotation = sourceHips.localRotation;
            chest.localRotation = sourceChest.localRotation;
            head.localRotation = sourceHead.localRotation;
            if (!visitor)
            {
                left.SwingArm();
                right.SwingArm();
            }

            if (handsOnly)
            {
                resetSway = true;
                // Reframe both arms as a unit, never pull the wrist off its arm.
                bounce.localScale = Vector3.one;
                bounce.localPosition = Vector3.zero;
                bounce.position += right.SourcePalm - right.Palm;
                return;
            }

            // Both rigs have an upright Bounce. Keep the clip's volume compensation
            // and spring impulses here, above the unmodified joint lengths.
            bounce.localScale = sourceBounce.localScale;
            var offset = sourceBounce.localPosition * motionScale;
            offset.z = 0f; // Z is up in the parent FBX root.
            bounce.localPosition = offset;
            if (left == null) return;
            var leftStep = left.Travel(Source);
            var rightStep = right.Travel(Source);
            if (visitor)
            {
                // On the level tavern paths the authored floor is a lower bound.
                // A ray beyond a raised floor edge can hit the subfloor instead.
                leftStep.y -= Mathf.Min(floor.x, 0f);
                rightStep.y -= Mathf.Min(floor.y, 0f);
                floor = Vector2.Max(Vector2.zero, floor);
                // Scale clip travel, keeping the ground samples in metres.
                leftStep = leftStep * motionScale + Vector3.up * (floor.x * (1 - motionScale));
                rightStep = rightStep * motionScale + Vector3.up * (floor.y * (1 - motionScale));
            }
            float span = stanceWidth * bounce.localScale.y;
            float roll = Mathf.Asin(Mathf.Clamp((rightStep.y - leftStep.y) / span, -.16f, .16f));
            var tilt = Quaternion.AngleAxis(roll * Mathf.Rad2Deg, Vector3.forward);
            hips.localRotation *= tilt;
            var counter = Quaternion.Inverse(tilt) * chest.localRotation;
            // Short torsos have very little skin between the chest and hip weights.
            chest.localRotation = Quaternion.RotateTowards(Quaternion.identity, counter, 13f);

            float leftHeight = left.Step(leftStep, floor.x, this);
            float rightHeight = right.Step(rightStep, floor.y, this);
            // Solve from the lower sole relative to its own ground sample. Do not
            // apply the source's vertical bounce again after planting the feet.
            float lift = Mathf.Min(leftStep.y - floor.x, rightStep.y - floor.y);
            offset.z = Mathf.Clamp(lift, 0f, .008f) - Mathf.Min(leftHeight - floor.x, rightHeight - floor.y);
            bounce.localPosition = offset;

            if (visitor) return;

            // Positive compression fans the side pieces out. The centre leaf
            // pitches forward, while the hat rocks across its slanted brim.
            float compression = 1f - bounce.localScale.y;
            bool reset = resetSway || dt > .2f;
            resetSway = false;
            var leftSway = left.SwayDelta;
            var rightSway = right.SwayDelta;
            var leftBend = left.BendDelta;
            var rightBend = right.BendDelta;
            left.crest?.Apply(leftSway, leftBend, compression, dt, reset);
            right.crest?.Apply(rightSway, rightBend, compression, dt, reset);
            crown?.Apply((leftSway + rightSway) * .5f, (leftBend + rightBend) * .5f, compression, dt, reset);
        }

        // Each visible joint follows its own damped target, relative to bind pose.
        // No motion is written to the reference skeleton or accumulated on the skin.
        internal sealed class Ornament
        {
            readonly Transform root, tip;
            readonly Quaternion rest, tipRest;
            readonly float gain, frequency, limit;
            readonly Vector3 compressionAxis;
            Vector3 angle, speed, bend, bendSpeed;

            internal Ornament(Transform root, float gain, float frequency, float limit,
                Vector3 compressionAxis, Transform tip = null)
            {
                this.root = root;
                this.tip = tip;
                this.gain = gain;
                this.frequency = frequency;
                this.limit = limit;
                this.compressionAxis = compressionAxis;
                rest = root.localRotation;
                if (tip) tipRest = tip.localRotation;
            }

            internal void Apply(Vector3 sway, Vector3 flex, float compression, float dt, bool reset)
            {
                var target = sway * gain + compressionAxis * compression;
                Follow(ref angle, ref speed, target, frequency, limit, dt, reset);
                root.localRotation = Rotation(angle, limit) * rest;
                if (!tip) return;

                // A softer second joint lets the blade continue past the stem.
                Follow(ref bend, ref bendSpeed, flex * 1.25f + angle * .5f, 19f, 17f, dt, reset);
                tip.localRotation = Quaternion.Inverse(rest) * Rotation(bend, 17f) * rest * tipRest;
            }

            // Ease into the stop without clipping the spring's return velocity.
            internal static Quaternion Rotation(Vector3 value, float limit)
            {
                float angle = value.magnitude;
                if (angle < .0001f) return Quaternion.identity;
                float excess = angle - limit * .75f;
                if (excess > 0f)
                    angle = limit * .75f + excess / (1f + 4f * excess / limit);
                return Quaternion.AngleAxis(angle, value);
            }

            internal static void Follow(ref Vector3 value, ref Vector3 velocity, Vector3 target,
                float frequency, float limit, float dt, bool reset)
            {
                target = Vector3.ClampMagnitude(target, limit);
                if (reset)
                {
                    value = target;
                    velocity = Vector3.zero;
                    return;
                }
                if (dt <= 0f) return;
                int count = Mathf.CeilToInt(dt * 120f);
                float h = dt / count;
                for (int i = 0; i < count; ++i)
                {
                    velocity += ((target - value) * frequency - .85f * velocity) * (frequency * h);
                    value += velocity * h;
                }
            }
        }

        sealed class Limb
        {
            readonly Transform arm, hand, leg, foot;
            readonly Transform sourceArm, sourceHand, sourceFoot;
            readonly Quaternion armRest, wristRest, legRest, ankleRest;
            readonly Vector3 stepOrigin, ankleOrigin, palm;
            readonly float length;
            readonly Transform horn, bend;
            readonly Quaternion hornInverse, bendInverse;
            internal readonly Ornament crest;
            internal float HipX => leg.localPosition.x;
            // Small angular displacements in head space, including the authored clip.
            static Vector3 Degrees(Quaternion q) =>
                new Vector3(q.x, q.y, q.z) * (Mathf.Sign(q.w) * 2f * Mathf.Rad2Deg);
            internal Vector3 SwayDelta => Degrees(horn.localRotation * hornInverse);
            internal Vector3 BendDelta => bend ? horn.localRotation * Degrees(bend.localRotation * bendInverse) : Vector3.zero;
            internal Vector3 Palm => hand.TransformPoint(palm);
            internal Vector3 SourcePalm => sourceHand.TransformPoint(palm);

            internal Limb(QingciRetarget rig, string side, float sign)
            {
                arm = rig.chest.Find("Arm." + side);
                hand = arm ? arm.Find("Hand." + side) : null;
                leg = rig.hips.Find("Leg." + side);
                foot = leg.Find("Foot." + side);
                sourceArm = rig.sourceChest.Find("Arm." + side);
                sourceHand = sourceArm.Find("Hand." + side);
                sourceFoot = rig.sourceHips.Find("Leg." + side + "/Foot." + side);
                if (!rig.visitor)
                {
                    armRest = arm.localRotation;
                    wristRest = hand.localRotation;
                    palm = hand.localPosition * .48f;
                }
                legRest = leg.localRotation;
                ankleRest = legRest * foot.localRotation;
                stepOrigin = rig.Source.InverseTransformPoint(sourceFoot.position);
                length = foot.localPosition.magnitude;
                ankleOrigin = rig.Source.InverseTransformPoint(foot.position);
                if (rig.visitor) return;
                horn = rig.sourceHead.Find("Horn." + side);
                hornInverse = Quaternion.Inverse(horn.localRotation);
                var plume = rig.head.Find("Plume." + side);
                var antler = rig.head.Find("Horn." + side);
                var fitting = rig.head.Find("Helmet/Horn." + side);
                if (plume)
                {
                    bend = horn.Find("Horn.Bend." + side);
                    bendInverse = Quaternion.Inverse(bend.localRotation);
                    crest = new Ornament(plume, 1.55f, 27f, 14f, new Vector3(18f, 0f, -sign * 65f),
                        plume.Find("Plume.Tip." + side));
                }
                else if (antler)
                    crest = new Ornament(antler, 1.35f, 30f, 12f, new Vector3(18f, 0f, -sign * 58f));
                else if (fitting)
                    crest = new Ornament(fitting, .92f, 26f, 9f, new Vector3(12f, 0f, -sign * 44f));
            }

            internal void SwingArm()
            {
                // Transfer swing without copying the twist of the outstretched
                // Qingci bind pose onto a downward-facing shoulder.
                var swing = Quaternion.FromToRotation(armRest * Vector3.up, sourceArm.localRotation * Vector3.up);
                var rotation = Quaternion.RotateTowards(Quaternion.identity, swing, 83f) * armRest;
                arm.localRotation = rotation;
                var direction = Quaternion.Inverse(rotation) * (sourceArm.localRotation * (sourceHand.localRotation * Vector3.up));
                var turn = Quaternion.FromToRotation(wristRest * Vector3.up, direction);
                hand.localRotation = Quaternion.RotateTowards(Quaternion.identity, turn, 22f) * wristRest;
            }

            internal Vector3 Travel(Transform source) => source.InverseTransformPoint(sourceFoot.position) - stepOrigin;

            internal float Step(Vector3 travel, float floor, QingciRetarget rig)
            {
                // Aim for the sampled path about this rig's stance. Work in unscaled
                // Bounce space so hip yaw and lateral sway aren't added to the stride.
                var goal = rig.Source.TransformPoint(ankleOrigin + travel);
                var stride = rig.bounce.InverseTransformPoint(goal) -
                    (rig.hips.localPosition + rig.hips.localRotation * leg.localPosition);
                stride.y = 0f;
                stride = Vector3.ClampMagnitude(stride, length * .56f);
                stride.y = -Mathf.Sqrt(length * length - stride.sqrMagnitude);
                var swing = Quaternion.FromToRotation(Vector3.down, stride);
                var legPose = swing * legRest;
                leg.localRotation = Quaternion.Inverse(rig.hips.localRotation) * legPose;

                // Keep the broad sole flat in stance, rolling the toe through the swing.
                float lift = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.008f, .065f, travel.y - floor));
                var tilt = Quaternion.Slerp(Quaternion.identity, swing, .42f + lift * .12f);
                foot.localRotation = Quaternion.Inverse(legPose) * tilt * ankleRest;
                var normal = tilt * Vector3.up;
                // The sole is longer along the direction of the toes.
                float reach = .68f * Mathf.Abs(normal.x) + .95f * Mathf.Abs(normal.z);
                float sole = ankleOrigin.y + length * reach;
                return rig.Source.InverseTransformPoint(foot.position).y - sole * rig.bounce.localScale.y;
            }
        }
    }
}
