namespace S.Core
{
    public sealed class PlayerDef
    {
        public const float WalkSpeed = 3f, SprintSpeed = 4.35f;
        public const float MaxHp = 100f, SprintTime = .55f, SprintCooldown = 1.4f;
        public const float JumpHeight = 1.3f, HitGrace = .25f;
        public readonly float Gravity = 22f;
    }

    [System.Flags]
    public enum AmmoTags { None = 0, Body = 1, Laser = 2, Projectile = 4, Summon = 8, Sound = 16 }

    public enum Part { Amplifier = 4, Accelerator, Caliber, LongRange, Magazine, QuickReload,
        DewCore, GrenadeCore, FocusCore, HornCore, SeedCore,
        Scatter = 16, Charge, Echo, TwinCast, Alternation, Homing, Guidance, Pierce, Lightning, ReturnShot,
        Orbit, Blast, Burn, Freeze, Gravity, Plague, Overload, Throttle, Area, Concentration, Duration,
        Burst, ImpactRelay, KillRelay, FireRate, Economy, Lifetime, Magnet, ChargeLaser, Palu }

    public enum PartRarity { Common, Fine, Rare, Epic, Ammo }

    public static class Parts
    {
        // Keep serialized IDs stable after retiring the slow-wave core at index 15.
        public static readonly System.Collections.Generic.IReadOnlyList<Part> Available =
            System.Array.AsReadOnly(System.Array.FindAll((Part[])System.Enum.GetValues(typeof(Part)), p => p != Part.LongRange));
        public static int Count => Available.Count;
        static readonly string[] names = { "已移除","已移除","已移除","已移除","威能","急速","极巨化","延程","扩容","速效",
            "露珠芯","水冠芯","聚焦芯","涟音芯","荚籽芯","已移除",
            "散射","蓄力","留声","双色排簧","轮奏","追踪","引导","穿透","跳电","回旋","回环","爆炸","余烬","寒冰",
            "引力弹","毒孢子","超载","节流","广域","集束","长效","积能","谢幕礼","狩","射速","开源","持久","磁力弹","蓄力激光","帕鲁弹" };
        public static string Name(Part id) => names[(int)id];
        public static PartRarity Rarity(Part part)
        {
            switch (part)
            {
                case Part.Caliber:
                case Part.Burn:
                case Part.Overload:
                case Part.Area:
                case Part.Duration:
                case Part.FireRate:
                case Part.Economy:
                case Part.Lifetime:
                    return PartRarity.Fine;
                case Part.Scatter:
                case Part.Charge:
                case Part.Homing:
                case Part.Guidance:
                case Part.Pierce:
                case Part.Lightning:
                case Part.Blast:
                case Part.Plague:
                case Part.Throttle:
                    return PartRarity.Rare;
                case Part.Echo:
                case Part.TwinCast:
                case Part.Alternation:
                case Part.ReturnShot:
                case Part.Orbit:
                case Part.Freeze:
                case Part.Gravity:
                case Part.Burst:
                case Part.ImpactRelay:
                case Part.KillRelay:
                    return PartRarity.Epic;
                case Part.DewCore:
                case Part.GrenadeCore:
                case Part.FocusCore:
                case Part.HornCore:
                case Part.SeedCore:
                case Part.Magnet:
                case Part.ChargeLaser:
                case Part.Palu:
                    return PartRarity.Ammo;
                default: return PartRarity.Common;
            }
        }
        public static bool IsRoundCore(Part id) => id >= Part.DewCore && id <= Part.SeedCore;
        public static bool IsBullet(Part id) => IsRoundCore(id) || id == Part.Gravity || id == Part.Magnet || id == Part.ChargeLaser || id == Part.Palu;
    }

    public sealed class ChainItem
    {
        public readonly Part Kind;
        public int Level { get; internal set; }
        public ChainItem(Part kind) { Kind = kind; Level = 1; }
        public float Strength => 1f + .5f * (Level - 1);
    }
}
