using System;
using System.Collections.Generic;
using S.Battle.UI;
using S.Core;
using S.Core.Balance;
using S.Core.Spawning;
using S.Infrastructure.PhysicsQuery;
using S.World;
using UnityEngine;
using Random = UnityEngine.Random;

namespace S.Battle
{
    [Serializable]
    internal sealed class BattleWorldRewards
    {
        [SerializeField] GameObject portalPrefab;
        [SerializeField] Animator stationPrefab, chestPrefab, shopPrefab;
        [SerializeField, Min(1)] float shopInterval = 150f;
        float shopElapsed;
        enum Site { Station, Chest, Shop }
        readonly List<Animator> shops = new List<Animator>();
        readonly Dictionary<Animator, RunState.ShopStock> stocks = new Dictionary<Animator, RunState.ShopStock>();
        [SerializeField] Material stationGuideMaterial;
        internal Material GuideMaterial => stationGuideMaterial;
        [SerializeField, Min(1)] int chestExperience = 120;
        [SerializeField, Tooltip("Optional base pool for chest rolls before the one-tier rarity increase.")]
        Part[] eliteChestPool = Array.Empty<Part>();

        readonly List<Animator> stations = new List<Animator>(), chests = new List<Animator>();
        static readonly int Open = Animator.StringToHash("Open");
        static readonly int SpecialIdle = Animator.StringToHash("SpecialIdle");
        BattleSession game;
        LandscapePlayArea area;
        Animator nearby, opening;
        Site nearbyKind;
        bool firstStationPending;
        float elapsed, nextCheck;

        internal Transform Exit { get; private set; }
        internal bool Opening => opening;
        internal int UnopenedChests => chests.Count + unplacedChests;
        int unplacedChests;
        bool nearExit;
        Vector3 entry;

        (GameLanguage language, KeyCode key, Site site, int stage, bool retry) lastPrompt;
        string prompt;

        internal string Prompt
        {
            get
            {
                bool portal = nearExit && game.CanExit;
                if (!portal && !nearby) return null;
                var key = GameSettings.Key(GameAction.Interact);
                var state = (Loc.Current, key, nearbyKind, portal ? game.Stage : 0, game.ExitError != null);
                if (state == lastPrompt && prompt != null) return prompt;
                lastPrompt = state;
                string action = portal
                    ? game.ExitError != null ? Loc.T("battle.retry")
                    : game.Stage + 1 == MapRoute.Length ? Loc.T("battle.goFinal") : Loc.Format("battle.goStage", game.Stage + 1)
                    : Loc.T(nearbyKind == Site.Chest ? "battle.chest" : nearbyKind == Site.Shop ? "battle.shop" : "battle.station");
                return prompt = GameSettings.Caption(key) + "  " + action;
            }
        }

        [Serializable]
        internal struct Snapshot
        {
            public float shopElapsed, elapsed, nextCheck;
            public int unplaced;
            public bool first, exit;
            public Vector3 portal;
            public Vector3[] stations, chests, shops;
            public RunState.ShopStock.Snapshot[] stock;
            public int activeShop;
        }

        internal Snapshot Capture()
        {
            // An opening chest has not awarded anything yet. Put it back if interrupted.
            var boxes = chests.ConvertAll(x => x.transform.position);
            if (opening) boxes.Add(opening.transform.position);
            return new Snapshot
            {
                shopElapsed = shopElapsed, elapsed = elapsed, nextCheck = nextCheck,
                unplaced = unplacedChests, first = firstStationPending,
                exit = Exit, portal = Exit ? Exit.position : default,
                stations = stations.ConvertAll(x => x.transform.position).ToArray(),
                chests = boxes.ToArray(),
                shops = shops.ConvertAll(x => x.transform.position).ToArray(),
                stock = shops.ConvertAll(x => stocks[x].Capture()).ToArray(),
                activeShop = shops.FindIndex(x => stocks[x] == game.ActiveShop)
            };
        }

        internal RunState.ShopStock Restore(Snapshot state)
        {
            shopElapsed = state.shopElapsed;
            elapsed = state.elapsed;
            nextCheck = state.nextCheck;
            unplacedChests = state.unplaced;
            firstStationPending = state.first;
            if (state.exit) PlacePortal(state.portal);
            foreach (var position in state.stations) RegisterStation(Place(stationPrefab, position));
            foreach (var position in state.chests) DropChest(position);
            for (int i = 0; i < state.shops.Length; i++)
                PlaceShop(state.shops[i], new RunState.ShopStock(game.Run, state.stock[i]));
            return state.activeShop < 0 ? null : stocks[shops[state.activeShop]];
        }

        internal void Bind(BattleSession owner, LandscapePlayArea arena, int carriedChests)
        {
            game = owner;
            entry = owner.transform.position;
            area = arena;
            shopElapsed = 0f;
            elapsed = 0f;
            firstStationPending = true;
            ref readonly var ec = ref GameDataCatalog.Current.Economy;
            if (!owner.IsPractice)
            {
                shopInterval = ec.ShopSpawnInterval;
                chestExperience = ec.ChestOpenXp;
                unplacedChests = carriedChests;
                PlaceCarriedChests();
            }
            nextCheck = Random.Range(ec.FirstStationMin, ec.FirstStationMax);
        }

