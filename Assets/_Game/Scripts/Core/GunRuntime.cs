using System;
using System.Collections.Generic;
using S.Core.Balance;
using S.Core.Weapons;

namespace S.Core
{
    public enum AttackMode { Single, Burst3, SemiAuto, FullAuto, Charge }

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
        public int SummonPellets;
        public bool Positive;
        public float Lightning, Blast, Burn, Freeze, Plague, ReturnDamage;
        public ShotLink[] Links;

        public Shot ForPellet(int index)
        {
            var pellet = this;
            if (index > 0) pellet.Damage *= SidePelletScale;
            if (Kind == Part.Palu) pellet.SummonPellets = Pellets;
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
                return (3f + .5f * (lv - 1)) / (.3f + .1f * (lv - 1));
            }
        }

        public int BeamTicks
        {
            get
            {
                int lv = Math.Clamp(Level, 1, 3);
                int baseTicks = 5;
                float extra = 30f;
                if (GameDataCatalog.Current.TryGetSpecialAmmo(Part.ChargeLaser, lv, out var sp) && sp.MaxCount > 0)
                {
                    baseTicks = sp.MaxCount;
                    extra = sp.ExtraParam;
                }
                return (int)Math.Floor(baseTicks + extra * BeamFraction + .00001f);
            }
        }
    }

    public sealed class ShotLink
    {
        public Shot Right;
        public float DamageScale = 1f, KillChance;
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
        public AttackMode Mode => state.Mode;
        public int ModeCount => state.ModeCount;
        public bool CycleMode() => state.CycleMode();
        public bool SelectMode(AttackMode mode) => state.SelectMode(mode);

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
            state = new WeaponStateMachine(rounds, stats.Reload, GameDataCatalog.Current.GetWeapon(frame).AttackModes);
            CompileInternal(fillAmmo: true);
        }

        public static int AmmoCost(float cost) => (int)Math.Floor(Math.Round((double)cost, 5) + .4);

        public void Refresh() => CompileInternal(fillAmmo: false);

        void CompileInternal(bool fillAmmo)
        {
            state.CancelCharge();
            LoadoutCompiler.Compile(GameDataCatalog.Current, frame, in stats, equipment, resolvedSlots,
                copySources, rounds, affectedSlots, out int capacity, out float reloadSpeed, out float fireRate);
            state.ApplyCompiledStats(capacity, reloadSpeed, fireRate, fillAmmo);
        }

        internal WeaponStateMachine.Snapshot Capture() => state.Capture();
        internal void Restore(WeaponStateMachine.Snapshot saved) => state.Restore(saved);

        public void StartReload() => state.StartReload();
        public void Tick(float dt) => state.Tick(dt);
        public void EndChannel() => state.EndChannel();
        public bool PayBeamTick() => state.PayBeamTick();
        public void CancelCharge() => state.CancelCharge();
        public bool Trigger(bool pressed, bool held, float dt, out Shot shot) => state.Trigger(pressed, held, dt, out shot);
        public bool TryFire(out Shot shot, float cadence = 1f) => state.TryFire(out shot, cadence);
    }
}
