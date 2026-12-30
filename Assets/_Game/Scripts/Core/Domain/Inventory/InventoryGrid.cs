using System;

namespace S.Core.Inventory
{
    internal sealed class InventoryGrid
    {
        public ChainItem[] Equipment { get; private set; } = new ChainItem[12];
        public ChainItem[] Bag { get; }
        public int ActiveSlots { get; private set; } = 12;
        public int TotalSlots => Equipment.Length + Bag.Length;

        public InventoryGrid(int bagCapacity, Part initialAmmo = Part.DewCore)
        {
            Bag = new ChainItem[bagCapacity];
            Equipment[0] = new ChainItem(initialAmmo);
        }

        public int FreeBagSlots
        {
            get
            {
                int free = 0;
                for (int i = 0; i < Bag.Length; i++)
                    if (Bag[i] == null) free++;
                return free;
            }
        }

        public void EquipRack(ChainItem[] rack, Part frame)
        {
            Equipment = rack;
            UseSlots(GunStats.For(frame).Slots);
            ReturnOverflow(Equipment, ActiveSlots);
        }

        public void UseSlots(int count)
        {
            ActiveSlots = count;
            if (HasActiveBullet()) return;
            int bullet = FindBullet(Equipment, count, Equipment.Length);
            if (bullet >= 0)
                (Equipment[count - 1], Equipment[bullet]) = (Equipment[bullet], Equipment[count - 1]);
        }

        bool HasActiveBullet() => FindBullet(Equipment, 0, ActiveSlots) >= 0;

        static int FindBullet(ChainItem[] array, int start, int end)
        {
            for (int i = start; i < end && i < array.Length; i++)
                if (array[i] != null && Parts.IsBullet(array[i].Kind)) return i;
            return -1;
        }

        bool IsLocked(int i) => i >= ActiveSlots && i < Equipment.Length;

        public ChainItem At(int i) => i < Equipment.Length ? Equipment[i] : Bag[i - Equipment.Length];

        void Put(int i, ChainItem item)
        {
            if (i < Equipment.Length) Equipment[i] = item;
            else Bag[i - Equipment.Length] = item;
        }

        public bool StoreInFirstFreeBagSlot(Part kind)
        {
            int cell = Array.IndexOf(Bag, null);
            if (cell < 0) return false;
            Bag[cell] = new ChainItem(kind);
            return true;
        }

        public bool StorePair(Part a, Part b, BagReplacement[] replace)
        {
            if (replace == null || replace.Length != Math.Max(0, 2 - FreeBagSlots)) return false;
            int first = Array.IndexOf(Bag, null);
            int second = first < 0 ? -1 : Array.IndexOf(Bag, null, first + 1);
            foreach (var slot in replace)
            {
                if (!slot.Matches(Bag)) return false;
                if (first < 0) first = slot.Index;
                else second = slot.Index;
            }
            if (first < 0 || second < 0 || first == second) return false;
            var left = new ChainItem(a);
            var right = new ChainItem(b);
            Bag[first] = left;
            Bag[second] = right;
            return true;
        }

        internal bool CanMergeThree(BagReplacement[] slots)
        {
            if (practice || slots == null || slots.Length != 3) return false;
            foreach (var slot in slots)
                if (!slot.Matches(Bag)) return false;
            var first = Bag[slots[0].Index];
            var second = Bag[slots[1].Index];
            var third = Bag[slots[2].Index];
            return second != third && ItemFusion.CanUseInShop(first) &&
                ItemFusion.CanUseInShop(second, first) && ItemFusion.CanUseInShop(third, first);
        }

        internal bool TryMergeThree(BagReplacement[] slots, ChainItem result)
        {
            if (!CanMergeThree(slots)) return false;
            Bag[slots[0].Index] = result;
            Bag[slots[1].Index] = Bag[slots[2].Index] = null;
            ReturnOverflow(Equipment, ActiveSlots);
            return true;
        }

        // Practice slots are reusable templates. Only the active rack ever changes on transfer.
        bool practice;
        internal void SetPracticeTier(int level)
        {
            if (Bag.Length != Parts.Count || level < 1 || level > ItemFusion.MaxLevel)
                throw new ArgumentOutOfRangeException(nameof(level));
            practice = true;
            for (int i = 0; i < Bag.Length; i++)
                Bag[i] = new ChainItem(Parts.Available[i]) { Level = level };
        }

