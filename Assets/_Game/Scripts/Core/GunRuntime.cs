using System;
using System.Collections.Generic;

namespace S.Core
{
    public readonly struct GunStats
    {
        public readonly int Slots, Magazine;
        public readonly float Damage, Reload, Rate;
        GunStats(int slots, float damage, int magazine, float reload, float rate)
        { Slots = slots; Damage = damage; Magazine = magazine; Reload = reload; Rate = rate; }
        // The held instrument's native core identifies its frame independently of the equipped ammo.
        public static GunStats For(Part nativeCore) => nativeCore switch
        {
            Part.DewCore => new GunStats(12,18,50,1.5f,6),
            Part.GrenadeCore => new GunStats(8,31,40,2.4f,2),
            Part.FocusCore => new GunStats(10,14,48,1.2f,8),
            Part.HornCore => new GunStats(11,24,44,1.9f,2.5f),
            Part.SeedCore => new GunStats(8,10,60,1.65f,9),
            _ => throw new ArgumentOutOfRangeException(nameof(nativeCore))
        };
    }

    public struct Shot
    {
        public Part Kind, Trajectory, SourceFrame;
        public int Level, Pierce, Pellets, Burst;
        public float Damage, Speed, Radius, Range, RangeBonus, Area, Duration, Spread, OrbitSpeed;
        public float Life, BeamFraction, SidePelletScale;

        public Shot ForPellet(int index)
        {
            var pellet = this;
            if (index > 0) pellet.Damage *= SidePelletScale;
            if (Kind == Part.Palu) pellet.SummonPellets = Pellets;
            pellet.Pellets = 1;
            return pellet;
        }
        // The deployed ally uses the parent's spread even though each thrown capsule is a single pellet.
        public int SummonPellets;
        public bool Positive;
        public float FocusBurstRatio => (3f+.5f*(Level-1))/(.3f+.1f*(Level-1));
        public int BeamTicks => (int)Math.Floor(5 + 30*BeamFraction + .00001f);
        public float Lightning, Blast, Burn, Freeze, Plague, ReturnDamage;
        public ShotLink[] Links;
    }

    public sealed class ShotLink
    {
        public Shot Right;
        public float DamageScale = 1, KillChance;
    }

    public sealed class GunRuntime
    {
        const float LaserTapDuration = .1f;
        const float ModifierChargeDelay = .3f;

        sealed class Round
        {
            public Shot Shot;
            public float Cost, Delay, ChargeBonus, ChargeFee, PairScale;
            public int Pair = -1;
            public bool Alternate, UseSecond, Skip;
            public bool FixedCost;
        }

        readonly ChainItem[] equipment;
        readonly ChainItem[] slots;
        readonly int[] copySources;
        public int CopySource(int slot) => slot >= 0 && slot < slots.Length ? copySources[slot] : -1;
        public bool IsBulletSlot(int slot) => slot >= 0 && slot < rounds.Length && rounds[slot] != null;
        readonly Part frame;
        readonly GunStats stats;
        readonly Round[] rounds;
        readonly bool[,] affectedSlots;
        public bool AffectsSlot(int source, int target) =>
            source >= 0 && source < rounds.Length && target >= 0 && target < rounds.Length
            && affectedSlots[source, target];
        readonly List<Shot> extras = new List<Shot>();
        public IReadOnlyList<Shot> ExtraShots => extras;
        int cursor, charging = -1, paidTicks;
        float cooldown, heldTime, reloadSpeed, fireRate;
        public int Capacity { get; private set; }
        public int Ammo { get; private set; }
        public int LastFiredSlot { get; private set; }
        public float ReloadDuration { get; private set; }
        public float ReloadLeft { get; private set; }
        public bool Charging => charging >= 0;
        public bool ChargeActive => Charging && (rounds[Actual(charging)].Shot.Kind == Part.ChargeLaser
            ? heldTime > LaserTapDuration : heldTime >= ModifierChargeDelay);
        public float ModifierChargeProgress => Charging && rounds[Actual(charging)].ChargeBonus > 0
            ? Math.Max(0f, Math.Min(1f, (heldTime - ModifierChargeDelay) / (1.8f - ModifierChargeDelay))) : 0f;
        public float LaserChargeProgress => Charging && rounds[Actual(charging)].Shot.Kind == Part.ChargeLaser
            && heldTime > LaserTapDuration ? Math.Min(1f, heldTime / 2f) : 0f;

        public GunRuntime(ChainItem[] equipment, Part nativeCore = Part.DewCore)
        {
            frame = nativeCore;
            stats = GunStats.For(nativeCore);
            this.equipment = equipment;
            rounds = new Round[Math.Min(equipment.Length, stats.Slots)];
            slots = new ChainItem[rounds.Length];
            copySources = new int[rounds.Length];
            affectedSlots = new bool[rounds.Length, rounds.Length];
            Refresh();
            Ammo = Capacity;
        }

