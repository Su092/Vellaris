using S.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace S.Battle
{
    public sealed class BattleHeldWeapon : MonoBehaviour
    {
        [SerializeField] Transform muzzle;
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
            // Standalone players require an Animator on the object sampled by non-legacy clips.
            if (!TryGetComponent<Animator>(out _)) gameObject.AddComponent<Animator>();
        }

        internal void SetView(bool showBody, MaterialPropertyBlock shading)
        {
            foreach (var surface in surfaces)
            {
                surface.SetPropertyBlock(shading);
                surface.shadowCastingMode = showBody ? ShadowCastingMode.On : ShadowCastingMode.Off;
            }
        }

        internal void Fire()
        {
            if (rotatingPorts != null && rotatingPorts.Length > 0)
            {
                muzzle = rotatingPorts[port];
                port = (port + 1) % rotatingPorts.Length;
            }
            playing = fire;
            // Shots are accepted after the view tick. Show the impulse on this rendered frame.
            elapsed = Mathf.Min(Time.deltaTime, 1f / fire.frameRate);
            fire.SampleAnimation(gameObject, elapsed);
        }

        internal void UpdateCharge(bool active, float dt)
        {
            if (!chargeLoop) return;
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
        }

        internal void Tick(GunRuntime gun, float dt)
        {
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
        }
    }
}
