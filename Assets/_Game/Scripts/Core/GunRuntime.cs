using System;
using System.Collections.Generic;
using S.Core.Balance;
using S.Core.Weapons;

namespace S.Core
{

    public readonly struct GunStats
    {
        public readonly int Slots, Magazine;
        public readonly float Damage, Reload, Rate;

        GunStats(int slots, float damage, int magazine, float reload, float rate)
        {
            Slots = slots; Damage = damage; Magazine = magazine; Reload = reload; Rate = rate;
        }

        public static GunStats For(Part nativeCore)
        {
            ref readonly var w = ref GameDataCatalog.Current.GetWeapon(nativeCore);
            return new GunStats(w.Slots, w.BaseDamage, w.Magazine, w.ReloadSeconds, w.FireRate);
        }
    }

    public struct Shot
    {
        public Part Kind, Trajectory, SourceFrame;
        public int Level, Pierce, Pellets, Burst;
        public float Damage, Speed, Radius, Range, RangeBonus, Area, Duration, Spread, OrbitSpeed;
        public float Life, BeamFraction, SidePelletScale;
        internal ShotEffects Effects;
        internal bool Fragment, SplitChild, Returned, Prepaid, FixedAim, PassiveButterfly;
        internal object SplitHost;
        internal bool CanSplit => !Fragment && !SplitChild && Effects?.SplitCount > 0;

        internal Shot ForSplit(float impactDamage, object host)
        {
            // Copy this hit's payload and relay budget, not the whole firing sequence.
            var child = this;
            child.SplitChild = true;
            child.SplitHost = host;
            child.Damage = impactDamage * Effects.SplitRatio;
            child.Burst = child.Pellets = 1;
            child.Progress = null;
            child.TrailKey = null;
            return child;
        }

        internal ShotProgress Progress;
        // Owned by one trigger, shared by its pellets, replays and downstream cores.
        // A flight can restart (return shot, laser burst) without resetting these counts.
        internal int[] RelayUses;
        internal int VisualVariant;
        internal float ReplayDelay, SeekRadius;
        internal object TrailKey;
        internal void StartFlight()
        {
            Progress = Kind == Part.Magnet || ReturnDamage > 0f ? new ShotProgress() : null;
            TrailKey = Effects?.TrailRatio > 0f ? new object() : null;
        }

        // Summon attacks use their own damage ratio, not the carrier's impact
        // multiplier (or the Horn's multiplier for a mushroom wave).
        float summonRatio;
        internal float SummonRate, SummonOrbitSpeed, CarrierScale;
        internal float FromBase(float ratio)
        {
            float scale = summonRatio > 0f ? summonRatio : GameDataCatalog.Current.GetAmmo(Kind, Level).DamageMultiplier;
            return Damage * ratio / scale;
        }

        internal Shot SummonAttack(int id, in SpecialAmmoRow config, bool special = false)
        {
            // Share only immutable compiled effects. The carrier owns the summon
            // slot, relay links, gun volley and mutable flight progress.
            float ratio = special ? config.SecondaryRatio : config.PrimaryRatio;
            // Separate the carrier's base stat from its final multipliers.
            float power = 14f + .4f * BaseDamage;
            var attack = new Shot
            {
                Kind = Kind, Level = Level, SourceFrame = SourceFrame, SummonerId = id,
                Damage = FromBase(ratio) * (power / BaseDamage) / (CarrierScale > 0f ? CarrierScale : 1f),
                summonRatio = ratio, BaseDamage = power,
                Effects = Effects, Burn = Burn, Freeze = Freeze, Plague = Plague,
                Lightning = Lightning, Blast = Blast, Area = Area, Duration = Duration,
                Burst = 1, Pellets = 1, Spread = 1f, SidePelletScale = 1f
            };
            if (Kind != Part.MushroomCore) return attack;

            var db = GameDataCatalog.Current;
            ref readonly var horn = ref db.GetAmmo(Part.HornCore, Level);
            attack.Kind = Part.HornCore;
            attack.Speed = horn.Speed * (Speed / db.GetAmmo(Kind, Level).Speed);
            attack.Life = horn.Lifetime * Duration;
            attack.Range = attack.Speed * attack.Life;
            attack.Radius = horn.BaseRadius * config.EffectRadius * Area;
            attack.Pierce = Pierce;
            attack.Trajectory = Trajectory == Part.Orbit ? default : Trajectory;
            attack.ReturnDamage = ReturnDamage;
            return attack;
        }

        float pierceBonus;
        internal void AfterPierce()
        {
            float bonus = Effects?.PierceBonus ?? 0f;
            if (bonus <= 0f) return;
            // Each enemy adds a share of the shot's unpierced damage, including for unlimited waves.
            Damage *= (1f + pierceBonus + bonus) / (1f + pierceBonus);
            pierceBonus += bonus;
        }
        internal int ChildIndex, StoredIndex;
        internal ChainItem SummonCore;
        internal int SummonerId;
        internal float BaseDamage;
        internal bool IsBeam => Kind == Part.ChargeLaser || Kind == Part.FocusCore;
        public bool Positive;
        public float Lightning, Blast, Burn, Freeze, Plague, ReturnDamage;
        public ShotLink[] Links;

        public Shot ForPellet(int index)
        {
            var pellet = this;
            if (index > 0)
            {
                pellet.Damage *= SidePelletScale;
                // Capped summons do not inherit the spread or burst of the carrier.
                if (SummonCore != null) pellet.CarrierScale *= SidePelletScale;
            }
            pellet.Pellets = 1;
            return pellet;
        }

