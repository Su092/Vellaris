using System;
using System.Collections.Generic;
using S.Battle;
using S.Battle.UI;
using S.Core;
using S.Core.Balance;
using S.World;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace S.AppServices
{
    internal sealed class EnemyRegistry : IDisposable
    {
        const int MaxIdleModels = 20;
        const float RelocationInterval = .05f;
        const float RelocationRadiusScale = 2f;
        const float ForwardHalfAngle = 60f;

        readonly BattleSession session;
        readonly LandscapePlayArea area;
        readonly LandscapeDayNight palette;
        // Store each definition once. A zero-weight row cannot win a draw.
        internal sealed class SpawnPool
        {
            readonly List<(EnemySpec spec, int end)> ranges = new();
            public int TotalWeight { get; private set; }

            public void Add(EnemySpec spec, int weight)
            {
                if (weight <= 0) return;
                TotalWeight = checked(TotalWeight + weight);
                ranges.Add((spec, TotalWeight));
            }

            internal EnemySpec At(int ticket)
            {
                if ((uint)ticket >= (uint)TotalWeight) throw new ArgumentOutOfRangeException(nameof(ticket));
                foreach (var range in ranges)
                    if (ticket < range.end) return range.spec;
                throw new InvalidOperationException("Invalid enemy pool");
            }

            public EnemySpec Draw() => At(Random.Range(0, TotalWeight));
        }

        readonly SpawnPool normalPool = new();
        readonly SpawnPool elitePool = new();
        readonly Dictionary<EnemySpec, Stack<BattleEnemy>> idleModels = new Dictionary<EnemySpec, Stack<BattleEnemy>>();
        readonly HashSet<BattleEnemy> nightEnemies = new HashSet<BattleEnemy>();
        readonly Collider[] spawnContacts = new Collider[16];
        readonly Dictionary<BattleEnemy, EnemySpec> living = new();
        float relocationDelay;
        int relocationCursor;
        Vector2? lastPlayerPosition;
        Vector2 travelDirection;
        int bossFailures;
        readonly EnemySpec bossSpec;
        int idleCount;

        public int RegularAlive { get; private set; }
        public BattleEnemy Boss { get; private set; }

        public EnemyRegistry(BattleSession session, EnemySpec[] roster, LandscapePlayArea area, LandscapeDayNight palette)
        {
            this.session = session;
            this.area = area;
            this.palette = palette;

            if (roster == null) return;
            foreach (var spec in roster)
                if (!idleModels.ContainsKey(spec))
                    idleModels.Add(spec, new Stack<BattleEnemy>());
            bossSpec = FillPools(roster, session.Catalog, normalPool, elitePool);
        }

        internal static EnemySpec FillPools(EnemySpec[] roster, IGameDataCatalog catalog, SpawnPool normal, SpawnPool elites)
        {
            EnemySpec boss = null;
            foreach (var spec in roster)
            {
                if (spec.boss)
                {
                    boss = spec;
                    continue;
                }
                var pool = spec.tier == EnemyTier.Elite ? elites : normal;
                var key = spec.model ? spec.model.name : null;
                ref readonly var row = ref catalog.GetEnemyStats(key, (EnemyArchetypeRole)spec.role, spec.elite, false);
                pool.Add(spec, row.DrawWeight);
            }
            return boss;
        }

        public bool TrySpawnBoss()
        {
            if (Boss || bossSpec == null) return false;
            if (TryPlace(bossSpec, true)) { bossFailures = 0; return true; }
            if (++bossFailures < 12) return false;
            bossFailures = 0;
            for (int i = 0; i < 16; i++)
            {
                var p = area.Centre + new Vector2(Mathf.Cos(i * .392699f), Mathf.Sin(i * .392699f)) * area.Radius * .5f;
                var ray = new Ray(new Vector3(p.x, session.ground.bounds.max.y + 2, p.y), Vector3.down);
                if ((p - new Vector2(session.transform.position.x, session.transform.position.z)).magnitude < 20 ||
                    !session.ground.Raycast(ray, out var hit, 120) || SpawnBlocked(bossSpec, hit.point, Quaternion.identity)) continue;
                var actor = SpawnAt(bossSpec, true, hit.point);
                nightEnemies.Add(actor);
                if (palette) palette.SetNight(true);
                return true;
            }
            Debug.LogWarning("首领备用落点被占用，继续尝试");
            return false;
        }
        public bool TrySpawnRandomElite() => !Boss && elitePool.TotalWeight > 0 && TryPlace(elitePool.Draw(), false);
        public bool TrySpawnRandomNormal() => normalPool.TotalWeight > 0 && TryPlace(normalPool.Draw(), false);

        float NearRadius => Mathf.Max(SpawnRules.MinimumSpawnRadius, session.waves.nearRadius);
        float FarRadius => Mathf.Max(NearRadius, session.waves.farRadius);
        static Vector2 Planar(Vector3 p) => new Vector2(p.x, p.z);

        internal void TickRelocation(float dt)
        {
            relocationDelay -= dt;
            if (dt <= 0f || relocationDelay > 0f) return;
            relocationDelay = RelocationInterval;

            var player = session.transform.position;
            var centre = Planar(player);
            var movement = centre - (lastPlayerPosition ?? centre);
            lastPlayerPosition = centre;
            if (movement.sqrMagnitude > .0001f) travelDirection = movement.normalized;
            var forward = travelDirection == Vector2.zero ? Planar(session.transform.forward).normalized : travelDirection;

            // Try one enemy per tick. Advance even on failure so a blocked large body can't stall the wave.
            float limit = FarRadius * RelocationRadiusScale;
            int index = 0;
            foreach (var pair in living)
            {
                if (index++ < relocationCursor) continue;
                var actor = pair.Key;
                if (!actor || (Planar(actor.transform.position) - centre).sqrMagnitude <= limit * limit ||
                    !actor.CanRelocate) continue;

                relocationCursor = index;
                float heading = Mathf.Atan2(forward.y, forward.x);
                for (int attempt = 0; attempt < 10; attempt++)
                {
                    float angle = heading + Random.Range(-ForwardHalfAngle, ForwardHalfAngle) * Mathf.Deg2Rad;
                    if (!TrySpawnGround(player, angle, forward, out var point)) continue;
                    var rotation = Quaternion.LookRotation(new Vector3(player.x - point.x, 0f, player.z - point.z));
                    if (SpawnBlocked(pair.Value, point, rotation)) continue;
                    actor.Relocate(point, rotation);
                    break;
                }
                return;
            }
            relocationCursor = 0;
        }

        bool TrySpawnGround(Vector3 player, float angle, Vector2 forward, out Vector3 point)
        {
            point = default;
            Vector2 centre = Planar(player);
            float near = NearRadius;
            float r = Random.Range(near, FarRadius);
            Vector2 p = area.ClampPosition(centre + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * r, 1.5f);
            Vector2 offset = p - centre;
            if (offset.sqrMagnitude < near * near) return false;
            // Clamping near the map edge can turn a forward sample sideways or behind the player.
            if (forward != Vector2.zero && Vector2.Dot(offset.normalized, forward) < Mathf.Cos(ForwardHalfAngle * Mathf.Deg2Rad))
                return false;
            var ray = new Ray(new Vector3(p.x, player.y + 40f, p.y), Vector3.down);
            if (!session.ground.Raycast(ray, out var hit, 100f)) return false;
            point = hit.point;
            return true;
        }

        // Direct crowd seeding must respect the same exclusions as an ordinary wave.
        public bool TrySpawn(EnemySpec spec) => spec != null && !spec.elite && TryPlace(spec, false);

        bool TryPlace(EnemySpec spec, bool asBoss)
        {
            if (spec == null) return false;
            var player = session.transform.position;
            for (int attempt = 0; attempt < 10; attempt++)
            {
                float angle = Random.value * 2f * Mathf.PI;
                if (!TrySpawnGround(player, angle, Vector2.zero, out var point)) continue;

                bool measured = spec.restBounds.size != Vector3.zero;
                if (measured && SpawnBlocked(spec, point, Quaternion.identity)) continue;
                var actor = SpawnAt(spec, asBoss, point);
                if (!measured && SpawnBlocked(spec, point, Quaternion.identity, actor))
                {
                    if (asBoss) Boss = null;
                    else if (!spec.elite) RegularAlive--;
                    Retire(actor, spec);
                    continue;
                }
                if (palette && (asBoss || spec.elite))
                {
                    nightEnemies.Add(actor);
                    palette.SetNight(true);
                }
                return true;
            }
            return false;
        }

        bool SpawnBlocked(EnemySpec spec, Vector3 point, Quaternion rotation, BattleEnemy ignore = null)
        {
            var rest = spec.restBounds;
            Vector3 centre = point + rotation * rest.center + Vector3.up * (spec.hoverHeight - rest.min.y + .015f);
            int mask = BattleSession.MapMask | (1 << BattleSession.EnemyLayer) | (1 << BattleSession.PlayerLayer);
            int count = Physics.OverlapBoxNonAlloc(centre, rest.extents * BattleEnemy.BoxScale, spawnContacts,
                rotation, mask, QueryTriggerInteraction.Ignore);
            if (count == spawnContacts.Length) return true;
            for (int i = 0; i < count; ++i)
            {
                var c = spawnContacts[i];
                if (c != session.ground && (!ignore || c.gameObject != ignore.gameObject)) return true;
            }
            return false;
        }

        public BattleEnemy SpawnAt(EnemySpec spec, bool asBoss, Vector3 point)
        {
            if (!idleModels.TryGetValue(spec, out var pool))
            {
                pool = new Stack<BattleEnemy>();
                idleModels.Add(spec, pool);
            }
            BattleEnemy actor = null;
            while (pool.Count > 0 && !actor)
            {
                actor = pool.Pop();
                idleCount--;
            }
            if (!actor) actor = new GameObject(spec.model.name).AddComponent<BattleEnemy>();
            actor.transform.SetPositionAndRotation(point + Vector3.up * .05f, Quaternion.identity);
            actor.gameObject.SetActive(true);
            actor.Init(session, spec, asBoss);
            living[actor] = spec;
            session.Hud.AddMarker(actor.transform, BattleHudView.Marker.Enemy);
            if (asBoss) Boss = actor;
            else if (!spec.elite) RegularAlive++;
            return actor;
        }

        public void Retire(BattleEnemy actor, EnemySpec spec)
        {
#if UNITY_EDITOR || BATTLE_FRAME_TRACE
            using var trace = new BattleFrameTrace.Span(FrameTask.Retire);
            BattleFrameSimulation.Retired(actor);
#endif
            living.Remove(actor);
            if (Boss == actor) Boss = null;
            session.Hud.RemoveMarker(actor.transform);
            if (idleCount >= MaxIdleModels || !idleModels.TryGetValue(spec, out var pool))
            {
                Object.Destroy(actor.gameObject);
                return;
            }
            actor.gameObject.SetActive(false);
            pool.Push(actor);
            idleCount++;
        }

        public bool NotifyDied(BattleEnemy actor, EnemySpec spec)
        {
            if (!living.Remove(actor)) return false;
            int focusHits = actor.TakeFocusHits();
            if (focusHits > 0) TransferFocusHits(actor.Aim, focusHits);
            session.Hud.RemoveMarker(actor.transform);
            if (!actor.IsBoss && !spec.elite) RegularAlive--;
            if (nightEnemies.Remove(actor) && palette && (actor.IsBoss || nightEnemies.Count == 0))
                palette.SetNight(false, duringVictory: actor.IsBoss);
            return true;
        }

        void TransferFocusHits(Vector3 origin, int hits)
        {
            BattleEnemy nearest = null;
            float best = float.PositiveInfinity;
            foreach (var enemy in living.Keys)
            {
                if (!enemy || !enemy.isActiveAndEnabled || enemy.Hp <= 0f) continue;
                float distanceSq = (enemy.Aim - origin).sqrMagnitude;
                if (distanceSq >= best) continue;
                nearest = enemy;
                best = distanceSq;
            }
            if (nearest) nearest.InheritFocusHits(hits);
        }

        internal BattleEnemy.Snapshot[] Capture()
        {
            var enemies = new BattleEnemy.Snapshot[living.Count];
            int i = 0;
            foreach (var pair in living)
                enemies[i++] = pair.Key.Capture(Array.IndexOf(session.roster, pair.Value));
            return enemies;
        }

        internal void Restore(BattleEnemy.Snapshot[] saved)
        {
            foreach (var state in saved)
            {
                // Old runs used the rock creature in the boss slot. Restore by role across that migration.
                var spec = state.boss ? bossSpec : session.roster[state.rosterIndex];
                var actor = SpawnAt(spec, state.boss, state.position);
                actor.Restore(state);
                if (state.boss || spec.elite) nightEnemies.Add(actor);
            }
            if (palette && nightEnemies.Count > 0) palette.SetNight(true);
        }

        public void ClearSurvivors()
        {
            var survivors = new List<KeyValuePair<BattleEnemy, EnemySpec>>(living);
            foreach (var entry in survivors)
                if (entry.Key) Retire(entry.Key, entry.Value);
            living.Clear();
            nightEnemies.Clear();
            RegularAlive = 0;
        }

        public void Dispose()
        {
            foreach (var stack in idleModels.Values)
                while (stack.Count > 0) { var e = stack.Pop(); if (e) Object.Destroy(e.gameObject); }
            idleModels.Clear();
            nightEnemies.Clear();
        }
    }
}
