using System;
using System.Text.RegularExpressions;

namespace S.Core.Balance
{
    public readonly struct PartEffectRow
    {
        public readonly Part Part;
        public readonly int Level, Count;
        public readonly PartStackMode StackMode;
        public readonly float DamageMul, CostMul, CostAdd, Chance, Bonus, Value, Radius, Duration, Interval, Limit;

        internal PartEffectRow(Part part, int level, TsvTable.Row row)
        {
            Part = part;
            Level = level;
            StackMode = row.GetEnum<PartStackMode>("stackMode");
            DamageMul = row.GetFloat("damageMul");
            CostMul = row.GetFloat("costMul");
            CostAdd = row.GetFloat("costAdd");
            Count = row.GetInt("count");
            Chance = row.GetFloat("chance");
            Bonus = row.GetFloat("bonus");
            Value = row.GetFloat("value");
            Radius = row.GetFloat("radius");
            Duration = row.GetFloat("duration");
            Interval = row.GetFloat("interval");
            Limit = row.GetFloat("limit");
            row.Require(DamageMul > 0f && CostMul > 0f && Count >= 0 && Chance >= 0f && Chance <= 1f &&
                Radius >= 0f && Duration >= 0f && Interval >= 0f, "id", "效果倍率、次数、概率或时长不合法");
        }
    }

    public sealed class PartTextRow
    {
        static readonly Regex TierValues = new Regex(@"\{([^{}|]+)\|([^{}|]+)\|([^{}|]+)\}", RegexOptions.Compiled);
        static readonly Regex NumberHighlight = new Regex(@"[+−]?\d+(?:\.\d+)?[%°]?", RegexOptions.Compiled);

        public readonly string Id, VerifyName, Tag, Template, SimpleTemplate;
        readonly string[] plain = new string[3], brief = new string[3], briefRich = new string[3];
        readonly string[] highlighted = new string[3];

        public PartTextRow(string id, string verifyName, string tag, string template, string simpleTemplate)
        {
            Id = id; VerifyName = verifyName; Tag = tag; Template = template; SimpleTemplate = simpleTemplate;
            for (int level = 1; level <= 3; level++)
            {
                int tier = level;
                string expanded = TierValues.Replace(template, m => m.Groups[tier].Value);
                plain[level - 1] = expanded;
                brief[level - 1] = TierValues.Replace(simpleTemplate, m => m.Groups[tier].Value);
                briefRich[level - 1] = NumberHighlight.Replace(brief[level - 1], "<color=#943B59>$0</color>");
                highlighted[level - 1] = NumberHighlight.Replace(expanded, "<color=#943B59>$0</color>");
            }
        }

        public string Description(int level, bool detailed = true) => (detailed ? plain : brief)[Math.Clamp(level, 1, 3) - 1];
        public string HighlightedDescription(int level, bool detailed = true) => (detailed ? highlighted : briefRich)[Math.Clamp(level, 1, 3) - 1];
    }

    public readonly struct StatusRow
    {
        public readonly string Id;
        public readonly float BaseDuration, TickInterval, ControlDuration, MoveSpeedScale;
        public readonly int MaxStacks;

        public StatusRow(string id, float baseDuration, float tickInterval, int maxStacks,
            float controlDuration, float moveSpeedScale)
        {
            Id = id; BaseDuration = baseDuration; TickInterval = tickInterval;
            MaxStacks = maxStacks; ControlDuration = controlDuration; MoveSpeedScale = moveSpeedScale;
        }
    }

    public enum PackRole { Melee, Fast, Ranged, Heavy, Bomber, Special, Leader }

