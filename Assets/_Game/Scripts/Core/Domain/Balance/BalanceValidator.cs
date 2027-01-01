using System;
using System.Collections.Generic;

namespace S.Core.Balance
{
    public static class BalanceValidator
    {
        static readonly HashSet<string> ValidBehaviors = new HashSet<string>(StringComparer.Ordinal)
        {
            "Summon", "WaterDrop", "WaterGrenade", "FocusBeam", "HornWave", "ShardFan",
            "GravityOrb", "MagnetShot", "ChargeLaser", "Bubble", "Meteor", "Lance", "TwinLeaf", "Butterfly"
        };

        public static bool IsPartIconKey(string key) =>
            !string.IsNullOrEmpty(key) &&
            System.Text.RegularExpressions.Regex.IsMatch(key, @"\Acom_icon_[BP](?:0[1-9]|[1-9][0-9])\z");

        public static void Validate(BalanceDatabase db)
        {
            ref readonly var p = ref db.Player;
            Require(p.MaxHp > 0 && p.WalkSpeed > 0 && p.SprintSpeed >= p.WalkSpeed && p.Gravity > 0 && p.PickupRadius > 0,
                "Player.tsv 基础数值必须为正数且冲刺速度不低于行走速度。");

            Require(p.SprintTime > 0f && p.SprintCooldown >= 0f,
                "Player.tsv 冲刺时长必须大于零，冷却时间不能为负。");

            ref readonly var ec = ref db.Economy;
            Require(ec.MaxLevel >= 1 && ec.BagCapacity >= 2 && ec.GunLimit >= 1 && ec.MaxPartLevel == 3,
                "EconomyAndWorld.tsv 等级或背包上限配置非法。");
            Require(ec.MagnetDropChance >= 0f && ec.MagnetDropChance <= 1f &&
                    ec.NormalHeartChance >= 0f && ec.NormalHeartChance <= 1f &&
                    ec.HeartHealRatio > 0f && ec.HeartHealRatio <= 1f &&
                    ec.NormalWaterLowProb >= 0f && ec.NormalWaterLowProb <= 1f,
                "EconomyAndWorld.tsv 概率比例必须位于 [0, 1]。");

            Require(ec.FirstStationMin >= 0 && ec.FirstStationMax >= ec.FirstStationMin &&
                    ec.StationCheckMin > 0 && ec.StationCheckMax >= ec.StationCheckMin &&
                    ec.StationWeibullScale > 0 && ec.StationWeibullPower > 0 && ec.StationGuaranteeAt > 0,
                "EconomyAndWorld.tsv 升级台时间区间或分布参数非法。");
            Require(db.AvailableParts.Count >= Math.Max(5, Math.Max(ec.ShopSlots, ec.ChestPartOffers)),
                "Parts.tsv 可用奖励不足，无法无重复抽取。");
            foreach (PartRarity rarity in Enum.GetValues(typeof(PartRarity)))
                Require(ec.RewardWeight(rarity) > 0, $"EconomyAndWorld.tsv {rarity} 抽取权重必须为正。");
            Require(ec.ChestRarityStep >= 1 && ec.MaxLevel <= 10000, "EconomyAndWorld.tsv 品质步长或等级上限非法。");
            for (int level = 1; level <= ec.MaxLevel; level++)
            {
                var xp = (double)ec.XpQuadA * level * level + (double)ec.XpLinearB * level + ec.XpConstC;
                Require(xp > 0 && xp <= int.MaxValue, $"EconomyAndWorld.tsv 等级 {level} 的经验公式越界。");
            }

            var iconKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var designIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (Part enumVal in (Part[])Enum.GetValues(typeof(Part)))
            {
                if (Parts.Migrate(enumVal) != enumVal)
                {
                    Require(!db.HasPart(enumVal), $"旧编号 {enumVal} 仅用于存档迁移。");
                    continue;
                }
                if (Parts.IsFrameOnly(enumVal))
                {
                    Require(!db.HasPart(enumVal) && db.WeaponsById.ContainsKey(enumVal.ToString()),
                        $"独立武器编号 '{enumVal}' 仅应在 Weapons.tsv 中登记。");
                    continue;
                }
                Require(db.HasPart(enumVal), $"Parts.tsv 缺少枚举成员 '{enumVal}' 的定义。");
                ref readonly var part = ref db.GetPart(enumVal);
                var code = part.DesignId;
                Require(code.Length == 3 && code[0] == (part.IsBullet ? 'B' : 'P') &&
                    code[1] >= '0' && code[1] <= '9' && code[2] >= '0' && code[2] <= '9' &&
                    (code[1] != '0' || code[2] != '0') && designIds.Add(code),
                    $"Parts.tsv 中 {code} 重复或格式不正确，核心用 B01 起的编号，插件用 P01 起的编号。");
                Require(IsPartIconKey(part.IconKey) && part.IconKey["com_icon_".Length] == code[0] &&
                    iconKeys.Add(part.IconKey), $"Parts.tsv 中 {part.Id} 的图标名 {part.IconKey} 重复或格式有误，应使用 com_icon_B01、com_icon_P01 等完整资源名。");
                Require(part.LegacyEnumId == (int)enumVal,
                    $"Parts.tsv 中 '{enumVal}' 的 legacyEnumId ({part.LegacyEnumId}) 与枚举整型值 ({(int)enumVal}) 不一致。");
                Require(db.TextsById.TryGetValue(part.TextKey, out var textRow),
                    $"Parts.tsv 中 '{part.Id}' 引用的文案键 '{part.TextKey}' 在 PartsText.tsv 中不存在。");
                Require(textRow.VerifyName == part.DisplayName,
                    $"PartsText.tsv 中 '{part.Id}' 的核对名称 '{textRow.VerifyName}' 与 Parts.tsv 显示名称 '{part.DisplayName}' 不一致。");

                for (int lv = 1; lv <= 3; lv++)
                {
                    Require(!textRow.Description(lv).Contains("{") && !textRow.Description(lv, false).Contains("{"),
                        $"PartsText.tsv 的 {part.Id} 等级占位符无效。");
                    if (part.IsBullet)
                    {
                        Require(db.HasAmmoTier(enumVal, lv), $"Ammo.tsv 缺少弹芯 '{enumVal}' 的 Lv.{lv} 行。");
                        ref readonly var ammo = ref db.GetAmmo(enumVal, lv);
                        Require(ValidBehaviors.Contains(ammo.BehaviorId), $"Ammo.tsv 中 '{enumVal}' 的 behaviorId '{ammo.BehaviorId}' 未注册。");
                        Require(ammo.DamageMultiplier > 0 && ammo.Speed >= 0 && ammo.AmmoCost > 0 && ammo.BaseRadius > 0 &&
                            (ammo.Speed > 0 ? ammo.Lifetime > 0 : ammo.DefaultRange > 0), $"Ammo.tsv 数值不合法 {part.Id}/{lv}");
                        if (enumVal == Part.DewCore)
                            Require(ammo.BehaviorId == "WaterDrop" && ammo.SpecialParamId == "-", "水滴弹不使用特殊参数。");
                        else
                        {
                            Require(db.TryGetSpecialAmmo(enumVal, lv, out var special) && special.Mechanism == ammo.BehaviorId,
                                $"SpecialAmmo.tsv 机制不匹配 {part.Id}/{lv}");
                            ValidateSpecial(enumVal, lv, special);
                        }
                    }
                    else
                    {
                        Require(db.HasEffectTier(enumVal, lv), $"PartEffects.tsv 缺少配件 '{enumVal}' 的 Lv.{lv} 行。");
                        ValidateEffect(db.GetPartEffect(enumVal, lv));
                    }
                }
            }

            foreach (var pair in db.WeaponsById)
            {
                var w = pair.Value;
                Require(w.Slots >= 1 && w.Slots <= 12 && w.BaseDamage > 0 && w.Magazine > 0 && w.ReloadSeconds > 0 && w.FireRate > 0,
                    $"Weapons.tsv 中 '{w.Id}' 的枪械属性超出有效范围。");
                Require(w.PassiveValue >= 0 && w.PassiveInterval >= 0 && w.PassiveCount >= 0 && w.PassiveRadius >= 0 &&
                    !string.IsNullOrWhiteSpace(w.FormatEffect(w.SimpleTemplate)) &&
                    !string.IsNullOrWhiteSpace(w.FormatEffect(w.Template)), $"Weapons.tsv 中 '{w.Id}' 被动配置无效。");
                if (Enum.TryParse<Part>(w.Id, out var frame))
                {
                    if (frame == Part.DewCore || frame == Part.GrenadeCore || frame == Part.LilyBellStaffFrame || frame == Part.TwinStarLeafFrame)
                        Require(w.PassiveCount > 0, $"Weapons.tsv 中 '{w.Id}' 被动次数须大于零。");
                    if (frame == Part.DewCore || frame == Part.GrenadeCore)
                        Require(w.PassiveInterval > 0, $"Weapons.tsv 中 '{w.Id}' 被动周期须大于零。");
                }
                Require(db.PartsById.TryGetValue(w.DefaultAmmoId, out var defAmmo) && defAmmo.IsBullet,
                    $"Weapons.tsv 中 '{w.Id}' 的 defaultAmmoId '{w.DefaultAmmoId}' 必须是有效弹芯。");
            }

            foreach (string statusId in new[] { "Burn", "Plague", "Freeze", "BellSlow" })
                Require(db.StatusesById.ContainsKey(statusId), $"Statuses.tsv 缺少必需状态 '{statusId}'。");

            Require(db.BurnStatus.TickInterval > 0f && db.PlagueStatus.TickInterval > 0f &&
                db.PlagueStatus.MaxStacks > 0 && db.FreezeStatus.MaxStacks > 0 && db.FreezeStatus.ControlDuration > 0f,
                "Statuses.tsv 的周期、层数和冻结时长必须为正。");

            Require(db.SpawnsByMapId.ContainsKey("Map01"), "SpawnRules.tsv 缺少默认地图 'Map01'。");

            foreach (var trial in db.Trials)
            {
                Require(db.WeaponsById.TryGetValue(trial.WeaponId, out var w) && w.Enabled,
                    $"Trials.tsv 中 '{trial.Id}' 引用了不存在或未启用的武器 '{trial.WeaponId}'。");
                Require(trial.PartLevel >= 1 && trial.PartLevel <= 3 && trial.Parts.Length <= w.Slots,
                    $"Trials.tsv 中 '{trial.Id}' 的配件数量 ({trial.Parts.Length}) 超过武器槽数 ({w.Slots}) 或等级非法。");
                foreach (var pId in trial.Parts)
                    Require(db.HasPart(pId), $"Trials.tsv 中 '{trial.Id}' 包含未定义配件 '{pId}'。");
            }
        }

