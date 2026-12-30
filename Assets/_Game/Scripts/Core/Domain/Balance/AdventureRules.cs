using System;
using System.Globalization;
using System.Linq;
using S.Core.Spawning;

namespace S.Core.Balance
{
    public sealed class AdventureStage
    {
        public readonly int Seconds, WaterDivisor, Kills, Bank, Batch, Bombers, Heavy, BossBatch, BossCap;
        public readonly float BudgetStart, BudgetEnd, Ranged, BossInterval;
        public readonly int[] Elites, Stations, Shops, Weights;

        internal AdventureStage(TsvTable.Row row)
        {
            int Positive(string key)
            {
                int n = row.GetInt(key);
                row.Require(n > 0, key, "必须为正");
                return n;
            }
            int[] List(string key, bool nodes = true)
            {
                var values = Array.ConvertAll(row.GetString(key).Split('|'), x => int.Parse(x, CultureInfo.InvariantCulture));
                if (nodes)
                    for (int i = 0; i < values.Length; i++)
                        row.Require(values[i] > (i == 0 ? 0 : values[i-1]) && values[i] < 100, key, "节点须递增且在 1 至 99 之间");
                return values;
            }
            Seconds = Positive("seconds");
            WaterDivisor = Positive("waterDivisor");
            Kills = Positive("kills");
            Bank = Positive("bank");
            Batch = Positive("batch");
            Bombers = Positive("bombers");
            Heavy = Positive("heavy");
            Ranged = row.GetFloat("ranged");
            BudgetStart = row.GetFloat("budgetStart");
            BudgetEnd = row.GetFloat("budgetEnd");
            BossBatch = Positive("bossBatch");
            BossCap = Positive("bossCap");
            BossInterval = row.GetFloat("bossInterval");
            row.Require(Ranged > 0 && Ranged <= 1 && BudgetStart > 0 && BudgetEnd >= BudgetStart && BossInterval > 0,
                "id", "刷怪参数无效");
            Elites = List("eliteNodes");
            Stations = List("stations");
            Shops = List("shops");
            Weights = List("packWeights", false);
            row.Require(Weights.Length == 7 && Weights.All(x => x >= 0) && Weights.Sum() == 100, "packWeights", "七类怪群权重之和须为 100");
        }
    }

    public sealed class AdventureRules
    {
        readonly AdventureStage[] stages = new AdventureStage[MapRoute.Length];
        readonly (float start, float budget, float interval)[] phases;
        public AdventureStage this[int stage] => stages[stage - 1];

        internal AdventureRules(in TsvBundle bundle)
        {
            var rows = TsvTable.Parse("AdventureStages.tsv", bundle.AdventureStages).Rows;
            if (rows.Count != stages.Length) throw new FormatException("冒险关数不匹配");
            for (int i = 0; i < rows.Count; i++)
            {
                rows[i].Require(rows[i].GetInt("id") == i + 1, "id", "按关卡顺序排列");
                stages[i] = new AdventureStage(rows[i]);
            }
            rows = TsvTable.Parse("ThreatPhases.tsv", bundle.ThreatPhases).Rows;
            if (rows.Count == 0) throw new FormatException("缺少威胁阶段");
            phases = new (float, float, float)[rows.Count];
            for (int i = 0; i < rows.Count; i++)
            {
                var r = rows[i];
                var p = phases[i] = (r.GetFloat("start"), r.GetFloat("budget"), r.GetFloat("interval"));
                r.Require((i == 0 ? p.start == 0 : p.start > phases[i-1].start) && p.start < 100 &&
                    p.budget > 0 && p.interval > 0, "start", "阶段必须从零开始递增，倍率为正");
            }
        }

        // Ease into the new phase over two percentage points.
        internal (float budget, float interval) Phase(float progress)
        {
            float percent = progress * 100;
            int i = phases.Length - 1;
            while (i > 0 && phases[i].start > percent) i--;
            var b = phases[i];
            var a = phases[Math.Max(0, i - 1)];
            float t = Math.Clamp((percent - b.start) / 2f, 0f, 1f);
            t = t * t * (3 - 2 * t);
            return (a.budget + (b.budget - a.budget) * t, a.interval + (b.interval - a.interval) * t);
        }
    }
}
