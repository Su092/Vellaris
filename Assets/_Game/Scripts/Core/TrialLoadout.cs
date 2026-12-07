using System;

namespace S.Core
{
    public sealed class TrialLoadout
    {
        public static readonly System.Collections.Generic.IReadOnlyList<TrialLoadout> All =
            Array.AsReadOnly(new[] {
                new TrialLoadout("扇面磁网", "荚铃", "扇射三枚异极交替的磁弹，露珠直击阵线中央。", Part.SeedCore,
                    Part.TwinCast, Part.Scatter, Part.Area, Part.Magnet, Part.DewCore, Part.FireRate),
                new TrialLoadout("燃烬花火", "青籽短铳", "蓄力把水冠弹打进怪群，落地成片点燃，命中接射火种露珠。", Part.GrenadeCore,
                    Part.Charge, Part.Burn, Part.GrenadeCore, Part.ImpactRelay, Part.Burn, Part.DewCore, Part.Duration),
                new TrialLoadout("孢潮回声", "荚铃", "每枪四连发穿透荚籽，伴随一道带毒音浪；沿怪群纵深叠毒。", Part.SeedCore,
                    Part.TwinCast, Part.Burst, Part.Plague, Part.SeedCore, Part.Plague, Part.HornCore, Part.Pierce, Part.Magazine),
                new TrialLoadout("冰棱合奏", "双叉音枪", "四连冰露与聚焦光束轮射，对准同一目标积满十层霜冻。", Part.FocusCore,
                    Part.Alternation, Part.Burst, Part.DewCore, Part.FocusCore, Part.Freeze, Part.FireRate),
                new TrialLoadout("四重星落", "青籽短铳", "引力场击杀敌人时有80%概率在其四周依次落下四枚引力弹。", Part.GrenadeCore,
                    Part.Overload, Part.Gravity, Part.KillRelay, Part.Burst, Part.Gravity, Part.Area),
                new TrialLoadout("引火哨队", "三孔笛枪", "朝地面散射部署帕鲁。伙伴扇射火种、跳电，命中再射荚籽。", Part.DewCore,
                    Part.Scatter, Part.Burn, Part.Lightning, Part.Palu, Part.ImpactRelay, Part.SeedCore),
                new TrialLoadout("雷光织梭", "双叉音枪", "蓄力后松开，光束持续命中时跳电，并从命中点接射正负交替的磁力弹。", Part.FocusCore,
                    Part.Lightning, Part.ChargeLaser, Part.ImpactRelay, Part.Magnet, Part.Magazine, Part.QuickReload)
            });

        public readonly string Name, WeaponName, Description;
        public readonly Part Frame;
        readonly Part[] parts;

        TrialLoadout(string name, string weaponName, string description, Part frame, params Part[] parts)
        {
            Name = name;
            WeaponName = weaponName;
            Description = description;
            Frame = frame;
            this.parts = parts;
        }

        public string EquipmentNames => string.Join(" · ", Array.ConvertAll(parts, Parts.Name));

        public void Equip(RunState run)
        {
            var rack = new ChainItem[run.Equipment.Length];
            for (int i = 0; i < parts.Length; i++)
                rack[i] = new ChainItem(parts[i]) { Level = 3 };
            run.EquipRack(rack, Frame);
        }
    }
}
