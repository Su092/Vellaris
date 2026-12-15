using UnityEngine;

namespace S.Player
{
    // The Generic clips contain absolute joint positions and Qingci-only corrective
    // blend shapes. Evaluate them on a meshless copy of the original skeleton.
    // The visible FBX keeps its own bone lengths, joint offsets and bind axes.
    internal sealed class QingciRetarget
    {
        internal Transform Source { get; }
        readonly Transform bounce, hips, chest, head;
        readonly Transform sourceBounce, sourceHips, sourceChest, sourceHead;
        readonly Limb left, right;
        readonly float stanceWidth;
        readonly Transform plume;
        readonly Quaternion plumeRest;

        internal Vector3 Palm => right.Palm;

        internal QingciRetarget(Transform body, GameObject qingci)
        {
            Source = new GameObject("Qingci motion").transform;
            Source.SetParent(body, false);
            var rig = Object.Instantiate(qingci.transform.Find("Rig"), Source, false);
            rig.name = "Rig";
            sourceBounce = rig.Find("Root/Bounce");
            sourceHips = sourceBounce.Find("Hips");
            sourceChest = sourceHips.Find("Chest");
            sourceHead = sourceChest.Find("Head");
            bounce = body.Find("Rig/Root/Bounce");
            hips = bounce.Find("Hips");
            chest = hips.Find("Chest");
            head = chest.Find("Head");
            plume = head.Find("Plume.Center");
            if (plume) plumeRest = plume.localRotation;
            left = new Limb(this, "L");
            right = new Limb(this, "R");
            stanceWidth = right.HipX - left.HipX;
        }

        internal void Apply(bool handsOnly = false)
        {
            hips.localRotation = sourceHips.localRotation;
            chest.localRotation = sourceChest.localRotation;
            head.localRotation = sourceHead.localRotation;
            left.SwingArm();
            right.SwingArm();

            if (handsOnly)
            {
                // Reframe both arms as a unit, never pull the wrist off its arm.
                bounce.localPosition = Vector3.zero;
                bounce.position += right.SourcePalm - right.Palm;
                return;
            }

            // Qingci's bounce and hip translations cancel at the supporting foot.
            // Track that foot rather than lifting the entire body by the clip offset.
            var leftStep = left.Travel(Source);
            var rightStep = right.Travel(Source);
            float roll = Mathf.Asin(Mathf.Clamp((rightStep.y - leftStep.y) / stanceWidth, -.14f, .14f));
            var tilt = Quaternion.AngleAxis(roll * Mathf.Rad2Deg, Vector3.forward);
            hips.localRotation *= tilt;
            var counter = Quaternion.Inverse(tilt) * chest.localRotation;
            // Short torsos have very little skin between the chest and hip weights.
            chest.localRotation = Quaternion.RotateTowards(Quaternion.identity, counter, 13f);
            left.Step(leftStep);
            right.Step(rightStep);
            var offset = sourceBounce.localPosition;
            offset.z = 0f;
            bounce.localPosition = offset;
            float support = Mathf.Min(left.Height(Source), right.Height(Source));
            float lift = Mathf.Clamp(Mathf.Min(leftStep.y, rightStep.y), 0f, .022f);
            // Bounce's parent is a Z-up FBX root. Turn squash into vertical travel.
            offset.z = lift - support + (sourceBounce.localScale.y - 1f) * .05f;
            bounce.localPosition = offset;
            left.Sway();
            right.Sway();
            if (plume) plume.localRotation = Quaternion.Slerp(left.SwayDelta, right.SwayDelta, .5f) * plumeRest;
        }

        sealed class Limb
        {
            readonly Transform arm, hand, leg, foot;
            readonly Transform sourceArm, sourceHand, sourceFoot;
            readonly Quaternion armRest, wristRest, legRest, ankleRest;
            readonly Vector3 stepOrigin, palm;
            readonly float strideLength, ankleHeight;
            readonly Transform horn, crest, tip;
            readonly Quaternion hornInverse, crestRest, tipRest;
            internal float HipX => leg.localPosition.x;
            internal Quaternion SwayDelta => horn.localRotation * hornInverse;
            internal Vector3 Palm => hand.TransformPoint(palm);
            internal Vector3 SourcePalm => sourceHand.TransformPoint(palm);

            internal Limb(QingciRetarget rig, string side)
            {
                arm = rig.chest.Find("Arm." + side);
                hand = arm.Find("Hand." + side);
                leg = rig.hips.Find("Leg." + side);
                foot = leg.Find("Foot." + side);
                sourceArm = rig.sourceChest.Find("Arm." + side);
                sourceHand = sourceArm.Find("Hand." + side);
                sourceFoot = rig.sourceHips.Find("Leg." + side + "/Foot." + side);
                armRest = arm.localRotation;
                wristRest = hand.localRotation;
                legRest = leg.localRotation;
                ankleRest = legRest * foot.localRotation;
                stepOrigin = rig.Source.InverseTransformPoint(sourceFoot.position);
                strideLength = sourceFoot.localPosition.magnitude;
                palm = hand.localPosition * .48f;
                ankleHeight = rig.Source.InverseTransformPoint(foot.position).y;
                horn = rig.sourceHead.Find("Horn." + side);
                hornInverse = Quaternion.Inverse(horn.localRotation);
                crest = rig.head.Find("Plume." + side);
                if (crest)
                {
                    tip = crest.Find("Plume.Tip." + side);
                    if (tip) tipRest = tip.localRotation;
                }
                else crest = rig.head.Find("Horn." + side);
                if (crest) crestRest = crest.localRotation;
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

            internal void Sway()
            {
                // Helmet and hat stay rigid. Single horns pivot about their native
                // bases and leaves have an extra bend at the tip.
                if (!crest) return;
                var delta = SwayDelta;
                crest.localRotation = Quaternion.Slerp(Quaternion.identity, delta, tip ? .85f : .38f) * crestRest;
                if (tip) tip.localRotation = Quaternion.Inverse(crestRest) * delta * crestRest * tipRest;
            }

            internal Vector3 Travel(Transform source) => source.InverseTransformPoint(sourceFoot.position) - stepOrigin;
            internal float Height(Transform source)
            {
                // These FBXs have broad, nearly flat soles. Include the lower edge
                // when the ankle tips, not just the centre of the joint.
                var ankle = Quaternion.Inverse(source.rotation) * foot.rotation * Quaternion.Inverse(ankleRest);
                var normal = ankle * Vector3.up;
                var slope = Mathf.Sqrt(normal.x * normal.x + normal.z * normal.z);
                return source.InverseTransformPoint(foot.position).y - ankleHeight - foot.localPosition.y * slope;
            }

            internal void Step(Vector3 travel)
            {
                // Read the final foot path after directional steps, terrain and
                // jump corrections. A single short leg pivots about its own hip.
                var stride = new Vector3(travel.x, 0f, travel.z) * .65f;
                var swing = Quaternion.FromToRotation(Vector3.down, Vector3.down * strideLength + stride);
                swing = Quaternion.RotateTowards(Quaternion.identity, swing, 22f);
                leg.localRotation = swing * legRest;
                float lift = Mathf.InverseLerp(.01f, .065f, travel.y);
                var tilt = Quaternion.Slerp(Quaternion.identity, swing, .24f + lift * .3f);
                foot.localRotation = Quaternion.Inverse(leg.localRotation) * tilt * ankleRest;
            }
        }
    }
}
