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

        public RewardRoller(int seed)
        {
            random = new Random(seed);
        }

        public static bool IsEligibleReward(Part kind)
        {
            var catalog = GameDataCatalog.Current;
            return catalog.HasPart(kind) && catalog.GetPart(kind).InRewardPool;
        }

        public Part[] Roll(int count, Part[] preferred = null)
        {
            var available = Parts.Available;
            if (count < 1 || count > available.Count)
                throw new ArgumentOutOfRangeException(nameof(count));

            poolBuffer.Clear();
            if (preferred != null)
            {
                for (int i = 0; i < preferred.Length; i++)
                {
                    var kind = preferred[i];
                    if (IsEligibleReward(kind) && !poolBuffer.Contains(kind))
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
                        if (Array.IndexOf(choices, kind, 0, i) < 0)
                            poolBuffer.Add(kind);
                    }
                }
                int index = random.Next(poolBuffer.Count);
                choices[i] = poolBuffer[index];
                poolBuffer.RemoveAt(index);
            }
            return choices;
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
                    if (Parts.Rarity(part) == nextRarity && Array.IndexOf(choices, part) < 0)
                        upgradeBuffer.Add(part);
                }
                if (upgradeBuffer.Count > 0)
                    choices[i] = upgradeBuffer[random.Next(upgradeBuffer.Count)];
            }
            return choices;
        }
    }
}