        static void ValidateSpecial(Part part, int level, in SpecialAmmoRow sp)
        {
            bool valid = part switch
            {
                Part.FocusCore => sp.Duration > 0f && sp.MaxCount > 0 && sp.PrimaryRatio > 0f,
                Part.SeedCore => sp.MaxCount > 0 && sp.ExtraParam > 0f,
                Part.HornCore => sp.EffectRadius > 0f && sp.MaxCount >= 0,
                Part.ChargeLaser => sp.TickInterval > 0f && sp.Duration > .1f && sp.MaxCount > 0 && sp.ExtraParam >= 0f,
                Part.Bubble => sp.TickInterval > 0f && sp.EffectRadius > 0f && sp.SecondaryRatio >= 0f,
                Part.Meteor => sp.MaxCount == 1 && sp.TickInterval > 0f && sp.Duration >= sp.TickInterval && sp.ExtraParam > 0f && sp.EffectRadius > 0f &&
                    sp.SecondaryRatio > 0f && sp.PrimaryRatio > sp.SecondaryRatio * sp.Duration,
                Part.GrenadeCore => sp.EffectRadius > 0f && sp.SecondaryRatio > 0f,
                Part.Lance => sp.PrimaryRatio > 0f,
                Part.TwinLeaf => sp.MaxCount == 2 && sp.EffectRadius > 0f && sp.SecondaryRatio > 0f,
                Part.Butterfly => sp.MaxCount > 0 && sp.Duration > 0f && sp.SecondaryRatio > 0f,
                Part.RamCore or Part.PufferCore or Part.MushroomCore =>
                    sp.MaxCount > 0 && sp.TickInterval > 0f && sp.PrimaryRatio > 0f && sp.EffectRadius > 0f &&
                    sp.ExtraParam > 0f && (part == Part.MushroomCore || sp.SecondaryRatio > 0f && sp.Duration > 0f),
                Part.Gravity => sp.Duration > 0f && sp.TickInterval > 0f && sp.EffectRadius > 0f,
                Part.Magnet => sp.Duration > 0f && sp.TickInterval > 0f && sp.MaxCount >= 2 && sp.ExtraParam > 0f,
                _ => false
            };
            Require(valid, $"SpecialAmmo.tsv 中 {part}/{level} 的数量、时长、频率或范围无效。");
        }

