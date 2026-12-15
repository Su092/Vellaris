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

        readonly BattleSession session;
        readonly LandscapePlayArea area;
        readonly LandscapeDayNight palette;
        readonly List<EnemySpec> normalPool = new List<EnemySpec>();
        readonly List<EnemySpec> elitePool = new List<EnemySpec>();
        readonly Dictionary<EnemySpec, Stack<BattleEnemy>> idleModels = new Dictionary<EnemySpec, Stack<BattleEnemy>>();
        readonly HashSet<BattleEnemy> nightEnemies = new HashSet<BattleEnemy>();
        readonly Collider[] spawnContacts = new Collider[16];
        readonly Dictionary<BattleEnemy, EnemySpec> living = new();
        int bossFailures;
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
            var catalog = session.Catalog;
            foreach (var spec in roster)
            {
                if (!idleModels.ContainsKey(spec))
                    idleModels.Add(spec, new Stack<BattleEnemy>());
                if (spec.boss) bossSpec = spec;
                var pool = spec.elite ? elitePool : normalPool;
                string modelName = spec.model ? spec.model.name : null;
                ref readonly var row = ref catalog.GetEnemyStats(modelName, (EnemyArchetypeRole)spec.role, spec.elite, false);
                int weight = Math.Max(1, row.DrawWeight);
                for (int w = 0; w < weight; w++)
                    pool.Add(spec);
            }
        }

        public bool TrySpawnBoss()
        {
            if (Boss || bossSpec == null) return false;
            if (TrySpawn(bossSpec, true)) { bossFailures = 0; return true; }
            if (++bossFailures < 12) return false;
            bossFailures = 0;
            for (int i = 0; i < 16; i++)
            {
                var p = area.Centre + new Vector2(Mathf.Cos(i * .392699f), Mathf.Sin(i * .392699f)) * area.Radius * .5f;
                var ray = new Ray(new Vector3(p.x, session.ground.bounds.max.y + 2, p.y), Vector3.down);
                if ((p - new Vector2(session.transform.position.x, session.transform.position.z)).magnitude < 20 ||
                    !session.ground.Raycast(ray, out var hit, 120) || SpawnBlocked(bossSpec, true, hit.point)) continue;
                var actor = SpawnAt(bossSpec, true, hit.point);
                nightEnemies.Add(actor);
                if (palette) palette.SetNight(true);
                return true;
            }
            Debug.LogWarning("首领备用落点被占用，继续尝试");
            return false;
        }
        public bool TrySpawnRandomElite() => elitePool.Count > 0 && TrySpawn(Pick(elitePool), false);
        public bool TrySpawnRandomNormal() => normalPool.Count > 0 && TrySpawn(Pick(normalPool), false);

        static EnemySpec Pick(List<EnemySpec> pool) => pool[Random.Range(0, pool.Count)];

        public bool TrySpawn(EnemySpec spec, bool asBoss = false)
        {
            if (spec == null) return false;
            float near = Mathf.Max(SpawnRules.MinimumSpawnRadius, session.waves.nearRadius);
            float far = Mathf.Max(near, session.waves.farRadius);
            Vector2 centre = new Vector2(session.transform.position.x, session.transform.position.z);

            for (int attempt = 0; attempt < 10; attempt++)
            {
                float angle = Random.value * 2f * Mathf.PI;
                float r = Random.Range(near, far);
                Vector2 p = area.ClampPosition(centre + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * r, 1.5f);
                if ((p - centre).sqrMagnitude < near * near) continue;
                if (!session.ground.Raycast(new Ray(new Vector3(p.x, session.transform.position.y + 40f, p.y), Vector3.down), out var hit, 100f))
                    continue;

                bool measured = spec.restBounds.size != Vector3.zero;
                if (measured && SpawnBlocked(spec, asBoss, hit.point)) continue;
                var actor = SpawnAt(spec, asBoss, hit.point);
                if (!measured && SpawnBlocked(spec, asBoss, hit.point, actor))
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

        bool SpawnBlocked(EnemySpec spec, bool asBoss, Vector3 point, BattleEnemy ignore = null)
        {
            var rest = spec.BodyBounds(asBoss);
            Vector3 centre = point + rest.center + Vector3.up * (spec.hoverHeight - rest.min.y + .015f);
            int mask = BattleSession.MapMask | (1 << BattleSession.EnemyLayer) | (1 << BattleSession.PlayerLayer);
            int count = Physics.OverlapBoxNonAlloc(centre, rest.extents * BattleEnemy.BoxScale, spawnContacts,
                Quaternion.identity, mask, QueryTriggerInteraction.Ignore);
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
