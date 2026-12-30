using System.Linq;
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

        [MenuItem("Tools/Validation/Part Icon Styles")]
        public static void CheckPartIcons()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new System.InvalidOperationException("请先退出播放模式。");
            var cards = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/_Game/Res/UI/Prefabs/Battle_Prefab_ItemChoice.prefab").GetComponent<BattleItemChoiceView>();
            using var serialized = new SerializedObject(cards);
            var icons = serialized.FindProperty("iconBindings");
            Require(icons.arraySize == Parts.Count, "Expected one icon binding per part");
            int index = 0, pairs = 0, pending = 0;
            foreach (var part in Parts.Available)
            {
                string key = GameDataCatalog.Current.GetPart(part).IconKey;
                var binding = icons.GetArrayElementAtIndex(index++);
                Require(binding.FindPropertyRelative("part").intValue == (int)part, $"Wrong icon slot {part}");

                Sprite CheckSprite(string field, bool crayon)
                {
                    var reference = binding.FindPropertyRelative(field);
                    var path = BattleItemChoiceBuilder.PartIconPath(key, crayon);
                    if (!File.Exists(path))
                    {
                        Require(reference.objectReferenceEntityIdValue == default(EntityId), $"Stale {field} for {part}");
                        return null;
                    }
                    var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                    Require(sprite && sprite.name == key && reference.objectReferenceValue == sprite, $"Invalid {path}");
                    return sprite;
                }

                var sticker = CheckSprite("icon", false);
                var crayon = CheckSprite("crayonIcon", true);
                if (!Parts.IsBullet(part) && part != Part.Scatter)
                    Require(sticker && crayon && sticker != crayon, $"Missing style pair for {key}");
                if (sticker && crayon) pairs++;
                if (!sticker && !crayon) pending++;
                var expected = PartVisualLibrary.CrayonIcons ? crayon ?? sticker : sticker ?? crayon;
                Require(cards.IconFor(part) == expected, $"Icon lookup mismatch {part}");
            }
            Debug.Log($"PART ICONS PASS: {pairs} style pairs, {pending} awaiting artwork.");
        }

        static void CheckBaseline()
        {
            BalanceCatalogBuilder.CheckCurrent();
            S.EditorTools.Audio.SfxCatalogBuilder.Check();
            var prebuiltAsset = Resources.Load<BalanceCatalogAsset>(UnityBalanceBootstrap.CatalogResourcePath);
            Require(prebuiltAsset != null && !string.IsNullOrEmpty(prebuiltAsset.partsTsv),
                "BalanceCatalog.asset failed to serialize MonoScript or load from Resources");

            var catalog = prebuiltAsset.BuildDatabase();
            GameDataCatalog.UseDatabase(catalog);

            Require(Parts.Count == 61 && !Parts.Available.Contains(Part.Trail), $"Expected 61 available parts, got {Parts.Count}");
            Require(!catalog.HasPart(Part.LongRange), "Retired parts cannot return to the reward pool");
            CheckPartIcons();
            int cores = 0;
            var source = GameDataCatalog.LoadFromDirectory(GameDataCatalog.DefaultBalanceDirectory);
            foreach (var part in Parts.Available)
            {
                if (Parts.IsBullet(part)) cores++;
                var data = catalog.GetPart(part);
                Require(data.IconKey == source.GetPart(part).IconKey, $"Icon key mismatch {part}");
                for (int level = 1; level <= 3; level++)
                {
                    var info = BattleItemChoiceView.GetInfo(part, level);
                    var row = source.GetPartText(part);
                    Require(info.Tag == row.Tag && info.Description == row.Description(level), $"Detail mismatch: {part} L{level}");
                    Require(!string.IsNullOrEmpty(row.Description(level, false)) &&
                        catalog.GetPartText(part).Description(level, false) == row.Description(level, false),
                        $"Brief mismatch on {part} L{level}");
                }
            }
            Require(cores == 16, "Expected 16 cores and 45 plugins");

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
                Require(Parts.IsRoundCore(row.DefaultAmmo) && catalog.GetAmmo(row.DefaultAmmo, 1).Id == row.DefaultAmmoId,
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
            Require(state.Need == 35 && state.Bag.Length == 20 && state.FreeBagSlots == state.Bag.Length, "Initial RunState mismatch");
            state.AddXp(state.Need);
            Require(state.Level == 2 && state.Pending == 1, "Level 2 progression mismatch");
            var rolled = state.Roll();
            Require(rolled.Length == 3 && state.TakeReward(rolled[0]) && state.FreeBagSlots == state.Bag.Length - 1, "Reward take mismatch");
            Require(state.Discard(state.Equipment.Length) && state.FreeBagSlots == state.Bag.Length, "Bag discard mismatch");

            state.AwardWater(200);
            var shop = new RunState.ShopStock(state);
            Require(shop.Count == 5 && shop.Buy(0) && shop.Refresh(), "ShopStock buy/refresh mismatch");

            var director = new RunDirector(new SpawnRules(), trial: false);
            Require(Mathf.Approximately(director.SpawnHealth(false, false, true), 51.2f), "Bomber HP mismatch");
            Require(Mathf.Approximately(director.SpawnHealth(false, true, false), 400f), "Elite HP mismatch");
            var trialDirector = new RunDirector(new SpawnRules(), trial: true);
            Require(Mathf.Approximately(director.SpawnHealth(false, false, false), 67.2f), "Normal HP baseline mismatch");
            Require(Mathf.Approximately(trialDirector.SpawnHealth(false, false, false), 134.4f), "Trial HP 2x mismatch");
            Require(Mathf.Approximately(director.SpawnHealth(true, true, false), 2400f), "Boss HP baseline mismatch");

            Debug.Log($"BALANCE TSV PARITY PASS: all 14 TSV tables, {Parts.Count}x3 dual part texts, {frames.Count}x{Parts.Count}x3 weapon chains, 7 trials, and progression rules verified.");
        }
    }
}
