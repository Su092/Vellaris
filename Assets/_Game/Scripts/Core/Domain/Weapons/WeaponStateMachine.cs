using System;
using System.Collections.Generic;
using S.Core.Balance;

namespace S.Core.Weapons
{
    internal sealed class WeaponStateMachine
    {
        const float LaserTapDuration = .1f;
        const float ModifierChargeDelay = .3f;

        readonly CompiledRound[] rounds;
        readonly List<Shot> extras = new List<Shot>(2);
        float baseReloadSeconds;
        int cursor, charging = -1, paidTicks, beamFee;
        float cooldown, heldTime, reloadSpeed = 1f, fireRate = 1f;

        public IReadOnlyList<Shot> ExtraShots => extras;
        public int Capacity { get; private set; }
        public int Ammo { get; private set; }
        public int LastFiredSlot { get; private set; }
        public float ReloadDuration { get; private set; }
        public float ReloadLeft { get; private set; }
        public bool Channeling { get; private set; }
        public bool Charging => charging >= 0;

        public WeaponStateMachine(CompiledRound[] rounds, float baseReloadSeconds)
        {
            this.rounds = rounds;
            this.baseReloadSeconds = baseReloadSeconds;
        }

        public void ApplyCompiledStats(int capacity, float newReloadSpeed, float newFireRate, bool fillAmmo = false)
        {
            Capacity = capacity;
            reloadSpeed = newReloadSpeed;
            fireRate = newFireRate;
            Ammo = fillAmmo ? Capacity : Math.Min(Ammo, Capacity);
        }

        int Actual(int i) => rounds[i].Alternate && rounds[i].UseSecond ? rounds[i].Pair : i;

        public bool ChargeActive => Charging && (rounds[Actual(charging)].Shot.Kind == Part.ChargeLaser
            ? heldTime > LaserTapDuration : heldTime >= ModifierChargeDelay);

        public float ModifierChargeProgress => Charging && rounds[Actual(charging)].ChargeBonus > 0f
            ? Math.Max(0f, Math.Min(1f, (heldTime - ModifierChargeDelay) / (1.8f - ModifierChargeDelay))) : 0f;

        public float LaserChargeProgress
        {
            get
            {
                if (!Charging || rounds[Actual(charging)].Shot.Kind != Part.ChargeLaser) return 0f;
                float maxHold = LaserMaxHold(rounds[Actual(charging)].Shot.Level);
                return heldTime > LaserTapDuration ? Math.Min(1f, heldTime / maxHold) : 0f;
            }
        }

        static float LaserMaxHold(int level) =>
            GameDataCatalog.Current.TryGetSpecialAmmo(Part.ChargeLaser, level, out var sp) && sp.Duration > 0f
                ? sp.Duration : 2f;

        public void CancelCharge() { charging = -1; heldTime = 0f; paidTicks = 0; }
        public void EndChannel() => Channeling = false;

        public void StartReload()
        {
            if (ReloadLeft > 0f || Ammo >= Capacity || Charging || Channeling) return;
            ReloadLeft = ReloadDuration = baseReloadSeconds / reloadSpeed;
        }

        public void Tick(float dt)
        {
            cooldown = Math.Max(0f, cooldown - dt);
            if (ReloadLeft <= 0f) return;
            ReloadLeft = Math.Max(0f, ReloadLeft - dt);
            if (ReloadLeft == 0f) Ammo = Capacity;
        }

        public bool PayBeamTick()
        {
            if (!Channeling) return false;
            if (Ammo < beamFee) { EndChannel(); StartReload(); return false; }
            Ammo -= beamFee;
            return true;
        }

        int Next()
        {
            if (Channeling || cooldown > 0f || ReloadLeft > 0f) return -1;
            for (int n = 0; n < rounds.Length; n++)
            {
                int i = (cursor + n) % rounds.Length;
                if (rounds[i] != null && !rounds[i].Skip) return i;
            }
            return -1;
        }

