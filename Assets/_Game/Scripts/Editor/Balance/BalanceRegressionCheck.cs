using System;
using System.IO;
using System.Text.RegularExpressions;
using S.Battle;
using S.Core;
using S.Core.Balance;
using S.Infrastructure.Flow;
using UnityEditor;
using UnityEngine;

namespace S.EditorTools.Balance
{
    public static class BalanceRegressionCheck
    {
        [MenuItem("Tools/Validation/Project Regression (Edit Mode)")]
        public static void RunEditSuite()
        {
            CheckEntryPoints();
            CheckFireInput();
            CoreLibraryCheck.Run();
            Run();
            ArenaBuildGuard.ValidatePool();
            MapProgressionCheck.Rules();
            PracticeRangeCheck.Rules();
            BalanceParityCheck.Run();
            BattleArenaHudCheck.Run();
            BattleHudFontCheck.Run();
            CheckSceneMusic();
            BattleSpecialAmmoImportCheck.Run();
            Debug.Log("PROJECT EDIT SUITE PASS");
        }

        static void CheckSceneMusic()
        {
            void CheckClip(string cue)
            {
                var importer = AssetImporter.GetAtPath($"Assets/_Game/Resources/Music/{cue}.ogg") as AudioImporter;
                Check(importer && importer.defaultSampleSettings.loadType == AudioClipLoadType.Streaming,
                    "Missing or non-streaming music clip: " + cue);
            }

            void CheckScene(string name)
            {
                string cue = SceneMusicPlayer.CueFor(name);
                Check(!string.IsNullOrEmpty(cue), "Missing music assignment: " + name);
                CheckClip(cue);
            }

            CheckScene(SceneFlowService.StartMenuName);
            CheckScene(SceneFlowService.StartRoomName);
            CheckScene(SceneFlowService.PracticeRangeName);
            foreach (var id in GameDataCatalog.Current.MapPool) CheckScene(SceneFlowService.ArenaName(id));
            CheckClip(SceneMusicPlayer.BossCue);
        }

        // Guard direct bypasses in UI scripts. Compiler boundaries cover Domain and Flow.
        static void CheckEntryPoints()
        {
            var bypass = new Regex(@"\b(?:Bag|Equipment)\s*\[[^\]]+\]\s*=(?!=)|\bActiveShop\s*\.\s*(?:Buy|Refresh|TryMerge)\s*\(|\b\w+\s*\.\s*(?:Discard|SpendWater)\s*\(|\bGameDataCatalog\s*\.\s*(?:ReadDirectory|LoadFromDirectory)\s*\(");
            foreach (var file in Directory.EnumerateFiles("Assets/_Game/Scripts/UI", "*.cs", SearchOption.AllDirectories))
            {
                int lineNumber = 0;
                foreach (var line in File.ReadLines(file))
                {
                    lineNumber++;
                    if (line.TrimStart().StartsWith("//", StringComparison.Ordinal)) continue;
                    Check(!bypass.IsMatch(line), $"{file}:{lineNumber} 请使用登记的业务入口。");
                    if (Path.GetFileName(file) != "SceneLoadingView.cs")
                        Check(!line.Contains("SceneManager.LoadScene"), $"{file}:{lineNumber} 请使用 SceneFlowService。");
                }
            }
        }

        static void Check(bool result, string message)
        {
            if (!result) throw new InvalidDataException(message);
        }

        static TsvBundle Variant(string table, Func<string, string> transform)
        {
            return TsvBundle.Read(file =>
            {
                var text = File.ReadAllText(Path.Combine(GameDataCatalog.DefaultBalanceDirectory, file));
                if (file != table + ".tsv") return text;
                // The test mutations address the header and first data row, ignoring TSV notes.
                var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
                var records = Array.FindAll(lines, line => !string.IsNullOrWhiteSpace(line) &&
                    !line.TrimStart().StartsWith("#", StringComparison.Ordinal));
                return transform(string.Join("\n", records));
            });
        }

        static string Cell(string text, string column, string value)
        {
            var rows = text.Replace("\r\n", "\n").Split('\n');
            int index = Array.IndexOf(rows[0].Split('\t'), column);
            var fields = rows[1].Split('\t');
            fields[index] = value;
            rows[1] = string.Join("\t", fields);
            return string.Join("\n", rows);
        }

        static void Reject(string table, Func<string, string> transform)
        {
            var bundle = Variant(table, transform);
            try { BalanceDatabase.FromBundle(bundle); }
            catch (FormatException) { return; }
            throw new InvalidDataException("Invalid table accepted: " + table);
        }

