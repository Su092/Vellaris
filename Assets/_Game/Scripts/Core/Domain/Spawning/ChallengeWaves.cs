using System;

namespace S.Core.Spawning
{
    // The clock is tied to stage four, not to kill speed. Each gap is a real
    // cease-fire for reinforcements; survivors and loot stay on the field.
    internal sealed class ChallengeWaves
    {
        internal readonly struct Tide
        {
            internal readonly int End, RestEnd, CapBonus;
            internal readonly float Rate, Interval;
            internal readonly int[] Weights;

            internal Tide(int end, int restEnd, int capBonus, float rate, float interval, params int[] weights)
            {
                End = end;
                RestEnd = restEnd;
                CapBonus = capBonus;
                Rate = rate;
                Interval = interval;
                Weights = weights;
            }
        }

        // End points in percent. Weights follow EnemyRegistry's seven pack patterns:
        // melee, fast, ranged, heavy, bomber, special, encirclement.
        static readonly Tide[] Tides =
        {
            new(16, 20,  2, 1.28f, .81f, 32, 38, 10,  6,  6,  4,  4),
            new(30, 34,  6, 1.42f, .74f, 17, 20, 30,  6,  7, 10, 10),
            new(48, 52,  8, 1.56f, .70f, 15, 14, 10, 32,  7, 16,  6),
            new(70, 74, 10, 1.64f, .68f, 10, 24, 13,  8,  8, 10, 27),
            new(95,100, 12, 1.72f, .65f,  8, 23, 12, 14, 10, 16, 17)
        };
        static readonly int[] EliteNodes = { 10, 25, 41, 60, 78, 90 };
        internal int Index { get; private set; }
        internal int Number => Index + 1;
        internal static int Count => Tides.Length;
        internal Tide Current => Tides[Index];
        internal bool Resting { get; private set; }
        internal float UntilChange { get; private set; }
        internal float Rate { get; private set; }
        internal bool EliteDue(int cursor, float progress) =>
            cursor < EliteNodes.Length && progress * 100 >= EliteNodes[cursor];

        // A single shooter may lead the player at a time, even in a full pack.
        float nextIntercept;
        internal bool TryIntercept(float elapsed)
        {
            if (Resting || elapsed < nextIntercept || (Number != 2 && Number != 4 && Number != 5)) return false;
            nextIntercept = elapsed + (Number == 2 ? 3f : Number == 4 ? 2.5f : 2f);
            return true;
        }

        internal void Update(float progress, int seconds)
        {
            float percent = progress * 100;
            int i = 0;
            while (i + 1 < Count && percent >= Tides[i].RestEnd) i++;
            Index = i;
            Resting = percent >= Current.End;
            UntilChange = Math.Max(0, ((Resting ? Current.RestEnd : Current.End) - percent) * seconds / 100);
            // Give the player time to orient before the first pursuit.
            Rate = Resting ? 0 : percent < 3 ? .8f : Current.Rate;
        }
    }
}
