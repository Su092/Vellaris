using System;
using System.Collections.Generic;

namespace S.Core.Progression
{
    public enum ContractKind { Fragile, Fasting, Tithe, Pursuit }

    public sealed class ExchangeContract
    {
        public const int ChancePercent = 40;
        public readonly ContractKind Kind;
        public readonly string Name, Restriction, Goal;
        public readonly int Target, Water;
        public int Progress { get; private set; }
        public bool Completed => Progress >= Target;
        public string Prize => $"+{Water} 水源，恢复全部生命";
        float seconds;

        ExchangeContract(ContractKind kind, string name, string restriction, string goal, int target, int water)
        {
            Kind = kind;
            Name = name;
            Restriction = restriction;
            Goal = goal;
            Target = target;
            Water = water;
        }

        internal static List<ExchangeContract> CreatePool() => new List<ExchangeContract>
        {
            new ExchangeContract(ContractKind.Fragile, "薄冰", "受到伤害增加 50%", "击败敌人", 35, 120),
            new ExchangeContract(ContractKind.Fasting, "枯泉", "无法恢复生命", "存活秒数", 75, 100),
            new ExchangeContract(ContractKind.Tithe, "献纳", "击败敌人不获得水源", "击败敌人", 25, 110),
            new ExchangeContract(ContractKind.Pursuit, "追猎", "受伤保护时间减半", "击败精英或首领", 1, 150)
        };

        public static ExchangeContract[] Roll(int seed, int stage)
        {
            if (stage <= 1) return null;
            var random = new Random(unchecked(seed ^ (stage * 16777619)));
            if (random.Next(100) >= ChancePercent) return null;
            var pool = CreatePool();
            var choices = new ExchangeContract[3];
            for (int i = 0; i < choices.Length; i++)
            {
                int index = random.Next(pool.Count);
                choices[i] = pool[index];
                pool.RemoveAt(index);
            }
            return choices;
        }

        internal float Seconds => seconds;

        internal void Restore(int progress, float elapsed)
        {
            Progress = progress;
            seconds = elapsed;
        }

        public bool Restricts(ContractKind kind) => !Completed && Kind == kind;

        public bool Tick(float dt)
        {
            if (!Restricts(ContractKind.Fasting) || dt <= 0f) return false;
            seconds += dt;
            Progress = (int)Math.Min(seconds, Target);
            return Completed;
        }

        public bool OnKill(bool eliteOrBoss)
        {
            if (Completed || Kind == ContractKind.Fasting || (Kind == ContractKind.Pursuit && !eliteOrBoss))
                return false;
            Progress++;
            return Completed;
        }
    }
}
