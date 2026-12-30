using System;
using System.Collections.Generic;

namespace S.Core.Spawning
{
    public sealed class MapRoute
    {
        public const int Length = 4;
        readonly string[] maps = new string[Length];
        public int Seed { get; }
        public string this[int index] => maps[index];

        internal static MapRoute Restore(string[] order, int seed)
        {
            if (order == null || order.Length != Length) throw new ArgumentException(nameof(order));
            var route = new MapRoute(order, seed);
            Array.Copy(order, route.maps, Length);
            return route;
        }

        internal bool CanOffer(int next, string id) =>
            next > 0 && next < Length && !string.IsNullOrWhiteSpace(id) &&
            Array.IndexOf(maps, id, 0, next + 1) < 0;

        // Keep the current route intact until the new scene accepts the transfer.
        internal MapRoute Choose(int next, string id)
        {
            if (maps[next] == id) return this;
            if (!CanOffer(next, id)) throw new ArgumentException(nameof(id));
            var route = Restore(maps, Seed);
            int later = Array.IndexOf(maps, id, next + 1);
            if (later >= 0) route.maps[later] = maps[next];
            route.maps[next] = id;
            return route;
        }

        public MapRoute(IReadOnlyList<string> pool, int seed, string first = null)
        {
            if (pool.Count < Length)
                throw new InvalidOperationException($"可用战斗地图只有 {pool.Count} 张，需要 {Length} 张。");
            Seed = seed;
            var random = new Random(seed);
            var candidates = new List<string>(pool);
            candidates.Sort(StringComparer.Ordinal);
            var unique = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var id in candidates)
                if (string.IsNullOrWhiteSpace(id) || !unique.Add(id))
                    throw new InvalidOperationException("地图 ID 无效或重复 " + id);
            if (first != null && !candidates.Contains(first)) throw new ArgumentException(nameof(first));
            for (int i = 0; i < Length; i++)
            {
                int pick = first != null && i == 0 ? candidates.IndexOf(first) : random.Next(i, candidates.Count);
                maps[i] = candidates[pick];
                candidates[pick] = candidates[i];
            }
        }
    }
}
