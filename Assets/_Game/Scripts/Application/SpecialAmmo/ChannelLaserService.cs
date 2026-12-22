using System.Collections;
using System.Collections.Generic;
using S.Battle;
using S.Core;
using S.Core.Balance;
using S.Infrastructure.PhysicsQuery;
using UnityEngine;

namespace S.AppServices.SpecialAmmoServices
{
    internal sealed class ChannelLaserService
    {
        const int Enemies = 1 << BattleSession.EnemyLayer;

        readonly BattleSession game;
        readonly MonoBehaviour coroutineHost;
        GunRuntime channel;
        int channelVersion;
        readonly List<IEnumerator> muzzleLasers = new List<IEnumerator>();

        bool Finished => game.Safe || game.Screen == ScreenState.Defeat || game.Screen == ScreenState.Victory;

        public ChannelLaserService(BattleSession game, MonoBehaviour coroutineHost)
        {
            this.game = game;
            this.coroutineHost = coroutineHost;
        }

        public void CancelChannel()
        {
            channelVersion++;
            channel?.EndChannel();
            channel = null;
        }

        public void BeginLaser(Shot shot, Vector3 origin, Vector3 direction, bool muzzle, GunRuntime payer, bool aimLive)
        {
            if (payer != null) channel = payer;
            bool grouped = muzzle && !shot.Prepaid && channel != null;
            var laser = RunLaser(shot, origin, direction, muzzle, payer, aimLive, grouped ? channelVersion : -1);
            // Unity resumes normal coroutines before LateUpdate, when the hands still have last frame's pose.
            if (!muzzle) coroutineHost.StartCoroutine(laser);
            else if (laser.MoveNext()) muzzleLasers.Add(laser);
        }

        internal void TickMuzzleLasers()
        {
            // Pay the shared cost before advancing free companions. A completed group closes after its final pulse.
            for (int i = 0; i < muzzleLasers.Count;)
                if (muzzleLasers[i].MoveNext()) i++;
                else muzzleLasers.RemoveAt(i);
        }

        IEnumerator RunLaser(Shot shot, Vector3 start, Vector3 initial, bool muzzle, GunRuntime payer, bool aimLive, int version)
        {
            int ticks = shot.BeamTicks;
            int count = Mathf.Max(1, shot.Pellets);
            var pellets = new Shot[count];
            for (int i = 0; i < count; i++)
            {
                pellets[i] = shot.ForPellet(i);
                pellets[i].StartFlight();
            }
            var factory = game.ObjectFactory;
            var lines = new LineRenderer[count];
            var endings = new GameObject[count];
            for (int i = 0; i < count; i++)
            {
                lines[i] = factory.AcquirePooledLine(coroutineHost.transform, "蓄力激光", shot.Radius, game.AmmoArt.EnergyStroke);
                lines[i].enabled = false;
            }

            float tickInterval = GameDataCatalog.Current.TryGetSpecialAmmo(Part.ChargeLaser, shot.Level, out var sp) && sp.TickInterval > 0f
                ? sp.TickInterval : .2f;
            float elapsed = 0f, visualAge = 0f;
            bool ignited = false;
            Vector3 lastOrigin = start, lastAxis = initial;
            Vector3 homingDirection = initial;
            BattleEnemy locked = null;
            bool active = true;

            while (ticks > 0 && !Finished && active && (version < 0 || version == channelVersion))
            {
                yield return null;
                if (!game.Playing || (version >= 0 && version != channelVersion)) continue;

                Vector3 origin = muzzle && !shot.Prepaid ? game.MuzzlePosition : start;
                Vector3 axis = aimLive ? game.Aim(origin, shot.Range) : initial;
                if (shot.Trajectory == Part.Homing)
                {
                    locked = game.Track(locked, shot.Range);
                    Vector3 desired = locked ? locked.Aim - origin : axis;
                    homingDirection = PartFlight.TurnTowards(homingDirection, desired, Time.deltaTime);
                    axis = homingDirection;
                }
                if (shot.Trajectory == Part.Orbit)
                    axis = Quaternion.AngleAxis(Time.time * shot.OrbitSpeed / PartFlight.OrbitRadius * Mathf.Rad2Deg, Vector3.up) * game.transform.forward;

                bool covered = muzzle && Physics.Linecast(game.PlayerAimPosition, origin, BattleSession.MapMask);
                if (covered) origin = game.PlayerAimPosition;

                Vector3 Direction(int idx)
                {
                    if (covered) return (game.MuzzlePosition - origin).normalized;
                    return idx == 0 ? axis : Quaternion.AngleAxis((idx == 1 ? -1f : 1f) * (shot.Effects?.SpreadDegrees ?? 20f) * shot.Spread, Vector3.up) * axis;
                }

                visualAge += Time.deltaTime;
                lastOrigin = origin;
                lastAxis = Direction(0);
                float width = shot.Radius * Mathf.Lerp(.22f, 1f, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(visualAge / .085f)));
                if (!ignited)
                {
                    ignited = true;
                    LaserFlash(origin, lastAxis, shot.Radius * 2.9f, muzzle);
                }

                for (int i = 0; i < count; i++)
                {
                    Vector3 dir = Direction(i);
                    bool hitMap = Physics.Raycast(origin, dir, out var wall, shot.Range, BattleSession.MapMask);
                    var end = hitMap ? wall.point : origin + dir * shot.Range;
                    lines[i].enabled = true;
                    lines[i].startWidth = width * (1f + .085f * Mathf.Sin(visualAge * 29f));
                    lines[i].endWidth = width * .84f;
                    lines[i].SetPosition(0, origin);
                    lines[i].SetPosition(1, end);
                    if (hitMap)
                    {
                        var face = SpecialAmmoPresentation.OnSurface(wall.normal);
                        float size = Mathf.Max(shot.Radius * 3.9f, .11f) * (1f + .10f * Mathf.Sin(visualAge * 18f));
                        var loc = end + wall.normal * .018f;
                        if (!endings[i])
                            endings[i] = factory.AcquirePooledModel(game.AmmoArt, game.ground.transform, "LaserSurfaceEnd", "激光墙面终点", loc, face, size);
                        if (endings[i])
                        {
                            endings[i].SetActive(true);
                            endings[i].transform.SetPositionAndRotation(loc, face);
                            endings[i].transform.localScale = Vector3.one * size;
                        }
                    }
                    else if (endings[i]) endings[i].SetActive(false);
                }

                elapsed += Time.deltaTime;
                while (ticks > 0 && elapsed + .00001f >= tickInterval)
                {
                    if (payer != null && !payer.PayBeamTick()) { active = false; break; }
                    ticks--;
                    elapsed -= tickInterval;
                    for (int i = 0; i < count; i++)
                    {
                        Vector3 dir = Direction(i);
                        var pellet = pellets[i];
                        TracePulse(pellet, origin, dir);
                        if (pellet.Burst > 1) game.Scheduler.ScheduleLaserBurst(in pellet, origin, dir);
                    }
                }
            }