    public readonly struct EnemyRow
    {
        public readonly string Id, ModelKey;
        public readonly EnemyArchetypeRole Role;
        public readonly bool Elite, Boss;
        public readonly PackRole PackRole;
        public readonly float KillWeight;
        public readonly int DrawWeight, SpawnCost;
        public readonly float BaseHp, BaseDamage, MoveSpeed, LocomotionPace, CycleMeters, ReachOffset, BomberBlastRadius;
        public readonly float AttackCooldown, StrafeMin, StrafeMax, KnockbackDist;
        public readonly float EnemyShotSpeed, EnemyShotRadius, EnemyShotRange, ShotRecoil;

        public EnemyRow(string id, string modelKey, EnemyArchetypeRole role, bool elite, bool boss,
            int drawWeight, float baseHp, float baseDamage, float moveSpeed, float locomotionPace,
            float reachOffset, float bomberBlastRadius, float attackCooldown, float strafeMin,
            float strafeMax, float knockbackDist, float enemyShotSpeed, float enemyShotRadius, float enemyShotRange, float shotRecoil, float cycleMeters, PackRole packRole, int spawnCost, float killWeight)
        {
            Id = id; ModelKey = modelKey; Role = role; Elite = elite; Boss = boss;
            PackRole = packRole; SpawnCost = spawnCost; KillWeight = killWeight;
            DrawWeight = drawWeight; BaseHp = baseHp; BaseDamage = baseDamage;
            MoveSpeed = moveSpeed; LocomotionPace = locomotionPace; CycleMeters = cycleMeters; ReachOffset = reachOffset;
            BomberBlastRadius = bomberBlastRadius; AttackCooldown = attackCooldown;
            StrafeMin = strafeMin; StrafeMax = strafeMax; KnockbackDist = knockbackDist;
            EnemyShotSpeed = enemyShotSpeed; EnemyShotRadius = enemyShotRadius; EnemyShotRange = enemyShotRange; ShotRecoil = shotRecoil;
        }
    }

    public readonly struct SpawnRuleRow
    {
        public readonly string MapId;
        public readonly bool InMapPool;
        public readonly int BossEliteKills, BossMaxCount;
        public readonly float BossRepeatSeconds, BossStageHpMul, NormalHpThreatBonus;
        public readonly int StartCount, EndCount, StartCap, EndCap;
        public readonly float StartInterval, EndInterval, RampSeconds, HpThreatBonus, DmgThreatBonus;
        public readonly float FirstElite, EliteInterval, BossAt, NearRadius, FarRadius;
        public readonly float TrialHpMul, TrialEliteIntervalMul;

        public SpawnRuleRow(string mapId, int startCount, int endCount, int startCap, int endCap,
            float startInterval, float endInterval, float rampSeconds, float hpThreatBonus,
            float dmgThreatBonus, float firstElite, float eliteInterval, float bossAt,
            float nearRadius, float farRadius, float trialHpMul, float trialEliteIntervalMul,
            bool inMapPool, int bossEliteKills, float bossRepeatSeconds, int bossMaxCount, float bossStageHpMul, float normalHpThreatBonus)
        {
            InMapPool = inMapPool;
            BossEliteKills = bossEliteKills;
            BossRepeatSeconds = bossRepeatSeconds;
            BossMaxCount = bossMaxCount;
            BossStageHpMul = bossStageHpMul;
            NormalHpThreatBonus = normalHpThreatBonus;
            MapId = mapId; StartCount = startCount; EndCount = endCount; StartCap = startCap; EndCap = endCap;
            StartInterval = startInterval; EndInterval = endInterval; RampSeconds = rampSeconds;
            HpThreatBonus = hpThreatBonus; DmgThreatBonus = dmgThreatBonus;
            FirstElite = firstElite; EliteInterval = eliteInterval; BossAt = bossAt;
            NearRadius = nearRadius; FarRadius = farRadius;
            TrialHpMul = trialHpMul; TrialEliteIntervalMul = trialEliteIntervalMul;
        }
    }

