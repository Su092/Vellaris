using System.Linq;
using S.Core;
using S.Core.Progression;
using UnityEngine;

namespace S.AppServices
{
    internal static class PreparationStore
    {
        const string Key = "S.Preparation.v1";
        // Keep automated play checks isolated from the player's profile.
        static string testProfile;

        internal static Preparation Load()
        {
            string value = Application.isBatchMode ? testProfile : PlayerPrefs.GetString(Key);
            if (string.IsNullOrEmpty(value)) return new Preparation();
            var fields = value.Split(',');
            if (fields.Length < 2 || !int.TryParse(fields[0], out int unlocked) ||
                !int.TryParse(fields[1], out int equipped)) return new Preparation();
            var setup = new Preparation((MagicItem)unlocked, (MagicItem)equipped);
            for (int i = 2; i < fields.Length; i++)
                if (int.TryParse(fields[i], out int id)) setup.TryBlock((Part)id, true);
            return setup;
        }

        internal static void Save(Preparation setup)
        {
            var blocked = Parts.Available.Where(setup.IsBlocked).Select(p => (int)p);
            string value = $"{(int)setup.Unlocked},{(int)setup.Equipped}," + string.Join(",", blocked);
            if (Application.isBatchMode) { testProfile = value; return; }
            PlayerPrefs.SetString(Key, value);
            PlayerPrefs.Save();
        }
    }
}
