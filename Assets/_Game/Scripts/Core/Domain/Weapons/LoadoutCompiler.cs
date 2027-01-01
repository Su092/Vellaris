using System;
using System.Collections.Generic;
using S.Core.Balance;

namespace S.Core.Weapons
{
    internal sealed class CompiledRound
    {
        public Shot Shot;
        public float Cost, Delay, PairScale = 1f;
        public int Pair = -1;
        public bool Skip, CanCharge;
    }

    internal static class LoadoutCompiler
    {
        public static void Compile(IGameDataCatalog db, Part frame, in GunStats stats, ChainItem[] equipment,
            ChainItem[] slots, int[] copies, CompiledRound[] rounds, bool[,] affected, out WeaponEffects compiled)
        {
            int n = rounds.Length, empty = 0;
            var strength = new float[n];
            Array.Clear(affected, 0, affected.Length);
            Array.Clear(rounds, 0, n);
            // Resolve copies without modifying the inventory. A gap is not a valid left neighbour.
            for (int i = 0; i < n; i++)
            {
                var item = equipment[i];
                copies[i] = -1;
                strength[i] = 1f;
                if (item == null) empty++;
                if (item?.Kind == Part.Echo)
                {
                    int level = item.Level;
                    var left = i > 0 ? slots[i - 1] : null;
                    item = left == null ? null : new ChainItem(left.Kind) { Level = level };
                    if (item != null) { copies[i] = i - 1; affected[i, i - 1] = true; }
                }
                slots[i] = item;
            }

            bool Bullet(int i) => i >= 0 && i < n && slots[i] != null && db.GetPart(slots[i].Kind).IsBullet;
            int Next(int from, bool unpaired = false)
            {
                for (int i = from + 1; i < n; i++)
                    if (Bullet(i) && (!unpaired || (!rounds[i].Skip && rounds[i].Pair < 0))) return i;
                return -1;
            }

            for (int i = n - 1; i > 0; i--)
            {
                if (slots[i]?.Kind != Part.Promote || slots[i - 1] == null) continue;
                var target = slots[i - 1];
                ref readonly var boost = ref db.GetPartEffect(Part.Promote, slots[i].Level);
                if (target.Level < 3)
                    slots[i - 1] = new ChainItem(target.Kind) { Level = Math.Min(3, target.Level + boost.Count) };
                else strength[i - 1] += (Bullet(i - 1) ? boost.Bonus : boost.Value) * strength[i];
                affected[i, i - 1] = true;
            }

            var gun = compiled = new WeaponEffects();
            ref readonly var weapon = ref db.GetWeapon(frame);
            bool Highest(int index, int target)
            {
                var here = slots[index];
                if (db.GetPartEffect(here.Kind, here.Level).StackMode != PartStackMode.Highest) return true;
                for (int j = 0; j < n; j++)
                {
                    if (j == index || slots[j]?.Kind != here.Kind || !Applies(j, target, here.Kind)) continue;
                    int compare = slots[j].Level.CompareTo(here.Level);
                    if (compare == 0) compare = strength[j].CompareTo(strength[index]);
                    if (compare > 0 || compare == 0 && j < index) return false;
                }
                return true;
            }

            bool Applies(int source, int target, Part kind)
            {
                switch (db.GetPart(kind).LogicScope)
                {
                    case PartLogicScope.RightBullet: return Next(source) == target;
                    case PartLogicScope.AdjacentRight: return source + 1 == target;
                    case PartLogicScope.RightTwoBullets:
                        int first = Next(source);
                        return first == target || first >= 0 && Next(first) == target;
                    case PartLogicScope.WholeGunBullets: return true;
                    case PartLogicScope.WholeGunWeapon: return target == -1;
                    default: return false;
                }
            }

            // Rank copies per affected core, after mirror, promotion and fusion.
            // A weaker copy on the left must not reduce the strongest one's benefit.
            float StackStrength(int source, int target, Part kind, int level, float weight, bool inherited = false)
            {
                if (kind != Part.Overload && kind != Part.ShortMag && kind != Part.Encore) return weight;
                float Power(int tier, float scale)
                {
                    ref readonly var fx = ref db.GetPartEffect(kind, tier);
                    return (kind == Part.Encore ? fx.Chance : fx.DamageMul - 1f) * scale;
                }
                float current = Power(level, weight);
                int rank = 0;
                for (int j = 0; j < n; j++)
                {
                    if (slots[j]?.Kind == kind && Applies(j, target, kind))
                    {
                        float other = Power(slots[j].Level, strength[j]);
                        if (other > current || other == current && (j < source || j == source && inherited)) rank++;
                    }
                    if (equipment[j]?.InheritedKind != kind) continue;
                    if (target >= 0 && (Bullet(j) ? target != j : Next(j) != target)) continue;
                    float donor = Power(equipment[j].InheritedLevel, .5f);
                    if (donor > current || donor == current && j < source) rank++;
                }
                return weight * (rank == 0 ? 1f : rank == 1 ? .70f : rank == 2 ? .45f : .30f);
            }

            for (int i = 0; i < n; i++)
            {
                var item = slots[i];
                if (item != null && !Bullet(i) && Applies(i, -1, item.Kind) && Highest(i, -1))
                    ApplyWeapon(gun, db.GetPartEffect(item.Kind, item.Level),
                        StackStrength(i, -1, item.Kind, item.Level, strength[i]));
                if (item?.Kind == Part.Guard)
                {
                    ref readonly var guard = ref db.GetPartEffect(item.Kind, item.Level);
                    gun.Reduction = Math.Min(guard.Limit, gun.Reduction + guard.Value * strength[i]);
                }
                if (equipment[i]?.InheritedKind is Part donor && db.GetPart(donor).LogicScope == PartLogicScope.WholeGunWeapon)
                    ApplyWeapon(gun, db.GetPartEffect(donor, equipment[i].InheritedLevel),
                        StackStrength(i, -1, donor, equipment[i].InheritedLevel, .5f, true));
            }

            // Build children first so the right-side shot snapshot already contains its own links.
            for (int i = n - 1; i >= 0; i--)
            {
                if (!Bullet(i)) continue;
                var item = slots[i];
                ref readonly var ammo = ref db.GetAmmo(item.Kind, item.Level);
                var r = rounds[i] = new CompiledRound
                {
                    Cost = ammo.AmmoCost, Delay = 1f / stats.Rate,
                    CanCharge = item.Kind == Part.ChargeLaser || ammo.ChargeUnlocked
                };
                ref var shot = ref r.Shot;
                shot.SourceFrame = frame;
                // Keep the real inventory instance, even for Echo or a promoted slot.
                if (item.Kind == Part.RamCore || item.Kind == Part.PufferCore || item.Kind == Part.MushroomCore)
                {
                    shot.SummonCore = equipment[i];
                    shot.SummonRate = gun.FireRate;
                }
                shot.Kind = item.Kind;
                shot.Level = item.Level;
                shot.BaseDamage = stats.Damage;
                shot.Damage = stats.Damage * ammo.DamageMultiplier * strength[i] * gun.DamageScale;
                shot.Speed = ammo.Speed;
                shot.Area = shot.Duration = shot.Spread = shot.SidePelletScale = shot.CarrierScale = 1f;
                if (frame == Part.HornCore) shot.Duration += weapon.PassiveValue;
                if (frame == Part.LeafFluteFrame) shot.Area += weapon.PassiveValue;
                shot.Burst = shot.Pellets = 1;
                shot.Effects = new ShotEffects();
                affected[i, i] = true;
                float costMul = 1f;
                for (int j = 0; j < n; j++)
                {
                    var mod = slots[j];
                    if (mod != null && !Bullet(j) && Applies(j, i, mod.Kind) && Highest(j, i))
                    {
                        ApplyShot(r, db.GetPartEffect(mod.Kind, mod.Level),
                            StackStrength(j, i, mod.Kind, mod.Level, strength[j]), empty, ref costMul);
                        affected[j, i] = true;
                    }
                    // Fusion grants half of the donor's continuous bonus, never a recursive slot.
                    if (!(equipment[j]?.InheritedKind is Part donor)) continue;
                    if (Bullet(j) ? i != j : !Applies(j, i, donor) && Next(j) != i) continue;
                    if (db.GetPart(donor).IsBullet)
                        shot.Damage += .5f * stats.Damage * db.GetAmmo(donor, equipment[j].InheritedLevel).DamageMultiplier;
                    else if (db.GetPart(donor).LogicScope != PartLogicScope.WholeGunWeapon)
                        ApplyShot(r, db.GetPartEffect(donor, equipment[j].InheritedLevel),
                            StackStrength(j, i, donor, equipment[j].InheritedLevel, .5f, true), empty, ref costMul);
                    affected[j, i] = true;
                }

                int next = Next(i);
                List<ShotLink> links = null;
                for (int j = i + 1; j < next; j++)
                {
                    var mod = slots[j];
                    if (mod == null || db.GetPart(mod.Kind).LogicScope != PartLogicScope.RelayLeftToRight) continue;
                    ref readonly var fx = ref db.GetPartEffect(mod.Kind, mod.Level);
                    bool kill = mod.Kind == Part.KillRelay;
                    affected[j, i] = affected[j, next] = true;
                    rounds[next].Skip = true;
                    costMul *= fx.CostMul;
                    (links ??= new List<ShotLink>()).Add(new ShotLink
                    {
                        Right = rounds[next].Shot, DamageScale = fx.DamageMul * strength[j],
                        Slot = j, BossThreshold = kill ? fx.Count : 0, ImpactLimit = kill ? (int)fx.Limit : fx.Count
                    });
                }
                shot.Links = links?.ToArray() ?? Array.Empty<ShotLink>();
                r.Cost = Math.Max(1f, r.Cost * costMul);
                shot.Damage *= (1f + shot.Effects.GenericBonus) * shot.CarrierScale;
                if (shot.IsBeam) shot.Damage *= 1f + shot.Effects.BeamBonus;
                shot.RangeBonus = shot.Duration - 1f;
                shot.Life = ammo.Lifetime * shot.Duration * (1f + shot.Effects.OrbitLifeBonus);
                shot.Range = ammo.Speed > 0f ? shot.Speed * shot.Life : ammo.DefaultRange * shot.Duration;
                shot.Radius = ammo.BaseRadius * shot.Area;
                gun.Duration = Math.Max(gun.Duration, shot.Duration);
                gun.Area = Math.Max(gun.Area, shot.Area);
            }

            for (int i = 0; i < n; i++)
            {
                if (slots[i]?.Kind != Part.TwinCast) continue;
                int a = Next(i, true), b = a < 0 ? -1 : Next(a, true);
                if (b < 0) continue;
                affected[i, a] = affected[i, b] = true;
                rounds[a].Pair = b;
                rounds[a].PairScale = Math.Max(0f, 1f - (1f - db.GetPartEffect(Part.TwinCast, slots[i].Level).CostMul) * strength[i]);
                rounds[b].Skip = true;
            }
            // Keep half-round ties stable across Mono and .NET (e.g. 50 * 1.61 = 80.5).
            double capacity = Math.Round((double)stats.Magazine * gun.Magazine * gun.CapacityScale, 4);
            gun.Capacity = Math.Max(1, (int)Math.Round(capacity, MidpointRounding.ToEven));
            foreach (var round in rounds)
                if (round != null && !round.Skip)
                    gun.Capacity = Math.Max(gun.Capacity, GunRuntime.AmmoCost((round.Cost +
                        (round.Pair < 0 ? 0f : rounds[round.Pair].Cost)) * round.PairScale));
        }

