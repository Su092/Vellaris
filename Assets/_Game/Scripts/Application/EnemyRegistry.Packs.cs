using System;
using System.Collections.Generic;
using S.Battle;
using S.Core.Balance;
using UnityEngine;
using Random = UnityEngine.Random;

namespace S.AppServices
{
    internal sealed partial class EnemyRegistry
    {
        // Matches packWeights in AdventureStages.tsv. Each pattern lists preferred
        // roles in deployment order. Missing roles fall back to affordable locals.
        static readonly PackRole[][] Patterns =
        {
            new[] { PackRole.Melee },
            new[] { PackRole.Fast },
            new[] { PackRole.Ranged, PackRole.Melee, PackRole.Ranged },
            new[] { PackRole.Heavy, PackRole.Melee, PackRole.Melee },
            new[] { PackRole.Bomber, PackRole.Melee, PackRole.Melee },
            new[] { PackRole.Special, PackRole.Ranged, PackRole.Fast, PackRole.Melee },
            new[] { PackRole.Melee, PackRole.Fast, PackRole.Ranged }
        };

        [Serializable]
        internal struct PackState
        {
            public int kind, streak, placed, failures;
            public float heading, gap, dangerUntil, bomberUntil;
            public bool guard;
        }
        internal PackState pack;
        internal float MeanKillWeight { get; private set; } = 1f;
        readonly List<(EnemySpec spec, EnemyRow stats)> locals = new();
        readonly int[] counts = new int[(int)PackRole.Leader + 1];

        void PreparePacks(EnemySpec[] roster)
        {
            float total = 0;
            foreach (var spec in roster)
            {
                if (spec.elite) continue;
                var row = session.Catalog.GetEnemyStats(spec.model ? spec.model.name : null,
                    (EnemyArchetypeRole)spec.role, false, false);
                if (row.DrawWeight == 0) continue;
                locals.Add((spec, row));
                total += row.DrawWeight * row.KillWeight;
            }
            if (normalPool.TotalWeight > 0) MeanKillWeight = total / normalPool.TotalWeight;
        }

        internal void ClearPack() => pack = default;

        bool HasRole(PackRole role)
        {
            foreach (var local in locals) if (local.stats.PackRole == role) return true;
            return false;
        }

        internal int BeginPack(int limit)
        {
            var director = session.Director;
            var weights = director.Timeline.PackWeights;
            int total = 0, selected = 0;
            for (int i = 0; i < weights.Length; i++)
            {
                int weight = weights[i];
                if (weight == 0 || (pack.streak >= 2 && pack.kind == i) ||
                    (i >= 3 && director.Elapsed < pack.dangerUntil) ||
                    (i < 5 && !HasRole(Patterns[i][0]))) continue;
                total += weight;
                if (Random.Range(0, total) < weight) selected = i;
            }
            if (pack.guard) selected = 0;
            else pack.heading = Direction();
            pack.guard = false;
            pack.streak = pack.kind == selected ? pack.streak + 1 : 1;
            pack.kind = selected;
            pack.placed = pack.failures = 0;
            pack.gap = 0;
            if (selected >= 3) pack.dangerUntil = director.Elapsed + 5;
            if (director.BossPhase) return limit;
            int target = selected switch
            {
                0 => Random.Range(2, 5),
                1 => Random.Range(3, 7),
                2 or 3 or 4 => Random.Range(3, 6),
                _ => limit
            };
            // Spend large late-game waves in successive small groups.
            return Math.Min(limit, Math.Max(target, director.WaveSize));
        }

