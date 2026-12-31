using System;
using System.Collections.Generic;
using S.AppServices;
using S.Battle.UI;
using S.Core;
using S.Core.Balance;
using S.Core.Progression;
using S.Core.Spawning;
using S.Core.Weapons;
using S.Player;
using UnityEngine;

namespace S.Battle
{
    public sealed partial class BattleSession
    {
        [Serializable]
        internal struct Item
        {
            public Part kind, inherited;
            public int level, inheritedLevel;

            internal static Item[] Capture(ChainItem[] items) => Array.ConvertAll(items, item =>
                item == null ? default : new Item
                {
                    kind = item.Kind, level = item.Level,
                    inherited = item.InheritedKind ?? default, inheritedLevel = item.InheritedLevel
                });

            internal static void RestoreBag(Item[] items, ChainItem[] target)
            {
                // Keep legacy slot indices and leave the five new slots empty. Weapon racks still require an exact match.
                if (items.Length == 15 && target.Length == 20) Array.Resize(ref items, target.Length);
                Restore(items, target);
            }

            internal static void Restore(Item[] items, ChainItem[] target)
            {
                if (items.Length != target.Length) throw new InvalidOperationException("背包或装备容量已变更");
                for (int i = 0; i < target.Length; i++)
                {
                    var item = items[i];
                    if (item.level == 0) { target[i] = null; continue; }
                    // Retain the tier and slot of a disabled Trail in legacy saves.
                    item.kind = Parts.RestoreItem(item.kind);
                    item.inherited = Parts.RestoreItem(item.inherited);
                    if (!GameDataCatalog.Current.HasPart(item.kind) ||
                        (item.inherited != default && !GameDataCatalog.Current.HasPart(item.inherited)))
                        throw new InvalidOperationException("无法识别存档中的配件");
                    var primary = new ChainItem(item.kind) { Level = item.level };
                    target[i] = item.inherited == default ? primary :
                        new ChainItem(primary, new ChainItem(item.inherited) { Level = item.inheritedLevel });
                }
            }
        }

        [Serializable]
        internal struct Weapon
        {
            public Part frame;
            public Item[] rack;
            public WeaponStateMachine.Snapshot state;
        }

        [Serializable]
        internal sealed class Snapshot
        {
            public string[] maps;
            public string arenaLayout;
            public int seed, index, kills, bosses, level, xp, pending, water, fusion, attempts;
            public float hp, shield, grace, previousElapsed;
            public ShieldPool.Layer[] shieldLayers;
            public double regen;
            public LandscapeWalkTest.Snapshot player;
            public Item[] bag;
            public Weapon[] weapons;
            public Part active, chestGun;
            public DamageLedger.Entry[] damage;
            public MapPhase phase;
            public ScreenState screen;
            public WaveTimeline.Snapshot timeline;
            public EnemyRegistry.PackState pack;
            public int regular, elites;
            public bool boss, bell, hasContract, thirdPerson;
            public ContractKind contract;
            public int progress;
            public float seconds;
            public RewardSource source;
            public Part[] offers;
            public bool[] selected;
            public BattleEnemy.Snapshot[] enemies;
            public BattleWorldRewards.Snapshot world;
            public FloatingBattlePickup.Snapshot[] drops;
        }

        bool saving, saveRequested;
        float nextSave;