        static float Tier(int level, float a, float b, float c) => level == 1 ? a : level == 2 ? b : c;
        public static int AmmoCost(float cost) => (int)Math.Floor(Math.Round((double)cost, 5) + .4);
        int Bullet(int from, int step)
        {
            for (int i = from + step; i >= 0 && i < rounds.Length; i += step)
                if (slots[i] != null && Parts.IsBullet(slots[i].Kind)) return i;
            return -1;
        }

        Round Build(int index, int level)
        {
            var kind = slots[index].Kind;
            float coefficient, speed, life;
            int cost;
            float growth = 1 + .5f*(level-1);
            switch (kind)
            {
                case Part.DewCore: (coefficient,speed,life,cost) = (growth,64,.75f,1); break;
                case Part.GrenadeCore: (coefficient,speed,life,cost) = (.85f*growth,21,3,3); break;
                case Part.FocusCore: (coefficient,speed,life,cost) = (Tier(level,.3f,.4f,.5f),0,0,1); break;
                case Part.SeedCore: (coefficient,speed,life,cost) = (Tier(level,.8f,1,1.2f),92,.65f,1); break;
                case Part.HornCore: (coefficient,speed,life,cost) = (.7f*growth,10,Tier(level,2.4f,2.7f,3),2); break;
                case Part.Gravity: (coefficient,speed,life,cost) = (.55f*growth,32,1.1f,6); break;
                case Part.Magnet: (coefficient,speed,life,cost) = (.45f*growth,58,1,1); break;
                case Part.ChargeLaser: (coefficient,speed,life,cost) = (Tier(level,.02f,.03f,.04f),0,0,1); break;
                case Part.Palu: (coefficient,speed,life,cost) = (.36f*growth,16,2.5f,5); break;
                default: throw new ArgumentOutOfRangeException(nameof(kind));
            }
            var r = new Round { Cost = cost, Delay = 1f/stats.Rate };
            ref Shot s = ref r.Shot;
            s.SourceFrame = frame;
            s.Kind = kind;
            s.Level = level;
            s.Damage = stats.Damage * coefficient;
            s.Speed = speed;
            s.Radius = kind == Part.Palu ? .30f : .085f;
            s.Area = s.Duration = s.Spread = 1;
            s.Pellets = s.Burst = 1;
            float costMultiplier = 1;
            int chargeSource = -1, burstSource = -1, returnSource = -1, throttleSource = -1;
            float throttleScale = 1;
            void ReplaceSource(ref int previous, int current)
            {
                if (previous >= 0) affectedSlots[previous, index] = false;
                previous = current;
            }
            for (int i = 0; i < rounds.Length; i++)
            {
                var mod = slots[i];
                if (mod == null || Parts.IsBullet(mod.Kind)) continue;
                int l = mod.Level;
                float V(float a,float b,float c) => Tier(l,a,b,c);
                bool right = Bullet(i,1) == index;
                switch (mod.Kind)
                {
                    case Part.Scatter when right && s.Pellets == 1:
                        s.Pellets = 3;
                        s.SidePelletScale = V(.45f,.5f,.55f);
                        costMultiplier *= V(1.45f,1.35f,1.25f);
                        break;
                    case Part.Charge when right:
                        ReplaceSource(ref chargeSource, i);
                        r.ChargeBonus = V(1.5f,1.8f,2.5f); r.ChargeFee = V(.2f,.18f,.16f); break;
                    case Part.Homing when s.Trajectory == default:
                        s.Trajectory = mod.Kind; s.Damage *= V(.7f,.8f,.9f); break;
                    case Part.Guidance when s.Trajectory == default:
                        s.Trajectory = mod.Kind; costMultiplier *= V(1.15f,1.1f,1.05f); break;
                    case Part.Orbit when s.Trajectory == default:
                        s.Trajectory = mod.Kind; s.OrbitSpeed = V(6,10,15); break;
                    case Part.Pierce: s.Pierce += l; break;
                    case Part.Lightning when right: s.Lightning += V(.5f,.65f,.8f); break;
                    case Part.ReturnShot:
                        ReplaceSource(ref returnSource, i);
                        s.ReturnDamage = V(.6f,.7f,.8f); break;
                    case Part.Accelerator: s.Speed *= V(1.3f,1.45f,1.6f); break;
                    case Part.Caliber: s.Radius *= V(1.2f,1.35f,1.5f); break;
                    case Part.Blast when right: s.Blast += V(.3f,.4f,.5f); break;
                    case Part.Burn when right: s.Burn += V(.08f,.14f,.2f); break;
                    case Part.Freeze: s.Freeze += V(1.5f,1.8f,2.1f); break;
                    case Part.Plague when right: s.Plague += V(.001f,.002f,.003f); break;
                    case Part.Amplifier: s.Damage *= V(1.15f,1.2f,1.25f); break;
                    case Part.Overload: s.Damage *= V(1.25f,1.4f,1.6f); costMultiplier *= 1.3f; break;
                    case Part.Throttle when right:
                        ReplaceSource(ref throttleSource, i);
                        r.FixedCost = true;
                        throttleScale = V(.5f,.6f,.7f);
                        break;
                    case Part.Area when right || Bullet(i,-1) == index: s.Area *= V(1.3f,1.6f,1.9f); break;
                    case Part.Concentration: s.Spread *= V(.7f,.6f,.4f); break;
                    case Part.Duration: s.Duration *= V(1.2f,1.4f,1.6f); break;
                    case Part.Burst when right:
                        ReplaceSource(ref burstSource, i);
                        s.Burst = l + 1; break;
                    case Part.LongRange: s.RangeBonus += .35f * mod.Strength; break;
                    case Part.Lifetime: s.RangeBonus = (1+s.RangeBonus)*V(1.4f,1.6f,1.9f)-1; break;
                    case Part.Economy when right: costMultiplier *= V(.85f,.7f,.5f); s.Damage *= V(.8f,.9f,1); break;
                    default: continue;
                }
                affectedSlots[i, index] = true;
            }
            if (r.ChargeBonus > 0)
            {
                s.Burst = 1;
                if (burstSource >= 0) affectedSlots[burstSource, index] = false;
            }
            s.Damage *= throttleScale;
            r.Cost = r.FixedCost ? 1 : r.Cost * costMultiplier * (s.Burst > 1 ? 2 : 1);
            s.Life = life*(1+s.RangeBonus);
            s.Range = speed == 0 ? 48*(1+s.RangeBonus) : s.Speed*s.Life;
            s.Radius *= s.Area;
            return r;
        }