        internal void AdvancePack(float dt, ref int remaining)
        {
            pack.gap -= dt;
            if (pack.gap > 0) return;
            var d = session.Director;
            var stage = d.Timeline.Stage;
            if (RegularAlive >= d.Cap) { remaining = 0; return; }
            Array.Clear(counts, 0, counts.Length);
            foreach (var actor in living.Keys) counts[(int)actor.GroupRole]++;
            var pattern = Patterns[pack.kind];
            var preferred = pattern[pack.placed % pattern.Length];
            int total = 0;
            EnemySpec choice = null;
            EnemyRow row = default;
            foreach (var local in locals)
            {
                var s = local.stats;
                if (!d.BossPhase && s.SpawnCost > d.Timeline.Budget) continue;
                int count = counts[(int)s.PackRole];
                if (s.PackRole == PackRole.Ranged && count >= d.Timeline.RangedCap) continue;
                if (s.PackRole == PackRole.Heavy && count >= stage.Heavy) continue;
                if (s.PackRole == PackRole.Bomber && (count >= stage.Bombers || d.Elapsed < pack.bomberUntil)) continue;
                int weight = s.DrawWeight * (s.PackRole == preferred ? 16 : 1);
                total += weight;
                if (Random.Range(0, total) < weight) { choice = local.spec; row = s; }
            }
            if (choice == null) { remaining = 0; return; }
            (float near, float far) = row.PackRole switch
            {
                PackRole.Fast => (24f, 30f),
                PackRole.Ranged => (22f, 30f),
                PackRole.Heavy => (20f, 25f),
                PackRole.Bomber => (25f, 32f),
                _ => (20f, 26f)
            };
            float angle = pack.heading + (pack.kind == 6 ? pack.placed * 2.4f : 0);
            if (!NavigationReady(choice)) { pack.gap = .05f; return; }
            if (!PlaceMember(choice, angle, near, far, out var actorSpawned))
            {
                pack.heading = Direction();
                pack.gap = .15f;
                if (++pack.failures >= 4) remaining = 0;
                return;
            }
            if (!d.BossPhase) d.Timeline.Spend(row.SpawnCost);
            if (row.PackRole == PackRole.Bomber) pack.bomberUntil = d.Elapsed + 4;
            if (row.PackRole == PackRole.Ranged) actorSpawned.FirstAttackDelay = .15f + pack.placed * .12f + Random.value * .45f;
            pack.placed++;
            if (pack.placed % 4 == 0) pack.heading = Direction();
            pack.gap = pack.kind == 6 ? .1f : .055f;
            remaining--;
        }

        internal Vector3 InterceptOffset(float flightTime)
        {
            // Use the existing movement sample. A turn, stop or roll after
            // launch beats the shot. Never predict close-range snap shots.
            if (travelDirection == Vector2.zero || flightTime < .7f ||
                !session.Director.Timeline.Challenge.TryIntercept(session.Director.Elapsed))
                return Vector3.zero;
            return new Vector3(travelDirection.x, 0f, travelDirection.y) *
                (session.Catalog.Player.WalkSpeed * Mathf.Min(1.4f, flightTime));
        }

        float Heading(Vector3 location)
        {
            Vector2 v = Planar(location - session.transform.position);
            return Mathf.Atan2(v.y, v.x);
        }

        float Direction()
        {
            if (travelDirection == Vector2.zero) return Random.value * 2 * Mathf.PI;
            float p = Random.value;
            float angle = p < .35f ? Random.Range(0f, 30f) : p < .65f ? Random.Range(30f, 65f)
                : p < .9f ? Random.Range(65f, 120f) : Random.Range(120f, 180f);
            return Mathf.Atan2(travelDirection.y, travelDirection.x) + angle * Mathf.Deg2Rad * (Random.value < .5f ? 1 : -1);
        }

        bool Visible(Vector3 point)
        {
            var camera = session.eyes;
            if (!camera) return false;
            Vector3 p = camera.WorldToViewportPoint(point);
            return p.z > 0 && p.x > -.05f && p.x < 1.05f && p.y > -.05f && p.y < 1.05f &&
                !Physics.Linecast(camera.transform.position, point, BattleSession.MapMask, QueryTriggerInteraction.Ignore);
        }

        bool PlaceMember(EnemySpec spec, float heading, float near, float far, out BattleEnemy actor)
        {
            actor = null;
            if (!NavigationReady(spec)) return false;
            var player = session.transform.position;
            near = Mathf.Max(near, NearRadius);
            far = Mathf.Max(near, far);
            for (int i = 0; i < 14; i++)
            {
                float a = i < 8 ? heading + Random.Range(-.22f, .22f) : Random.value * 2 * Mathf.PI;
                var p = Planar(player) + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * Random.Range(near, far);
                if (!area.Contains(p, 1.5f)) continue;
                var ray = new Ray(new Vector3(p.x, player.y + 40, p.y), Vector3.down);
                if (!session.ground.Raycast(ray, out var hit, 100) || !Connected(spec, hit.point)) continue;
                if (i < 12 && Visible(hit.point + Vector3.up)) continue;
                if (SpawnBlocked(spec, hit.point, Quaternion.identity)) continue;
                if (Physics.CheckSphere(hit.point + Vector3.up, 1.25f, 1 << BattleSession.EnemyLayer, QueryTriggerInteraction.Collide)) continue;
                actor = SpawnAt(spec, false, hit.point);
                if (SpawnBlocked(spec, hit.point, Quaternion.identity, actor))
                {
                    if (!spec.elite) RegularAlive--;
                    Retire(actor, spec);
                    actor = null;
                    continue;
                }
                return true;
            }
            return false;
        }
    }
}
