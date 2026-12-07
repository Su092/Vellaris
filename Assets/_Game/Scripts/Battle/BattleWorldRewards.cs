using System;
using System.Collections.Generic;
using UnityEngine;
using S.Battle.UI;
using S.World;
using Random = UnityEngine.Random;

namespace S.Battle
{
    [Serializable]
    internal sealed class BattleWorldRewards
    {
        [SerializeField] Animator stationPrefab, chestPrefab, shopPrefab;
        [SerializeField, Min(1)] float shopInterval = 150f;
        float shopElapsed;
        enum Site { Station, Chest, Shop }
        readonly List<Animator> shops = new List<Animator>();
        readonly Dictionary<Animator, S.Core.RunState.ShopStock> stocks = new Dictionary<Animator, S.Core.RunState.ShopStock>();
        [SerializeField] Material stationGuideMaterial;
        [SerializeField, Min(1)] int chestExperience = 120;
        [SerializeField, Tooltip("Optional base pool for chest rolls before the one-tier rarity increase.")]
        S.Core.Part[] eliteChestPool = Array.Empty<S.Core.Part>();

        readonly List<Animator> stations = new List<Animator>(), chests = new List<Animator>();
        static readonly int Open = Animator.StringToHash("Open");
        static readonly int SpecialIdle = Animator.StringToHash("SpecialIdle");
        BattleSession game;
        LandscapePlayArea area;
        Animator nearby, opening;
        Site nearbyKind;
        bool firstStationPending;
        float elapsed, nextCheck;

        internal string Prompt => !nearby ? null : nearbyKind == Site.Chest ? "F  打开宝箱" : nearbyKind == Site.Shop ? "F  商店" : "F  装配配件";

        internal void Bind(BattleSession owner, LandscapePlayArea arena)
        {
            game = owner;
            area = arena;
            elapsed = 0f;
            firstStationPending = true;
            nextCheck = Random.Range(20f, 25f);
        }

        internal static float SpawnChance(float seconds)
        {
            // Checks are at most 9.6 seconds apart, so a guaranteed roll occurs by 96 seconds.
            return seconds >= 86.4f ? 1f : 1f - Mathf.Exp(-Mathf.Pow(seconds / 67.2f, 5f));
        }

        internal void Tick(float dt, bool interact)
        {
            if (stationPrefab) AdvanceStations(dt);
            shopElapsed += dt;
            if (shopPrefab && shopElapsed >= shopInterval)
                shopElapsed -= TryPlaceSite(true) ? shopInterval : 1f;
            if (opening)
            {
                var state = opening.GetCurrentAnimatorStateInfo(0);
                if (state.IsName("Open") && state.normalizedTime >= 1f)
                {
                    UnityEngine.Object.Destroy(opening.gameObject);
                    opening = null;
                    game.OpenChestReward(chestExperience, eliteChestPool);
                }
                return;
            }

            nearby = null;
            float nearest = 2.5f * 2.5f;
            FindNearby(stations, Site.Station, ref nearest);
            FindNearby(chests, Site.Chest, ref nearest);
            FindNearby(shops, Site.Shop, ref nearest);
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
            foreach (var item in items)
            {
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
            while (elapsed >= nextCheck)
            {
                float due = nextCheck;
                if ((firstStationPending || Random.value <= SpawnChance(due)) && TryPlaceSite(false))
                {
                    firstStationPending = false;
                    elapsed -= due;
                    nextCheck = 0f;
                }
                nextCheck += Random.Range(6.4f, 9.6f);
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
            // Dense cover near the player must not postpone a successful roll.
            float radius = area.Radius - 2f;
            for (float x = -radius; x <= radius; x += 4f)
                for (float z = -radius; z <= radius; z += 4f)
                {
                    var offset = new Vector2(x, z);
                    if (offset.sqrMagnitude < radius * radius && PlaceAt(area.Centre + offset, shop)) return true;
                }
            return false;
        }

        bool PlaceAt(Vector2 p, bool shop)
        {
            Bounds bounds = game.ground.bounds;
            var ray = new Ray(new Vector3(p.x, bounds.max.y + 1f, p.y), Vector3.down);
            if (!game.ground.Raycast(ray, out var hit, bounds.size.y + 2f) || hit.normal.y < .8f) return false;
            var obstacles = Physics.OverlapSphere(hit.point + Vector3.up, 1.15f,
                BattleSession.MapMask | (1 << BattleSession.PlayerLayer), QueryTriggerInteraction.Ignore);
            foreach (var obstacle in obstacles)
                if (obstacle != game.ground) return false;
            foreach (var station in stations)
                if ((hit.point - station.transform.position).sqrMagnitude < 9f) return false;
            foreach (var chest in chests)
                if ((hit.point - chest.transform.position).sqrMagnitude < 9f) return false;
            foreach (var store in shops)
                if ((hit.point - store.transform.position).sqrMagnitude < 9f) return false;
            if (shop)
            {
                var item = Place(shopPrefab, hit.point);
                shops.Add(item);
                stocks.Add(item, new S.Core.RunState.ShopStock(game.Run));
                game.Hud.AddMarker(item.transform, BattleHudView.Marker.Shop);
            }
            else RegisterStation(Place(stationPrefab, hit.point));
            return true;
        }

        internal void RemoveShop(S.Core.RunState.ShopStock stock)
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
            if (stationGuideMaterial)
            {
                var guide = new GameObject("Station guide");
                guide.transform.SetParent(item.transform, false);
                guide.AddComponent<StationGuide>().Bind(game, stationGuideMaterial);
            }
        }

        Animator Place(Animator prefab, Vector3 ground)
        {
            var yaw = Quaternion.AngleAxis(Random.Range(0f, 360f), Vector3.up);
            return UnityEngine.Object.Instantiate(prefab, ground, yaw * prefab.transform.rotation);
        }

        internal void ReleaseStationWave() => StationShockwave.Emit(game, stationGuideMaterial);

        internal void RegisterChest(Animator item)
        {
            chests.Add(item);
            game.Hud.AddMarker(item.transform, BattleHudView.Marker.Chest);
        }

        internal void DropChest(Vector3 ground)
        {
            if (chestPrefab) RegisterChest(Place(chestPrefab, ground));
        }
    }
}
