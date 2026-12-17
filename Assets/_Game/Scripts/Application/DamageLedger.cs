using System.Collections.Generic;
using S.Core;

namespace S.AppServices
{
    internal sealed class DamageLedger
    {
        readonly Dictionary<Part, double> byWeapon = new Dictionary<Part, double>();

        [System.Serializable]
        internal struct Entry { public Part frame; public double total; }

        internal Entry[] Capture()
        {
            var result = new Entry[byWeapon.Count];
            int i = 0;
            foreach (var pair in byWeapon)
                result[i++] = new Entry { frame = pair.Key, total = pair.Value };
            return result;
        }

        public double GetDamage(Part frame) =>
            byWeapon.TryGetValue(frame, out double value) ? value : 0d;

        public void Record(Part frame, double amount)
        {
            if (frame == default || amount <= 0d) return;
            byWeapon[frame] = GetDamage(frame) + amount;
        }

        public void RecordPlagueTick(Dictionary<Part, int> sources, int totalLayers, double lostHp)
        {
            if (sources == null || totalLayers <= 0 || lostHp <= 0d) return;
            foreach (var pair in sources)
                Record(pair.Key, lostHp * pair.Value / totalLayers);
        }
    }
}