        static void CheckBagCapacity()
        {
            var run = new RunState(42);
            Check(run.Bag.Length == 20, "Normal bag capacity");
            var legacy = new BattleSession.Item[15];
            legacy[14] = new BattleSession.Item { kind = Part.Split, level = 2 };
            BattleSession.Item.RestoreBag(legacy, run.Bag);
            Check(run.Bag[14]?.Kind == Part.Split && run.Bag[14].Level == 2 &&
                run.FreeBagSlots == 19 && run.Bag[19] == null, "Legacy bag slot order");
            while (run.FreeBagSlots > 0)
                Check(run.StoreReward(Part.Split), "Store up to 20 plugins");
            Check(!run.StoreReward(Part.Split) && run.FreeBagSlots == 0, "Reject 21st plugin");
            var saved = BattleSession.Item.Capture(run.Bag);
            var restored = new RunState(43);
            BattleSession.Item.RestoreBag(saved, restored.Bag);
            Check(restored.FreeBagSlots == 0 && restored.Bag[19].Kind == Part.Split, "Restore full bag");
            var replacements = new[] { new BagReplacement(18, restored.Bag[18]), new BagReplacement(19, restored.Bag[19]) };
            Check(restored.StoreBossPair(Part.DewCore, Part.Gravity, replacements) &&
                restored.Bag[18].Kind == Part.DewCore && restored.Bag[19].Kind == Part.Gravity &&
                restored.FreeBagSlots == 0, "Replace final two slots");
            Debug.Log("BAG CAPACITY PASS: migration, 20 plugins, overflow, restore and boss replacement");
        }

        static void CheckShopMerge()
        {
            var run = new RunState(42, 3);
            var shop = new RunState.ShopStock(run);
            BagReplacement Pick(int index) => new BagReplacement(index, run.Bag[index]);
            BagReplacement[] Picks() => new[] { Pick(0), Pick(1), Pick(2) };

            Check(run.StoreReward(Part.Gravity) && run.StoreReward(Part.DewCore) &&
                run.StoreReward(Part.Amplifier), "Shop merge setup");
            Check(!shop.TryMerge(Picks(), out _, out _), "Mixed shop categories");
            run.Bag[2] = new ChainItem(Part.Magnet) { Level = 2 };
            Check(!shop.TryMerge(Picks(), out _, out _), "Mixed shop tiers");
            run.Bag[2].Level = 1;
            var stale = Picks();
            run.Bag[2] = new ChainItem(Part.Magnet);
            Check(!shop.TryMerge(stale, out _, out _) &&
                !shop.TryMerge(new[] { Pick(0), Pick(1), Pick(1) }, out _, out _) &&
                !shop.TryMerge(null, out _, out _) && run.FreeBagSlots == 0 &&
                run.WaterPoints == 0 && shop.MergeAttempts == 0, "Invalid shop selection mutated inventory");
            Check(shop.MergeChance == 1 && shop.TryMerge(Picks(), out var ammo, out int water) &&
                ammo != null && Parts.IsBullet(ammo.Kind) && ammo.Level == 2 &&
                run.Bag[0] == ammo && run.FreeBagSlots == 2 && water == 0, "Full bag bullet merge");

            var sameRun = new RunState.ShopStock(run);
            run.AwardWater(RunState.ShopStock.RefreshCost);
            Check(sameRun.Refresh() && sameRun.MergeChance == .7, "Shop merge attempts reset");
            var original = GameDataCatalog.Current;
            try
            {
                GameDataCatalog.UseDatabase(BalanceDatabase.FromBundle(
                    Variant("EconomyAndWorld", s => Cell(s, "shopMergeSecondPct", "0"))));
                run.Bag[0] = new ChainItem(Part.Amplifier);
                run.Bag[1] = new ChainItem(Part.Caliber);
                run.Bag[2] = new ChainItem(Part.Scatter);
                var picks = Picks();
                int total = 0;
                foreach (var item in run.Bag) total += GameDataCatalog.Current.GetShopPrice(Parts.Rarity(item.Kind));
                Check(shop.PreviewMerge(picks, out var refund) && refund == total * shop.RefundPercent / 100 &&
                    shop.TryMerge(picks, out var result, out var credit) && result == null &&
                    credit == refund && run.WaterPoints == credit && run.FreeBagSlots == 3 &&
                    !shop.TryMerge(picks, out _, out _) && run.WaterPoints == credit, "Shop merge refund");
            }
            finally { GameDataCatalog.UseDatabase(original); }

            Check(sameRun.MergeChance == .35, "Failed attempt not counted");
            for (int i = 0; i < 3; i++) run.Bag[i] = new ChainItem(Part.Caliber) { Level = ItemFusion.MaxLevel };
            Check(!shop.TryMerge(Picks(), out _, out _), "Max tier merge");
            foreach (var item in run.Bag) item.Level = 1;
            Check(shop.TryMerge(Picks(), out _, out _) && shop.MergeChance == .175, "Shop merge decay");

            var fresh = new RunState(8, 3);
            foreach (var kind in new[] { Part.Amplifier, Part.Caliber, Part.Echo })
                Check(fresh.StoreReward(kind), "Accessory setup");
            foreach (var item in fresh.Bag) item.Level = 2;
            var full = new RunState.ShopStock(fresh);
            var materials = new[] { new BagReplacement(0, fresh.Bag[0]), new BagReplacement(1, fresh.Bag[1]),
                new BagReplacement(2, fresh.Bag[2]) };
            Check(full.MergeChance == 1 && full.TryMerge(materials, out var accessory, out _) &&
                accessory != null && !Parts.IsBullet(accessory.Kind) && accessory.Level == 3, "Accessory upgrade");
        }