        // Retry after a chest is opened if the spawn clearing was completely full.
        void PlaceCarriedChests()
        {
            if (unplacedChests == 0 || !chestPrefab) return;
            var origin = new Vector2(entry.x, entry.z);
            const float spacing = 3.6f;
            float reach = area.Radius + Vector2.Distance(origin, area.Centre);
            for (int ring = 1; ring * spacing <= reach && unplacedChests > 0; ring++)
            {
                int slots = 6 * ring;
                for (int i = 0; i < slots && unplacedChests > 0; i++)
                {
                    float angle = i * 2f * Mathf.PI / slots;
                    var offset = new Vector2(Mathf.Sin(angle), Mathf.Cos(angle)) * (spacing * ring);
                    if (!TryGround(origin + offset, out var point)) continue;
                    DropChest(point);
                    unplacedChests--;
                }
            }
        }

        internal static float SpawnChance(float seconds)
        {
            ref readonly var ec = ref GameDataCatalog.Current.Economy;
            return seconds >= ec.StationGuaranteeAt
                ? 1f
                : 1f - Mathf.Exp(-Mathf.Pow(seconds / ec.StationWeibullScale, ec.StationWeibullPower));
        }

        internal void Tick(float dt, bool interact)
        {
            if (!game.Safe)
            {
                if (stationPrefab) AdvanceStations(dt);
                shopElapsed += dt;
                if (shopPrefab && shopElapsed >= shopInterval)
                    shopElapsed -= TryPlaceSite(true) ? shopInterval : 1f;
            }
            nearExit = false;
            if (opening)
            {
                var state = opening.GetCurrentAnimatorStateInfo(0);
                if (state.IsName("Open") && state.normalizedTime >= 1f)
                {
                    UnityEngine.Object.Destroy(opening.gameObject);
                    opening = null;
                    PlaceCarriedChests();
                    game.OpenChestReward(chestExperience, eliteChestPool);
                }
                return;
            }

            nearby = null;
            float nearest = 2.5f * 2.5f;
            FindNearby(stations, Site.Station, ref nearest);
            FindNearby(chests, Site.Chest, ref nearest);
            FindNearby(shops, Site.Shop, ref nearest);
            if (Exit && game.CanExit && (Exit.position - game.transform.position).sqrMagnitude < nearest &&
                (!Physics.Linecast(game.PlayerAimPosition, Exit.position + Vector3.up, out var hit,
                     BattleSession.MapMask, QueryTriggerInteraction.Ignore) || hit.transform == Exit))
            {
                nearExit = true;
                nearby = null;
                if (interact) game.Travel();
                return;
            }
            if (!interact || !nearby) return;

            var item = nearby;
            nearby = null;
            if (nearbyKind == Site.Shop)
            {
                game.OpenShop(stocks[item]);
                return;
            }
            game.Hud.RemoveMarker(item.transform);
            if (nearbyKind == Site.Chest)
            {
                chests.Remove(item);
                var guide = item.GetComponentInChildren<StationGuide>();
                if (guide) guide.gameObject.SetActive(false);
                opening = item;
                opening.SetTrigger(Open);
            }
            else
            {
                stations.Remove(item);
                UnityEngine.Object.Destroy(item.gameObject);
                game.OpenStationLoadout();
            }
        }

        void FindNearby(List<Animator> items, Site kind, ref float nearest)
        {
            for (int i = 0; i < items.Count; i++)
            {
                var item = items[i];
                Vector3 at = item.transform.position;
                float distance = (at - game.transform.position).sqrMagnitude;
                if (kind != Site.Chest) item.SetBool(SpecialIdle, distance <= 25f);
                if (distance > nearest || Physics.Linecast(game.PlayerAimPosition, at + Vector3.up * .6f,
                    BattleSession.MapMask, QueryTriggerInteraction.Ignore)) continue;
                nearby = item;
                nearbyKind = kind;
                nearest = distance;
            }
        }

        void AdvanceStations(float dt)
        {
            elapsed += dt;
            ref readonly var ec = ref GameDataCatalog.Current.Economy;
            while (elapsed >= nextCheck)
            {
                float due = nextCheck;
                if ((firstStationPending || Random.value <= SpawnChance(due)) && TryPlaceSite(false))
                {
                    firstStationPending = false;
                    elapsed -= due;
                    nextCheck = 0f;
                }
                nextCheck += Random.Range(ec.StationCheckMin, ec.StationCheckMax);
            }
        }

