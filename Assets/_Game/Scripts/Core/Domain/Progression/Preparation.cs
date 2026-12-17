using System;
using System.Collections.Generic;
using S.Core.Balance;

namespace S.Core.Progression
{
    [Flags]
    public enum MagicItem { None = 0, Purse = 1, Sprout = 2, Prism = 4, Bell = 8 }

    public sealed class Preparation
    {
        public static readonly IReadOnlyList<MagicItem> Items = Array.AsReadOnly(new[]
            { MagicItem.Purse, MagicItem.Sprout, MagicItem.Prism, MagicItem.Bell });

        public static string Name(MagicItem item) => item switch
        {
            MagicItem.Purse => "潮汐钱袋",
            MagicItem.Sprout => "常青芽",
            MagicItem.Prism => "星露棱镜",
            MagicItem.Bell => "守夜铃",
            _ => throw new ArgumentOutOfRangeException(nameof(item))
        };

        public static string Effect(MagicItem item) => item switch
        {
            MagicItem.Purse => "每开启一个精英宝箱，额外获得 20 水源",
            MagicItem.Sprout => "每击败 20 个敌人，恢复 8% 生命上限",
            MagicItem.Prism => "拾取经验时，经验值增加 25%",
            MagicItem.Bell => "每张地图抵挡第一次伤害",
            _ => throw new ArgumentOutOfRangeException(nameof(item))
        };

        public static string Condition(MagicItem item) => item switch
        {
            MagicItem.Purse => "初始解锁",
            MagicItem.Sprout => "单局击败 60 个敌人",
            MagicItem.Prism => "击败精英",
            MagicItem.Bell => "击败地图首领",
            _ => throw new ArgumentOutOfRangeException(nameof(item))
        };

        readonly HashSet<Part> blocked = new HashSet<Part>();
        public int BlockedCount => blocked.Count;
        public bool IsBlocked(Part part) => blocked.Contains(part);
        public MagicItem Unlocked { get; private set; } = MagicItem.Purse;
        public MagicItem Equipped { get; private set; } = MagicItem.Purse;
        // Flat bonus in metres, supplied by out-of-run progression.
        public float PickupRadiusBonus { get; private set; }
        public void SetPickupRadiusBonus(float metres)
        {
            PickupRadiusBonus = metres > 0f && !float.IsInfinity(metres) ? metres : 0f;
        }

        public bool Carries(MagicItem item) => (Equipped & item) != 0;
        public bool Has(MagicItem item) => (Unlocked & item) != 0;
        public bool Full => ((int)Equipped & ((int)Equipped - 1)) != 0;

        public Preparation(MagicItem unlocked = MagicItem.Purse, MagicItem equipped = MagicItem.Purse)
        {
            Equipped = MagicItem.None;
            foreach (var item in Items)
            {
                if ((item & unlocked) != 0) Unlocked |= item;
                if (Has(item) && (item & equipped) != 0 && !Full) Equipped |= item;
            }
            if (Equipped == MagicItem.None) Equipped = MagicItem.Purse;
        }

        public bool TryToggle(MagicItem item)
        {
            if (!Has(item) || ((int)item & ((int)item - 1)) != 0 || Equipped == item || (!Carries(item) && Full))
                return false;
            Equipped ^= item;
            return true;
        }

        public bool RecordKill(int kills, bool elite, bool boss)
        {
            var before = Unlocked;
            if (kills >= 60) Unlocked |= MagicItem.Sprout;
            if (elite && !boss) Unlocked |= MagicItem.Prism;
            if (boss) Unlocked |= MagicItem.Bell;
            return Unlocked != before;
        }

        public static int MinimumPool => Math.Max(5, Math.Max(GameDataCatalog.Current.Economy.ShopSlots,
            GameDataCatalog.Current.Economy.ChestPartOffers));

        public bool TryBlock(Part part, bool value)
        {
            if (!value) return blocked.Remove(part);
            if (IsBlocked(part) || !RewardRoller.IsEligibleReward(part) ||
                Parts.Count - blocked.Count <= MinimumPool) return false;
            if (Parts.IsBullet(part))
            {
                bool other = false;
                foreach (var p in Parts.Available)
                    if (p != part && !IsBlocked(p) && Parts.IsBullet(p)) { other = true; break; }
                if (!other) return false;
            }
            return blocked.Add(part);
        }
    }
}
