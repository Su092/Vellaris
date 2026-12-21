using System;
using S.Player;
using UnityEngine;

namespace S.Battle
{
    // Read the evaluated character, including its foot plants and horn bends. Bind offsets
    // stay with each skeleton. No character mesh, controller, weapon or physics is copied.
    internal sealed class EnemyCharacterPose : IDisposable
    {
        internal readonly struct Side
        {
            public readonly Vector3 step, sway, bend, tip;
            public readonly float arm;

            public Side(Vector3 step, Vector3 sway, Vector3 bend, Vector3 tip, float arm)
            {
                this.step = step;
                this.sway = sway;
                this.bend = bend;
                this.tip = tip;
                this.arm = arm;
            }
        }

        readonly struct Joint
        {
            readonly Transform joint;
            readonly Quaternion fromParent, fromJoint;

            public Joint(Transform root, Transform target)
            {
                joint = target;
                fromParent = Quaternion.Inverse(root.rotation) * target.parent.rotation;
                fromJoint = Quaternion.Inverse(fromParent * target.localRotation);
            }

            public Vector3 Delta()
            {
                var q = fromParent * joint.localRotation * fromJoint;
                return new Vector3(q.x, q.y, q.z) * (Mathf.Sign(q.w) * 2f * Mathf.Rad2Deg);
            }
        }

        readonly struct Half
        {
            readonly Transform foot, arm, hand;
            readonly Joint horn, bend, tip;
            readonly Vector3 ankle;

            public Half(Transform rig, Transform hips, Transform chest, Transform head, string side)
            {
                foot = hips.Find($"Leg.{side}/Foot.{side}");
                ankle = rig.InverseTransformPoint(foot.position);
                arm = chest.Find("Arm." + side);
                hand = arm.Find("Hand." + side);
                var baseHorn = head.Find("Horn." + side);
                var mid = baseHorn.Find("Horn.Bend." + side);
                horn = new Joint(rig, baseHorn);
                bend = new Joint(rig, mid);
                tip = new Joint(rig, mid.Find("Horn.Tip." + side));
            }

            public Side Read(Transform rig, float floor)
            {
                var step = rig.InverseTransformPoint(foot.position) - ankle;
                step.y -= floor;
                float swing = rig.InverseTransformDirection((hand.position - arm.position).normalized).z;
                return new Side(step, horn.Delta(), bend.Delta(), tip.Delta(), swing);
            }
        }

        // Rear feet and the odd leg of a tripod use a delayed, directional character step.
        // Sampling by stride phase preserves the spacing as the character changes speed.
        struct Steps
        {
            public double cycle;
            public Vector3 left, right;
            public Vector3 At(bool useLeft) => useLeft ? left : right;
        }

        readonly Steps[] history = new Steps[64];
        int cursor, samples;
        readonly Transform rig, bounce;
        readonly Joint hips, chest, head;
        readonly Half left, right;
        readonly QingciLocomotion motion;
        internal Side Left { get; private set; }
        internal Side Right { get; private set; }
        internal Vector3 Hips { get; private set; }
        internal Vector3 Chest { get; private set; }
        internal Vector3 Head { get; private set; }
        internal Vector3 Offset { get; private set; }
        internal float Scale { get; private set; }
        internal float Run => motion.RunWeight;
        internal float StridePhase => (float)(motion.StrideCycles % 1d);
        internal Vector2 Floor => motion.Elastic.FloorOffsets;

        internal EnemyCharacterPose(Transform model, QingciMotionSource source, MeshCollider terrain, float height)
        {
            rig = source.CreateRig(model);
            rig.localScale = Vector3.one * height;
            bounce = rig.Find("Rig/Root/Bounce");
            var lower = bounce.Find("Hips");
            var upper = lower.Find("Chest");
            var skull = upper.Find("Head");
            hips = new Joint(rig, lower);
            chest = new Joint(rig, upper);
            head = new Joint(rig, skull);
            left = new Half(rig, lower, upper, skull, "L");
            right = new Half(rig, lower, upper, skull, "R");
            motion = source.Bind(rig, terrain);
        }

        internal void Reset(float idlePhase, float runPhase, float tempo)
        {
            motion.ResetForSpawn(idlePhase, runPhase, tempo);
            cursor = samples = 0;
            motion.Apply(1f / 120f, Vector3.zero, true, true, rig.rotation);
            Read();
        }

        internal void Advance(float dt, Vector3 localVelocity, float cyclesPerSecond, float pitch, bool hit)
        {
            if (dt <= 0f) return;
            motion.AdvanceStride(dt, cyclesPerSecond, Mathf.InverseLerp(.04f, 1.05f, localVelocity.magnitude));
            motion.Apply(dt, localVelocity, true, true, rig.rotation * Quaternion.Euler(pitch, 0f, 0f), hit);
            cursor = (cursor + 1) % history.Length;
            Read();
        }

        void Read()
        {
            Hips = hips.Delta();
            Chest = chest.Delta();
            Head = head.Delta();
            Offset = rig.InverseTransformPoint(bounce.position);
            Scale = bounce.localScale.y;
            var floor = Floor;
            Left = left.Read(rig, floor.x);
            Right = right.Read(rig, floor.y);
            history[cursor] = new Steps { cycle = motion.StrideCycles, left = Left.step, right = Right.step };
            if (samples < history.Length) samples++;
        }

        internal Vector3 Step(bool useLeft, float delay)
        {
            var next = history[cursor];
            if (delay <= 0f || Run < .01f) return next.At(useLeft);
            double phase = next.cycle - delay;
            for (int n = 1; n < samples; ++n)
            {
                var prev = history[(cursor + history.Length - n) % history.Length];
                if (prev.cycle <= phase)
                    return Vector3.Lerp(prev.At(useLeft), next.At(useLeft),
                        (float)((phase - prev.cycle) / (next.cycle - prev.cycle)));
                next = prev;
            }
            return next.At(useLeft);
        }

        public void Dispose() => motion.Dispose();
    }
}