        static int ScaledCount(int value, float strength) =>
            Math.Max(1, (int)Math.Round(value * strength, MidpointRounding.AwayFromZero));

        static void ApplyWeapon(WeaponEffects gun, in PartEffectRow fx, float strength)
        {
            float bonus = fx.Bonus * strength;
            switch (fx.Part)
            {
                case Part.FireRate: gun.FireRate += bonus; break;
                case Part.Magazine: gun.Magazine += bonus; break;
                case Part.QuickReload: gun.ReloadSpeed += bonus; break;
                case Part.ShortMag:
                    gun.CapacityScale *= 1f + (fx.Value - 1f) * Math.Min(1f, strength);
                    gun.ReloadSpeed += bonus;
                    gun.DamageScale *= 1f + (fx.DamageMul - 1f) * strength;
                    break;
                case Part.Overflow:
                    gun.FreeCount += ScaledCount(fx.Count, strength);
                    gun.FreeBonus += bonus;
                    break;
                case Part.Fireworks:
                    gun.Fireworks += ScaledCount(fx.Count, strength);
                    gun.FireworkRatio = fx.Bonus;
                    gun.FireworkSpeed = fx.Value;
                    gun.FireworkRadius = fx.Radius;
                    gun.FireworkLife = fx.Duration;
                    break;
                case Part.Refill:
                    gun.ReserveSeconds = fx.Interval;
                    gun.SwapSeconds = fx.Duration;
                    gun.SwapBonus = bonus;
                    break;
                case Part.SwitchRate:
                    gun.SwapRate += bonus;
                    gun.SwapRateSeconds = fx.Duration;
                    break;
                case Part.Steady:
                    gun.StandingBonus += bonus;
                    gun.StandingChance = Math.Min(fx.Limit, gun.StandingChance + fx.Chance * strength);
                    break;
                case Part.Volley:
                    gun.Storage = ScaledCount(fx.Count, strength);
                    gun.StoreBonus = bonus;
                    gun.StoreDelay = fx.Duration;
                    break;
            }
        }

