using System;
using System.Collections.Generic;
using S.Core.Balance;

namespace S.Core.Weapons
{
    internal sealed class CompiledRound
    {
        public Shot Shot;
        public float Cost, Delay, ChargeBonus, ChargeFee, PairScale;
        public int Pair = -1;
        public bool Alternate, UseSecond, Skip, FixedCost;
    }

    internal static class LoadoutCompiler
    {
        public static void Compile(
            IGameDataCatalog catalog,
            Part frame,
            in GunStats stats,
            ChainItem[] equipment,
            ChainItem[] resolvedSlots,
            int[] copySources,
            CompiledRound[] rounds,
            bool[,] affectedSlots,
            out int capacity,
            out float reloadSpeed,
            out float fireRate)
        {
            Array.Clear(affectedSlots, 0, affectedSlots.Length);
            int slotCount = resolvedSlots.Length;

            // Stage 1: Left-to-right Echo copy expansion.
            int previous = -1;
            for (int i = 0; i < slotCount; i++)
            {
                var item = equipment[i];
                copySources[i] = -1;
                resolvedSlots[i] = item;
                if (item == null) continue;
                ref readonly var meta = ref catalog.GetPart(item.Kind);
                if (meta.LogicScope == PartLogicScope.CopyLeftSlot)
                {
                    var source = previous < 0 ? null : resolvedSlots[previous];
                    copySources[i] = source == null ? -1 : previous;
                    resolvedSlots[i] = source == null ? null : new ChainItem(source.Kind) { Level = item.Level };
                }
                previous = i;
            }

            float cap = stats.Magazine;
            reloadSpeed = 1f;
            fireRate = 1f;

            // Stage 2 & 3: Right-to-left bullet build & downstream relay capture.
            var linkBuffer = new List<ShotLink>(4);
            for (int i = rounds.Length - 1; i >= 0; --i)
            {
                var original = equipment[i];
                if (original?.InheritedKind is Part donor && catalog.GetPart(donor).LogicScope == PartLogicScope.WholeGunWeapon)
                {
                    ref readonly var bonus = ref catalog.GetPartEffect(donor, original.InheritedLevel);
                    cap *= Half(bonus.MagazineMul);
                    reloadSpeed *= Half(bonus.ReloadSpeedMul);
                    fireRate *= Half(bonus.FireRateMul);
                }
                var item = resolvedSlots[i];
                rounds[i] = item != null && catalog.GetPart(item.Kind).IsBullet
                    ? BuildBulletRound(catalog, frame, in stats, equipment, resolvedSlots, rounds.Length, affectedSlots, i, item.Level)
                    : null;

                if (item == null) continue;
                ref readonly var itemMeta = ref catalog.GetPart(item.Kind);
                if (!itemMeta.IsBullet && itemMeta.LogicScope == PartLogicScope.WholeGunWeapon)
                {
                    ref readonly var weaponFx = ref catalog.GetPartEffect(item.Kind, item.Level);
                    cap *= weaponFx.MagazineMul;
                    reloadSpeed *= weaponFx.ReloadSpeedMul;
                    fireRate *= weaponFx.FireRateMul;
                }

                var r = rounds[i];
                if (r == null) continue;
                affectedSlots[i, i] = true;

                int next = FindBullet(catalog, resolvedSlots, rounds.Length, i, 1);
                int end = next < 0 ? rounds.Length : next;
                linkBuffer.Clear();
                for (int j = i + 1; j < end; j++)
                {
                    var mod = resolvedSlots[j];
                    if (mod == null || next < 0) continue;
                    ref readonly var modMeta = ref catalog.GetPart(mod.Kind);
                    if (modMeta.LogicScope != PartLogicScope.RelayLeftToRight) continue;
                    ref readonly var fx = ref catalog.GetPartEffect(mod.Kind, mod.Level);
                    if (mod.Kind == Part.ImpactRelay)
                    {
                        affectedSlots[j, i] = affectedSlots[j, next] = true;
                        linkBuffer.Add(new ShotLink { Right = rounds[next].Shot, DamageScale = fx.RelayValue });
                    }
                    else if (mod.Kind == Part.KillRelay)
                    {
                        affectedSlots[j, i] = affectedSlots[j, next] = true;
                        rounds[next].Skip = true;
                        linkBuffer.Add(new ShotLink { Right = rounds[next].Shot, KillChance = fx.RelayValue });
                    }
                }
                r.Shot.Links = linkBuffer.Count == 0 ? Array.Empty<ShotLink>() : linkBuffer.ToArray();
            }

            // Stage 4: Left-to-right dual-bullet pairing (TwinCast / Alternation).
            for (int i = 0; i < rounds.Length; i++)
            {
                var mod = resolvedSlots[i];
                if (mod == null) continue;
                ref readonly var modMeta = ref catalog.GetPart(mod.Kind);
                if (modMeta.LogicScope != PartLogicScope.PairRightTwo) continue;
                int a = FindBullet(catalog, resolvedSlots, rounds.Length, i, 1);
                int b = a < 0 ? -1 : FindBullet(catalog, resolvedSlots, rounds.Length, a, 1);
                if (b < 0 || rounds[a].Skip || rounds[a].Pair >= 0 || rounds[b].Skip) continue;

                ref readonly var fx = ref catalog.GetPartEffect(mod.Kind, mod.Level);
                affectedSlots[i, a] = affectedSlots[i, b] = true;
                rounds[a].Pair = b;
                rounds[b].Skip = true;
                rounds[a].Alternate = mod.Kind == Part.Alternation;
                rounds[a].PairScale = fx.RelayValue;
            }

            capacity = (int)Math.Round(cap);
        }