        [MenuItem("Tools/Validation/Automatic Fire and Charge")]
        public static void CheckFireInput()
        {
            BalanceCatalogBuilder.CheckCurrent();
            var original = GameDataCatalog.Current;
            ChainItem Item(Part kind) => new ChainItem(kind);
            foreach (var frame in original.EnabledFrames)
            {
                var auto = new GunRuntime(new[] { Item(Part.DewCore) }, frame);
                Check(auto.Trigger(true, true, 0f, out _) && !auto.Charging, frame + " initial shot");
                Check(!auto.Trigger(false, true, .01f, out _), frame + " cooldown");
                auto.Tick(2f);
                Check(auto.Trigger(false, true, .01f, out _), frame + " automatic repeat");
                auto.StartReload();
                Check(!auto.Trigger(false, true, .01f, out _), frame + " reload");
                auto.Tick(10f);
                Check(auto.Trigger(false, true, .01f, out _), frame + " resume on hold");
                auto.Tick(2f);
                Check(!auto.Trigger(false, false, 0f, out _), frame + " release");
            }

            var rack = new[] { Item(Part.DewCore), Item(Part.ChargeLaser) };
            var gun = new GunRuntime(rack);
            Check(gun.Trigger(true, true, 0f, out var first) && first.Kind == Part.DewCore, "Mixed first shot");
            gun.Tick(1f);
            Check(!gun.Trigger(false, true, 0f, out _) && gun.Charging, "Held through to laser");
            gun.Trigger(false, true, 1.2f, out _);
            Check(gun.LaserChargeProgress > .99f && gun.Trigger(false, false, 0f, out var charged) &&
                charged.BeamTicks == 12, "Charge release");
            gun.EndChannel();
            gun.Tick(1f);
            Check(gun.Trigger(true, true, 0f, out _) && !gun.Charging, "Next round is automatic");
            gun.Tick(1f);
            Check(!gun.Trigger(false, true, 0f, out _) && gun.Charging, "Charge again");
            rack[1] = null;
            gun.Refresh();
            Check(!gun.Charging && !gun.Trigger(false, false, 0f, out _), "Removed charge");
            var relay = new GunRuntime(new[] { Item(Part.DewCore), Item(Part.ImpactRelay), Item(Part.ChargeLaser) });
            Check(relay.Trigger(true, true, 0f, out _), "Relay parent");
            relay.Tick(1f);
            Check(relay.Trigger(false, true, 0f, out _), "Relay child intercepted trigger");
            var pair = new GunRuntime(new[] { Item(Part.TwinCast), Item(Part.DewCore), Item(Part.ChargeLaser) }, Part.FocusCore);
            var control = new GunRuntime(new[] { Item(Part.TwinCast), Item(Part.DewCore), Item(Part.ChargeLaser) }, Part.FocusCore);
            Check(!pair.Trigger(true, true, 0f, out _) && pair.Charging, "Paired laser");
            Check(pair.Trigger(false, false, 1.2f, out var normal) && pair.ExtraShots[0].BeamTicks == 12 &&
                control.TryFire(out var tap) && Mathf.Approximately(normal.Damage, tap.Damage), "Partner inherited charge");
            var volley = new GunRuntime(new[] { Item(Part.Volley), Item(Part.DewCore) });
            Check(!volley.Trigger(true, true, .3f, out _) && volley.StoredCount > 0 &&
                volley.Trigger(false, false, 0f, out var stored) && stored.Prepaid, "Volley release");

            // Only the selected ammo tier is unlocked, even on the same frame.
            try
            {
                var table = Variant("Ammo", s => Cell(s, "chargeUnlocked", "true"));
                GameDataCatalog.UseDatabase(BalanceDatabase.FromBundle(table));
                var unlocked = new GunRuntime(new[] { Item(Part.DewCore), new ChainItem(Part.DewCore) { Level = 2 } });
                Check(!unlocked.Trigger(true, true, 0f, out _) && unlocked.Charging, "Unlocked tier");
                Check(unlocked.Trigger(false, false, 1.8f, out var boosted) &&
                    Mathf.Approximately(boosted.Damage, first.Damage * 2.5f), "Unlocked damage");
                unlocked.Tick(1f);
                Check(unlocked.Trigger(true, true, 0f, out var ordinary) && ordinary.Level == 2, "Other tier");
            }
            finally { GameDataCatalog.UseDatabase(original); }
            Debug.Log("AUTOMATIC FIRE AND CHARGE PASS");
        }