        public float FocusBurstRatio
        {
            get
            {
                int lv = Math.Clamp(Level, 1, 3);
                var catalog = GameDataCatalog.Current;
                if (catalog.TryGetSpecialAmmo(Part.FocusCore, lv, out var sp))
                {
                    ref readonly var ammo = ref catalog.GetAmmo(Part.FocusCore, lv);
                    if (ammo.DamageMultiplier > 0f) return sp.PrimaryRatio / ammo.DamageMultiplier;
                }
                return 0f;
            }
        }

        public int BeamTicks
        {
            get
            {
                int lv = Math.Clamp(Level, 1, 3);
                if (!GameDataCatalog.Current.TryGetSpecialAmmo(Part.ChargeLaser, lv, out var sp)) return 1;
                return Math.Max(1, (int)Math.Floor((sp.MaxCount + sp.ExtraParam * BeamFraction)
                    * Math.Max(1f, Duration) + .00001f));
            }
        }
    }

    internal sealed class ShotProgress
    {
        public bool Returned, MagnetPaired;
    }

    public sealed class ShotLink
    {
        public Shot Right;
        public float DamageScale = 1f;
        public int BossThreshold, ImpactLimit;
        public bool OnKill => BossThreshold > 0;
        internal int Slot;

        internal bool Available(in Shot parent) => parent.RelayUses != null && parent.RelayUses[Slot] < ImpactLimit;

        internal Shot Emit(in Shot parent)
        {
            parent.RelayUses[Slot]++;
            var child = Right;
            child.RelayUses = parent.RelayUses;
            child.Damage *= DamageScale;
            return child;
        }
    }

    public sealed class GunRuntime
    {
        readonly ChainItem[] equipment;
        readonly ChainItem[] resolvedSlots;
        readonly int[] copySources;
        readonly Part frame;
        readonly GunStats stats;
        readonly CompiledRound[] rounds;
        readonly bool[,] affectedSlots;
        readonly WeaponStateMachine state;

        public int CopySource(int slot) => slot >= 0 && slot < resolvedSlots.Length ? copySources[slot] : -1;
        public bool IsBulletSlot(int slot) => slot >= 0 && slot < rounds.Length && rounds[slot] != null;
        public bool AffectsSlot(int source, int target) =>
            source >= 0 && source < rounds.Length && target >= 0 && target < rounds.Length && affectedSlots[source, target];

        public IReadOnlyList<Shot> ExtraShots => state.ExtraShots;
        public int Capacity => state.Capacity;
        public int Ammo => state.Ammo;
        public int LastFiredSlot => state.LastFiredSlot;
        public float ReloadDuration => state.ReloadDuration;
        public float ReloadLeft => state.ReloadLeft;
        public bool Charging => state.Charging;
        public bool ChargeActive => state.ChargeActive;
        public float ModifierChargeProgress => state.ModifierChargeProgress;
        public float LaserChargeProgress => state.LaserChargeProgress;
        public bool Channeling => state.Channeling;

        public GunRuntime(ChainItem[] equipment, Part nativeCore = Part.DewCore)
        {
            frame = nativeCore;
            stats = GunStats.For(nativeCore);
            this.equipment = equipment;
            int activeCount = Math.Min(equipment.Length, stats.Slots);
            rounds = new CompiledRound[activeCount];
            resolvedSlots = new ChainItem[activeCount];
            copySources = new int[activeCount];
            affectedSlots = new bool[activeCount, activeCount];
            state = new WeaponStateMachine(rounds, frame, GameDataCatalog.Current.GetWeapon(frame));
            CompileInternal(fillAmmo: true);
        }

        public static int AmmoCost(float cost) => Math.Max(1, (int)Math.Ceiling(Math.Round((double)cost, 5)));
        internal WeaponEffects Effects => state.Effects;
        internal int StoredCount => state.StoredCount;
        internal Shot StoredShot(int group, bool pair) => state.StoredShot(group, pair);
        internal void SetStationary(bool stationary) => state.Stationary = stationary;
        internal void Stow() => state.Stow();
        internal void Draw() => state.Draw();
        internal void TickReserve(float dt) => state.TickReserve(dt);
        internal float ReadyRange => state.ReadyRange;
        internal int TakeMeteors() => state.TakeMeteors();
        internal float LuckyBonus => state.LuckyBonus;
        internal void RecordLuckyHit(bool critical) => state.RecordLuckyHit(critical);
        internal float ShieldFromDamage(float damage) => state.ShieldFromDamage(damage);
        internal int TakeFireworks() => state.TakeFireworks();
        internal void Recover(int amount) => state.Recover(amount);
        internal bool LuckyRefund(int amount, float interval) => state.LuckyRefund(amount, interval);

        public void Refresh() => CompileInternal(fillAmmo: false);

        void CompileInternal(bool fillAmmo)
        {
            state.CancelCharge();
            LoadoutCompiler.Compile(GameDataCatalog.Current, frame, in stats, equipment, resolvedSlots,
                copySources, rounds, affectedSlots, out var compiled);
            state.ApplyCompiledStats(compiled, fillAmmo);
        }

        internal WeaponStateMachine.Snapshot Capture() => state.Capture();
        internal void Restore(WeaponStateMachine.Snapshot saved) => state.Restore(saved);

        internal void AutoReload() => state.AutoReload();
        public void StartReload() => state.StartReload();
        public void Tick(float dt) => state.Tick(dt);
        public void EndChannel() => state.EndChannel();
        public bool PayBeamTick() => state.PayBeamTick();
        public void CancelCharge() => state.CancelCharge();
        public bool Trigger(bool pressed, bool held, float dt, out Shot shot) => state.Trigger(pressed, held, dt, out shot);
        public bool TryFire(out Shot shot, float cadence = 1f) => state.TryFire(out shot, cadence);
    }
}
