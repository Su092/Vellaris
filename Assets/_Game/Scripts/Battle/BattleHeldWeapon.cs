using S.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace S.Battle
{
    public sealed partial class BattleHeldWeapon : MonoBehaviour
    {
        [SerializeField] Part frame;
        internal Part Frame => frame;
        [SerializeField, InspectorName("握持设置")] WeaponGrip grip;
        [SerializeField] Transform muzzle;
        bool fullBody;
        internal WeaponGrip Grip => grip;
        internal Transform Motion => muzzle.parent;
        internal Transform Muzzle => muzzle;
        internal void AlignGrip()
        {
            var pose = grip.RootPose(fullBody, Motion.localRotation);
            transform.SetLocalPositionAndRotation(pose.position, pose.rotation);
        }

        [SerializeField] TextAsset motionData;
        QingciWeaponMotion procedural;

        void OnDestroy() => ReleaseMotion();

        internal void ReleaseMotion()
        {
            procedural?.Dispose();
            procedural = null;
        }

        [SerializeField] AnimationClip fire, reload, chargeLoop;
        [SerializeField] InstrumentRound round;
        [SerializeField] Transform[] rotatingPorts;
        int port;
        internal InstrumentRound Round => round;
        Renderer[] surfaces;
        AnimationClip playing;
        float elapsed;

        internal Vector3 MuzzlePosition => muzzle.position;

        void Awake()
        {
            surfaces = GetComponentsInChildren<Renderer>(true);
            if (motionData)
            {
                procedural = new QingciWeaponMotion(this, motionData);
                return;
            }
            // Standalone players require an Animator on the object sampled by non-legacy clips.
            if (!TryGetComponent<Animator>(out _)) gameObject.AddComponent<Animator>();
        }

        internal void SetView(bool showBody, MaterialPropertyBlock shading)
        {
            if (fullBody != showBody) procedural?.ResetFlex();
            fullBody = showBody;
            AlignGrip();
            foreach (var surface in surfaces)
            {
                surface.SetPropertyBlock(shading);
                surface.shadowCastingMode = showBody ? ShadowCastingMode.On : ShadowCastingMode.Off;
            }
        }

        internal void Fire(bool sustained, bool automatic)
        {
            if (rotatingPorts != null && rotatingPorts.Length > 0)
            {
                muzzle = rotatingPorts[port];
                port = (port + 1) % rotatingPorts.Length;
            }
            if (procedural != null)
            {
                procedural.Fire(sustained, automatic);
                return;
            }
            if (!fire) return;
            playing = fire;
            // Shots are accepted after the view tick. Show the impulse on this rendered frame.
            elapsed = Mathf.Min(Time.deltaTime, 1f / fire.frameRate);
            fire.SampleAnimation(gameObject, elapsed);
            AlignGrip();
        }

        internal void UpdateCharge(bool active, float dt)
        {
            if (procedural != null || !chargeLoop || !fire) return;
            if (active)
            {
                if (playing != chargeLoop)
                {
                    // Charge clips animate only their moving parts. Clear any remaining shot or reload pose.
                    if (playing) fire.SampleAnimation(gameObject, 0f);
                    playing = chargeLoop;
                    elapsed = 0f;
                }
                else elapsed = Mathf.Repeat(elapsed + dt, chargeLoop.length);
                chargeLoop.SampleAnimation(gameObject, elapsed);
            }
            else if (playing == chargeLoop)
            {
                fire.SampleAnimation(gameObject, 0f);
                playing = null;
            }
            else return;
            AlignGrip();
        }

        internal void Tick(GunRuntime gun, float dt, bool focused)
        {
            if (procedural != null)
            {
                float progress = gun.ReloadLeft > 0 && gun.ReloadDuration > 0
                    ? Mathf.Clamp01(1f - gun.ReloadLeft / gun.ReloadDuration) : -1;
                procedural.Tick(dt, progress, gun.ChargeActive,
                    Mathf.Max(gun.LaserChargeProgress, gun.ModifierChargeProgress), gun.Channeling || focused);
                return;
            }
            if (!fire || !reload) { AlignGrip(); return; }
            // On an empty magazine, show the final shot's initial impulse before following the reload clock.
            if (gun.ReloadLeft > 0f && (playing != fire || elapsed >= .06f))
            {
                playing = reload;
                reload.SampleAnimation(gameObject, reload.length * (1f - gun.ReloadLeft / gun.ReloadDuration));
            }
            else if (playing == fire)
            {
                elapsed = Mathf.Min(fire.length, elapsed + dt);
                fire.SampleAnimation(gameObject, elapsed);
                if (elapsed >= fire.length) playing = null;
            }
            else if (playing == reload)
            {
                reload.SampleAnimation(gameObject, reload.length);
                playing = null;
            }
            AlignGrip();
        }
    }

    [System.Serializable]
    public struct GripPose
    {
        [InspectorName("位置（米）")] public Vector3 position;
        [InspectorName("旋转（度）")] public Vector3 angles;
        internal Quaternion Rotation => Quaternion.Euler(angles);
    }

    [System.Serializable]
    public struct WeaponGrip
    {
        [InspectorName("右手握点 · 武器空间")] public GripPose right;
        [InspectorName("第一人称 · 挂点偏移")] public GripPose firstPerson;
        [InspectorName("第三人称 · 挂点偏移")] public GripPose thirdPerson;
        [InspectorName("独立动画支点")] public bool customPivot;
        [InspectorName("动画支点 · 武器空间")] public Vector3 pivot;
        [InspectorName("启用左手辅助")] public bool support;
        [InspectorName("左手握点 · 武器空间")] public GripPose left;
        [InspectorName("左肩补位上限（米）"), Range(0f, .7f)] public float shoulderTravel;

        // GripRoot is keyed by all three clips. Move its parent to rotate the model
        // and muzzle around the same authored point without modifying clip curves.
        internal Pose RootPose(bool fullBody, Quaternion motion)
        {
            var view = fullBody ? thirdPerson : firstPerson;
            var rotation = view.Rotation * Quaternion.Inverse(right.Rotation);
            var center = customPivot ? pivot : right.position;
            return new Pose(view.position + rotation * (center - right.position - motion * center), rotation);
        }
    }

    // Qingci's hand is a direct child of the arm. Rotate that segment in chest
    // space, preserving its length. Optional shoulder travel is bounded in metres.
    internal sealed class SupportHand
    {
        readonly Transform arm, hand;
        readonly Vector3 palm;
        Pose sampled;
        Quaternion wrist;
        bool applied;

        internal SupportHand(Transform body, bool retargeted)
        {
            hand = body.Find("Rig/Root/Bounce/Hips/Chest/Arm.L/Hand.L");
            if (!hand) return;
            arm = hand.parent;
            palm = retargeted ? hand.localPosition * .48f : new Vector3(-.03f, .13f, .03f);
        }

        internal void Restore()
        {
            if (!applied) return;
            arm.SetLocalPositionAndRotation(sampled.position, sampled.rotation);
            hand.localRotation = wrist;
            applied = false;
        }

        internal float Apply(BattleHeldWeapon weapon)
        {
            Restore();
            var settings = weapon.Grip;
            if (!settings.support || !hand) return 0;
            sampled = new Pose(arm.localPosition, arm.localRotation);
            wrist = hand.localRotation;
            applied = true;

            var root = weapon.Motion;
            var target = root.TransformPoint(settings.left.position);
            var chest = arm.parent;
            var direction = chest.InverseTransformVector(target - arm.position);
            if (direction.sqrMagnitude > 1e-9f)
            {
                var axis = arm.localRotation * Vector3.Scale(arm.localScale, hand.localPosition);
                arm.localRotation = Quaternion.FromToRotation(axis, direction) * arm.localRotation;
                // The wrist also points along the reach by default. Left grip angles
                // are an additional twist in the weapon's axes.
                var reach = target - arm.position;
                var align = Quaternion.FromToRotation(hand.TransformVector(palm), reach);
                hand.rotation = root.rotation * settings.left.Rotation * Quaternion.Inverse(root.rotation)
                    * align * hand.rotation;
            }
            var delta = target - hand.TransformPoint(palm);
            if (settings.shoulderTravel > 0f)
                arm.position += Vector3.ClampMagnitude(delta, settings.shoulderTravel);
            return Vector3.Distance(target, hand.TransformPoint(palm));
        }
    }
}