            for (int i = 0; i < endings.Length; i++)
                if (endings[i]) factory.ReleasePooledModel("LaserSurfaceEnd", endings[i]);

            if (ignited && game.Playing)
            {
                LaserFlash(lastOrigin, lastAxis, shot.Radius * 1.85f, muzzle);
                coroutineHost.StartCoroutine(CloseLines(lines));
            }
            else
            {
                for (int i = 0; i < lines.Length; i++) factory.ReleasePooledLine(lines[i]);
            }

            if (payer != null && version == channelVersion)
            {
                if (!active) CancelChannel();
                else { payer.EndChannel(); channel = null; }
                if (payer.Ammo == 0) payer.StartReload();
            }
        }

        void LaserFlash(Vector3 origin, Vector3 direction, float size, bool muzzle)
        {
            if (direction.sqrMagnitude < .0001f) return;
            var rotation = Quaternion.LookRotation(direction) * Quaternion.Euler(90f, 0f, 0f);
            var point = muzzle ? game.MuzzleEffectPoint(origin, direction, .06f) : origin + direction * .06f;
            game.AmmoArt.Play("LaserMuzzleCharge", point, rotation, size, .12f, .8f, 1.22f);
        }

        IEnumerator CloseLines(LineRenderer[] lines)
        {
            float age = 0f;
            var widths = new Vector2[lines.Length];
            for (int i = 0; i < lines.Length; i++) widths[i] = new Vector2(lines[i].startWidth, lines[i].endWidth);
            while (age < .079f && game.Playing)
            {
                float t = 1f - Mathf.Clamp01(age / .079f);
                for (int i = 0; i < lines.Length; i++)
                {
                    if (!lines[i]) continue;
                    lines[i].startWidth = widths[i].x * t;
                    lines[i].endWidth = widths[i].y * t;
                }
                yield return null;
                age += Time.deltaTime;
            }
            var factory = game.ObjectFactory;
            for (int i = 0; i < lines.Length; i++) factory.ReleasePooledLine(lines[i]);
        }

        public void TracePulse(Shot shot, Vector3 origin, Vector3 dir)
        {
            if (Finished) return;
            if (shot.Progress == null) shot.StartFlight();
            if (shot.TrailKey != null) shot.TrailKey = new object();
            float reach = shot.Range;
            bool blocked = Physics.Raycast(origin, dir, out var wall, reach, BattleSession.MapMask);
            if (blocked) reach = wall.distance;

            using (var scope = PhysicsQueryService.SphereCastSorted(origin, shot.Radius, dir, reach, Enemies))
            {
                for (int i = 0; i < scope.Count; i++)
                {
                    var hit = scope.Buffer[i];
                    if (!hit.collider.TryGetComponent<BattleEnemy>(out var e)) continue;
                    if (e.Hp > 0f)
                        game.AmmoArt.Play("LaserActorContact", hit.point + hit.normal * .018f,
                            SpecialAmmoPresentation.OnSurface(hit.normal), Mathf.Max(.27f, shot.Radius * 4.2f), .13f, .44f, 1.14f);
                    game.Contact(shot, e, hit.point, hit.normal, dir, shot.Damage);
                    shot.AfterPierce();
                }
            }
            if (blocked) game.Contact(shot, null, wall.point, wall.normal, dir, shot.Damage);
            var end = origin + dir * reach;
            game.Combat.LeaveTrail(shot, origin, end);
            game.Combat.ReturnOnce(shot, end, -dir);
        }
    }
}
