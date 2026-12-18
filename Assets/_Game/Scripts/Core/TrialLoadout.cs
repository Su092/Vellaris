using System;
using System.Collections.Generic;
using S.Core.Balance;

namespace S.Core
{
    public sealed class TrialLoadout
    {
        static IGameDataCatalog cachedCatalog;
        static IReadOnlyList<TrialLoadout> cachedAll;

        public static IReadOnlyList<TrialLoadout> All
        {
            get
            {
                var catalog = GameDataCatalog.Current;
                if (cachedAll != null && ReferenceEquals(cachedCatalog, catalog))
                    return cachedAll;
                var rows = catalog.Trials;
                var list = new TrialLoadout[rows.Count];
                for (int i = 0; i < rows.Count; i++)
                {
                    var r = rows[i];
                    list[i] = new TrialLoadout(r.Name, r.WeaponName, r.Description, r.Frame, r.PartLevel, r.Parts);
                }
                cachedCatalog = catalog;
                cachedAll = Array.AsReadOnly(list);
                return cachedAll;
            }
        }

        public readonly string Name, WeaponName, Description;
        public readonly Part Frame;
        readonly int partLevel;
        readonly Part[] parts;

        TrialLoadout(string name, string weaponName, string description, Part frame, int partLevel, Part[] parts)
        {
            Name = name;
            WeaponName = weaponName;
            Description = description;
            Frame = frame;
            this.partLevel = partLevel;
            this.parts = parts;
        }

        public string EquipmentNames => string.Join(" · ", Array.ConvertAll(parts, Parts.Name));

        public void Equip(RunState run)
        {
            var rack = new ChainItem[run.Equipment.Length];
            for (int i = 0; i < parts.Length; i++)
                if (run.Allows(parts[i])) rack[i] = new ChainItem(parts[i]) { Level = partLevel };
            if (!Array.Exists(rack, item => item != null && Parts.IsBullet(item.Kind)))
                rack[Array.IndexOf(rack, null)] = new ChainItem(run.StartingBullet(GameDataCatalog.Current.GetWeapon(Frame).DefaultAmmo)) { Level = partLevel };
            run.EquipRack(rack, Frame);
        }
    }
}
