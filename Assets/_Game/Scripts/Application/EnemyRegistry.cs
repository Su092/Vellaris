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
    internal sealed partial class EnemyRegistry : IDisposable
    {
        const int MaxIdleModels = 20;
        const float RelocationInterval = .05f;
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
        float relocationDelay, relocationElapsed;
        int relocationCursor;
        Vector2? lastPlayerPosition;
        Vector2 travelDirection;
        int bossFailures, bossRing;
        readonly SpawnPool bosses = new();
        EnemySpec bossSpec;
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
            FillPools(roster, session.Catalog, normalPool, elitePool, bosses);
            PreparePacks(roster);
        }

        internal static void FillPools(EnemySpec[] roster, IGameDataCatalog catalog,
            SpawnPool normal, SpawnPool elites, SpawnPool bosses)
        {
            foreach (var spec in roster)
            {
                if (spec.boss)
                {
                    bosses.Add(spec, 1);
                    continue;
                }
                var pool = spec.tier == EnemyTier.Elite ? elites : normal;
                var key = spec.model ? spec.model.name : null;
                ref readonly var row = ref catalog.GetEnemyStats(key, (EnemyArchetypeRole)spec.role, spec.elite, false);
                pool.Add(spec, row.DrawWeight);
            }
        }

        public bool TrySpawnBoss()
        {
            if (Boss || bosses.TotalWeight == 0) return false;
            // Keep one choice through placement retries, including the fallback ring.
            bossSpec ??= bosses.Draw();
            if (!NavigationReady(bossSpec)) return false;
            if (TryPlace(bossSpec, true)) { bossFailures = bossRing = 0; return true; }
            if (++bossFailures < 12) return false;
            bossFailures = 0;
            // Alternate the original centre ring with wider player-relative rings.
            // Preserve the chosen boss and the minimum distance on all retries.
            int ring = bossRing++ % 4;
            var player = Planar(session.transform.position);
            for (int i = 0; i < 16; i++)
            {
                float a = (i + bossRing * .381966f) * .392699f;
                var p = (ring == 0 ? area.Centre : player) + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) *
                    (ring == 0 ? area.Radius * .5f : 20f + ring * 7f);
                if (!area.Contains(p, 1.5f)) continue;
                var ray = new Ray(new Vector3(p.x, session.ground.bounds.max.y + 2, p.y), Vector3.down);
                if ((p - player).sqrMagnitude < 400f || !session.ground.Raycast(ray, out var hit, 120) ||
                    !Connected(bossSpec, hit.point) || SpawnBlocked(bossSpec, hit.point, BossFacing(hit.point))) continue;
                bossRing = 0;
                var actor = SpawnAt(bossSpec, true, hit.point);
                actor.EnterArena();
                nightEnemies.Add(actor);
                if (palette) palette.SetNight(true);
                return true;
            }
            if (bossRing % 16 == 1) Debug.LogWarning($"首领 {bossSpec.model.name} 暂无可达落点，继续尝试，玩家位置 {player}");
            return false;
        }
        public bool TrySpawnRandomElite()
        {
            if (Boss || elitePool.TotalWeight == 0 || !session.Director.Timeline.EliteReady ||
                living.Count - RegularAlive >= session.Director.Timeline.EliteLimit) return false;
            float angle = Direction();
            if (!PlaceMember(elitePool.Draw(), angle, 22, 28, out var leader)) return false;
            if (palette) { nightEnemies.Add(leader); palette.SetNight(true); }
            pack.heading = Heading(leader.transform.position);
            pack.guard = true;
            session.Director.Timeline.ElitePlaced();
            return true;
        }
        public bool TrySpawnRandomNormal() => normalPool.TotalWeight > 0 && TryPlace(normalPool.Draw(), false);

        float NearRadius => Mathf.Max(SpawnRules.MinimumSpawnRadius, session.waves.nearRadius);
        float FarRadius => Mathf.Max(NearRadius, session.waves.farRadius);
        static Vector2 Planar(Vector3 p) => new Vector2(p.x, p.z);

        internal void TickRelocation(float dt)
        {
            relocationElapsed += dt;
            relocationDelay -= dt;
            if (dt <= 0f || relocationDelay > 0f) return;
            relocationDelay = RelocationInterval;

            var player = session.transform.position;
            var centre = Planar(player);
            var movement = centre - (lastPlayerPosition ?? centre);
            lastPlayerPosition = centre;
            travelDirection = movement.sqrMagnitude > .0001f ? movement.normalized : Vector2.zero;
            var forward = travelDirection == Vector2.zero ? Planar(session.transform.forward).normalized : travelDirection;

            // Try one enemy per tick. Advance even on failure so a blocked large body can't stall the wave.
            const float limit = 45f;
            foreach (var actor in living.Keys)
                if (actor && actor.CanRelocate && (Planar(actor.transform.position) - centre).sqrMagnitude > limit * limit &&
                    !Visible(actor.Aim)) actor.HiddenSeconds += relocationElapsed;
                else if (actor) actor.HiddenSeconds = 0;
            relocationElapsed = 0;
            int index = 0;
            foreach (var pair in living)
            {
                if (index++ < relocationCursor) continue;
                var actor = pair.Key;
                if (!actor || (Planar(actor.transform.position) - centre).sqrMagnitude <= limit * limit ||
                    actor.HiddenSeconds < 3f || !actor.CanRelocate) continue;

                relocationCursor = index;
                float heading = Mathf.Atan2(forward.y, forward.x);
                for (int attempt = 0; attempt < 10; attempt++)
                {
                    float angle = heading + Random.Range(-ForwardHalfAngle, ForwardHalfAngle) * Mathf.Deg2Rad;
                    if (!TrySpawnGround(player, angle, forward, out var point)) continue;
                    var rotation = Quaternion.LookRotation(new Vector3(player.x - point.x, 0f, player.z - point.z));
                    if (Visible(point + Vector3.up) || !Connected(pair.Value, point) || SpawnBlocked(pair.Value, point, rotation)) continue;
                    actor.HiddenSeconds = 0;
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

        // Measure once before checking any candidate. Keep the prepared model in
        // the usual pool, without registering a live actor or consuming spawn RNG.
        bool NavigationReady(EnemySpec spec)
        {
            if (spec.restBounds.size == Vector3.zero)
            {
                var obj = new GameObject(spec.model.name);
                obj.SetActive(false);
                var actor = obj.AddComponent<BattleEnemy>();
                actor.Prepare(session, spec);
                if (!idleModels.TryGetValue(spec, out var pool)) idleModels.Add(spec, pool = new Stack<BattleEnemy>());
                pool.Push(actor);
                idleCount++;
            }
            var flow = session.EnemyFlow;
            return flow == null || flow.For(spec).Ready;
        }

        bool Connected(EnemySpec spec, Vector3 point) =>
            session.EnemyFlow == null || session.EnemyFlow.For(spec).Reachable(point);

        Quaternion BossFacing(Vector3 point) =>
            Quaternion.LookRotation(Vector3.ProjectOnPlane(session.transform.position - point, Vector3.up));

        bool TryPlace(EnemySpec spec, bool asBoss)
        {
            if (spec == null || !NavigationReady(spec)) return false;
            var player = session.transform.position;
            for (int attempt = 0; attempt < 10; attempt++)
            {
                float angle = Random.value * 2f * Mathf.PI;
                // Prefer the visible part of the spawn annulus without taking the camera from the player.
                if (asBoss && attempt < 7 && session.eyes)
                {
                    var view = session.eyes.transform.forward;
                    angle = Mathf.Atan2(view.z, view.x) + (angle - Mathf.PI) * .12f;
                }
                if (!TrySpawnGround(player, angle, Vector2.zero, out var point)) continue;

                if (asBoss && attempt < 7 && session.eyes && Physics.Linecast(session.eyes.transform.position,
                    point + Vector3.up, BattleSession.MapMask, QueryTriggerInteraction.Ignore)) continue;
                if (!Connected(spec, point) || SpawnBlocked(spec, point, asBoss ? BossFacing(point) : Quaternion.identity)) continue;
                var actor = SpawnAt(spec, asBoss, point);
                if (asBoss) actor.EnterArena();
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
            actor.BossAdd = !spec.elite && !asBoss && session.Director.BossPhase;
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
            session.Hud.RemoveMarker(actor.transform);
            if (!actor.IsBoss && !spec.elite) RegularAlive--;
            if (nightEnemies.Remove(actor) && palette && (actor.IsBoss || nightEnemies.Count == 0))
                palette.SetNight(false, duringVictory: actor.IsBoss);
            return true;
        }

        internal BattleEnemy.Snapshot[] Capture()
        {
            var enemies = new BattleEnemy.Snapshot[living.Count];
            int i = 0;
            foreach (var pair in living)
                enemies[i++] = pair.Key.Capture(Array.IndexOf(session.roster, pair.Value));
            return enemies;
        }

        internal static EnemySpec ResolveSavedSpec(EnemySpec[] roster, in BattleEnemy.Snapshot state)
        {
            // Pre-HornGuard saves flagged a regular rock as the boss.
            if (state.boss && ((uint)state.rosterIndex >= (uint)roster.Length || !roster[state.rosterIndex].boss))
                return Array.Find(roster, s => s.boss);
            return roster[state.rosterIndex];
        }

        internal void Restore(BattleEnemy.Snapshot[] saved)
        {
            foreach (var state in saved)
            {
                var spec = ResolveSavedSpec(session.roster, state);
                if (state.boss) bossSpec = spec;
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
