using System;
using System.Collections.Generic;

namespace S.Core
{
    internal sealed class ShieldPool
    {
        const double Hold = 5, Fade = 1;

        [Serializable]
        internal struct Layer
        {
            public double amount, remaining;
        }

        // Oldest first. Neither taking a hit nor gaining another layer resets a timer.
        readonly List<Layer> layers = new List<Layer>();
        internal float Total
        {
            get
            {
                double sum = 0;
                foreach (var layer in layers) sum += layer.amount;
                return (float)sum;
            }
        }

        internal void Add(float amount)
        {
            if (amount > 0f) layers.Add(new Layer { amount = amount, remaining = Hold + Fade });
        }

        // Return the damage that reaches HP.
        internal float Absorb(float damage)
        {
            if (layers.Count == 0 || damage <= 0f) return damage;
            float total = Total;
            if (damage >= total)
            {
                layers.Clear();
                return damage - total;
            }

            double left = damage;
            int spent = 0;
            while (left > 0)
            {
                var layer = layers[spent];
                if (left < layer.amount)
                {
                    layer.amount -= left;
                    layers[spent] = layer;
                    break;
                }
                left -= layer.amount;
                spent++;
            }
            if (spent > 0) layers.RemoveRange(0, spent);
            return 0f;
        }

        internal bool Tick(float dt)
        {
            if (dt <= 0f || layers.Count == 0) return false;
            bool changed = false;
            for (int i = layers.Count - 1; i >= 0; i--)
            {
                var layer = layers[i];
                double before = layer.remaining;
                layer.remaining -= dt;
                if (layer.remaining <= 0)
                {
                    // All earlier layers have also expired.
                    layers.RemoveRange(0, i + 1);
                    return true;
                }
                if (layer.remaining < Fade)
                {
                    // Fade the unspent amount over the time left, even across a long frame.
                    layer.amount *= layer.remaining / Math.Min(before, Fade);
                    changed = true;
                }
                layers[i] = layer;
            }
            return changed;
        }

        internal Layer[] Capture() => layers.ToArray();

        internal void Restore(Layer[] saved, float legacyTotal = 0f)
        {
            layers.Clear();
            if (saved != null && saved.Length > 0) layers.AddRange(saved);
            else Add(legacyTotal);
        }
    }
}
