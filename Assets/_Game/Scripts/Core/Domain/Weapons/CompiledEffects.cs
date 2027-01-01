using System;
using System.Collections.Generic;

namespace S.Core
{
    // A shot keeps the bonuses of its own weapon, even if the player switches before impact.
    internal sealed class ShotEffects
    {
        internal float OrbitLifeBonus;
        public float PierceBonus, SpreadDegrees, PullRadius, PullSpeed, PullCooldown, BlastRadius;
        public int SplitCount;
        public float SplitRatio, SplitJitter, SplitRadius;
        public float TrailRadius, TrailRatio, TrailLife, TrailInterval;
        public float Knockback, KnockbackDistance, CollisionDamage;
        public float RefundChance, RefundRatio;
        public float PoisonRadius, PoisonShare, BurnBonus, BurnBlast, BurnRadius;
        public float IceRatio, IceSpeed, IceLife, ChainRadius, BeamBonus, BounceRadius;
        public int IceCount, LightningHops, BeamHops, Bounces;
        public float CriticalChance, FrozenChance, CriticalBonus, RefundCooldown;
        public int CriticalRefund;
        public float NearBonus, NearRange, FarBonus, FarStart, FarEnd, MoveBonus, MoveTime;
        public float GenericBonus;
        public List<float> Encores;

        public float DistanceFactor(float distance)
        {
            float far = FarBonus == 0f ? 0f :
                FarBonus * Math.Clamp((distance - FarStart) / Math.Max(.01f, FarEnd - FarStart), 0f, 1f);
            return 1f + far + (distance <= NearRange ? NearBonus : 0f);
        }
    }

    internal sealed class WeaponEffects
    {
        public int Capacity, FreeCount, Fireworks, Storage;
        public float ReloadSpeed = 1f, FireRate = 1f, Magazine = 1f, CapacityScale = 1f;
        public float FreeBonus, FireworkRatio, FireworkSpeed, FireworkRadius, FireworkLife, StoreDelay, StoreBonus;
        public float SwapBonus, SwapSeconds, ReserveSeconds, SwapRate, SwapRateSeconds;
        public float StandingBonus, StandingChance, Reduction, Duration = 1f, Area = 1f, DamageScale = 1f;
    }
}