        public void Refresh()
        {
            CancelCharge();
            Array.Clear(affectedSlots, 0, affectedSlots.Length);
            int previous = -1;
            for (int i = 0; i < slots.Length; i++)
            {
                var item = equipment[i];
                copySources[i] = -1;
                slots[i] = item;
                if (item == null) continue;
                if (item.Kind == Part.Echo)
                {
                    var source = previous < 0 ? null : slots[previous];
                    copySources[i] = source == null ? -1 : previous;
                    slots[i] = source == null ? null : new ChainItem(source.Kind) { Level = item.Level };
                }
                previous = i;
            }
            float capacity = stats.Magazine;
            reloadSpeed = fireRate = 1;
            // Resolve rightward links backwards so each child captures its own downstream links.
            for (int i = rounds.Length - 1; i >= 0; --i)
            {
                var item = slots[i];
                rounds[i] = item != null && Parts.IsBullet(item.Kind) ? Build(i,item.Level) : null;
                if (item == null) continue;
                int l = item.Level;
                switch (item.Kind)
                {
                    case Part.Magazine: capacity *= Tier(l,1.2f,1.3f,1.4f); break;
                    case Part.QuickReload: reloadSpeed *= Tier(l,1.1f,1.2f,1.3f); break;
                    case Part.FireRate: fireRate *= Tier(l,1.15f,1.3f,1.45f); break;
                }
                var r = rounds[i];
                if (r == null) continue;
                affectedSlots[i, i] = true;
                int next = Bullet(i,1);
                int end = next < 0 ? rounds.Length : next;
                var links = new List<ShotLink>();
                for (int j = i+1; j < end; j++)
                {
                    var mod = slots[j];
                    if (mod == null || next < 0) continue;
                    if (mod.Kind == Part.ImpactRelay)
                    {
                        affectedSlots[j, i] = affectedSlots[j, next] = true;
                        links.Add(new ShotLink { Right = rounds[next].Shot, DamageScale = Tier(mod.Level,.85f,1,1.15f) });
                    }
                    if (mod.Kind == Part.KillRelay)
                    {
                        affectedSlots[j, i] = affectedSlots[j, next] = true;
                        rounds[next].Skip = true;
                        links.Add(new ShotLink { Right = rounds[next].Shot, KillChance = Tier(mod.Level,.6f,.7f,.8f) });
                    }
                }
                r.Shot.Links = links.ToArray();
            }
            for (int i = 0; i < rounds.Length; i++)
            {
                var mod = slots[i];
                if (mod == null || (mod.Kind != Part.TwinCast && mod.Kind != Part.Alternation)) continue;
                int a = Bullet(i,1), b = a < 0 ? -1 : Bullet(a,1);
                if (b < 0 || rounds[a].Skip || rounds[a].Pair >= 0 || rounds[b].Skip) continue;
                affectedSlots[i, a] = affectedSlots[i, b] = true;
                rounds[a].Pair = b;
                rounds[b].Skip = true;
                rounds[a].Alternate = mod.Kind == Part.Alternation;
                rounds[a].PairScale = rounds[a].Alternate ? Tier(mod.Level,.8f,.9f,1.1f) : Tier(mod.Level,1.5f,1.35f,1.2f);
            }
            Capacity = (int)Math.Round(capacity);
            Ammo = Math.Min(Ammo,Capacity);
        }

