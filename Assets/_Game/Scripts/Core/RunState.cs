using System;

namespace S.Core
{
    public sealed class RunState
    {
        public ChainItem[] Equipment { get; private set; } = new ChainItem[12];
        public readonly ChainItem[] Bag;

        internal void EquipRack(ChainItem[] rack, Part frame)
        {
            Equipment = rack;
            UseSlots(GunStats.For(frame).Slots);
        }
        readonly Random random;
        public const int MaxLevel = 20;
        public int Level { get; private set; }
        public int WaterPoints { get; private set; }
        public void AwardWater(int amount)
        {
            if (amount > 0) WaterPoints += amount;
        }

        public sealed class ShopStock
        {
            public const int RefreshCost = 8;
            const int Slots = 5;
            readonly RunState run;
            readonly bool[] sold = new bool[Slots];
            Part[] parts;

            public ShopStock(RunState owner)
            {
                run = owner;
                parts = run.Roll(Slots);
            }

            public int Count => parts.Length;
            public bool SoldOut => Array.IndexOf(sold, false) < 0;
            public Part Item(int slot) => parts[slot];
            public bool Sold(int slot) => sold[slot];
            public int Price(int slot)
            {
                switch (Parts.Rarity(parts[slot]))
                {
                    case PartRarity.Fine: return 27;
                    case PartRarity.Rare: return 42;
                    case PartRarity.Epic: return 63;
                    case PartRarity.Ammo: return 36;
                    default: return 18;
                }
            }

            public bool Buy(int slot)
            {
                if (slot < 0 || slot >= Count || sold[slot]) return false;
                int price = Price(slot);
                if (run.WaterPoints < price || !run.StoreReward(parts[slot])) return false;
                run.WaterPoints -= price;
                sold[slot] = true;
                return true;
            }

            public bool Refresh()
            {
                if (SoldOut || run.WaterPoints < RefreshCost) return false;
                var choices = run.Roll(Slots);
                for (int i = 0; i < Slots; i++)
                    if (!sold[i]) parts[i] = choices[i];
                run.WaterPoints -= RefreshCost;
                return true;
            }
        }

        public int Xp { get; private set; }
        public int Pending { get; private set; }
        public int Need => 2 * Level * Level + 5 * Level + 8;
        public RunState(int seed, int bagCapacity = 15, int startingLevel = 1)
        {
            Level = Math.Clamp(startingLevel, 1, MaxLevel);
            Bag = new ChainItem[bagCapacity];
            random = new Random(seed);
            Equipment[0] = new ChainItem(Part.DewCore);
        }
        public void AddXp(int amount)
        {
            if (amount <= 0 || Level == MaxLevel) return;
            Xp += amount;
            while (Level < MaxLevel && Xp >= Need)
            {
                Xp -= Need;
                Level++;
                Pending++;
            }
            if (Level == MaxLevel) Xp = 0;
        }
        public Part[] Roll(int count = 3, Part[] preferred = null)
        {
            if (count < 1 || count > Parts.Count) throw new ArgumentOutOfRangeException(nameof(count));
            var pool = new System.Collections.Generic.List<Part>();
            if (preferred != null)
                foreach (var kind in preferred)
                    if (IsReward(kind) && !pool.Contains(kind)) pool.Add(kind);
            var choices = new Part[count];
            for (int i = 0; i < choices.Length; i++)
            {
                if (pool.Count == 0)
                    foreach (var kind in Parts.Available)
                        if (Array.IndexOf(choices, kind, 0, i) < 0) pool.Add(kind);
                int index = random.Next(pool.Count);
                choices[i] = pool[index];
                pool.RemoveAt(index);
            }
            return choices;
        }
        public Part[] RollChest(Part[] preferred = null)
        {
            var choices = Roll(4, preferred);
            for (int i = 0; i < choices.Length; i++)
            {
                var rarity = Parts.Rarity(choices[i]);
                if (rarity == PartRarity.Epic || rarity == PartRarity.Ammo) continue;
                var next = rarity + 1;
                var candidates = new System.Collections.Generic.List<Part>();
                foreach (var part in Parts.Available)
                    if (Parts.Rarity(part) == next && Array.IndexOf(choices, part) < 0)
                        candidates.Add(part);
                choices[i] = candidates[random.Next(candidates.Count)];
            }
            return choices;
        }