        bool TransferPractice(int from, int to)
        {
            bool take = from >= Equipment.Length;
            int slot = take ? to : from;
            if (slot >= ActiveSlots) return false;
            var original = Equipment[slot];
            var source = At(from);
            Equipment[slot] = take ? new ChainItem(source.Kind) { Level = source.Level } : null;
            if (HasActiveBullet()) return true;
            Equipment[slot] = original;
            return false;
        }

        public bool TryFuse(int primary, int donor)
        {
            if (practice || primary == donor || (uint)primary >= TotalSlots || (uint)donor >= TotalSlots ||
                IsLocked(primary) || IsLocked(donor)) return false;
            var a = At(primary);
            var b = At(donor);
            if (a == null || b == null || a == b || a.InheritedKind.HasValue || b.InheritedKind.HasValue)
                return false;
            Put(donor, null);
            if (!HasActiveBullet())
            {
                Put(donor, b);
                return false;
            }
            Put(primary, new ChainItem(a, b));
            ReturnOverflow(Equipment, ActiveSlots);
            return true;
        }

        public bool Move(int from, int to)
        {
            if (from < 0 || to < 0 || from >= TotalSlots || to >= TotalSlots || from == to || IsLocked(from) || IsLocked(to))
                return false;
            var a = At(from);
            var b = At(to);
            if (a == null) return false;
            if (practice && (from >= Equipment.Length || to >= Equipment.Length))
                return TransferPractice(from, to);
            bool fuse = ItemFusion.CanMerge(a, b);
            Put(from, fuse ? null : b);
            Put(to, fuse ? b : a);
            if (!HasActiveBullet())
            {
                Put(from, a);
                Put(to, b);
                return false;
            }
            if (fuse) b.Level++;
            ReturnOverflow(Equipment, ActiveSlots);
            return true;
        }

        public bool Discard(int slotIndex)
        {
            if (practice || slotIndex < Equipment.Length || slotIndex >= TotalSlots) return false;
            int bagIndex = slotIndex - Equipment.Length;
            if (Bag[bagIndex] == null) return false;
            Bag[bagIndex] = null;
            ReturnOverflow(Equipment, ActiveSlots);
            return true;
        }

        public static int Overflow(ChainItem[] rack, Part frame)
        {
            int nonNull = 0;
            for (int i = 0; i < rack.Length; i++)
                if (rack[i] != null) nonNull++;
            return Math.Max(0, nonNull - GunStats.For(frame).Slots);
        }

        public ChainItem[] TransferRack(ChainItem[] oldRack, Part frame)
        {
            if (Overflow(oldRack, frame) > FreeBagSlots) return null;
            return PackRack(oldRack, GunStats.For(frame).Slots);
        }

        // Old saves can have items in all twelve slots. Preserve intentional gaps
        // when the saved layout already fits the current frame.
        internal ChainItem[] RestoreRack(ChainItem[] rack, Part frame)
        {
            int capacity = GunStats.For(frame).Slots;
            for (int i = capacity; i < rack.Length; i++)
                if (rack[i] != null) return PackRack(rack, capacity);
            return rack;
        }

        // If a legacy save has a full bag, retain the excess in the serialized
        // inactive tail until space opens. Those slots never affect firing.
        void ReturnOverflow(ChainItem[] rack, int capacity)
        {
            for (int i = capacity; i < rack.Length; i++)
            {
                if (rack[i] == null) continue;
                int free = Array.IndexOf(Bag, null);
                if (free < 0) return;
                Bag[free] = rack[i];
                rack[i] = null;
            }
        }

        ChainItem[] PackRack(ChainItem[] oldRack, int capacity)
        {
            var rack = new ChainItem[oldRack.Length];
            int write = 0;
            foreach (var item in oldRack)
                if (item != null) rack[write++] = item;

            if (FindBullet(rack, 0, capacity) < 0)
            {
                int round = FindBullet(rack, capacity, write);
                if (round >= 0)
                    (rack[capacity - 1], rack[round]) = (rack[round], rack[capacity - 1]);
            }
            ReturnOverflow(rack, capacity);
            return rack;
        }
    }
}
