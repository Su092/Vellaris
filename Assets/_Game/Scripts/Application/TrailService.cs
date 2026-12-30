using System.Collections.Generic;
using S.Battle;
using S.Core;
using S.Infrastructure.PhysicsQuery;
using S.Infrastructure.Pooling;
using UnityEngine;

namespace S.AppServices
{
    // One sampled path per projectile. A target touching more than one segment only takes one hit per tick.
    internal sealed class TrailService
    {
        readonly BattleSession game;
        readonly BattleObjectFactory factory;
        readonly Dictionary<object, Path> byFlight = new Dictionary<object, Path>();
        readonly List<Path> active = new List<Path>();
        readonly Stack<Path> pool = new Stack<Path>();
        float clock;

        sealed class Path
        {
            public readonly List<(Vector3 Point, float Time)> Points = new List<(Vector3, float)>(32);
            public readonly HashSet<BattleEnemy> Hit = new HashSet<BattleEnemy>();
            public Shot Shot;
            public float Radius, NextTick, Life;
            public LineRenderer Line;
        }

        internal TrailService(BattleSession game, BattleObjectFactory factory)
        {
            this.game = game;
            this.factory = factory;
        }

        public void Append(Shot shot, Vector3 start, Vector3 end)
        {
            if ((end - start).sqrMagnitude < .00001f) return;
            if (!byFlight.TryGetValue(shot.TrailKey, out var path))
            {
                path = pool.Count > 0 ? pool.Pop() : new Path();
                path.Shot = shot;
                path.NextTick = clock + shot.Effects.TrailInterval;
                path.Life = shot.Effects.TrailLife * shot.Duration;
                path.Radius = shot.Effects.TrailRadius * shot.Area;
                path.Line = factory.AcquirePooledLine(game.ground.transform, "曳光", .36f * path.Radius, game.AmmoArt.EnergyStroke);
                path.Points.Add((start, clock));
                path.Line.SetPosition(0, start);
                byFlight.Add(shot.TrailKey, path);
                active.Add(path);
            }
            var points = path.Points;
            int last = points.Count - 1;
            if (last > 0 && clock - points[last - 1].Time < .08f &&
                Vector3.Angle(points[last].Point - points[last - 1].Point, end - start) < 8f)
                points[last] = (end, clock);
            else points.Add((end, clock));
            path.Line.positionCount = points.Count;
            path.Line.SetPosition(points.Count - 1, end);
        }

        public void Tick(float dt)
        {
            clock += dt;
            for (int i = active.Count - 1; i >= 0; --i)
            {
                var path = active[i];
                var points = path.Points;
                while (clock >= path.NextTick && path.NextTick <= points[points.Count - 1].Time + path.Life + .0001f)
                {
                    Pulse(path);
                    path.NextTick += path.Shot.Effects.TrailInterval;
                }
                int trim = 0;
                while (trim + 1 < points.Count && clock > points[trim + 1].Time + path.Life) trim++;
                if (trim == 0) continue;
                if (trim + 1 == points.Count)
                {
                    byFlight.Remove(path.Shot.TrailKey);
                    factory.ReleasePooledLine(path.Line);
                    path.Points.Clear();
                    path.Hit.Clear();
                    path.Shot = default;
                    active.RemoveAt(i);
                    pool.Push(path);
                    continue;
                }
                points.RemoveRange(0, trim);
                path.Line.positionCount = points.Count;
                for (int j = 0; j < points.Count; j++) path.Line.SetPosition(j, points[j].Point);
            }
        }

        void Pulse(Path path)
        {
            path.Hit.Clear();
            var points = path.Points;
            for (int i = 1; i < points.Count; i++)
            {
                if (points[i].Time + path.Life < path.NextTick - .0001f) continue;
                using var scope = PhysicsQueryService.OverlapCapsule(points[i-1].Point, points[i].Point,
                    path.Radius, 1 << BattleSession.EnemyLayer);
                for (int j = 0; j < scope.Count; j++)
                {
                    if (!scope.Buffer[j].TryGetComponent<BattleEnemy>(out var enemy) || !path.Hit.Add(enemy)) continue;
                    var from = points[i - 1].Point;
                    var segment = points[i].Point - from;
                    var offset = enemy.Aim - from;
                    float t = Mathf.Clamp01(Vector3.Dot(offset, segment) / Mathf.Max(.000001f, segment.sqrMagnitude));
                    game.Combat.Secondary(path.Shot, enemy, path.Shot.Damage * path.Shot.Effects.TrailRatio,
                        DamageKind.Trail, reactionDirection: offset - segment * t);
                }
            }
        }
    }
}
