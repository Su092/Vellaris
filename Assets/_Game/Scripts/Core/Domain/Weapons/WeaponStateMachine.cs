using System;
using System.Collections.Generic;
using S.Core.Balance;

namespace S.Core.Weapons
{
    internal sealed class WeaponStateMachine
    {
        const float DecayInterval = .3f;
        const float FruitRecoveryStart = 1f;
        const float LaserTapDuration = .1f;
        const float ModifierChargeDelay = .3f;

        readonly CompiledRound[] rounds;
        readonly List<Shot> extras = new List<Shot>(2);
        readonly float baseReloadSeconds;
        readonly Part frame;
        readonly WeaponRow weapon;
        int attackCount, pendingMeteors;
        float firingTime, idleTime, procCooldown;
        bool firing;
        internal float LuckyBonus { get; private set; }

        internal void RecordLuckyHit(bool critical)
        {
            if (frame != Part.FocusCore) return;
            if (critical) LuckyBonus = 0f;
            else if (procCooldown <= 0f)
            {
                LuckyBonus = Math.Min(1f, LuckyBonus + weapon.PassiveValue);
                procCooldown = weapon.PassiveInterval;
            }
        }

        internal float ShieldFromDamage(float damage)
        {
            if (frame != Part.SeedCore || procCooldown > 0f || damage <= 0f) return 0f;
            procCooldown = weapon.PassiveInterval;
            return damage * weapon.PassiveValue;
        }

        internal int TakeMeteors()
        {
            int count = pendingMeteors;
            pendingMeteors = 0;
            return count;
        }

        void TickPassive(float dt)
        {
            procCooldown = Math.Max(0f, procCooldown - dt);
            if (Channeling) { idleTime = 0f; return; }
            idleTime += dt;
            if (frame == Part.DewCore)
            {
                // Direct fire also works without button events (range tests and scripted shots).
                // A frame can cross the next automatic shot's cooldown at low frame rates.
                if (firing && idleTime > DecayInterval + .00001f &&
                    (cooldown <= 0f || ReloadLeft > 0f || dt > DecayInterval)) firing = false;
                if (firing)
                    firingTime = Math.Min(weapon.PassiveInterval * weapon.PassiveCount, firingTime + dt);
                else
                {
                    int lost = (int)((idleTime + .000001f) / DecayInterval);
                    idleTime -= lost * DecayInterval;
                    firingTime = Math.Max(0f, firingTime - lost * weapon.PassiveInterval);
                }
            }
            else if (frame == Part.GrenadeCore && idleTime + .000001f >= FruitRecoveryStart)
            {
                int ticks = 1 + (int)((idleTime + .000001f - FruitRecoveryStart) / weapon.PassiveInterval);
                idleTime -= ticks * weapon.PassiveInterval;
                Recover(ticks * weapon.PassiveCount);
                if (Ammo == Capacity && ReloadLeft > 0f) FinishReload();
            }
        }

        void StopSustainedFire()
        {
            if (frame != Part.DewCore || !firing) return;
            firing = false;
            idleTime = 0f;
        }

        // Count successful trigger groups, never individual pellets, modifiers or passive copies.
        void OnAttack(Shot first, Shot second, bool paired)
        {
            firing = true;
            idleTime = 0f;
            if (stowed) reserveTime = 0f;
            if (frame != Part.TwinStarLeafFrame && frame != Part.LilyBellStaffFrame) return;
            if (++attackCount < weapon.PassiveCount) return;
            attackCount = 0;
            if (frame == Part.LilyBellStaffFrame) { pendingMeteors++; return; }
            first.ReplayDelay = second.ReplayDelay = cooldown * .5f;
            extras.Add(first);
            if (paired) extras.Add(second);
        }
        readonly IReadOnlyList<AttackMode> configured;
        readonly bool nativeCharge;
        int pending;
        bool grantsCharge;
        public AttackMode Mode { get; private set; }
        public int ModeCount => configured.Count + (grantsCharge ? 1 : 0);
        int cursor, charging = -1, beamFee;
        float cooldown, heldTime;
        float reserveTime, swapBuff, swapRate, refundCooldown;
        bool stowed, storing;
        float storeProgress;
        int storeLimit;
        int fireworks, freeShots;
        static readonly Random chance = new Random();
        public bool Stationary { get; set; }
        public WeaponEffects Effects { get; private set; }
        public int StoredCount { get; private set; }

