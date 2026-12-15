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

        public void Record(double now, double amount)
        {
            if (!(amount > 0) || double.IsInfinity(amount)) return;
            Advance(now);
            hits.Enqueue((now, amount));
            Current += amount;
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
            Current = Peak = Total = 0;
        }
    }
}
