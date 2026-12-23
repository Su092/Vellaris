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
                    list[i] = new TrialLoadout(r.Id, r.Name, catalog.GetWeapon(r.Frame).DisplayName, r.Description, r.Frame, r.PartLevel, r.Parts);
                }
                cachedCatalog = catalog;
                cachedAll = Array.AsReadOnly(list);
                return cachedAll;
            }
        }

        public readonly string Id, Name, WeaponName, Description;
        public readonly Part Frame;
        readonly int partLevel;
        readonly Part[] parts;

        TrialLoadout(string id, string name, string weaponName, string description, Part frame, int partLevel, Part[] parts)
        {
            Id = id;
            Name = name;
            WeaponName = weaponName;
            Description = description;
            Frame = frame;
            this.partLevel = partLevel;
            this.parts = parts;
        }

        public int Level => partLevel;
        public Part RepresentativePart(bool core)
        {
            foreach (var slot in parts)
                if (Parts.IsBullet(slot) == core) return slot;
            return GameDataCatalog.Current.GetWeapon(Frame).DefaultAmmo;
        }

        public string EquipmentNames => FormatEquipment(Parts.Name);
        public string FormatEquipment(Converter<Part, string> name) => string.Join(" · ", Array.ConvertAll(parts, name));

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