        static void ApplyShot(CompiledRound round, in PartEffectRow fx, float strength, int empty, ref float costMul)
        {
            ref var s = ref round.Shot;
            var f = s.Effects;
            float bonus = fx.Bonus * strength;
            int count = ScaledCount(fx.Count, strength);
            float multiplier = 1f + (fx.DamageMul - 1f) * (fx.DamageMul > 1f ? strength : Math.Min(strength, 1f));
            switch (fx.Part)
            {
                case Part.Split:
                    f.SplitCount = fx.Count;
                    f.SplitRatio = Math.Max(f.SplitRatio, bonus);
                    f.SplitJitter = fx.Value;
                    f.SplitRadius = fx.Radius;
                    break;
                case Part.Scatter:
                    s.Pellets = fx.Count;
                    f.SpreadDegrees = fx.Value;
                    // Keep the aimed shot useful when the two side shots miss.
                    float center = fx.DamageMul * Math.Max(1f, strength);
                    s.SidePelletScale = bonus / center;
                    if (s.SummonCore != null) s.CarrierScale *= center;
                    else s.Damage *= center;
                    break;
                case Part.Burst:
                    s.Burst = 1 + ScaledCount(fx.Count - 1, strength);
                    if (s.SummonCore != null) s.CarrierScale *= multiplier;
                    else s.Damage *= multiplier;
                    round.Cost += fx.CostAdd;
                    break;
                case Part.Pierce: s.Pierce += count; f.PierceBonus += bonus; break;
                case Part.Homing:
                    if (s.Trajectory == default) s.Trajectory = Part.Homing;
                    s.Speed *= 1f + bonus;
                    break;
                case Part.Orbit:
                    // Keep the carrier's arc and lifetime, and leave homing available to mushroom waves.
                    if (s.SummonCore != null)
                    {
                        s.SummonOrbitSpeed = fx.Value * strength * .25f;
                        break;
                    }
                    s.Trajectory = Part.Orbit;
                    s.OrbitSpeed = fx.Value * strength;
                    f.OrbitLifeBonus = Math.Max(f.OrbitLifeBonus, bonus);
                    break;
                case Part.Encore: (f.Encores ??= new List<float>()).Add(fx.Chance * strength); break;
                case Part.Trail:
                    f.TrailRatio += bonus;
                    f.TrailRadius = fx.Radius;
                    f.TrailLife = fx.Duration;
                    f.TrailInterval = fx.Interval;
                    break;
                case Part.ReturnShot: s.ReturnDamage = fx.DamageMul * strength; break;
                case Part.Blast: s.Blast += bonus; f.BlastRadius = fx.Radius; break;
                case Part.Overload:
                    s.Damage *= multiplier;
                    costMul *= 1f + (fx.CostMul - 1f) * Math.Min(strength, 1f);
                    break;
                case Part.Throttle:
                    round.Cost += fx.CostAdd * strength;
                    f.RefundChance += fx.Chance * strength;
                    f.RefundRatio += bonus;
                    break;
                case Part.Knockback:
                    f.Knockback += fx.Value * strength;
                    f.KnockbackDistance = fx.Radius;
                    f.CollisionDamage += bonus;
                    break;
                case Part.Pull:
                    f.PullRadius = fx.Radius * strength;
                    f.PullSpeed = fx.Value;
                    f.PullCooldown = fx.Interval;
                    break;
                case Part.Rest: f.GenericBonus += Math.Min(empty, fx.Count) * bonus; break;
                case Part.Burn: s.Burn += bonus; break;
                case Part.Freeze: s.Freeze += bonus; break;
                case Part.Lightning:
                    f.LightningHops = Math.Max(f.LightningHops, count);
                    f.ChainRadius = Math.Max(f.ChainRadius, fx.Radius);
                    s.Lightning += bonus;
                    break;
                case Part.Plague:
                    s.Plague += bonus;
                    f.PoisonRadius = fx.Radius;
                    f.PoisonShare = fx.Value;
                    break;
                case Part.Wildfire:
                    f.BurnBonus += bonus;
                    f.BurnBlast += fx.Value * strength;
                    f.BurnRadius = fx.Radius;
                    break;
                case Part.Icicle:
                    f.IceCount += count;
                    f.IceRatio = fx.Bonus;
                    f.IceSpeed = fx.Value;
                    f.IceLife = fx.Duration;
                    break;
                case Part.Conductor:
                    f.BeamBonus += bonus;
                    f.BeamHops += count;
                    f.ChainRadius = Math.Max(f.ChainRadius, fx.Radius);
                    break;
                case Part.Bounce: f.Bounces += count; f.BounceRadius = fx.Radius; break;
                case Part.Amplifier: f.GenericBonus += bonus; break;
                case Part.Caliber: s.Area += bonus; break;
                case Part.Duration: s.Duration += bonus; break;
                case Part.Lucky: f.CriticalChance += fx.Chance * strength; f.FrozenChance += fx.Value * strength; break;
                case Part.Critical:
                    f.CriticalBonus += bonus;
                    f.CriticalRefund = fx.Count;
                    f.RefundCooldown = fx.Interval;
                    break;
                case Part.FarShot: f.FarBonus += bonus; f.FarStart = fx.Value; f.FarEnd = fx.Radius; break;
                case Part.Guard: f.NearBonus += bonus; f.NearRange = fx.Radius; break;
                case Part.Momentum: f.MoveBonus += bonus; f.MoveTime = fx.Duration; break;
                default:
                    // A fused arrangement modifier has no second physical slot to link.
                    f.GenericBonus += .08f * fx.Level;
                    break;
            }
        }
    }
}
