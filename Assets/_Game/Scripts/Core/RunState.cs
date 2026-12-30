using System;
using S.Core.Balance;
using S.Core.Inventory;
using S.Core.Progression;

namespace S.Core
{
    public readonly struct BagReplacement
    {
        public readonly int Index;
        readonly ChainItem item;
        readonly int level;
        public BagReplacement(int index, ChainItem expected)
        {
            Index = index;
            item = expected;
            level = expected?.Level ?? 0;
        }
        internal bool Matches(ChainItem[] bag) => (uint)Index < bag.Length &&
            item != null && bag[Index] == item && item.Level == level;
    }

    public sealed class RunState
    {
        readonly InventoryGrid inventory;
        readonly ExperienceTracker experience;
        readonly RewardRoller roller;

        public ChainItem[] Equipment => inventory.Equipment;
        public ChainItem[] Bag => inventory.Bag;
        public static int MaxLevel => GameDataCatalog.Current.Economy.MaxLevel;
        public int Level => experience.Level;
        public int Xp => experience.Xp;
        public int Pending => experience.PendingRewards;
        public int Need => experience.Need;
        public int WaterPoints { get; private set; }
        public int ActiveSlots => inventory.ActiveSlots;
        public int Slots => inventory.TotalSlots;
        public int FreeBagSlots => inventory.FreeBagSlots;

        public RunState(int seed, int bagCapacity = -1, int startingLevel = 1, Preparation setup = null)
        {
            int cap = bagCapacity < 0 ? GameDataCatalog.Current.Economy.BagCapacity : bagCapacity;
            roller = new RewardRoller(seed, setup);
            inventory = new InventoryGrid(cap, StartingBullet(GameDataCatalog.Current.GetWeapon(Part.DewCore).DefaultAmmo));
            experience = new ExperienceTracker(startingLevel);
        }

        internal int MergeAttempts => shopMergeAttempts;

        internal void RestoreProgress(int xp, int pending, int water, int fusion, int attempts)
        {
            experience.Restore(xp, pending);
            WaterPoints = water;
            FusionCharges = fusion;
            shopMergeAttempts = attempts;
        }

        public bool Allows(Part kind) => roller.Allows(kind);
        public Part StartingBullet(Part preferred) => roller.StartingBullet(preferred);

        internal ChainItem[] RestoreRack(ChainItem[] rack, Part frame) => inventory.RestoreRack(rack, frame);
        internal void EquipRack(ChainItem[] rack, Part frame) => inventory.EquipRack(rack, frame);
        internal void SetPracticeTier(int level) => inventory.SetPracticeTier(level);
        public void UseSlots(int count) => inventory.UseSlots(count);
        public ChainItem At(int i) => inventory.At(i);
        public int FusionCharges { get; private set; }
        internal void GrantFusion() => FusionCharges++;

        public bool TryFuse(int primary, int donor)
        {
            if (FusionCharges <= 0 || !inventory.TryFuse(primary, donor)) return false;
            FusionCharges--;
            return true;
        }

        public bool Move(int from, int to) => inventory.Move(from, to);
        public bool Discard(int slotIndex) => inventory.Discard(slotIndex);

        public static int Overflow(ChainItem[] rack, Part frame) => InventoryGrid.Overflow(rack, frame);
        public ChainItem[] TransferRack(ChainItem[] oldRack, Part frame) => inventory.TransferRack(oldRack, frame);

        public void AwardWater(int amount)
        {
            if (amount > 0) WaterPoints += amount;
        }

        internal bool SpendWater(int amount)
        {
            if (amount < 0 || WaterPoints < amount) return false;
            WaterPoints -= amount;
            return true;
        }

        public void AddXp(int amount) => experience.AddXp(amount);
        public Part[] Roll(int count = 3, Part[] preferred = null) => roller.Roll(count, preferred);
        public Part[] RollChest(Part[] preferred = null) => roller.RollChest(preferred);

