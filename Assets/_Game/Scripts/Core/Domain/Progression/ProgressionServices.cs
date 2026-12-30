using System;
using System.Collections.Generic;
using S.Core.Balance;

namespace S.Core.Progression
{
    internal sealed class ExperienceTracker
    {
        public int Level { get; private set; }
        public int Xp { get; private set; }
        public int PendingRewards { get; private set; }

        public int MaxLevel => GameDataCatalog.Current.Economy.MaxLevel;

        public int Need
        {
            get
            {
                ref readonly var ec = ref GameDataCatalog.Current.Economy;
                return ec.XpQuadA * Level * Level + ec.XpLinearB * Level + ec.XpConstC;
            }
        }

        public ExperienceTracker(int startingLevel)
        {
            Level = Math.Clamp(startingLevel, 1, MaxLevel);
        }

        internal void Restore(int xp, int pending)
        {
            Xp = 0;
            PendingRewards = pending;
            // A prior save may already be over the new level threshold.
            AddXp(xp);
        }

        public void AddXp(int amount)
        {
            int max = MaxLevel;
            if (amount <= 0 || Level >= max) return;
            Xp += amount;
            while (Level < max && Xp >= Need)
            {
                Xp -= Need;
                Level++;
                PendingRewards++;
            }
            if (Level >= max) Xp = 0;
        }

        public bool ConsumePending()
        {
            if (PendingRewards <= 0) return false;
            PendingRewards--;
            return true;
        }
    }

    internal sealed class RewardRoller
    {
        readonly Random random;
        readonly List<Part> poolBuffer = new List<Part>(48);
        readonly List<Part> upgradeBuffer = new List<Part>(24);

        readonly HashSet<Part> blocked = new HashSet<Part>();

        public RewardRoller(int seed, Preparation setup = null)
        {
            random = new Random(seed);
            if (setup != null)
                foreach (var part in Parts.Available)
                    if (setup.IsBlocked(part)) blocked.Add(part);
        }

        public bool Allows(Part part) => !blocked.Contains(part) && IsEligibleReward(part);

        public Part StartingBullet(Part preferred)
        {
            if (Parts.IsBullet(preferred) && Allows(preferred)) return preferred;
            foreach (var part in Parts.Available)
                if (Parts.IsBullet(part) && Allows(part)) return part;
            throw new InvalidOperationException("当前没有可用弹芯");
        }

        public static bool IsEligibleReward(Part kind)
        {
            var catalog = GameDataCatalog.Current;
            return catalog.HasPart(kind) && catalog.GetPart(kind).InRewardPool;
        }

        // Each remaining item contributes its rarity weight, including in a preferred pool.
        int DrawIndex()
        {
            ref readonly var economy = ref GameDataCatalog.Current.Economy;
            long total = 0;
            foreach (var part in poolBuffer)
                total += economy.RewardWeight(Parts.Rarity(part));

            double ticket = random.NextDouble() * total;
            for (int i = 0; i < poolBuffer.Count; i++)
            {
                ticket -= economy.RewardWeight(Parts.Rarity(poolBuffer[i]));
                if (ticket < 0) return i;
            }
            throw new InvalidOperationException("奖励池为空或权重无效");
        }

        public Part[] Roll(int count, Part[] preferred = null)
        {
            var available = Parts.Available;
            if (count < 1 || count > available.Count - blocked.Count)
                throw new ArgumentOutOfRangeException(nameof(count));

            poolBuffer.Clear();
            if (preferred != null)
            {
                for (int i = 0; i < preferred.Length; i++)
                {
                    var kind = preferred[i];
                    if (Allows(kind) && !poolBuffer.Contains(kind))
                        poolBuffer.Add(kind);
                }
            }

            var choices = new Part[count];
            for (int i = 0; i < choices.Length; i++)
            {
                if (poolBuffer.Count == 0)
                {
                    for (int k = 0; k < available.Count; k++)
                    {
                        var kind = available[k];
                        if (!blocked.Contains(kind) && Array.IndexOf(choices, kind, 0, i) < 0)
                            poolBuffer.Add(kind);
                    }
                }
                int index = DrawIndex();
                choices[i] = poolBuffer[index];
                poolBuffer.RemoveAt(index);
            }
            return choices;
        }

        // An empty pool cancels the attempt. A null result with a valid pool is a failed roll.
        public bool TryRollShopMerge(ChainItem first, double chance, out ChainItem result)
        {
            result = null;
            bool bullet = Parts.IsBullet(first.Kind);
            poolBuffer.Clear();
            foreach (var part in Parts.Available)
                if (Allows(part) && Parts.IsBullet(part) == bullet) poolBuffer.Add(part);
            if (poolBuffer.Count == 0) return false;
            if (random.NextDouble() < chance)
                result = new ChainItem(poolBuffer[DrawIndex()]) { Level = first.Level + 1 };
            return true;
        }

        public Part[] RollChest(Part[] preferred = null)
        {
            ref readonly var ec = ref GameDataCatalog.Current.Economy;
            var choices = Roll(ec.ChestPartOffers, preferred);
            var available = Parts.Available;
            int step = Math.Max(1, ec.ChestRarityStep);

            for (int i = 0; i < choices.Length; i++)
            {
                var rarity = Parts.Rarity(choices[i]);
                if (rarity == PartRarity.Epic || rarity == PartRarity.Ammo) continue;
                int targetRank = Math.Min((int)PartRarity.Epic, (int)rarity + step);
                var nextRarity = (PartRarity)targetRank;
                upgradeBuffer.Clear();
                for (int k = 0; k < available.Count; k++)
                {
                    var part = available[k];
                    if (!blocked.Contains(part) && Parts.Rarity(part) == nextRarity && Array.IndexOf(choices, part) < 0)
                        upgradeBuffer.Add(part);
                }
                if (upgradeBuffer.Count > 0)
                    choices[i] = upgradeBuffer[random.Next(upgradeBuffer.Count)];
            }
            return choices;
        }
    }
}