        public IReadOnlyList<Shot> ExtraShots => extras;
        public int Capacity { get; private set; }
        public int Ammo { get; private set; }
        public int LastFiredSlot { get; private set; }
        public float ReloadDuration { get; private set; }
        public float ReloadLeft { get; private set; }
        public bool Channeling { get; private set; }
        public bool Charging => charging >= 0;

        public WeaponStateMachine(CompiledRound[] rounds, Part frame, in WeaponRow weapon)
        {
            this.rounds = rounds;
            this.frame = frame;
            this.weapon = weapon;
            baseReloadSeconds = weapon.ReloadSeconds;
            configured = weapon.AttackModes;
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


        void RefreshModes()
        {
            grantsCharge = !nativeCharge && Array.Exists(rounds, x => x != null && !x.Skip &&
                (x.Shot.Kind == Part.ChargeLaser || x.Pair >= 0 && rounds[x.Pair].Shot.Kind == Part.ChargeLaser));
            if (!nativeCharge && !grantsCharge && Mode == AttackMode.Charge) Mode = configured[0];
        }

        public void ApplyCompiledStats(WeaponEffects compiled, bool fillAmmo)
        {
            RefreshModes();
            Effects = compiled;
            Capacity = compiled.Capacity;
            Ammo = fillAmmo ? Capacity : Math.Min(Ammo, Capacity);
            freeShots = Math.Min(freeShots, Effects.FreeCount);
        }

        bool IsLaser(int i) => rounds[i].Shot.Kind == Part.ChargeLaser ||
            rounds[i].Pair >= 0 && rounds[rounds[i].Pair].Shot.Kind == Part.ChargeLaser;

        int LaserLevel(int i) => rounds[i].Shot.Kind == Part.ChargeLaser ?
            rounds[i].Shot.Level : rounds[rounds[i].Pair].Shot.Level;
        public bool ChargeActive => charging >= 0 && heldTime > (IsLaser(charging) ? LaserTapDuration : ModifierChargeDelay);
        public float ModifierChargeProgress => charging >= 0 && !IsLaser(charging)
            ? Math.Clamp((heldTime - ModifierChargeDelay) / (1.8f - ModifierChargeDelay), 0f, 1f) : 0f;
        public float LaserChargeProgress => charging >= 0 && IsLaser(charging) && heldTime > LaserTapDuration
            ? Math.Min(1f, heldTime / LaserMaxHold(LaserLevel(charging))) : 0f;
        static float LaserMaxHold(int level)
        {
            GameDataCatalog.Current.TryGetSpecialAmmo(Part.ChargeLaser, level, out var sp);
            return sp.Duration;
        }

        [Serializable]
        internal struct Snapshot
        {
            public AttackMode mode;
            public int ammo, cursor, last, freeShots;
            public float cooldown, reloadDuration, reloadLeft, reserveTime, swapBuff, swapRate, refundCooldown;
            public int attackCount;
            public float firingTime, idleTime, procCooldown, lucky;
            public bool stowed, firing;
        }

        internal Snapshot Capture() => new Snapshot
        {
            mode = Mode, ammo = Ammo, cursor = cursor, last = LastFiredSlot, cooldown = cooldown,
            reloadDuration = ReloadDuration, reloadLeft = ReloadLeft, freeShots = freeShots,
            reserveTime = reserveTime, swapBuff = swapBuff, swapRate = swapRate,
            attackCount = attackCount, firingTime = firingTime, idleTime = idleTime,
            procCooldown = procCooldown, lucky = LuckyBonus,
            refundCooldown = refundCooldown, stowed = stowed, firing = firing
        };

        internal void Restore(Snapshot saved)
        {
            SelectMode(saved.mode);
            Ammo = Math.Clamp(saved.ammo, 0, Capacity);
            cursor = (uint)saved.cursor < rounds.Length ? saved.cursor : 0;
            LastFiredSlot = (uint)saved.last < rounds.Length ? saved.last : 0;
            cooldown = saved.cooldown;
            ReloadDuration = saved.reloadDuration;
            ReloadLeft = saved.reloadLeft;
            freeShots = Math.Min(saved.freeShots, Effects.FreeCount);
            reserveTime = saved.reserveTime;
            swapBuff = saved.swapBuff;
            swapRate = saved.swapRate;
            refundCooldown = saved.refundCooldown;
            stowed = saved.stowed;
            firing = saved.firing;
            attackCount = saved.attackCount;
            firingTime = saved.firingTime;
            idleTime = saved.idleTime;
            procCooldown = saved.procCooldown;
            LuckyBonus = saved.lucky;
        }

        public void CancelCharge()
        {
            charging = -1;
            heldTime = 0f;
            pending = StoredCount = 0;
            storing = false;
        }
        public void EndChannel() => Channeling = false;
        public int TakeFireworks() { int count = fireworks; fireworks = 0; return count; }
        public void Recover(int amount) => Ammo = Math.Min(Capacity, Ammo + Math.Max(0, amount));

        public bool LuckyRefund(int amount, float interval)
        {
            if (refundCooldown > 0f || amount <= 0) return false;
            refundCooldown = interval;
            Recover(amount);
            return true;
        }

        internal void AutoReload()
        {
            // Natural recovery can make a dry fruit usable before a full manual reload.
            if (frame != Part.GrenadeCore) StartReload();
        }

        public void StartReload()
        {
            if (ReloadLeft > 0f || Ammo >= Capacity || Charging || Channeling) return;
            CancelCharge();
            StopSustainedFire();
            if (!stowed) fireworks = Effects.Fireworks;
            ReloadLeft = ReloadDuration = baseReloadSeconds / Effects.ReloadSpeed;
        }

        void FinishReload()
        {
            ReloadLeft = 0f;
            Ammo = Capacity;
            freeShots = Effects.FreeCount;
        }

        public void Stow()
        {
            CancelCharge();
            StopSustainedFire();
            stowed = true;
            reserveTime = swapBuff = swapRate = 0f;
            fireworks = 0;
        }

        public void Draw()
        {
            stowed = false;
            swapBuff = Effects.SwapSeconds * Effects.Duration;
            swapRate = Effects.SwapRateSeconds * Effects.Duration;
        }

        public void TickReserve(float dt)
        {
            stowed = true;
            if (frame == Part.JellyfishFrame) Tick(dt, 1f - weapon.PassiveValue);
            else
            {
                TickPassive(dt);
                cooldown = Math.Max(0f, cooldown - dt);
                refundCooldown = Math.Max(0f, refundCooldown - dt);
            }
            if (Effects.ReserveSeconds <= 0f || Ammo == Capacity) return;
            reserveTime += dt;
            if (reserveTime >= Effects.ReserveSeconds)
            {
                FinishReload();
                reserveTime = 0f;
            }
        }

        public void Tick(float dt, float actionSpeed = 1f)
        {
            TickPassive(dt);
            cooldown = Math.Max(0f, cooldown - dt * actionSpeed);
            refundCooldown = Math.Max(0f, refundCooldown - dt);
            swapBuff = Math.Max(0f, swapBuff - dt);
            swapRate = Math.Max(0f, swapRate - dt);
            if (ReloadLeft <= 0f) return;
            ReloadLeft = Math.Max(0f, ReloadLeft - dt * actionSpeed);
            if (ReloadLeft == 0f) FinishReload();
        }

        public bool PayBeamTick()
        {
            if (!Channeling) return false;
            if (Ammo < beamFee) { EndChannel(); AutoReload(); return false; }
            Ammo -= beamFee;
            return true;
        }

        internal float ReadyRange
        {
            get
            {
                int i = Next();
                return i < 0 ? 0f : rounds[i].Shot.Range;
            }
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

        float Rate => (Effects.FireRate + (frame == Part.DewCore
            ? weapon.PassiveValue * (int)(firingTime / weapon.PassiveInterval) / weapon.PassiveCount : 0f))
            * (swapRate > 0f ? 1f + Effects.SwapRate : 1f);
        public bool Trigger(bool pressed, bool held, float dt, out Shot shot)
        {
            shot = default;
            if (!held && !pressed && pending == 0) StopSustainedFire();
            if (Effects.Storage > 0) return StoreOrRelease(pressed, held, dt, out shot);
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
            bool laser = IsLaser(i);
            if (!laser && !nativeCharge) return pressed && Fire(i, out shot);
            if (!Charging)
            {
                if (!pressed) return false;
                charging = i;
                heldTime = 0f;
                return false;
            }

            float max = laser ? LaserMaxHold(LaserLevel(i)) : 1.8f;
            heldTime = Math.Min(max, heldTime + dt);
            if (held) return false;
            float fraction = laser ? Math.Clamp((heldTime - LaserTapDuration) / (max - LaserTapDuration), 0f, 1f)
                : ModifierChargeProgress;
            CancelCharge();
            return Fire(i, out shot, fraction: fraction);
        }

        // One stored unit is one trigger group. Cancelling never spends ammunition.
        bool StoreOrRelease(bool pressed, bool held, float dt, out Shot shot)
        {
            shot = default;
            if (!storing)
            {
                if (!pressed || Next() < 0) return false;
                storing = true;
                storeLimit = 0;
                storeProgress = 0f;
                heldTime = 0f;
            }
            heldTime += dt;
            int i = Next();
            if (i < 0) { CancelCharge(); return false; }
            if (held && heldTime >= Effects.StoreDelay)
            {
                // Integrate the real rate. Buff expiry must not remove a loaded round.
                if (storeLimit == 0) storeLimit = 1;
                storeProgress += Math.Min(dt, heldTime - Effects.StoreDelay) * Rate / rounds[i].Delay;
                int added = (int)storeProgress;
                storeLimit = Math.Min(Effects.Storage, storeLimit + added);
                storeProgress -= added;
                StoredCount = AffordableCount(i, storeLimit);
            }
            if (held) return false;
            int total = StoredCount;
            CancelCharge();
            if (total == 0) return Fire(i, out shot);
            extras.Clear();
            int fired = 0, marker = 0;
            for (int k = 0; k < total; k++)
            {
                if (!Fire(i, out var stored, store: true, storedIndex: marker)) break;
                marker += rounds[i].Pair >= 0 ? 2 : 1;
                if (fired++ == 0) shot = stored;
                else extras.Add(stored);
                if (ReloadLeft > 0f) break;
                cooldown = 0f;
                i = Next();
                if (i < 0) break;
            }
            if (fired > 0) cooldown = rounds[LastFiredSlot].Delay / Rate;
            return fired > 0;
        }

        internal Shot StoredShot(int group, bool pair)
        {
            int index = Next();
            if (index < 0 || group < 0 || group >= StoredCount) return default;
            while (group-- > 0)
            {
                do index = (index + 1) % rounds.Length;
                while (rounds[index] == null || rounds[index].Skip);
            }
            if (pair) index = rounds[index].Pair;
            return index < 0 ? default : rounds[index].Shot;
        }

        int AffordableCount(int index, int limit)
        {
            // Reserve space for every shown group without rolling free attacks or spending ammo while held.
            int budget = Ammo;
            for (int k = 0; k < limit; k++)
            {
                var r = rounds[index];
                var paired = r.Pair >= 0 ? rounds[r.Pair] : null;
                if (k >= freeShots)
                {
                    int cost = GunRuntime.AmmoCost((r.Cost + (paired?.Cost ?? 0f)) * r.PairScale);
                    if (IsLaser(index))
                    {
                        bool a = r.Shot.Kind == Part.ChargeLaser, b = paired?.Shot.Kind == Part.ChargeLaser;
                        float fee = ((a ? r.Cost : 0f) + (b ? paired.Cost : 0f)) * r.PairScale;
                        cost += ((a ? r : paired).Shot.BeamTicks - 1) * GunRuntime.AmmoCost(fee);
                    }
                    budget -= cost;
                    if (budget < 0) return k;
                }
                do index = (index + 1) % rounds.Length;
                while (rounds[index] == null || rounds[index].Skip);
            }
            return limit;
        }

        public bool TryFire(out Shot shot, float cadence = 1f)
        {
            shot = default;
            int i = Next();
            return i >= 0 && !Charging && Fire(i, out shot, cadence);
        }

        static bool Roll(float probability) => probability >= 1f || probability > 0f && chance.NextDouble() < probability;
        static int Replays(in Shot shot)
        {
            int count = 0;
            if (shot.Effects.Encores != null)
                foreach (var p in shot.Effects.Encores) if (Roll(p)) count++;
            return count;
        }

        Shot Prepare(CompiledRound round, float fraction, float bonus, bool store)
        {
            var shot = round.Shot;
            if (shot.Links.Length > 0) shot.RelayUses = new int[rounds.Length];
            shot.Prepaid = store;
            shot.Damage *= 1f + bonus / (1f + shot.Effects.GenericBonus);
            if (shot.Kind == Part.ChargeLaser)
            {
                var db = GameDataCatalog.Current;
                db.TryGetSpecialAmmo(shot.Kind, shot.Level, out var sp);
                shot.Damage *= 1f + fraction * sp.PrimaryRatio / db.GetAmmo(shot.Kind, shot.Level).DamageMultiplier;
                shot.BeamFraction = fraction;
            }
            else if (fraction > 0f && nativeCharge) shot.Damage *= 1f + 1.5f * fraction;
            return shot;
        }

        bool Fire(int index, out Shot shot, float cadence = 1f, float fraction = 0f, bool store = false, int storedIndex = 0)
        {
            shot = default;
            var r = rounds[index];
            var other = r.Pair >= 0 ? rounds[r.Pair] : null;
            bool free = freeShots > 0 || Stationary && Roll(Effects.StandingChance);
            float extra = (freeShots > 0 ? Effects.FreeBonus : 0f) + (Stationary ? Effects.StandingBonus : 0f)
                + (swapBuff > 0f ? Effects.SwapBonus : 0f) + (store ? Effects.StoreBonus : 0f);
            var first = Prepare(r, fraction, extra, store);
            var second = other == null ? default : Prepare(other, fraction, extra, store);
            first.StoredIndex = storedIndex;
            second.StoredIndex = storedIndex + 1;
            int replayA = Replays(first), replayB = other == null ? 0 : Replays(second);
            float costA = free || replayA > 0 ? 0f : r.Cost;
            float costB = free || replayB > 0 || other == null ? 0f : other.Cost;
            bool laserA = first.Kind == Part.ChargeLaser, laserB = second.Kind == Part.ChargeLaser;
            int Fee(float raw) => raw <= 0f ? 0 : GunRuntime.AmmoCost(raw * r.PairScale);
            int fee = Fee(costA + costB);
            int nextBeamFee = Fee((laserA ? costA : 0f) + (laserB ? costB : 0f));
            if (store && (laserA || laserB)) fee += nextBeamFee * ((laserA ? first : second).BeamTicks - 1);
            if (Ammo < fee) { AutoReload(); return false; }

            if (!store) extras.Clear();
            shot = first;
            if (other != null) extras.Add(second);
            for (int j = 0; j < replayA; j++) extras.Add(first);
            for (int j = 0; j < replayB; j++) extras.Add(second);
            if (!store && (laserA || laserB))
            {
                Channeling = true;
                // The first interval includes the non-laser companion. Subsequent intervals do not.
                beamFee = nextBeamFee;
                Ammo -= fee - beamFee;
            }
            else Ammo -= fee;
            cooldown = r.Delay * cadence / Rate;
            OnAttack(first, second, other != null);
            if (freeShots > 0) freeShots--;
            LastFiredSlot = index;
            cursor = (index + 1) % rounds.Length;
            if (Ammo == 0 && !Channeling) AutoReload();
            return true;
        }
    }
}
