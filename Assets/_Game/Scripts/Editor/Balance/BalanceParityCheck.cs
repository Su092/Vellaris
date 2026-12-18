using System.IO;
using S.Battle.UI;
using S.Core;
using S.Core.Balance;
using S.Infrastructure.Balance;
using UnityEditor;
using UnityEngine;

namespace S.EditorTools.Balance
{
    public static class BalanceParityCheck
    {
        static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidDataException("[BalanceParityCheck] " + message);
        }

        [MenuItem("Tools/Validation/Balance TSV Parity")]
        public static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new System.InvalidOperationException("请先退出播放模式。");
            var previous = GameDataCatalog.Current;
            try { CheckBaseline(); }
            finally { GameDataCatalog.UseDatabase(previous); }
        }

        static void CheckBaseline()
        {
            BalanceCatalogBuilder.CheckCurrent();
            var prebuiltAsset = Resources.Load<BalanceCatalogAsset>(UnityBalanceBootstrap.CatalogResourcePath);
            Require(prebuiltAsset != null && !string.IsNullOrEmpty(prebuiltAsset.partsTsv),
                "BalanceCatalog.asset failed to serialize MonoScript or load from Resources");

            var catalog = prebuiltAsset.BuildDatabase();
            GameDataCatalog.UseDatabase(catalog);

            Require(Parts.Count == 40, $"Expected 40 available parts, got {Parts.Count}");
            Require(!catalog.GetPart(Part.LongRange).InRewardPool, "LongRange must stay out of reward pool");
            Require(Parts.IsBullet(Part.Gravity) && Parts.Rarity(Part.Gravity) == PartRarity.Epic,
                "Gravity must be Epic rarity while behaving as a bullet");

            // Verify 100% text parity with legacy CSV asset across all 40 parts x 3 tiers
            var legacyCsv = Resources.Load<TextAsset>("配件文案清单");
            Require(legacyCsv != null, "Legacy 配件文案清单.csv missing");
            var legacyEntries = PartTextCatalog.Read(legacyCsv.text);
            foreach (var part in Parts.Available)
            {
                Require(legacyEntries.TryGetValue(part, out var legacy), $"Legacy CSV missing {part}");
                for (int level = 1; level <= 3; level++)
                {
                    var info = BattleItemChoiceView.GetInfo(part, level);
                    Require(info.Tag == legacy.Tag, $"Tag mismatch on {part}: '{info.Tag}' != '{legacy.Tag}'");
                    Require(info.Description == legacy.Description(level),
                        $"Description mismatch on {part} L{level}: '{info.Description}' != '{legacy.Description(level)}'");
                }
            }

            // Verify all configured frames without treating the frame itself as ammunition.
            var frames = catalog.EnabledFrames;
            var station = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/_Game/Res/UI/Prefabs/Battle_Prefab_UpgradeStation.prefab").GetComponent<UpgradeStationView>();
            Require(station.weaponChoices.Length == frames.Count, "Upgrade station weapon count differs from Weapons.tsv");
            for (int i = 0; i < frames.Count; ++i)
            {
                var weapon = station.weaponChoices[i];
                var row = catalog.GetWeapon(frames[i]);
                Require(weapon && weapon.Frame == frames[i] && weapon.name == row.WeaponAssetKey,
                    $"Weapon binding mismatch at {i}: {row.WeaponAssetKey}");
                Require(weapon.Round && weapon.Round.name == row.RoundAssetKey && weapon.Round.CorePart == row.DefaultAmmo,
                    $"Default ammo mismatch: {row.WeaponAssetKey}");
            }
            foreach (var frame in frames)
            {
                var stats = GunStats.For(frame);
                Require(stats.Slots >= 8 && stats.Damage > 0f && stats.Magazine > 0 && stats.Rate > 0f,
                    $"Invalid GunStats for {frame}");

                foreach (var mod in Parts.Available)
                {
                    for (int level = 1; level <= 3; level++)
                    {
                        var rack = new ChainItem[12];
                        rack[0] = new ChainItem(mod) { Level = level };
                        rack[1] = new ChainItem(catalog.GetWeapon(frame).DefaultAmmo) { Level = level };
                        rack[2] = new ChainItem(Part.Echo) { Level = level };
                        rack[3] = new ChainItem(Part.DewCore) { Level = level };
                        var gun = new GunRuntime(rack, frame);
                        Require(gun.Capacity > 0 && gun.Ammo == gun.Capacity, $"Invalid compiled gun for {frame}+{mod} L{level}");
                        Require(gun.TryFire(out var shot) && shot.Damage > 0f, $"Failed firing {frame}+{mod} L{level}");
                        if (gun.Channeling) gun.EndChannel();
                        if (gun.Ammo < gun.Capacity && gun.ReloadLeft <= 0f)
                        {
                            gun.StartReload();
                            Require(gun.ReloadDuration > 0f && gun.ReloadLeft > 0f, $"Failed reload on {frame}+{mod} L{level}");
                        }
                    }
                }
            }

            // Verify all 7 trial presets equip & fire cleanly
            var presets = TrialLoadout.All;
            Require(presets.Count == 7, $"Expected 7 trial presets, got {presets.Count}");
            foreach (var preset in presets)
            {
                var run = new RunState(42, startingLevel: RunState.MaxLevel);
                run.UseSlots(GunStats.For(preset.Frame).Slots);
                preset.Equip(run);
                var gun = new GunRuntime(run.Equipment, preset.Frame);
                bool immediate = gun.Trigger(true, true, .05f, out var shot);
                if (!immediate && gun.Charging)
                {
                    gun.Trigger(false, true, 1.1f, out _);
                    immediate = gun.Trigger(false, false, .01f, out shot);
                }
                Require(immediate && shot.Damage > 0f, $"Trial {preset.Name} failed to fire");
            }

            // Verify RunState progression, inventory, fusion, discard, shop & RunDirector curve
            var state = new RunState(12345);
            Require(state.Need == 15 && state.FreeBagSlots == 15, "Initial RunState mismatch");
            state.AddXp(15);
            Require(state.Level == 2 && state.Pending == 1, "Level 2 progression mismatch");
            var rolled = state.Roll();
            Require(rolled.Length == 3 && state.TakeReward(rolled[0]) && state.FreeBagSlots == 14, "Reward take mismatch");
            Require(state.Discard(state.Equipment.Length) && state.FreeBagSlots == 15, "Bag discard mismatch");

            state.AwardWater(200);
            var shop = new RunState.ShopStock(state);
            Require(shop.Count == 5 && shop.Buy(0) && shop.Refresh(), "ShopStock buy/refresh mismatch");

            var director = new RunDirector(new SpawnRules(), trial: false);
            var trialDirector = new RunDirector(new SpawnRules(), trial: true);
            Require(Mathf.Approximately(director.SpawnHealth(false, false, false), 84f), "Normal HP baseline mismatch");
            Require(Mathf.Approximately(trialDirector.SpawnHealth(false, false, false), 168f), "Trial HP 2x mismatch");
            Require(Mathf.Approximately(director.SpawnHealth(true, true, false), 1250f), "Boss HP baseline mismatch");

            Debug.Log($"BALANCE TSV PARITY PASS: all 12 TSV tables, 40x3 part texts, {frames.Count}x40x3 weapon chains, 7 trials, and progression rules verified.");
        }
    }
}