    public readonly struct EconomyWorldRow
    {
        public readonly string Id;
        public readonly int MaxLevel, XpQuadA, XpLinearB, XpConstC, BagCapacity, GunLimit, MaxPartLevel;
        public readonly int NormalXp, EliteXp, BossXp, ChestOpenXp;
        public readonly float MagnetDropChance, NormalHeartChance, HeartHealRatio, NormalWaterLowProb;
        public readonly bool EliteGuaranteedHeart;
        public readonly int NormalWaterLow, NormalWaterHigh, EliteWater, BossWater, ChestOpenWater;
        public readonly int ChestPartOffers, ChestRarityStep, ChestMaxQuota;
        public readonly float ShopSpawnInterval;
        public readonly int ShopSlots, ShopRefreshCost, PriceCommon, PriceFine, PriceAmmo, PriceRare, PriceEpic;
        public readonly int ShopMergeFirstPct, ShopMergeSecondPct, ShopMergeDecayPct, ShopMergeRefundPct;
        public readonly float FirstStationMin, FirstStationMax, StationCheckMin, StationCheckMax;
        public readonly float StationWeibullScale, StationWeibullPower, StationGuaranteeAt;

        public readonly int WeightCommon, WeightFine, WeightRare, WeightEpic, WeightAmmo;

        public int RewardWeight(PartRarity rarity) => rarity switch
        {
            PartRarity.Common => WeightCommon,
            PartRarity.Fine => WeightFine,
            PartRarity.Rare => WeightRare,
            PartRarity.Epic => WeightEpic,
            PartRarity.Ammo => WeightAmmo,
            _ => throw new ArgumentOutOfRangeException(nameof(rarity))
        };

        public EconomyWorldRow(string id, int maxLevel, int xpQuadA, int xpLinearB, int xpConstC,
            int bagCapacity, int gunLimit, int maxPartLevel, int normalXp, int eliteXp, int bossXp, int chestOpenXp,
            float magnetDropChance, float normalHeartChance, bool eliteGuaranteedHeart, float heartHealRatio,
            int normalWaterLow, int normalWaterHigh, float normalWaterLowProb, int eliteWater, int bossWater,
            int chestOpenWater, int chestPartOffers, int chestRarityStep, int chestMaxQuota,
            float shopSpawnInterval, int shopSlots, int shopRefreshCost,
            int priceCommon, int priceFine, int priceAmmo, int priceRare, int priceEpic,
            int shopMergeFirstPct, int shopMergeSecondPct, int shopMergeDecayPct, int shopMergeRefundPct,
            float firstStationMin, float firstStationMax, float stationCheckMin, float stationCheckMax,
            float stationWeibullScale, float stationWeibullPower, float stationGuaranteeAt,
            int weightCommon, int weightFine, int weightRare, int weightEpic, int weightAmmo)
        {
            Id = id; MaxLevel = maxLevel; XpQuadA = xpQuadA; XpLinearB = xpLinearB; XpConstC = xpConstC;
            BagCapacity = bagCapacity; GunLimit = gunLimit; MaxPartLevel = maxPartLevel;
            NormalXp = normalXp; EliteXp = eliteXp; BossXp = bossXp; ChestOpenXp = chestOpenXp;
            MagnetDropChance = magnetDropChance;
            NormalHeartChance = normalHeartChance; EliteGuaranteedHeart = eliteGuaranteedHeart;
            HeartHealRatio = heartHealRatio; NormalWaterLow = normalWaterLow; NormalWaterHigh = normalWaterHigh;
            NormalWaterLowProb = normalWaterLowProb; EliteWater = eliteWater; BossWater = bossWater;
            ChestOpenWater = chestOpenWater; ChestPartOffers = chestPartOffers;
            ChestRarityStep = chestRarityStep; ChestMaxQuota = chestMaxQuota;
            ShopSpawnInterval = shopSpawnInterval; ShopSlots = shopSlots; ShopRefreshCost = shopRefreshCost;
            PriceCommon = priceCommon; PriceFine = priceFine; PriceAmmo = priceAmmo;
            PriceRare = priceRare; PriceEpic = priceEpic;
            ShopMergeFirstPct = shopMergeFirstPct; ShopMergeSecondPct = shopMergeSecondPct;
            ShopMergeDecayPct = shopMergeDecayPct; ShopMergeRefundPct = shopMergeRefundPct;
            FirstStationMin = firstStationMin; FirstStationMax = firstStationMax;
            StationCheckMin = stationCheckMin; StationCheckMax = stationCheckMax;
            StationWeibullScale = stationWeibullScale; StationWeibullPower = stationWeibullPower;
            StationGuaranteeAt = stationGuaranteeAt;
            WeightCommon = weightCommon; WeightFine = weightFine; WeightRare = weightRare;
            WeightEpic = weightEpic; WeightAmmo = weightAmmo;
        }
    }

    public sealed class TrialRow
    {
        public readonly string Id, Name, WeaponName, WeaponId, Description;
        public readonly Part Frame;
        public readonly int PartLevel;
        public readonly Part[] Parts;

        public TrialRow(string id, string name, string weaponName, string weaponId, Part frame,
            int partLevel, string description, Part[] parts)
        {
            Id = id; Name = name; WeaponName = weaponName; WeaponId = weaponId;
            Frame = frame; PartLevel = partLevel; Description = description; Parts = parts;
        }
    }
}
