using System.Collections.Generic;
using S.Core;

namespace S.AppServices
{
    internal sealed class DamageLedger
    {
        readonly Dictionary<Part, double> byWeapon = new Dictionary<Part, double>();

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