        float Cost(int i)
        {
            var round = rounds[Actual(i)];
            if (round.FixedCost) return 1f;
            return round.Cost * (rounds[i].Pair >= 0 && !rounds[i].Alternate ? rounds[i].PairScale : 1f);
        }

        public bool Trigger(bool pressed, bool held, float dt, out Shot shot)
        {
            shot = default;
            int i = Charging ? charging : Next();
            if (i < 0) return false;
            var r = rounds[Actual(i)];
            bool laser = r.Shot.Kind == Part.ChargeLaser;
            if (!laser && r.ChargeBonus <= 0f) return held && Fire(i, out shot, 1f, 1f, false);
            if (!Charging)
            {
                if (!pressed) return false;
                charging = i;
                return false;
            }

            float laserMax = laser ? LaserMaxHold(r.Shot.Level) : 1.8f;
            heldTime = Math.Min(laserMax, heldTime + dt);
            int ticks = laser ? 0 : Math.Max(0, (int)Math.Floor((heldTime - ModifierChargeDelay + .00001f) * 10f));
            int fee = r.FixedCost ? 0 : GunRuntime.AmmoCost(Cost(i) * r.ChargeFee);
            while (paidTicks < ticks && Ammo >= fee) { Ammo -= fee; paidTicks++; }
            if (held && paidTicks == ticks && (fee == 0 || Ammo > 0 || ticks == 15)) return false;

            bool charged = r.ChargeBonus > 0f && heldTime >= ModifierChargeDelay;
            float scale = 1f + r.ChargeBonus * Math.Min(heldTime - ModifierChargeDelay, paidTicks < ticks ? paidTicks * .1f : 1.5f) / 1.5f;
            float tap = laser && GameDataCatalog.Current.TryGetSpecialAmmo(Part.ChargeLaser, r.Shot.Level, out var spTap) && spTap.TickInterval > 0f
                ? spTap.TickInterval : LaserTapDuration;
            float fraction = laser ? Math.Max(0f, (heldTime - tap) / (laserMax - tap)) : 0f;
            CancelCharge();

            float laserScale = 1f;
            if (laser)
            {
                ref readonly var ammoRow = ref GameDataCatalog.Current.GetAmmo(Part.ChargeLaser, r.Shot.Level);
                float bonusCoeff = GameDataCatalog.Current.TryGetSpecialAmmo(Part.ChargeLaser, r.Shot.Level, out var spLaser)
                    ? spLaser.PrimaryRatio : .06f;
                laserScale = 1f + fraction * bonusCoeff / ammoRow.DamageMultiplier;
            }
            if (!Fire(i, out shot, 1f, (charged ? scale : 1f) * laserScale, charged && !laser && !r.FixedCost)) return false;
            shot.BeamFraction = fraction;
            return true;
        }

        public bool TryFire(out Shot shot, float cadence = 1f)
        {
            shot = default;
            int i = Next();
            return i >= 0 && !Charging && Fire(i, out shot, cadence, 1f, false);
        }

        bool Fire(int index, out Shot shot, float cadence, float scale, bool prepaid)
        {
            shot = default;
            int fee = prepaid ? 0 : GunRuntime.AmmoCost(Cost(index));
            if (Ammo < fee) { StartReload(); return false; }
            if (rounds[Actual(index)].Shot.Kind == Part.ChargeLaser)
            {
                Channeling = true;
                beamFee = fee;
            }
            else Ammo -= fee;

            var group = rounds[index];
            int actual = Actual(index);
            var r = rounds[actual];
            shot = r.Shot;
            extras.Clear();
            if (group.Pair >= 0)
            {
                var other = rounds[group.Pair];
                if (group.Alternate)
                {
                    shot.Damage = (group.Shot.Damage + other.Shot.Damage) * group.PairScale;
                    group.UseSecond = !group.UseSecond;
                }
                else extras.Add(other.Shot);
            }
            shot.Damage *= scale;
            LastFiredSlot = actual;
            cursor = (index + 1) % rounds.Length;
            cooldown = r.Delay * cadence / fireRate;
            if (Ammo == 0) StartReload();
            return true;
        }
    }
}
