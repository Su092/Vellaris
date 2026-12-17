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
        readonly float baseReloadSeconds;
        readonly IReadOnlyList<AttackMode> configured;
        readonly bool nativeCharge;
        int pending;
        bool grantsCharge;
        public AttackMode Mode { get; private set; }
        public int ModeCount => configured.Count + (grantsCharge ? 1 : 0);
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

        public WeaponStateMachine(CompiledRound[] rounds, float baseReloadSeconds, IReadOnlyList<AttackMode> configured)
        {
            this.rounds = rounds;
            this.baseReloadSeconds = baseReloadSeconds;
            this.configured = configured;
            Mode = configured[0];
            for (int i = 0; i < configured.Count; i++)
                if (configured[i] == AttackMode.Charge) nativeCharge = true;
        }

        AttackMode ModeAt(int index) => index < configured.Count ? configured[index] : AttackMode.Charge;

        public bool SelectMode(AttackMode mode)
        {
            for (int i = 0; i < ModeCount; i++)
            {
                if (ModeAt(i) != mode) continue;
                if (Mode != mode) CancelCharge();
                Mode = mode;
                return true;
            }
            return false;
        }

        public bool CycleMode()
        {
            if (ModeCount < 2) return false;
            for (int i = 0; i < ModeCount; i++)
                if (ModeAt(i) == Mode) return SelectMode(ModeAt((i + 1) % ModeCount));
            return false;
        }

        static bool SupportsCharge(CompiledRound round) =>
            round.ChargeBonus > 0f || round.Shot.Kind == Part.ChargeLaser;

        void RefreshModes()
        {
            // Only reachable rounds grant modes. Linked-only rounds never receive trigger input.
            grantsCharge = false;
            foreach (var round in rounds)
            {
                if (round == null || round.Skip) continue;
                if (SupportsCharge(round) || (round.Alternate && SupportsCharge(rounds[round.Pair])))
                    grantsCharge = !nativeCharge;
            }
            if (!nativeCharge && !grantsCharge && Mode == AttackMode.Charge) Mode = configured[0];
        }

        public void ApplyCompiledStats(int capacity, float newReloadSpeed, float newFireRate, bool fillAmmo = false)
        {
            RefreshModes();
            Capacity = capacity;
            reloadSpeed = newReloadSpeed;
            fireRate = newFireRate;
            Ammo = fillAmmo ? Capacity : Math.Min(Ammo, Capacity);
        }

        int Actual(int i) => rounds[i].Alternate && rounds[i].UseSecond ? rounds[i].Pair : i;

        public bool ChargeActive => Charging && (rounds[Actual(charging)].Shot.Kind == Part.ChargeLaser
            ? heldTime > LaserTapDuration : heldTime >= ModifierChargeDelay);

        public float ModifierChargeProgress => Charging && rounds[Actual(charging)].Shot.Kind != Part.ChargeLaser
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

        [Serializable]
        internal struct Snapshot
        {
            public AttackMode mode;
            public int ammo, cursor, last;
            public float cooldown, reloadDuration, reloadLeft;
            public bool[] alternate;
        }

        internal Snapshot Capture() => new Snapshot
        {
            mode = Mode, ammo = Ammo, cursor = cursor, last = LastFiredSlot, cooldown = cooldown,
            reloadDuration = ReloadDuration, reloadLeft = ReloadLeft,
            alternate = Array.ConvertAll(rounds, r => r != null && r.UseSecond)
        };

        internal void Restore(Snapshot saved)
        {
            SelectMode(saved.mode);
            Ammo = Math.Clamp(saved.ammo, 0, Capacity);
            cursor = saved.cursor;
            LastFiredSlot = saved.last;
            cooldown = saved.cooldown;
            ReloadDuration = saved.reloadDuration;
            ReloadLeft = saved.reloadLeft;
            for (int i = 0; i < rounds.Length && i < saved.alternate.Length; i++)
                if (rounds[i] != null) rounds[i].UseSecond = saved.alternate[i];
        }

        public void CancelCharge() { charging = -1; heldTime = 0f; paidTicks = pending = 0; }
        public void EndChannel() => Channeling = false;

        public void StartReload()
        {
            if (ReloadLeft > 0f || Ammo >= Capacity || Charging || Channeling) return;
            pending = 0;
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
            if (Mode != AttackMode.Charge)
            {
                if (ReloadLeft > 0f || Channeling) return false;
                switch (Mode)
                {
                    case AttackMode.Single:
                        if (!pressed) return false;
                        break;
                    case AttackMode.SemiAuto:
                        // Keep at most one input made during the previous shot's cooldown.
                        if (pressed) pending = 1;
                        if (pending == 0) return false;
                        break;
                    case AttackMode.Burst3:
                        if (pressed && pending == 0 && cooldown <= 0f) pending = 3;
                        if (pending == 0) return false;
                        break;
                    case AttackMode.FullAuto:
                        if (!held && !pressed) return false;
                        break;
                }
                if (!TryFire(out shot)) return false;
                if (pending > 0) pending--;
                return true;
            }

            int i = Charging ? charging : Next();
            if (i < 0) return false;
            var r = rounds[Actual(i)];
            bool laser = r.Shot.Kind == Part.ChargeLaser;
            float bonus = r.ChargeBonus;
            float tickFee = r.ChargeFee;
            if (!laser && bonus <= 0f)
            {
                // Native charge uses the level-one curve. An accessory keeps its configured scope.
                if (!nativeCharge) return pressed && Fire(i, out shot, 1f, 1f, false);
                ref readonly var baseline = ref GameDataCatalog.Current.GetPartEffect(Part.Charge, 1);
                bonus = baseline.ChargeBonus;
                tickFee = baseline.ChargeTickFee;
            }
            if (!Charging)
            {
                if (!pressed) return false;
                charging = i;
                return false;
            }

            float laserMax = laser ? LaserMaxHold(r.Shot.Level) : 1.8f;
            heldTime = Math.Min(laserMax, heldTime + dt);
            int ticks = laser ? 0 : Math.Max(0, (int)Math.Floor((heldTime - ModifierChargeDelay + .00001f) * 10f));
            int fee = r.FixedCost ? 0 : GunRuntime.AmmoCost(Cost(i) * tickFee);
            while (paidTicks < ticks && Ammo >= fee) { Ammo -= fee; paidTicks++; }
            if (held && paidTicks == ticks && (fee == 0 || Ammo > 0 || ticks == 15)) return false;

            bool charged = bonus > 0f && heldTime >= ModifierChargeDelay;
            float scale = 1f + bonus * Math.Min(heldTime - ModifierChargeDelay, paidTicks < ticks ? paidTicks * .1f : 1.5f) / 1.5f;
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
            if (!Fire(i, out shot, 1f, (charged ? scale : 1f) * laserScale, charged && paidTicks > 0 && fee > 0 && !laser && !r.FixedCost)) return false;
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
