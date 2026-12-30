using S.Core;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace S.Player
{
    // Pass the player prefab's actual rig, clips and tuning to non-humanoid retargets too.
    internal readonly struct QingciMotionSource
    {
        readonly GameObject model;
        readonly AnimationClip idle, run;
        readonly ElasticMotionSettings settings;

        internal QingciMotionSource(GameObject model, AnimationClip idle, AnimationClip run, ElasticMotionSettings settings)
        {
            this.model = model;
            this.idle = idle;
            this.run = run;
            this.settings = settings;
        }

        internal QingciLocomotion BindVisitor(Transform body, Transform bounce, TavernRole role, TavernProps props) =>
            new QingciLocomotion(body, model, idle, run, null, settings, false, false,
                npcBounce: bounce, npcRole: role, props: props);

        internal Transform CreateRig(Transform parent) => QingciRetarget.CreateSource(parent, model, false);

        internal QingciLocomotion Bind(Transform rig, MeshCollider ground) =>
            new QingciLocomotion(rig, null, idle, run, ground, settings, false, false);
    }

    // One independent gait and set of springs per actor, including the tavern guests.
    internal sealed class QingciLocomotion
    {
        readonly PlayableGraph graph;
        readonly AnimationMixerPlayable mixer;
        readonly AnimationClipPlayable runMotion;
        readonly TavernPose unarmed;
        readonly float runDuration;
        internal QingciRetarget Retarget { get; }
        internal QingciElasticMotion Elastic { get; }
        internal Transform Source { get; }
        internal Transform RightHand { get; }
        internal float RunWeight { get; private set; }
        // Unwrapped phase lets additional feet follow the same stride at any speed.
        internal double StrideCycles => runMotion.GetTime() / runDuration;

        internal QingciLocomotion(Transform body, GameObject reference, AnimationClip idle, AnimationClip run,
            MeshCollider terrain, ElasticMotionSettings settings, bool armed, bool includeSkin, float offset = 0f, string tavernCharacter = null,
            Transform npcBounce = null, TavernRole npcRole = default, TavernProps props = null)
        {
            if (!armed) unarmed = new TavernPose(body, tavernCharacter, npcBounce, npcRole, props);
            Source = body;
            if (reference)
            {
                Retarget = new QingciRetarget(body, reference, includeSkin, npcBounce);
                Source = Retarget.Source;
            }
            RightHand = Source.Find("Rig/Root/Bounce/Hips/Chest/Arm.R/Hand.R");
            Elastic = new QingciElasticMotion(Source, RightHand, terrain, settings, armed);
            if (!Source.TryGetComponent<Animator>(out var animator)) animator = Source.gameObject.AddComponent<Animator>();
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            graph = PlayableGraph.Create(body.name + " locomotion");
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            mixer = AnimationMixerPlayable.Create(graph, 2);
            var idleMotion = AnimationClipPlayable.Create(graph, idle);
            idleMotion.SetTime(Mathf.Repeat(offset, idle.length));
            runDuration = run.length;
            runMotion = AnimationClipPlayable.Create(graph, run);
            graph.Connect(idleMotion, 0, mixer, 0);
            graph.Connect(runMotion, 0, mixer, 1);
            mixer.SetInputWeight(0, 1f);
            var output = AnimationPlayableOutput.Create(graph, "Body", animator);
            output.SetSourcePlayable(mixer);
            graph.Play();
            graph.Evaluate(0f);
        }

        // A pooled actor gets new phases without reallocating its graph or retaining a planted foot.
        internal void ResetForSpawn(float idlePhase, float runPhase, float idleRate)
        {
            Elastic.ResetForSpawn();
            unarmed?.ResetForSpawn();
            RunWeight = 0f;
            var idleMotion = (AnimationClipPlayable)mixer.GetInput(0);
            idleMotion.SetSpeed(idleRate);
            idleMotion.SetTime(idleMotion.GetAnimationClip().length * idlePhase);
            runMotion.SetSpeed(0);
            runMotion.SetTime(runDuration * runPhase);
            Sample(0f);
        }

        internal TavernPerformance Performance => unarmed?.Performance;

        internal void StepGuest(float dt, Vector3 velocity, float greetingTime, float metresPerCycle = .68f,
            bool grounded = true)
        {
            // Preserve the guests' short walking cycle at their slower world speed.
            var gait = velocity * (PlayerDef.WalkSpeed * runDuration / metresPerCycle);
            gait.y = velocity.y;
            Advance(dt, gait);
            Apply(dt, Source.InverseTransformDirection(gait), grounded, true, Source.rotation, greetingTime: greetingTime);
        }

        internal void Advance(float dt, Vector3 velocity)
        {
            float speed = new Vector2(velocity.x, velocity.z).magnitude;
            AdvanceGait(dt, Mathf.Min(speed, PlayerDef.SprintSpeed) / PlayerDef.WalkSpeed,
                Mathf.InverseLerp(.08f, 1.8f, speed));
        }

        // Retargeted creatures have their own stride lengths, independent of player sprint speed.
        internal void AdvanceStride(float dt, float cyclesPerSecond, float amount) =>
            AdvanceGait(dt, cyclesPerSecond * runDuration, amount);

        void AdvanceGait(float dt, float playbackRate, float amount)
        {
            unarmed?.Restore();
            Elastic.Restore();
            RunWeight = Mathf.MoveTowards(RunWeight, amount, dt * 7f);
            runMotion.SetSpeed(playbackRate);
            Sample(dt);
        }

        void Sample(float dt)
        {
            mixer.SetInputWeight(0, 1f - RunWeight);
            mixer.SetInputWeight(1, RunWeight);
            graph.Evaluate(dt);
        }

#if UNITY_EDITOR
        internal void Seek(bool jogging, float idleTime, float runTime)
        {
            unarmed?.Restore();
            Elastic.Restore();
            RunWeight = jogging ? 1f : 0f;
            mixer.GetInput(0).SetTime(idleTime);
            runMotion.SetTime(runTime);
            Sample(0f);
        }
#endif

        internal void Apply(float dt, Vector3 localVelocity, bool grounded, bool visible, Quaternion look,
            bool hit = false, float readyWeight = 0f, float greetingTime = 0f, Vector3 hitTilt = default)
        {
            // Sample the gesture at the same point as the gait. Its impulse goes through
            // the clip's volume compensation and foot solve, before posing the visible rig.
            var gesture = visible ? Performance : null;
            gesture?.Sample(dt, grounded && greetingTime <= 0f, RunWeight);
            Elastic.Apply(dt, localVelocity, grounded, hit, visible, look, readyWeight,
                gesture?.Extension ?? 0f, gesture?.OnSofa ?? false, hitTilt);
            Retarget?.Apply(dt, !visible, Elastic.FloorOffsets);
            if (visible) unarmed?.Step(dt, RunWeight, grounded, greetingTime, Elastic.Inertia);
        }

        internal void Dispose()
        {
            unarmed?.Dispose();
            if (graph.IsValid()) graph.Destroy();
        }
    }
}
