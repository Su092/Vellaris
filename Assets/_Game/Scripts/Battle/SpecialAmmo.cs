using S.AppServices.SpecialAmmoServices;
using S.Core;
using UnityEngine;

namespace S.Battle
{
    // Thin MonoBehaviour coordinator delegating to modular laser, magnetic field and frame-scheduled tasks.
    // Advance existing bursts after BattlePlayerView (-150), before new shots in BattleSession (-100).
    [DefaultExecutionOrder(-125)]
    internal sealed class SpecialAmmo : MonoBehaviour
    {
        BattleSession owner;
        ChannelLaserService laserService;
        MagnetFieldService magnetService;

        internal void Bind(BattleSession session)
        {
            owner = session;
            laserService = new ChannelLaserService(session, this);
            magnetService = new MagnetFieldService(session, this);
        }

        internal bool UpcomingPole => magnetService.UpcomingPole;
        internal bool NextPole() => magnetService.NextPole();
        internal void CancelChannel() => laserService?.CancelChannel();

        internal void BeginLaser(Shot shot, Vector3 origin, Vector3 direction, bool muzzle, GunRuntime payer, bool aimLive) =>
            laserService.BeginLaser(shot, origin, direction, muzzle, payer, aimLive);

        internal void TraceLaserPulse(Shot shot, Vector3 origin, Vector3 dir) =>
            laserService.TracePulse(shot, origin, dir);

        internal void LaserBounce(Shot shot, BattleEnemy from, BattleEnemy to, Vector3 point) =>
            laserService.Bounce(shot, from, to, point);

        internal void Attach(Shot shot, BattleEnemy target, Vector3 point, Vector3 normal) =>
            magnetService.Attach(shot, target, point, normal);


        void Update()
        {
            if (!owner) return;
            owner.ObjectFactory?.TickBeamPulses(owner.EffectDeltaTime);
        }

        void LateUpdate()
        {
            if (!owner) return;
            // Movement has resolved this frame. Interrupt the muzzle before any repeat can fire.
            if (owner.IsRolling)
            {
                owner.Scheduler?.CancelMuzzleBursts();
                if (owner.Gun.Channeling) CancelChannel();
            }
            owner.Scheduler?.Tick(Time.deltaTime, owner.Playing,
                owner.Screen == ScreenState.Victory || owner.Screen == ScreenState.Defeat);
            laserService.TickMuzzleLasers();
            magnetService.TickLateUpdate();
        }
    }
}
