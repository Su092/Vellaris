using System;

namespace S.Core.Balance
{
    public enum PartLogicScope
    {
        Self,
        WholeGunWeapon,
        WholeGunBullets,
        RightBullet,
        AdjacentRight,
        RightTwoBullets,
        UpgradeLeft,
        CopyLeftSlot,
        RelayLeftToRight,
        PairRightTwo
    }

    public enum PartUiScope
    {
        Self,
        RightOne,
        LeftOne,
        RightTwo,
        BothSides,
        WholeGun
    }

    public enum PartStackMode
    {
        Multiply,
        Add,
        Highest,
        Independent,
        Pair,
        Chain
    }

    public enum EnemyArchetypeRole
    {
        Melee = 0,
        Ranged = 1,
        Bomber = 2
    }

    public readonly struct PlayerRow
    {
        public readonly string Id;
        public readonly float MaxHp, WalkSpeed, SprintSpeed, SprintTime, SprintCooldown;
        public readonly float JumpHeight, HitGrace, Gravity, PickupRadius;

        public PlayerRow(string id, float maxHp, float walkSpeed, float sprintSpeed, float sprintTime,
            float sprintCooldown, float jumpHeight, float hitGrace, float gravity, float pickupRadius)
        {
            Id = id; MaxHp = maxHp; WalkSpeed = walkSpeed; SprintSpeed = sprintSpeed;
            SprintTime = sprintTime; SprintCooldown = sprintCooldown; JumpHeight = jumpHeight;
            HitGrace = hitGrace; Gravity = gravity; PickupRadius = pickupRadius;
        }
    }

    public readonly struct WeaponRow
    {
        public readonly string Id, DisplayName, DefaultAmmoId, WeaponAssetKey, RoundAssetKey;
        public readonly bool Enabled;
        public readonly int Slots, Magazine;
        public readonly Part DefaultAmmo;
        public readonly float BaseDamage, ReloadSeconds, FireRate;
        public readonly float PassiveValue, PassiveInterval, PassiveRadius;
        public readonly int PassiveCount;
        public readonly string SimpleTemplate, Template;

        public string FormatEffect(string template) => string.Format(System.Globalization.CultureInfo.InvariantCulture,
            template, Math.Round(PassiveValue * 100, 3), PassiveInterval, PassiveCount, PassiveRadius);
        public readonly System.Collections.Generic.IReadOnlyList<AttackMode> AttackModes;

        public WeaponRow(string id, string displayName, bool enabled, int slots, float baseDamage,
            int magazine, float reloadSeconds, float fireRate, string defaultAmmoId,
            string weaponAssetKey, string roundAssetKey, AttackMode[] attackModes,
            float passiveValue, float passiveInterval, int passiveCount, float passiveRadius,
            string simpleTemplate, string template)
        {
            Id = id; DisplayName = displayName; Enabled = enabled; Slots = slots;
            BaseDamage = baseDamage; Magazine = magazine; ReloadSeconds = reloadSeconds;
            FireRate = fireRate; DefaultAmmoId = defaultAmmoId;
            if (!Enum.TryParse<Part>(defaultAmmoId, out var ammo))
                throw new FormatException($"Weapons.tsv 中 '{id}' 的默认弹芯 '{defaultAmmoId}' 不存在。");
            DefaultAmmo = ammo;
            WeaponAssetKey = weaponAssetKey; RoundAssetKey = roundAssetKey;
            AttackModes = Array.AsReadOnly(attackModes);
            PassiveValue = passiveValue; PassiveInterval = passiveInterval;
            PassiveCount = passiveCount; PassiveRadius = passiveRadius;
            SimpleTemplate = simpleTemplate; Template = template;
        }
    }

    public readonly struct AmmoRow
    {
        public readonly string Id, BehaviorId, SpecialParamId;
        public readonly Part Part;
        public readonly int Level;
        public readonly float DamageMultiplier, Speed, Lifetime, DefaultRange, AmmoCost, BaseRadius;

        public AmmoRow(string id, Part part, int level, float damageMultiplier, float speed,
            float lifetime, float defaultRange, float ammoCost, float baseRadius,
            string behaviorId, string specialParamId)
        {
            Id = id; Part = part; Level = level; DamageMultiplier = damageMultiplier;
            Speed = speed; Lifetime = lifetime; DefaultRange = defaultRange;
            AmmoCost = ammoCost; BaseRadius = baseRadius;
            BehaviorId = behaviorId; SpecialParamId = specialParamId;
        }
    }

    public readonly struct SpecialAmmoRow
    {
        public readonly string Id, Mechanism;
        public readonly float Duration, TickInterval, EffectRadius, PrimaryRatio, SecondaryRatio, ExtraParam;
        public readonly int MaxCount;

        public SpecialAmmoRow(string id, string mechanism, float duration, float tickInterval,
            float effectRadius, float primaryRatio, float secondaryRatio, int maxCount, float extraParam)
        {
            Id = id; Mechanism = mechanism; Duration = duration; TickInterval = tickInterval;
            EffectRadius = effectRadius; PrimaryRatio = primaryRatio; SecondaryRatio = secondaryRatio;
            MaxCount = maxCount; ExtraParam = extraParam;
        }
    }

    public readonly struct PartRow
    {
        public readonly string Id, DisplayName, IconKey, TextKey, DesignId;
        public readonly Part Part;
        public readonly int LegacyEnumId;
        public readonly PartRarity Rarity;
        public readonly bool IsBullet, IsNativeCore, InRewardPool;
        public readonly PartLogicScope LogicScope;
        public readonly PartUiScope UiScope;
        public readonly AmmoTags AmmoTags;

        public PartRow(string id, Part part, int legacyEnumId, string displayName, PartRarity rarity,
            bool isBullet, bool isNativeCore, bool inRewardPool, PartLogicScope logicScope,
            PartUiScope uiScope, AmmoTags ammoTags, string iconKey, string textKey, string designId)
        {
            Id = id; Part = part; LegacyEnumId = legacyEnumId; DisplayName = displayName;
            Rarity = rarity; IsBullet = isBullet; IsNativeCore = isNativeCore;
            InRewardPool = inRewardPool; LogicScope = logicScope; UiScope = uiScope;
            AmmoTags = ammoTags; IconKey = iconKey; TextKey = textKey; DesignId = designId;
        }
    }
}
