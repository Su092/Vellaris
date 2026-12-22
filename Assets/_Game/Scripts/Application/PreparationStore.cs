using System.Globalization;
using System.Linq;
using S.Core;
using S.Core.Progression;
using UnityEngine;

namespace S.AppServices
{
    internal static class PreparationStore
    {
        const string Key = "S.Preparation.v1";
        const string RadiusPrefix = "radius=";
        // Keep automated play checks isolated from the player's profile.
        static string testProfile;

        internal static string Legacy => Application.isBatchMode ? testProfile : PlayerPrefs.GetString(Key);
        internal static Preparation Load() => Decode(SaveSlots.Current?.preparation ?? Legacy);

        internal static Preparation Decode(string value)
        {
            if (string.IsNullOrEmpty(value)) return new Preparation();
            var fields = value.Split(',');
            if (fields.Length < 2 || !int.TryParse(fields[0], out int unlocked) ||
                !int.TryParse(fields[1], out int equipped)) return new Preparation();
            var setup = new Preparation((MagicItem)unlocked, (MagicItem)equipped);
            for (int i = 2; i < fields.Length; i++)
            {
                if (int.TryParse(fields[i], out int id)) setup.TryBlock(Parts.Migrate((Part)id), true);
                else if (fields[i].StartsWith(RadiusPrefix, System.StringComparison.Ordinal) &&
                    float.TryParse(fields[i].Substring(RadiusPrefix.Length), NumberStyles.Float, CultureInfo.InvariantCulture, out float bonus))
                    setup.SetPickupRadiusBonus(bonus);
            }
            return setup;
        }

        internal static void Save(Preparation setup)
        {
            var blocked = Parts.Available.Where(setup.IsBlocked).Select(p => (int)p);
            string value = $"{(int)setup.Unlocked},{(int)setup.Equipped}," + string.Join(",", blocked);
            if (setup.PickupRadiusBonus > 0f)
                value += "," + RadiusPrefix + setup.PickupRadiusBonus.ToString("R", CultureInfo.InvariantCulture);
            if (SaveSlots.Current != null)
            {
                SaveSlots.Current.preparation = value;
                // Battle rewards are committed together with the matching combat snapshot.
                if (!SaveSlots.Current.inBattle) SaveSlots.Save();
                return;
            }
            if (Application.isBatchMode) { testProfile = value; return; }
            PlayerPrefs.SetString(Key, value);
            PlayerPrefs.Save();
        }
    }
}
