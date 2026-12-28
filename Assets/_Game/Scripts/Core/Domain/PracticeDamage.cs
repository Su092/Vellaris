using System;
using System.Collections.Generic;

namespace S.Core
{
    // The caller supplies scaled game time. Hits at exactly t - 1 have expired.
    public sealed class PracticeDamage
    {
        readonly Queue<(double time, double amount)> hits = new();
        public double Current { get; private set; }
        public double Peak { get; private set; }
        public double Total { get; private set; }

        // Freeze the one-second sample at the last hit while the live meter drains.
        const double DisplaySeconds = 20;
        double lastHitDps, displayUntil;
        public double DisplayDps(double now) => now < displayUntil ? lastHitDps : 0;

        public void Record(double now, double amount)
        {
            if (!(amount > 0) || double.IsInfinity(amount)) return;
            Advance(now);
            hits.Enqueue((now, amount));
            Current += amount;
            lastHitDps = Current;
            displayUntil = now + DisplaySeconds;
            Total += amount;
            Peak = Math.Max(Peak, Current);
        }

        public void Advance(double now)
        {
            while (hits.Count > 0 && hits.Peek().time <= now - 1)
                Current -= hits.Dequeue().amount;
            if (hits.Count == 0) Current = 0;
        }

        public void Reset()
        {
            hits.Clear();
            lastHitDps = displayUntil = 0;
            Current = Peak = Total = 0;
        }
    }
}