        public int FreeBagSlots => Array.FindAll(Bag, item => item == null).Length;

        public static int Overflow(ChainItem[] rack, Part frame) =>
            Math.Max(0, Array.FindAll(rack, item => item != null).Length - GunStats.For(frame).Slots);

        public ChainItem[] TransferRack(ChainItem[] oldRack, Part frame)
        {
            if (Overflow(oldRack, frame) > FreeBagSlots) return null;
            int capacity = GunStats.For(frame).Slots;
            var packed = Array.FindAll(oldRack, item => item != null);
            var rack = new ChainItem[oldRack.Length];
            Array.Copy(packed, rack, Math.Min(capacity, packed.Length));
            // Keep the weapon usable if its only round was near the end of the old chain.
            if (!Array.Exists(rack, item => item != null && Parts.IsBullet(item.Kind)))
            {
                int round = Array.FindIndex(packed, item => Parts.IsBullet(item.Kind));
                if (round >= capacity)
                    (rack[capacity - 1], packed[round]) = (packed[round], rack[capacity - 1]);
            }
            for (int i = capacity; i < packed.Length; i++)
                Bag[Array.IndexOf(Bag, null)] = packed[i];
            return rack;
        }

        public bool TakeReward(Part choice)
        {
            if (Pending == 0 || !StoreReward(choice)) return false;
            Pending--;
            return true;
        }

        public bool StoreReward(Part choice)
        {
            if (!IsReward(choice)) return false;
            int cell = Array.IndexOf(Bag, null);
            if (cell < 0) return false;
            Bag[cell] = new ChainItem(choice);
            return true;
        }
        public void SkipReward() { if (Pending > 0) Pending--; }

        static bool IsReward(Part kind) => kind != Part.LongRange && Enum.IsDefined(typeof(Part), kind);
        public int ActiveSlots { get; private set; } = 12;

        public void UseSlots(int count)
        {
            ActiveSlots = count;
            if (Array.FindIndex(Equipment,0,count,x => x != null && Parts.IsBullet(x.Kind)) >= 0) return;
            int bullet = Array.FindIndex(Equipment,count,x => x != null && Parts.IsBullet(x.Kind));
            if (bullet >= 0)
                (Equipment[count-1],Equipment[bullet]) = (Equipment[bullet],Equipment[count-1]);
        }
        bool Locked(int i) => i >= ActiveSlots && i < Equipment.Length;
        public int Slots => Equipment.Length + Bag.Length;
        public ChainItem At(int i) => i < Equipment.Length ? Equipment[i] : Bag[i - Equipment.Length];
        void Put(int i, ChainItem item)
        {
            if (i < Equipment.Length) Equipment[i] = item;
            else Bag[i - Equipment.Length] = item;
        }
        // Moving onto a matching item fuses at the destination. Keep one usable bullet equipped.
        public bool Move(int from, int to)
        {
            if (from < 0 || to < 0 || from >= Slots || to >= Slots || from == to || Locked(from) || Locked(to)) return false;
            var a = At(from);
            var b = At(to);
            if (a == null) return false;
            bool fuse = ItemFusion.CanMerge(a, b);
            Put(from, fuse ? null : b);
            Put(to, fuse ? b : a);
            if (Array.FindIndex(Equipment,0,ActiveSlots,x => x != null && Parts.IsBullet(x.Kind)) < 0)
            {
                Put(from, a); Put(to, b); return false;
            }
            if (fuse) b.Level++;
            return true;
        }
    }
}