        static void ValidateEffect(in PartEffectRow effect)
        {
            bool valid = effect.Part switch
            {
                Part.Split => effect.Count == 3 && effect.Bonus > 0f && effect.Radius > 0f &&
                    effect.Value >= 0f && effect.Value < 60f,
                Part.Scatter => effect.Count == 3 && effect.DamageMul > 0f && effect.Bonus > 0f,
                Part.Burst => effect.Count > 1,
                Part.Trail => effect.Interval > 0f && effect.Radius > 0f && effect.Duration > 0f,
                Part.ImpactRelay or Part.Promote or Part.Volley => effect.Count > 0,
                Part.KillRelay => effect.Count > 0 && effect.Limit >= 1 && effect.Limit == (int)effect.Limit,
                Part.Pull or Part.Refill => effect.Interval > 0f,
                Part.FarShot => effect.Radius > effect.Value,
                Part.TwinCast => effect.CostMul <= 1f,
                Part.Fireworks => effect.Count > 0 && effect.Value > 0f && effect.Radius > 0f && effect.Duration > 0f,
                Part.Icicle => effect.Count > 0 && effect.Value > 0f && effect.Duration > 0f,
                _ => true
            };
            Require(valid, $"PartEffects.tsv 中 {effect.Part}/{effect.Level} 的参数与机制不匹配。");
        }

        static void Require(bool condition, string message)
        {
            if (!condition) throw new FormatException("[BalanceValidator] " + message);
        }
    }
}