        internal Snapshot CaptureBattle()
        {
            var order = new string[MapRoute.Length];
            for (int i = 0; i < order.Length; i++) order[i] = context.Route[i];
            var weapons = new List<Weapon>();
            foreach (var pair in weaponConfigs)
                weapons.Add(new Weapon
                {
                    frame = pair.Key, rack = Item.Capture(pair.Value.rack), state = pair.Value.gun.Capture()
                });

            var drops = new List<FloatingBattlePickup.Snapshot>();
            foreach (var pickup in FindObjectsByType<FloatingBattlePickup>()) drops.Add(pickup.Capture());
            foreach (var enemy in FindObjectsByType<BattleEnemy>())
                if (enemy.IsDead) enemy.CapturePendingLoot(drops);

            return new Snapshot
            {
                arenaLayout = ArenaLayout,
                maps = order, seed = context.Route.Seed, index = context.Index, previousElapsed = context.Elapsed,
                player = GetComponent<LandscapeWalkTest>().Capture(), hp = Hp, grace = grace, regen = TimeUntilRegen,
                shield = Shield, shieldLayers = Shields.Capture(),
                thirdPerson = playerView.ThirdPerson,
                kills = Kills, bosses = defeatedBosses, level = Run.Level, xp = Run.Xp, pending = Run.Pending,
                water = Run.WaterPoints, fusion = Run.FusionCharges, attempts = Run.MergeAttempts,
                bag = Item.Capture(Run.Bag), weapons = weapons.ToArray(), active = playerView.WeaponPrefab.Frame,
                damage = damageLedger.Capture(), phase = phase, screen = Screen,
                timeline = Director.Capture(), pack = enemyRegistry.pack, regular = pendingRegular, elites = pendingElites, boss = pendingBoss,
                bell = bellReady, hasContract = Contract != null, contract = Contract?.Kind ?? default,
                progress = Contract?.Progress ?? 0, seconds = Contract?.Seconds ?? 0,
                source = Reward, offers = Offers, selected = ChestSelected,
                chestGun = ChestGun ? ChestGun.Frame : default,
                enemies = enemyRegistry.Capture(), world = worldRewards.Capture(), drops = drops.ToArray()
            };
        }

        // A battle suspended on the former circular ground can now be over open water
        // or inside a cliff. Convert positions only when the footprint has changed.
        string ArenaLayout => area && area.Boundary != null ? ground.sharedMesh.name : null;

        void AlignTerrain(Snapshot saved)
        {
            string layout = ArenaLayout;
            if (layout == null || saved.arenaLayout == layout) return;

            var taken = new List<Vector2>();
            var contacts = new Collider[12];
            var bounds = ground.bounds;
            Vector3 Locate(Vector3 old, float clearance, float lift = 0f)
            {
                var centre = area.ClampPosition(new Vector2(old.x, old.z), clearance);
                for (int attempt = 0; attempt < 144; attempt++)
                {
                    float angle = attempt * 2.399963f;
                    var p = centre + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (1.14f * Mathf.Sqrt(attempt));
                    if (!area.Contains(p, clearance)) continue;
                    var ray = new Ray(new Vector3(p.x, bounds.max.y + 1f, p.y), Vector3.down);
                    if (!ground.Raycast(ray, out var hit, bounds.size.y + 2f) || hit.normal.y < .73f) continue;
                    bool blocked = false;
                    foreach (var other in taken)
                        if ((other - p).sqrMagnitude < 1.3f) { blocked = true; break; }
                    if (blocked) continue;
                    float r = Mathf.Min(.9f, clearance * .68f);
                    int count = Physics.OverlapCapsuleNonAlloc(hit.point + Vector3.up * (r + .08f),
                        hit.point + Vector3.up * (r + .96f), r, contacts, MapMask, QueryTriggerInteraction.Ignore);
                    for (int k = 0; k < count; k++)
                        if (contacts[k] != ground) { blocked = true; break; }
                    if (blocked) continue;
                    taken.Add(p);
                    return hit.point + Vector3.up * lift;
                }
                return GroundBelow(transform.position) + Vector3.up * lift;
            }

            saved.player.position = Locate(saved.player.position, .65f, .035f);
            saved.player.vertical = 0;
            if (saved.world.exit) saved.world.portal = Locate(saved.world.portal, 2f, .024f);
            if (!string.IsNullOrEmpty(saved.world.alternateMap))
                saved.world.alternatePortal = Locate(saved.world.alternatePortal, 2f, .024f);
            void GroundSites(Vector3[] sites)
            {
                if (sites == null) return;
                for (int i = 0; i < sites.Length; i++) sites[i] = Locate(sites[i], 1.5f);
            }
            GroundSites(saved.world.stations);
            GroundSites(saved.world.shops);
            GroundSites(saved.world.chests);
            for (int i = 0; i < saved.enemies.Length; i++)
                saved.enemies[i].position = Locate(saved.enemies[i].position, saved.enemies[i].boss ? 2f : 1.1f);
            for (int i = 0; i < saved.drops.Length; i++)
                saved.drops[i].position = Locate(saved.drops[i].position, .5f, .24f);
            saved.arenaLayout = layout;
        }

