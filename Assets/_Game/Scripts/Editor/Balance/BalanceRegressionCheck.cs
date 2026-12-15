using System;
using System.IO;
using System.Text.RegularExpressions;
using S.Battle;
using S.Core;
using S.Core.Balance;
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
            Run();
            ArenaBuildGuard.ValidatePool();
            MapProgressionCheck.Rules();
            PracticeRangeCheck.Rules();
            BalanceParityCheck.Run();
            BattleArenaHudCheck.Run();
            BattleHudFontCheck.Run();
            BattleSpecialAmmoImportCheck.Run();
            Debug.Log("PROJECT EDIT SUITE PASS");
        }

        // Guard direct bypasses in UI scripts. Compiler boundaries cover Domain and Flow.
        static void CheckEntryPoints()
        {
            var bypass = new Regex(@"\b(?:Bag|Equipment)\s*\[[^\]]+\]\s*=(?!=)|\bActiveShop\s*\.\s*(?:Buy|Refresh)\s*\(|\b\w+\s*\.\s*(?:Discard|SpendWater)\s*\(|\bGameDataCatalog\s*\.\s*(?:ReadDirectory|LoadFromDirectory)\s*\(");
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
                return file == table + ".tsv" ? transform(text) : text;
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
