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
        int[] stationNodes, shopNodes;
        int stationCursor, shopCursor;
        float retryStation, retryShop;
        enum Site { None, Station, Chest, Shop, Portal }
        readonly List<Animator> shops = new List<Animator>();
        readonly Dictionary<Animator, RunState.ShopStock> stocks = new Dictionary<Animator, RunState.ShopStock>();
        [SerializeField] Material stationGuideMaterial;
        internal Material GuideMaterial => stationGuideMaterial;
        int chestExperience;
        [SerializeField, Tooltip("Optional base pool for chest rolls before the one-tier rarity increase.")]
        Part[] eliteChestPool = Array.Empty<Part>();

        readonly List<Animator> stations = new List<Animator>(), chests = new List<Animator>();
        static readonly int Open = Animator.StringToHash("Open");
        static readonly int SpecialIdle = Animator.StringToHash("SpecialIdle");
        BattleSession game;
        LandscapePlayArea area;
        Animator nearby, opening;
        Site nearbyKind;


        internal Transform Exit { get; private set; }
        internal Transform Alternate { get; private set; }
        internal string AlternateMap { get; private set; }
        internal bool Opening => opening;
        bool SuppliesEnabled => !game.IsPractice && !game.IsChallenge;
        internal int UnopenedChests => chests.Count + unplacedChests;
        int unplacedChests;
        Vector3 entry;
        Vector3? bossDeath;

        (GameLanguage language, KeyCode key, Site site) lastPrompt;
        string prompt;

        internal string Prompt
        {
            get
            {
                if (nearbyKind == Site.Portal ? !game.CanExit : !nearby) return null;
                var key = GameSettings.Key(GameAction.Interact);
                var state = (Loc.Current, key, nearbyKind);
                if (state == lastPrompt && prompt != null) return prompt;
                lastPrompt = state;
                string action = Loc.T(nearbyKind switch
                {
                    Site.Portal => "battle.enterPortal",
                    Site.Chest => "battle.chest",
                    Site.Shop => "battle.shop",
                    _ => "battle.station"
                });
                return prompt = GameSettings.Caption(key) + "  " + action;
            }
        }

        [Serializable]
        internal struct Snapshot
        {
            public int[] stationNodes, shopNodes;
            public int stationCursor, shopCursor;
            public float retryStation, retryShop;
            public int unplaced;
            public bool exit, hasBossDeath;
            public Vector3 bossDeath;
            public Vector3 portal, alternatePortal;
            public string alternateMap;
            public float portalYaw;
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
                stationNodes = stationNodes, shopNodes = shopNodes,
                stationCursor = stationCursor, shopCursor = shopCursor,
                retryStation = retryStation, retryShop = retryShop, unplaced = unplacedChests,
                hasBossDeath = bossDeath.HasValue, bossDeath = bossDeath.GetValueOrDefault(),
                exit = Exit, portal = Exit ? Exit.position : default,
                portalYaw = Exit ? Exit.eulerAngles.y : 0f,
                alternateMap = AlternateMap, alternatePortal = Alternate ? Alternate.position : default,
                stations = stations.ConvertAll(x => x.transform.position).ToArray(),
                chests = boxes.ToArray(),
                shops = shops.ConvertAll(x => x.transform.position).ToArray(),
                stock = shops.ConvertAll(x => stocks[x].Capture()).ToArray(),
                activeShop = shops.FindIndex(x => stocks[x] == game.ActiveShop)
            };
        }

        internal RunState.ShopStock Restore(Snapshot state)
        {
            bossDeath = state.hasBossDeath ? state.bossDeath : (Vector3?)null;
            if (state.exit)
            {
                string other = !game.FinalStage && game.CanOfferAlternate(state.alternateMap) ? state.alternateMap : null;
                PlacePortals(state.portal, state.portalYaw, other, state.alternatePortal);
            }
            if (!SuppliesEnabled) return null;
            unplacedChests = state.unplaced;
            if (state.stationNodes is { Length: > 0 } && state.shopNodes is { Length: > 0 })
            {
                stationNodes = state.stationNodes;
                shopNodes = state.shopNodes;
                stationCursor = state.stationCursor;
                shopCursor = state.shopCursor;
                retryStation = state.retryStation;
                retryShop = state.retryShop;
            }
            else
            {
                // Legacy sites may already have been used. Skip all past thresholds.
                stationCursor = Math.Max(state.stations.Length, Array.FindAll(stationNodes, Due).Length);
                shopCursor = Math.Max(state.shops.Length, Array.FindAll(shopNodes, Due).Length);
            }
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
            ref readonly var ec = ref GameDataCatalog.Current.Economy;
            if (SuppliesEnabled)
            {
                var stage = owner.Director.Timeline.Stage;
                shopNodes = Array.ConvertAll(stage.Shops, x => x + Random.Range(-3, 4));
                stationNodes = Array.ConvertAll(stage.Stations, x =>
                {
                    int node = x + Random.Range(-3, 4);
                    foreach (int shop in shopNodes)
                        if (Math.Abs(shop - node) < 3) node = x < shop ? shop - 3 : shop + 3;
                    return Mathf.Clamp(node, x - 3, x + 3);
                });
                chestExperience = ec.ChestOpenXp;
                unplacedChests = carriedChests;
                PlaceCarriedChests();
            }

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

        bool Due(int percent) => game.Director.Progress * 100 >= percent;

        void AdvanceSite(bool shop, int[] nodes, ref int cursor, ref float retry, float dt)
        {
            if (cursor >= nodes.Length || !Due(nodes[cursor])) return;
            retry -= dt;
            if (retry > 0) return;
            if (TryPlaceSite(shop)) cursor++;
            retry = 1f;
        }

        internal void Tick(float dt, bool interact)
        {
            if (SuppliesEnabled && !game.Safe && !game.Director.BossPhase)
            {
                if (stationPrefab) AdvanceSite(false, stationNodes, ref stationCursor, ref retryStation, dt);
                if (shopPrefab) AdvanceSite(true, shopNodes, ref shopCursor, ref retryShop, dt);
            }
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
            nearbyKind = Site.None;
            float nearest = 2.5f * 2.5f;
            FindNearby(stations, Site.Station, ref nearest);
            FindNearby(chests, Site.Chest, ref nearest);
            FindNearby(shops, Site.Shop, ref nearest);
            if (Exit && game.CanExit)
            {
                bool primary = InReach(Exit, ref nearest);
                bool alternate = InReach(Alternate, ref nearest);
                if (primary || alternate)
                {
                    nearby = null;
                    nearbyKind = Site.Portal;
                    if (interact) game.Travel(alternate);
                    return;
                }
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

        bool InReach(Transform portal, ref float nearest)
        {
            if (!portal) return false;
            float distance = (portal.position - game.transform.position).sqrMagnitude;
            if (distance >= nearest || (Physics.Linecast(game.PlayerAimPosition, portal.position + Vector3.up,
                out var hit, BattleSession.MapMask, QueryTriggerInteraction.Ignore) && hit.transform != portal))
                return false;
            nearest = distance;
            return true;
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

        internal void MarkBossDeath(Vector3 position) => bossDeath = position;

        internal void OpenExit()
        {
            if (Exit && !bossDeath.HasValue) return;
            RemovePortal(Exit);
            RemovePortal(Alternate);
            Exit = Alternate = null;
            AlternateMap = null;
            // Older saves made during reward selection have no recorded death position.
            Vector3 anchor = bossDeath ?? entry;
            var origin = new Vector2(anchor.x, anchor.z);
            if (!TryGround(origin, out var location))
            {
                // Search outwards only if the portal would overlap the player or an obstacle.
                location = game.GroundBelow(anchor);
                for (int i = 1; i <= 64; i++)
                {
                    float angle = i * 2.39996f;
                    var p = origin + new Vector2(Mathf.Sin(angle), Mathf.Cos(angle)) * (.75f * Mathf.Sqrt(i));
                    if (TryGround(p, out var spot)) { location = spot; break; }
                }
            }
            bossDeath = null;
            var position = location + Vector3.up * .024f;
            var facing = Vector3.ProjectOnPlane(position - game.transform.position, Vector3.up);
            float yaw = Mathf.Atan2(facing.x, facing.z) * Mathf.Rad2Deg;
            string other = game.RollAlternate();
            Vector3 second = default;
            if (other != null && !FindAlternate(position, ref yaw, out second)) other = null;
            PlacePortals(position, yaw, other, second);
        }

        // Prefer side-by-side portals with disjoint 2.5 m interaction radii.
        bool FindAlternate(Vector3 first, ref float yaw, out Vector3 second)
        {
            var center = new Vector2(first.x, first.z);
            float reach = area.Radius + Vector2.Distance(center, area.Centre);
            for (float distance = 5.2f; distance <= reach; distance += 1.5f)
            {
                for (int i = 0; i < 24; i++)
                {
                    // Try right and left first, then turn the pair in 15 degree steps.
                    float angle = yaw + (i / 2) * 15f;
                    float radians = angle * Mathf.Deg2Rad;
                    var side = new Vector2(Mathf.Cos(radians), -Mathf.Sin(radians));
                    var point = center + side * (i % 2 == 0 ? distance : -distance);
                    if (!TryGround(point, out second)) continue;
                    if (Physics.Linecast(first + Vector3.up, second + Vector3.up,
                        BattleSession.MapMask, QueryTriggerInteraction.Ignore))
                    {
                        // In a narrow clearing, allow a second spot visible from the player.
                        if (Physics.Linecast(game.PlayerAimPosition, second + Vector3.up,
                            BattleSession.MapMask, QueryTriggerInteraction.Ignore)) continue;
                    }
                    second += Vector3.up * .024f;
                    yaw = angle;
                    return true;
                }
            }
            second = default;
            return false;
        }

        void RemovePortal(Transform portal)
        {
            if (!portal) return;
            game.Hud.RemoveMarker(portal);
            portal.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(portal.gameObject);
        }

        void PlacePortals(Vector3 first, float yaw, string other, Vector3 second)
        {
            Exit = BattleExit.Create(game, portalPrefab, first, yaw, game.NextMap, false);
            AlternateMap = other;
            if (other != null) Alternate = BattleExit.Create(game, portalPrefab, second, yaw, other, true);
        }

        bool TryGround(Vector2 p, out Vector3 point)
        {
            point = default;
            if (!area.Contains(p, 2f)) return false;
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
            if (Alternate && (Alternate.position - hit.point).sqrMagnitude < 9f) return false;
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
            if (SuppliesEnabled && chestPrefab) RegisterChest(Place(chestPrefab, ground));
        }
    }
}
