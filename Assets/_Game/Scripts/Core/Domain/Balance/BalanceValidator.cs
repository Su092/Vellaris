using System;
using System.Collections.Generic;

namespace S.Core.Balance
{
    public static class BalanceValidator
    {
        static readonly HashSet<string> ValidBehaviors = new HashSet<string>(StringComparer.Ordinal)
        {
            "WaterDrop", "WaterGrenade", "FocusBeam", "HornWave", "QuickSeed",
            "GravityOrb", "MagnetShot", "ChargeLaser", "PaluOrb"
        };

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
            Require(ec.ChestRarityStep >= 1 && ec.MaxLevel <= 10000, "EconomyAndWorld.tsv 品质步长或等级上限非法。");
            for (int level = 1; level <= ec.MaxLevel; level++)
            {
                var xp = (double)ec.XpQuadA * level * level + (double)ec.XpLinearB * level + ec.XpConstC;
                Require(xp > 0 && xp <= int.MaxValue, $"EconomyAndWorld.tsv 等级 {level} 的经验公式越界。");
            }

            foreach (Part enumVal in (Part[])Enum.GetValues(typeof(Part)))
            {
                if (Parts.IsFrameOnly(enumVal))
                {
                    Require(!db.HasPart(enumVal) && db.WeaponsById.ContainsKey(enumVal.ToString()),
                        $"独立武器编号 '{enumVal}' 仅应在 Weapons.tsv 中登记。");
                    continue;
                }
                Require(db.HasPart(enumVal), $"Parts.tsv 缺少枚举成员 '{enumVal}' 的定义。");
                ref readonly var part = ref db.GetPart(enumVal);
                Require(part.LegacyEnumId == (int)enumVal,
                    $"Parts.tsv 中 '{enumVal}' 的 legacyEnumId ({part.LegacyEnumId}) 与枚举整型值 ({(int)enumVal}) 不一致。");
                Require(db.TextsById.TryGetValue(part.TextKey, out var textRow),
                    $"Parts.tsv 中 '{part.Id}' 引用的文案键 '{part.TextKey}' 在 PartsText.tsv 中不存在。");
                Require(textRow.VerifyName == part.DisplayName,
                    $"PartsText.tsv 中 '{part.Id}' 的核对名称 '{textRow.VerifyName}' 与 Parts.tsv 显示名称 '{part.DisplayName}' 不一致。");

                for (int lv = 1; lv <= 3; lv++)
                {
                    if (part.IsBullet)
                    {
                        Require(db.HasAmmoTier(enumVal, lv), $"Ammo.tsv 缺少弹芯 '{enumVal}' 的 Lv.{lv} 行。");
                        ref readonly var ammo = ref db.GetAmmo(enumVal, lv);
                        Require(ValidBehaviors.Contains(ammo.BehaviorId), $"Ammo.tsv 中 '{enumVal}' 的 behaviorId '{ammo.BehaviorId}' 未注册。");
                        if (ammo.SpecialParamId != "-")
                            Require(db.SpecialById.ContainsKey(ammo.SpecialParamId),
                                $"Ammo.tsv 中 '{enumVal}' 引用的 specialParamId '{ammo.SpecialParamId}' 不存在于 SpecialAmmo.tsv。");
                    }
                    else
                    {
                        Require(db.HasEffectTier(enumVal, lv), $"PartEffects.tsv 缺少配件 '{enumVal}' 的 Lv.{lv} 行。");
                    }
                }
            }

            foreach (var pair in db.WeaponsById)
            {
                var w = pair.Value;
                Require(w.Slots >= 1 && w.Slots <= 12 && w.BaseDamage > 0 && w.Magazine > 0 && w.ReloadSeconds > 0 && w.FireRate > 0,
                    $"Weapons.tsv 中 '{w.Id}' 的枪械属性超出有效范围。");
                Require(db.PartsById.TryGetValue(w.DefaultAmmoId, out var defAmmo) && defAmmo.IsBullet,
                    $"Weapons.tsv 中 '{w.Id}' 的 defaultAmmoId '{w.DefaultAmmoId}' 必须是有效弹芯。");
            }

            foreach (string statusId in new[] { "Burn", "Plague", "Freeze", "BellSlow" })
                Require(db.StatusesById.ContainsKey(statusId), $"Statuses.tsv 缺少必需状态 '{statusId}'。");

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

        static void Require(bool condition, string message)
        {
            if (!condition) throw new FormatException("[BalanceValidator] " + message);
        }
    }
}
