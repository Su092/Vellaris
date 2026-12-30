using System.Collections.Generic;
using S.Core.Balance;

namespace S.Core
{
    public sealed class PlayerDef
    {
        public static float WalkSpeed => GameDataCatalog.Current.Player.WalkSpeed;
        public static float SprintSpeed => GameDataCatalog.Current.Player.SprintSpeed;
        public static float MaxHp => GameDataCatalog.Current.Player.MaxHp;
        public static float SprintTime => GameDataCatalog.Current.Player.SprintTime;
        public static float SprintCooldown => GameDataCatalog.Current.Player.SprintCooldown;
        public static float JumpHeight => GameDataCatalog.Current.Player.JumpHeight;
        public static float HitGrace => GameDataCatalog.Current.Player.HitGrace;
        public float Gravity => GameDataCatalog.Current.Player.Gravity;
    }

    [System.Flags]
    public enum AmmoTags { None = 0, Body = 1, Laser = 2, Projectile = 4, Summon = 8, Sound = 16 }

    public enum Part
    {
        Amplifier = 4, Accelerator, Caliber, LongRange, Magazine, QuickReload,
        DewCore, GrenadeCore, FocusCore, HornCore, SeedCore,
        Scatter = 16, Charge, Echo, TwinCast, Alternation, Homing, Guidance, Pierce, Lightning, ReturnShot,
        Orbit, Blast, Burn, Freeze, Gravity, Plague, Overload, Throttle, Area, Concentration, Duration,
        Burst, ImpactRelay, KillRelay, FireRate, Economy, Lifetime, Magnet, ChargeLaser, Palu,

        // Save files use Part for weapon keys. These IDs are frames only, never inventory items.
        JellyfishFrame = 48, CrescentStaffFrame = 49, LilyBellStaffFrame = 50, LeafFluteFrame = 51,
        VineHornFrame = 52, TwinStarLeafFrame = 53, ButterflyConchFrame = 54,

        Bubble = 55, MoonSlash, Meteor, Lance, TwinLeaf, Butterfly,
        Encore = 61, Trail, Knockback, Pull, Rest, Promote, Volley, Wildfire, Icicle, Conductor, Bounce,
        Lucky, Critical, FarShot, Guard, Overflow, Fireworks, ShortMag, Refill, SwitchRate, Momentum, Steady,
        Split = 83, RamCore = 84, PufferCore = 85, MushroomCore = 86
    }

    public enum PartRarity { Common, Fine, Rare, Epic, Ammo }

    public static class Parts
    {
        public static IReadOnlyList<Part> Available => GameDataCatalog.Current.AvailableParts;
        public static int Count => Available.Count;
        public static string Name(Part id) => GameDataCatalog.Current.GetPartName(id);
        public static PartRarity Rarity(Part part) => GameDataCatalog.Current.GetPart(part).Rarity;
        // These retired IDs can still occur in saved inventories and shop offers. Never reuse them.
        public static Part Migrate(Part id) => id switch
        {
            Part.Accelerator => Part.Homing, Part.LongRange or Part.Lifetime => Part.Duration,
            Part.Charge => Part.Volley, Part.Alternation => Part.TwinCast, Part.Guidance => Part.Homing,
            Part.Area => Part.Caliber, Part.Concentration => Part.Pierce, Part.Economy => Part.Throttle,
            Part.Palu => Part.Butterfly, Part.MoonSlash => Part.MushroomCore, _ => id
        };

        // Disabled Trail remains defined for content compatibility, but never enters a live loadout.
        internal static Part RestoreItem(Part id) => id == Part.Trail ? Part.Blast : Migrate(id);

        public static bool IsFrameOnly(Part id) => (int)id >= (int)Part.JellyfishFrame &&
            (int)id <= (int)Part.ButterflyConchFrame;
        public static bool IsRoundCore(Part id) =>
            GameDataCatalog.Current.HasPart(id) && GameDataCatalog.Current.GetPart(id).IsNativeCore;
        public static bool IsBullet(Part id) =>
            GameDataCatalog.Current.HasPart(id) && GameDataCatalog.Current.GetPart(id).IsBullet;
    }

    public sealed class ChainItem
    {
        public readonly Part Kind;
        public int Level { get; internal set; }
        public Part? InheritedKind { get; }
        public int InheritedLevel { get; }
        public ChainItem(Part kind) { Kind = kind; Level = 1; }
        internal ChainItem(ChainItem primary, ChainItem donor) : this(primary.Kind)
        {
            Level = primary.Level;
            InheritedKind = donor.Kind;
            InheritedLevel = donor.Level;
        }
        public float Strength => 1f + .5f * (Level - 1);
    }
}