        public bool TakeReward(Part choice)
        {
            if (Pending == 0 || !StoreReward(choice)) return false;
            experience.ConsumePending();
            return true;
        }

        public bool StoreReward(Part choice)
        {
            if (!Allows(choice)) return false;
            return inventory.StoreInFirstFreeBagSlot(choice);
        }

        public bool StoreBossPair(Part a, Part b, BagReplacement[] replace) =>
            a != b && Allows(a) && Allows(b) &&
            inventory.StorePair(a, b, replace);

        public void SkipReward() => experience.ConsumePending();

        // All shops in the same run share the attempt counter.
        int shopMergeAttempts;

        public sealed class ShopStock
        {
            public static int RefreshCost => GameDataCatalog.Current.Economy.ShopRefreshCost;

            readonly RunState run;
            readonly bool[] sold;
            readonly Part[] parts;

            public ShopStock(RunState owner)
            {
                run = owner;
                int slotCount = Math.Max(1, GameDataCatalog.Current.Economy.ShopSlots);
                sold = new bool[slotCount];
                parts = run.Roll(slotCount);
            }

            [Serializable]
            internal struct Snapshot
            {
                public Part[] parts;
                public bool[] sold;
            }

            internal Snapshot Capture() => new Snapshot { parts = parts, sold = sold };

            internal ShopStock(RunState owner, Snapshot saved)
            {
                run = owner;
                parts = Array.ConvertAll(saved.parts, Parts.RestoreItem);
                sold = saved.sold;
            }

            public int Count => parts.Length;
            public bool SoldOut => Array.IndexOf(sold, false) < 0;
            public Part Item(int slot) => parts[slot];
            public bool Sold(int slot) => sold[slot];
            static int PriceOf(Part kind) => GameDataCatalog.Current.GetShopPrice(Parts.Rarity(kind));
            public int Price(int slot) => PriceOf(parts[slot]);

            public int MergeAttempts => run.shopMergeAttempts;
            public int RefundPercent => GameDataCatalog.Current.Economy.ShopMergeRefundPct;
            public double MergeChance
            {
                get
                {
                    ref readonly var ec = ref GameDataCatalog.Current.Economy;
                    return MergeAttempts == 0 ? ec.ShopMergeFirstPct / 100d :
                        ec.ShopMergeSecondPct / 100d * Math.Pow(ec.ShopMergeDecayPct / 100d, MergeAttempts - 1);
                }
            }

            public bool PreviewMerge(BagReplacement[] slots, out int refund)
            {
                refund = 0;
                if (!run.inventory.CanMergeThree(slots)) return false;
                long total = 0;
                foreach (var slot in slots) total += PriceOf(run.Bag[slot.Index].Kind);
                refund = (int)(total * RefundPercent / 100);
                return true;
            }

            // A committed failure consumes all three inputs and pays the previewed refund.
            public bool TryMerge(BagReplacement[] slots, out ChainItem result, out int water)
            {
                result = null;
                water = 0;
                if (!PreviewMerge(slots, out int refund)) return false;
                var first = run.Bag[slots[0].Index];
                if (!run.roller.TryRollShopMerge(first, MergeChance, out var rolled) ||
                    !run.inventory.TryMergeThree(slots, rolled)) return false;
                run.shopMergeAttempts++;
                result = rolled;
                if (result == null)
                {
                    water = refund;
                    run.AwardWater(water);
                }
                return true;
            }

            public bool Buy(int slot)
            {
                if (slot < 0 || slot >= Count || sold[slot]) return false;
                int price = Price(slot);
                if (run.WaterPoints < price || !run.StoreReward(parts[slot])) return false;
                run.SpendWater(price);
                sold[slot] = true;
                return true;
            }

            public bool Refresh()
            {
                int cost = RefreshCost;
                if (SoldOut || run.WaterPoints < cost) return false;
                var choices = run.Roll(parts.Length);
                for (int i = 0; i < parts.Length; i++)
                    if (!sold[i]) parts[i] = choices[i];
                run.SpendWater(cost);
                return true;
            }
        }
    }
}