        static int FindBullet(IGameDataCatalog catalog, ChainItem[] slots, int length, int from, int step)
        {
            for (int i = from + step; i >= 0 && i < length; i += step)
                if (slots[i] != null && catalog.GetPart(slots[i].Kind).IsBullet) return i;
            return -1;
        }

        static float Half(float multiplier) => 1f + (multiplier - 1f) * .5f;

        // Continuous bonuses and penalties retain half their delta. Discrete mechanics yield
        // one related stat instead of creating another slot, firing sequence or recursive link.
        static void Inherit(IGameDataCatalog catalog, Part donor, int level, float baseDamage,
            ref Shot shot, ref float cost)
        {
            if (catalog.GetPart(donor).IsBullet)
            {
                shot.Damage += .5f * baseDamage * catalog.GetAmmo(donor, level).DamageMultiplier;
                return;
            }
            ref readonly var fx = ref catalog.GetPartEffect(donor, level);
            switch (donor)
            {
                case Part.Echo:
                case Part.TwinCast:
                case Part.Alternation:
                case Part.ImpactRelay:
                case Part.KillRelay:
                    shot.Damage *= 1f + .08f * level;
                    return;
                case Part.Scatter: shot.Damage *= 1f + fx.SidePelletScale; break;
                case Part.Charge: shot.Damage *= 1f + fx.ChargeBonus * .1f; break;
                case Part.Burst: shot.Damage *= 1f + (fx.BurstCount - 1) * .12f; break;
                case Part.Throttle: cost *= .8f; break;
                case Part.Homing:
                case Part.Guidance:
                case Part.Orbit:
                    if (shot.Trajectory == default)
                    {
                        shot.Trajectory = donor;
                        shot.OrbitSpeed = fx.OrbitSpeed * .5f;
                    }
                    else shot.RangeBonus += .1f * level;
                    break;
            }
            shot.Damage *= Half(fx.DamageMul);
            shot.Speed *= Half(fx.SpeedMul);
            shot.Radius *= Half(fx.RadiusMul);
            shot.Area *= Half(fx.AreaMul);
            shot.Duration *= Half(fx.DurationMul);
            shot.Spread *= Half(fx.SpreadMul);
            shot.RangeBonus = (1f + shot.RangeBonus) * Half(fx.LifetimeMul) - 1f + .5f * fx.RangeBonusAdd;
            cost *= Half(fx.CostMul);
            shot.Pierce += (fx.PierceAdd + 1) / 2;
            shot.Lightning += .5f * fx.LightningRatio;
            shot.Blast += .5f * fx.BlastRatio;
            shot.Burn += .5f * fx.BurnRatio;
            shot.Freeze += .5f * fx.FreezeRatio;
            shot.Plague += .5f * fx.PlagueMaxHpRatio;
            shot.ReturnDamage += .5f * fx.ReturnRatio;
        }