        [MenuItem("Tools/Validation/Balance and Flow Regression")]
        public static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("请先退出播放模式。");
            BalanceCatalogBuilder.CheckCurrent();
            var original = GameDataCatalog.Current;
            try
            {
                Reject("Player", s => s.Replace("maxHp", "unknown"));
                Reject("Player", s => s.TrimEnd() + "\n" + s.Split('\n')[1].Replace("QingciDefault", "Second"));
                Reject("Trials", s => s.TrimEnd() + "\n" + s.Split('\n')[1]);
                Reject("EconomyAndWorld", s => Cell(s, "shopRefreshCost", "-1"));
                Reject("SpawnRules", s => Cell(s, "farRadius", "0"));
                Reject("AdventureStages", s => Cell(s, "seconds", "0"));
                Reject("ThreatPhases", s => Cell(s, "budget", "-1"));
                Reject("SpawnRules", s => Cell(s, "bossStageHpMul", "0.5"));
                Reject("Parts", s => Cell(s, "textKey", "missing"));
                var changed = Variant("EconomyAndWorld", s => Cell(s, "shopRefreshCost", "9"));
                var source = GameDataCatalog.ReadDirectory(GameDataCatalog.DefaultBalanceDirectory);
                if (original.Economy.ShopRefreshCost != 9)
                    Check(BalanceCatalogBuilder.Fingerprint(source) != BalanceCatalogBuilder.Fingerprint(changed), "Stale catalog");
                GameDataCatalog.UseDatabase(BalanceDatabase.FromBundle(changed));
                var run = new RunState(42);
                var shop = new RunState.ShopStock(run);
                Check(RunState.ShopStock.RefreshCost == 9, "Displayed price");
                run.AwardWater(8);
                Check(!shop.Refresh() && run.WaterPoints == 8, "Insufficient funds");
                run.AwardWater(1);
                Check(shop.Refresh() && run.WaterPoints == 0, "Exact debit");
                if (shop.Count > 1)
                {
                    var first = shop.Item(0);
                    run.AwardWater(shop.Price(0) + 9);
                    Check(shop.Buy(0) && !shop.Buy(0) && shop.Refresh(), "Purchase once");
                    Check(shop.Sold(0) && shop.Item(0) == first && run.WaterPoints == 0, "Sold slot changed");
                }
                Reject("EconomyAndWorld", s => Cell(s, "shopMergeDecayPct", "101"));
                CheckBagCapacity();
                CheckShopMerge();
                var state = new RunState(12);
                state.AddXp(state.Need);
                var rewards = new RewardFlow(state, _ => true, 2);
                rewards.Begin(RewardSource.EliteChest, null);
                Check(!rewards.Choose(0) && rewards.Picks == 1 && !rewards.CanSelect(-1), "Chest toggle");
                rewards.CommitParts();
                int remaining = state.FreeBagSlots;
                rewards.CommitParts();
                Check(state.FreeBagSlots == remaining, "Duplicate chest reward");
                Check(rewards.Finish(), "Pending level lost");
                rewards.Begin(RewardSource.Level, null);
                Check(rewards.Choose(0) && !rewards.Choose(0) && !rewards.Finish() && !rewards.Choose(0), "Duplicate reward");
                Check(!new ScreenTransition(ScreenState.Victory, ScreenState.Victory).EnteringResult, "Repeated result");
                Check(new ScreenTransition(ScreenState.Shop, ScreenState.Playing).ClearShop, "Stale shop");
                var maps = Variant("SpawnRules", s => s.TrimEnd() + "\n" +
                    Cell(s, "bossAt", "90").Split('\n')[1].Replace("Map01", "MapTest"));
                var data = BalanceDatabase.FromBundle(maps);
                ref readonly var firstMap = ref data.GetSpawnRule("Map01");
                var rules = new SpawnRules();
                rules.Apply(data.GetSpawnRule("MapTest"));
                Check(firstMap.MapId == "Map01" && rules.bossAt == 90, "Map reference overwritten");
            }
            finally { GameDataCatalog.UseDatabase(original); }
            Debug.Log("BALANCE AND FLOW REGRESSION PASS");
        }
    }
}
