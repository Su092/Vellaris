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
        const float CloseDuration = .079f;
        const float BaseWidthScale = 1.5f;
        static readonly int MuzzleCone = Shader.PropertyToID("_MuzzleCone");
        static readonly int SolidLimit = Shader.PropertyToID("_SolidLimit");
        readonly MaterialPropertyBlock light = new MaterialPropertyBlock();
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
            bool grouped = !shot.Prepaid && channel != null && (muzzle || payer != null);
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
                lines[i] = factory.AcquirePooledLine(coroutineHost.transform, "蓄力激光", shot.Radius, game.AmmoArt.ChargeLaser);
                lines[i].enabled = false;
            }

            float tickInterval = TickInterval(shot);
            int variant = game.AmmoArt.NextVariant(Part.ChargeLaser);
            float elapsed = 0f, visualAge = 0f;
            bool ignited = false;
            float charge = Mathf.Clamp01(shot.BeamFraction);
            float sincePulse = 1f;
            int lastCost = 0;
            bool dry = false;
            Vector3 lastOrigin = start, lastAxis = initial;
            Vector3 homingDirection = initial;
            BattleEnemy locked = null;
            bool active = true;

            while (ticks > 0 && !Finished && active && (version < 0 || version == channelVersion))
            {
                yield return null;
                if (muzzle && game.IsRolling) break;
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
                sincePulse += Time.deltaTime;
                float width = shot.Radius * BaseWidthScale * (1f + variant * .10f) * Mathf.Lerp(1f, 2.5f, charge)
                    * Mathf.Lerp(.22f, 1f, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(visualAge / .085f)));
                if (!ignited)
                {
                    ignited = true;
                    LaserFlash(origin, lastAxis, shot.Radius * (2.9f + .35f * variant), muzzle);
                }

                if (dry && payer.Ammo >= lastCost) dry = false;
                for (int i = 0; i < count; i++)
                {
                    // A dry weapon can remain channelled until the next payment check.
                    // Only collapse the visuals here. Do not move that check or the reload.
                    if (dry)
                    {
                        if (endings[i]) endings[i].SetActive(false);
                        continue;
                    }
                    Vector3 dir = Direction(i);
                    bool hitMap = Physics.Raycast(origin, dir, out var wall, shot.Range, BattleSession.MapMask);
                    var end = hitMap ? wall.point : origin + dir * shot.Range;
                    lines[i].SetPosition(0, origin);
                    lines[i].SetPosition(1, end);
                    if (hitMap)
                    {
                        var face = SpecialAmmoPresentation.OnSurface(wall.normal);
                        float size = Mathf.Max(shot.Radius * 3.9f, .11f) * (1f + .10f * Mathf.Sin(visualAge * (18f + variant * 3f)));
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
                    int previousAmmo = payer?.Ammo ?? 0;
                    if (payer != null && !payer.PayBeamTick()) { active = false; break; }
                    if (payer != null) lastCost = previousAmmo - payer.Ammo;
                    sincePulse = 0f;
                    ticks--;
                    elapsed -= tickInterval;
                    for (int i = 0; i < count; i++)
                    {
                        Vector3 dir = Direction(i);
                        var pellet = pellets[i];
                        TracePulse(pellet, origin, dir);
                        if (pellet.Burst > 1) game.Scheduler.ScheduleLaserBurst(in pellet, origin, dir, muzzle: muzzle);
                    }
                    dry = payer != null && ticks > 0 && payer.Ammo < lastCost;
                }

                float pulse = 1f - Mathf.SmoothStep(0f, 1f, sincePulse / .115f);
                float collapse = dry ? Mathf.Clamp01(1f - sincePulse / CloseDuration) : 1f;
                float breathing = visualAge < .085f ? .085f * Mathf.Sin(visualAge * (29f + variant * 5f)) : (.085f + variant * .035f) * pulse;
                for (int i = 0; i < count; i++)
                {
                    var line = lines[i];
                    line.enabled = collapse > 0f;
                    if (!line.enabled) continue;
                    line.startWidth = width * (1f + breathing) * collapse;
                    line.endWidth = width * (.84f + .07f * pulse) * collapse;
                    float distance = (line.GetPosition(1) - line.GetPosition(0)).magnitude;
                    light.SetVector(SpecialAmmoPresentation.LaserState, new Vector4(visualAge, charge, pulse, distance));
                    // Only the soft glow can extend past the sphere cast diameter.
                    light.SetFloat(SolidLimit, Mathf.Clamp01(2f * shot.Radius / Mathf.Max(.00001f, line.startWidth)));
                    // The flare belongs to the live muzzle, never to stored shots or a covered origin.
                    float cone = muzzle && !shot.Prepaid && !covered
                        ? Mathf.Min(distance, Mathf.Lerp(.20f, .34f, charge)) : 0f;
                    light.SetFloat(MuzzleCone, cone);
                    line.SetPropertyBlock(light);
                }
            }

            for (int i = 0; i < endings.Length; i++)
                if (endings[i]) factory.ReleasePooledModel("LaserSurfaceEnd", endings[i]);

            if (ignited && game.Playing && !dry && !(muzzle && game.IsRolling))
            {
                LaserFlash(lastOrigin, lastAxis, shot.Radius * 1.85f, muzzle);
                coroutineHost.StartCoroutine(CloseLines(lines));
            }
            else
            {
                ReleaseLines(lines);
            }

            if (payer != null && version == channelVersion)
            {
                if (!active) CancelChannel();
                else { payer.EndChannel(); channel = null; }
                if (payer.Ammo == 0) payer.AutoReload();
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
            while (age < CloseDuration && game.Playing)
            {
                float t = 1f - Mathf.Clamp01(age / CloseDuration);
                for (int i = 0; i < lines.Length; i++)
                {
                    if (!lines[i]) continue;
                    lines[i].startWidth = widths[i].x * t;
                    lines[i].endWidth = widths[i].y * t;
                }
                yield return null;
                age += Time.deltaTime;
            }
            ReleaseLines(lines);
        }

        void ReleaseLines(LineRenderer[] lines)
        {
            foreach (var line in lines)
            {
                if (!line) continue;
                line.SetPropertyBlock(null);
                game.ObjectFactory.ReleasePooledLine(line);
            }
        }

        static float TickInterval(Shot shot) =>
            GameDataCatalog.Current.TryGetSpecialAmmo(Part.ChargeLaser, shot.Level, out var sp) && sp.TickInterval > 0f
                ? sp.TickInterval : .2f;

        internal void Bounce(Shot shot, BattleEnemy from, BattleEnemy to, Vector3 point) =>
            coroutineHost.StartCoroutine(DrawBounce(from, to, point, shot.Radius, shot.BeamFraction, TickInterval(shot)));

        IEnumerator DrawBounce(BattleEnemy from, BattleEnemy to, Vector3 point, float radius, float charge, float duration)
        {
            var offset = point - from.Aim;
            float width = radius * BaseWidthScale * Mathf.Lerp(1f, 2.5f, charge);
            var line = game.ObjectFactory.AcquirePooledLine(coroutineHost.transform, "Laser bounce", width, game.AmmoArt.ChargeLaser);
            float age = 0f;
            while (age < duration && from && to)
            {
                if (age > 0f && (Finished || !from.isActiveAndEnabled || !to.isActiveAndEnabled || from.IsDead || to.IsDead)) break;
                point = from.Aim + offset;
                var end = to.Aim;
                if (age > 0f && Physics.Linecast(point, end, BattleSession.MapMask, QueryTriggerInteraction.Ignore)) break;
                line.SetPosition(0, point);
                line.SetPosition(1, end);
                light.SetVector(SpecialAmmoPresentation.LaserState, new Vector4(age, charge, 1f - age / duration, Vector3.Distance(point, end)));
                light.SetFloat(SolidLimit, Mathf.Clamp01(2f * radius / Mathf.Max(width, .00001f)));
                light.SetFloat(MuzzleCone, 0f);
                line.SetPropertyBlock(light);
                yield return null;
                age += game.EffectDeltaTime;
            }
            line.SetPropertyBlock(null);
            game.ObjectFactory.ReleasePooledLine(line);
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
                    if (!hit.collider.TryGetComponent<BattleEnemy>(out var e) || ReferenceEquals(e, shot.SplitHost)) continue;
                    if (e.Hp > 0f)
                        game.ModifierArt.LaserHit(game.AmmoArt, hit.point, hit.normal, shot.BeamFraction, shot.Radius);
                    game.Contact(shot, e, hit.point, hit.normal, dir, shot.Damage);
                    shot.AfterPierce();
                }
            }
            if (blocked)
            {
                game.ModifierArt.LaserWall(wall.point, wall.normal, shot.BeamFraction);
                game.Contact(shot, null, wall.point, wall.normal, dir, shot.Damage);
            }
            var end = origin + dir * reach;
            game.AmmoArt.Gusts?.Sweep(null, origin, end, .72f+shot.Radius, .82f+.39f*shot.BeamFraction, 0f);
            game.Combat.LeaveTrail(shot, origin, end);
            game.Combat.ReturnOnce(shot, end, -dir);
        }
    }
}