        void RestoreBattle(Snapshot saved)
        {
            AlignTerrain(saved);
            GetComponent<LandscapeWalkTest>().Restore(saved.player);
            playerView.RestoreView(saved.thirdPerson);
            foreach (var weapon in saved.weapons) weaponConfigs[weapon.frame].gun.Restore(weapon.state);
            grace = saved.grace;
            defeatedBosses = saved.bosses;
            phase = saved.phase;
            Director.Restore(saved.timeline);
            enemyRegistry.pack = saved.pack;
            pendingRegular = saved.timeline.version > 0 ? saved.regular : 0;
            pendingElites = saved.elites;
            pendingBoss = saved.boss;
            // Dying actors aren't spawned again. Clearing can finish immediately.
            if (Clearing) bossRetired = true;
            else enemyRegistry.Restore(saved.enemies);
            var shop = worldRewards.Restore(saved.world);
            foreach (var drop in saved.drops)
                if (drop.pulled) FloatingBattlePickup.Restore(this, drop);
            MagnetPulse++;
            foreach (var drop in saved.drops)
                if (!drop.pulled) FloatingBattlePickup.Restore(this, drop);

            bellReady = saved.bell;
            if (ContractsEnabled && saved.hasContract)
            {
                Contract = Array.Find(ExchangeContract.Roll(saved.seed, Stage), c => c.Kind == saved.contract);
                Contract.Restore(saved.progress, saved.seconds);
            }
            if (saved.screen == ScreenState.Contract) { BeginMapBonuses(); return; }
            if (saved.offers != null && saved.offers.Length > 0)
            {
                rewards.Restore(saved.source, Array.ConvertAll(saved.offers, Parts.RestoreItem), saved.selected);
                if (saved.source == RewardSource.Level) Sounds.MarkOffers(Offers);
                if (saved.source == RewardSource.EliteChest)
                    ChestGun = Array.Find(menus.WeaponChoices, w => w.Frame == saved.chestGun);
            }
            if (saved.screen == ScreenState.Bag) Show(ScreenState.Bag);
            else if (shop != null) OpenShop(shop);
            else if (Offers != null) Show(ScreenState.Upgrade);
            else if (Run.Pending > 0) NextReward();
        }

        internal bool SaveProgress()
        {
            if (!saving || phase == MapPhase.Loading || SaveSlots.Current == null) return true;
            saveRequested = false;
            nextSave = Time.unscaledTime + 10f;
            try
            {
                var data = SaveSlots.Current;
                bool result = Screen == ScreenState.Victory || Screen == ScreenState.Defeat;
                data.battle = result ? null : CaptureBattle();
                data.inBattle = !result;
                data.result = result ? (Screen == ScreenState.Victory ? GameSave.Victory : GameSave.Defeat) : "";
                if (SaveSlots.Save())
                {
                    if (result) saving = false;
                    return true;
                }
            }
            catch (Exception ex) { Debug.LogException(ex); }
            Hud.NotifyProgress("save.writeError");
            return false;
        }

        void OnApplicationPause(bool paused) { if (paused) SaveProgress(); }
        void OnApplicationFocus(bool focused) { if (!focused) SaveProgress(); }
        void OnApplicationQuit() => SaveProgress();
    }
}