        bool TryPlaceSite(bool shop)
        {
            Vector3 player = game.transform.position;
            Vector2 center = new Vector2(player.x, player.z);
            for (int i = 0; i < 32; i++)
            {
                Vector2 direction = Random.insideUnitCircle.normalized;
                Vector2 p = area.ClampPosition(center + direction * Random.Range(12f, 28f), 2f);
                if ((p - center).sqrMagnitude >= 36f && PlaceAt(p, shop)) return true;
            }
            float radius = area.Radius - 2f;
            for (float x = -radius; x <= radius; x += 4f)
                for (float z = -radius; z <= radius; z += 4f)
                {
                    var offset = new Vector2(x, z);
                    if (offset.sqrMagnitude < radius * radius && PlaceAt(area.Centre + offset, shop)) return true;
                }
            return false;
        }

        internal void OpenExit()
        {
            if (Exit) return;
            var origin = new Vector2(entry.x, entry.z);
            // The common spawn clearing is reachable on foot. Try the radial anchors before falling back to spawn.
            Vector3 location = game.GroundBelow(entry);
            for (int i = 0; i < 32; i++)
            {
                float angle = i * 2.39996f;
                var p = origin + new Vector2(Mathf.Sin(angle), Mathf.Cos(angle)) * (5 + i % 8);
                if (TryGround(p, out var spot)) { location = spot; break; }
            }
            PlacePortal(location + Vector3.up * .024f);
            if (!stationPrefab) return;
            for (int i = 0; i < 16; i++)
            {
                var p = new Vector2(location.x, location.z) + new Vector2(Mathf.Cos(i * .393f), Mathf.Sin(i * .393f)) * 4f;
                if (PlaceAt(p, false)) return;
            }
            TryPlaceSite(false);
        }

        void PlacePortal(Vector3 position)
        {
            Exit = UnityEngine.Object.Instantiate(portalPrefab, position, Quaternion.identity).transform;
            Exit.name = "Map exit";
            game.Hud.AddMarker(Exit, BattleHudView.Marker.Exit);
            StationGuide.Attach(game, Exit, StationGuide.Kind.Exit);
        }

        bool TryGround(Vector2 p, out Vector3 point)
        {
            point = default;
            if ((p - area.Centre).magnitude > area.Radius - 2f) return false;
            Bounds bounds = game.ground.bounds;
            var ray = new Ray(new Vector3(p.x, bounds.max.y + 1f, p.y), Vector3.down);
            if (!game.ground.Raycast(ray, out var hit, bounds.size.y + 2f) || hit.normal.y < .8f) return false;

            using (var scope = PhysicsQueryService.OverlapSphere(hit.point + Vector3.up, 1.15f,
                BattleSession.MapMask | (1 << BattleSession.PlayerLayer)))
            {
                for (int i = 0; i < scope.Count; i++)
                    if (scope.Buffer[i] != game.ground) return false;
            }

            for (int i = 0; i < stations.Count; i++)
                if ((hit.point - stations[i].transform.position).sqrMagnitude < 9f) return false;
            for (int i = 0; i < chests.Count; i++)
                if ((hit.point - chests[i].transform.position).sqrMagnitude < 9f) return false;
            for (int i = 0; i < shops.Count; i++)
                if ((hit.point - shops[i].transform.position).sqrMagnitude < 9f) return false;

            if (Exit && (Exit.position - hit.point).sqrMagnitude < 9f) return false;
            point = hit.point;
            return true;
        }

        bool PlaceAt(Vector2 p, bool shop)
        {
            if (!TryGround(p, out var point)) return false;
            if (shop) PlaceShop(point, new RunState.ShopStock(game.Run));
            else RegisterStation(Place(stationPrefab, point));
            return true;
        }

        void PlaceShop(Vector3 point, RunState.ShopStock stock)
        {
            var item = Place(shopPrefab, point);
            shops.Add(item);
            stocks.Add(item, stock);
            game.Hud.AddMarker(item.transform, BattleHudView.Marker.Shop);
        }

        internal void RemoveShop(RunState.ShopStock stock)
        {
            var index = shops.FindIndex(item => stocks[item] == stock);
            if (index < 0) return;
            var shop = shops[index];
            shops.RemoveAt(index);
            stocks.Remove(shop);
            game.Hud.RemoveMarker(shop.transform);
            UnityEngine.Object.Destroy(shop.gameObject);
        }

        internal void RegisterStation(Animator item)
        {
            game.Hud.AddMarker(item.transform, BattleHudView.Marker.Upgrade);
            stations.Add(item);
            StationGuide.Attach(game, item.transform, StationGuide.Kind.Station);
        }

        static Animator Place(Animator prefab, Vector3 ground)
        {
            var yaw = Quaternion.AngleAxis(Random.Range(0f, 360f), Vector3.up);
            return UnityEngine.Object.Instantiate(prefab, ground, yaw * prefab.transform.rotation);
        }

        internal void ReleaseStationWave() => StationShockwave.Emit(game, stationGuideMaterial);

        internal void RegisterChest(Animator item)
        {
            chests.Add(item);
            StationGuide.Attach(game, item.transform, StationGuide.Kind.Chest);
            game.Hud.AddMarker(item.transform, BattleHudView.Marker.Chest);
        }

        internal void DropChest(Vector3 ground)
        {
            if (chestPrefab) RegisterChest(Place(chestPrefab, ground));
        }
    }
}