        public void StartReload()
        {
            if (ReloadLeft > 0 || Ammo >= Capacity || Charging || Channeling) return;
            ReloadLeft = ReloadDuration = stats.Reload / reloadSpeed;
        }
        public void Tick(float dt)
        {
            cooldown = Math.Max(0,cooldown-dt);
            if (ReloadLeft <= 0) return;
            ReloadLeft = Math.Max(0,ReloadLeft-dt);
            if (ReloadLeft == 0) Ammo = Capacity;
        }

        int beamFee;
        public bool Channeling { get; private set; }
        public void EndChannel() => Channeling = false;
        public bool PayBeamTick()
        {
            if (!Channeling) return false;
            if (Ammo < beamFee) { EndChannel(); StartReload(); return false; }
            Ammo -= beamFee;
            return true;
        }

        int Next()
        {
            if (Channeling || cooldown > 0 || ReloadLeft > 0) return -1;
            for (int n = 0; n < rounds.Length; n++)
            {
                int i = (cursor+n)%rounds.Length;
                if (rounds[i] != null && !rounds[i].Skip) return i;
            }
            return -1;
        }
        int Actual(int i) => rounds[i].Alternate && rounds[i].UseSecond ? rounds[i].Pair : i;
        float Cost(int i)
        {
            var round = rounds[Actual(i)];
            if (round.FixedCost) return 1;
            return round.Cost * (rounds[i].Pair >= 0 && !rounds[i].Alternate ? rounds[i].PairScale : 1);
        }
        public void CancelCharge() { charging = -1; heldTime = 0; paidTicks = 0; }
        public bool Trigger(bool pressed, bool held, float dt, out Shot shot)
        {
            shot = default;
            int i = Charging ? charging : Next();
            if (i < 0) return false;
            var r = rounds[Actual(i)];
            bool laser = r.Shot.Kind == Part.ChargeLaser;
            if (!laser && r.ChargeBonus <= 0) return held && Fire(i,out shot,1,1,false);
            if (!Charging)
            {
                if (!pressed) return false;
                charging = i;
                return false;
            }
            heldTime = Math.Min(laser ? 2f : 1.8f,heldTime+dt);
            int ticks = laser ? 0 : Math.Max(0,(int)Math.Floor((heldTime-ModifierChargeDelay+.00001f)*10));
            int fee = r.FixedCost ? 0 : AmmoCost(Cost(i)*r.ChargeFee);
            while (paidTicks < ticks && Ammo >= fee) { Ammo -= fee; paidTicks++; }
            if (held && paidTicks == ticks && (fee == 0 || Ammo > 0 || ticks == 15)) return false;
            bool charged = r.ChargeBonus > 0 && heldTime >= ModifierChargeDelay;
            float scale = 1 + r.ChargeBonus * Math.Min(heldTime-ModifierChargeDelay,paidTicks < ticks ? paidTicks*.1f : 1.5f)/1.5f;
            // Treat a press within one beam tick as a tap, including ordinary mouse-up frame time.
            float fraction = laser ? Math.Max(0,(heldTime-LaserTapDuration)/(2f-LaserTapDuration)) : 0;
            CancelCharge();
            float laserScale = laser ? 1 + fraction*.06f/Tier(r.Shot.Level,.02f,.03f,.04f) : 1;
            if (!Fire(i,out shot,1,(charged ? scale : 1)*laserScale,charged && !laser && !r.FixedCost)) return false;
            shot.BeamFraction = fraction;
            return true;
        }
        public bool TryFire(out Shot shot,float cadence = 1)
        {
            shot = default;
            int i = Next();
            return i >= 0 && !Charging && Fire(i,out shot,cadence,1,false);
        }
        bool Fire(int index,out Shot shot,float cadence,float scale,bool prepaid)
        {
            shot = default;
            int fee = prepaid ? 0 : AmmoCost(Cost(index));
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
                    shot.Damage = (group.Shot.Damage + other.Shot.Damage)*group.PairScale;
                    group.UseSecond = !group.UseSecond;
                }
                else extras.Add(other.Shot);
            }
            shot.Damage *= scale;
            LastFiredSlot = actual;
            cursor = (index+1)%rounds.Length;
            cooldown = r.Delay*cadence/fireRate;
            if (Ammo == 0) StartReload();
            return true;
        }
    }
}