        static CompiledRound BuildBulletRound(
            IGameDataCatalog catalog,
            Part frame,
            in GunStats stats,
            ChainItem[] equipment,
            ChainItem[] slots,
            int length,
            bool[,] affectedSlots,
            int index,
            int level)
        {
            Part kind = slots[index].Kind;
            ref readonly var ammo = ref catalog.GetAmmo(kind, level);
            var r = new CompiledRound { Cost = ammo.AmmoCost, Delay = 1f / stats.Rate };
            ref Shot s = ref r.Shot;
            s.SourceFrame = frame;
            s.Kind = kind;
            s.Level = level;
            s.Damage = stats.Damage * ammo.DamageMultiplier;
            s.Speed = ammo.Speed;
            s.Radius = ammo.BaseRadius;
            s.Area = s.Duration = s.Spread = 1f;
            s.Pellets = s.Burst = 1;

            float costMultiplier = 1f;
            int chargeSource = -1, burstSource = -1, returnSource = -1, throttleSource = -1;
            float throttleScale = 1f;

            void ReplaceSource(ref int previousSource, int currentSource)
            {
                if (previousSource >= 0) affectedSlots[previousSource, index] = false;
                previousSource = currentSource;
            }

            for (int i = 0; i < length; i++)
            {
                var mod = slots[i];
                if (mod == null) continue;
                ref readonly var meta = ref catalog.GetPart(mod.Kind);
                if (meta.IsBullet) continue;

                bool applies = meta.LogicScope switch
                {
                    PartLogicScope.WholeGunBullets => true,
                    PartLogicScope.RightBullet => FindBullet(catalog, slots, length, i, 1) == index,
                    PartLogicScope.BothAdjacentBullets => FindBullet(catalog, slots, length, i, 1) == index
                                                       || FindBullet(catalog, slots, length, i, -1) == index,
                    _ => false
                };
                if (!applies) continue;

                ref readonly var fx = ref catalog.GetPartEffect(mod.Kind, mod.Level);
                if (fx.TrajectoryPart != default)
                {
                    if (s.Trajectory != default) continue;
                    s.Trajectory = fx.TrajectoryPart;
                    s.OrbitSpeed = fx.OrbitSpeed;
                    s.Damage *= fx.DamageMul;
                    costMultiplier *= fx.CostMul;
                    affectedSlots[i, index] = true;
                    continue;
                }

                if (fx.Pellets > 1)
                {
                    if (s.Pellets != 1) continue;
                    s.Pellets = fx.Pellets;
                    s.SidePelletScale = fx.SidePelletScale;
                    costMultiplier *= fx.CostMul;
                    affectedSlots[i, index] = true;
                    continue;
                }

                bool appliedAny = false;
                if (fx.ChargeBonus > 0f)
                {
                    ReplaceSource(ref chargeSource, i);
                    r.ChargeBonus = fx.ChargeBonus;
                    r.ChargeFee = fx.ChargeTickFee;
                    appliedAny = true;
                }
                if (fx.ReturnRatio > 0f)
                {
                    ReplaceSource(ref returnSource, i);
                    s.ReturnDamage = fx.ReturnRatio;
                    appliedAny = true;
                }
                if (fx.FixedCost > 0)
                {
                    ReplaceSource(ref throttleSource, i);
                    r.FixedCost = true;
                    throttleScale = fx.ThrottleScale;
                    appliedAny = true;
                }
                if (fx.BurstCount > 1)
                {
                    ReplaceSource(ref burstSource, i);
                    s.Burst = fx.BurstCount;
                    appliedAny = true;
                }

                if (fx.DamageMul != 1f) { s.Damage *= fx.DamageMul; appliedAny = true; }
                if (fx.SpeedMul != 1f) { s.Speed *= fx.SpeedMul; appliedAny = true; }
                if (fx.RadiusMul != 1f) { s.Radius *= fx.RadiusMul; appliedAny = true; }
                if (fx.AreaMul != 1f) { s.Area *= fx.AreaMul; appliedAny = true; }
                if (fx.DurationMul != 1f) { s.Duration *= fx.DurationMul; appliedAny = true; }
                if (fx.SpreadMul != 1f) { s.Spread *= fx.SpreadMul; appliedAny = true; }
                if (fx.CostMul != 1f) { costMultiplier *= fx.CostMul; appliedAny = true; }
                if (fx.PierceAdd != 0) { s.Pierce += fx.PierceAdd; appliedAny = true; }
                if (fx.LightningRatio > 0f) { s.Lightning += fx.LightningRatio; appliedAny = true; }
                if (fx.BlastRatio > 0f) { s.Blast += fx.BlastRatio; appliedAny = true; }
                if (fx.BurnRatio > 0f) { s.Burn += fx.BurnRatio; appliedAny = true; }
                if (fx.FreezeRatio > 0f) { s.Freeze += fx.FreezeRatio; appliedAny = true; }
                if (fx.PlagueMaxHpRatio > 0f) { s.Plague += fx.PlagueMaxHpRatio; appliedAny = true; }
                if (fx.RangeBonusAdd != 0f) { s.RangeBonus += fx.RangeBonusAdd; appliedAny = true; }
                if (fx.LifetimeMul != 1f) { s.RangeBonus = (1f + s.RangeBonus) * fx.LifetimeMul - 1f; appliedAny = true; }

                if (appliedAny) affectedSlots[i, index] = true;
            }

            if (r.ChargeBonus > 0f)
            {
                s.Burst = 1;
                if (burstSource >= 0) affectedSlots[burstSource, index] = false;
            }
            // Read the physical slot once. Echo copies the main effect, never an extra inheritance.
            for (int i = 0; i < length; i++)
            {
                var item = equipment[i];
                if (!(item?.InheritedKind is Part donor)) continue;
                var scope = catalog.GetPart(donor).LogicScope;
                if (scope == PartLogicScope.WholeGunWeapon) continue;
                if (catalog.GetPart(item.Kind).IsBullet)
                {
                    if (index != i) continue;
                }
                else if (scope == PartLogicScope.RightBullet && FindBullet(catalog, slots, length, i, 1) != index)
                    continue;
                else if (scope == PartLogicScope.BothAdjacentBullets && FindBullet(catalog, slots, length, i, 1) != index &&
                         FindBullet(catalog, slots, length, i, -1) != index) continue;
                Inherit(catalog, donor, item.InheritedLevel, stats.Damage, ref s, ref costMultiplier);
                affectedSlots[i, index] = true;
            }
            s.Damage *= throttleScale;
            r.Cost = r.FixedCost ? 1f : r.Cost * costMultiplier * (s.Burst > 1 ? 2f : 1f);
            s.Life = ammo.Lifetime * (1f + s.RangeBonus);
            s.Range = ammo.Speed == 0f ? ammo.DefaultRange * (1f + s.RangeBonus) : s.Speed * s.Life;
            s.Radius *= s.Area;
            return r;
        }
    }
}
