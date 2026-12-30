using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace S.Battle
{
    // One immutable obstacle map per battle. Only the 96 m window moves with the player.
    internal sealed class EnemyFlowField
    {
        internal const float Cell = .5f, Clearance = 1.1f;
        const float Refresh = .2f;
        readonly Vector2 origin;
        readonly int width;
        readonly bool[] open;
        readonly byte[] slope;
        Window current, next = new Window();
        Task pending;
        Vector2 requested;
        float nextRefresh;
        bool failed;

        public EnemyFlowField(MeshCollider ground, Vector2 centre, float radius)
        {
            width = Mathf.CeilToInt(2f * radius / Cell);
            origin = centre - Vector2.one * (width * Cell * .5f);
            open = new bool[width * width];
            slope = new byte[open.Length];
            var area = ground ? ground.GetComponent<S.World.LandscapePlayArea>() : null;
            var boundary = area ? area.Boundary : null;
            float limit = Mathf.Max(0f, radius - Clearance);
            for (int z = 0; z < width; z++)
            for (int x = 0; x < width; x++)
            {
                Vector2 p = origin + new Vector2(x + .5f, z + .5f) * Cell;
                open[z * width + x] = boundary != null
                    ? boundary.Contains(p - centre, Clearance)
                    : (p - centre).sqrMagnitude <= limit * limit;
            }

            // Only sample cells around scenery. Terrain and actors are not obstacles.
            var bounds = ground.bounds;
            var obstacles = Physics.OverlapBox(bounds.center, bounds.extents + Vector3.up * 4f,
                Quaternion.identity, BattleSession.MapMask, QueryTriggerInteraction.Ignore);
            var contacts = new Collider[8];
            const float pad = Clearance + Cell * .5f;
            var half = new Vector3(pad, .65f, pad);
            // Compare the ground around both ends of a wall, including the first
            // few traversable cells past the clearance margin.
            const float scan = pad + 1.5f;
            foreach (var obstacle in obstacles)
            {
                if (obstacle == ground || obstacle.attachedRigidbody) continue;
                var b = obstacle.bounds;
                int left = Mathf.Max(0, X(b.min.x - scan)), right = Mathf.Min(width - 1, X(b.max.x + scan));
                int bottom = Mathf.Max(0, Z(b.min.z - scan)), top = Mathf.Min(width - 1, Z(b.max.z + scan));
                for (int z = bottom; z <= top; z++)
                for (int x = left; x <= right; x++)
                {
                    int id = z * width + x;
                    if (!open[id]) continue;
                    var point = new Vector3(origin.x + (x + .5f) * Cell, bounds.max.y + 1f, origin.y + (z + .5f) * Cell);
                    if (!ground.Raycast(new Ray(point, Vector3.down), out var hit, bounds.size.y + 2f))
                    {
                        open[id] = false;
                        continue;
                    }
                    // At about 6.4 degrees, add half a straight step. This biases
                    // detours away from slopes where an upright box can snag.
                    float incline = 1f - hit.normal.y;
                    slope[id] = (byte)Mathf.Clamp(Mathf.RoundToInt(incline * 800f), 0, Window.MaxSlopeCost);
                    if (point.x < b.min.x - pad || point.x > b.max.x + pad ||
                        point.z < b.min.z - pad || point.z > b.max.z + pad) continue;
                    int count = Physics.OverlapBoxNonAlloc(hit.point + Vector3.up * .75f, half, contacts,
                        Quaternion.identity, BattleSession.MapMask, QueryTriggerInteraction.Ignore);
                    for (int i = 0; i < count; i++)
                        if (contacts[i] != ground && !contacts[i].attachedRigidbody)
                        {
                            open[id] = false;
                            break;
                        }
                }
            }
        }

        int X(float x) => Mathf.FloorToInt((x - origin.x) / Cell);
        int Z(float z) => Mathf.FloorToInt((z - origin.y) / Cell);

        public void Tick(Vector3 player, float now)
        {
            if (failed) return;
            if (pending != null)
            {
                if (!pending.IsCompleted) return;
                if (pending.IsFaulted)
                {
                    Debug.LogException(pending.Exception);
                    failed = true;
                    current = null;
                    return;
                }
                pending = null;
                var old = current;
                current = next;
                next = old ?? new Window();
            }

            var target = new Vector2(player.x, player.z);
            if (current != null && (now < nextRefresh || (target - requested).sqrMagnitude < Cell * Cell)) return;
            requested = target;
            nextRefresh = now + Refresh;
            StartBuild(X(player.x), Z(player.z));
        }

        void StartBuild(int x, int z)
        {
            // Worker sees only plain arrays. Never publish a partially built field.
            var buffer = next;
#if UNITY_WEBGL && !UNITY_EDITOR
            buffer.Build(open, width, x, z, slope);
            pending = Task.CompletedTask;
#else
            pending = Task.Run(() => buffer.Build(open, width, x, z, slope));
#endif
        }

        internal bool Reachable(Vector3 position) =>
            current != null && current.Reachable(new Vector2(X(position.x), Z(position.z)));

        public Vector3 Steer(Vector3 position, Vector3 player, Vector3 forward)
        {
            if (current == null) return forward;
            var p = (new Vector2(position.x, position.z) - origin) / Cell;
            var goal = (new Vector2(player.x, player.z) - origin) / Cell;
            return current.Steer(p, goal, forward);
        }

        internal sealed class Window
        {
            // A one-cell blocked rim makes all eight neighbour reads safe.
            const int Size = 192, Stride = Size + 2, Count = Stride * Stride;
            internal const int MaxSlopeCost = 5;
            readonly byte[] extra = new byte[Count];
            const int Straight = 10, Diagonal = 14;
            readonly int[] cost = new int[Count], parent = new int[Count];
            readonly Queue<int>[] buckets = new Queue<int>[Diagonal + MaxSlopeCost + 1];
            int left, bottom, queued;
            bool ready;

            internal Window()
            {
                for (int i = 0; i < buckets.Length; i++) buckets[i] = new Queue<int>(128);
            }

            internal void Build(bool[] open, int width, int goalX, int goalZ, byte[] slope = null)
            {
                ready = false;
                left = goalX - Size / 2 - 1;
                bottom = goalZ - Size / 2 - 1;
                Array.Fill(cost, -1);
                for (int z = 1; z <= Size; z++)
                {
                    int row = bottom + z;
                    if ((uint)row >= (uint)width) continue;
                    for (int x = 1; x <= Size; x++)
                    {
                        int col = left + x;
                        if ((uint)col < (uint)width && open[row * width + col])
                        {
                            int cell = z * Stride + x;
                            cost[cell] = int.MaxValue;
                            extra[cell] = slope == null ? (byte)0 : slope[row * width + col];
                        }
                    }
                }

                int goal = (goalZ - bottom) * Stride + goalX - left;
                // A player can stand closer to scenery than the clearance of the grid.
                if (cost[goal] < 0)
                {
                    goal = NearestOpen(goal);
                    if (goal < 0) return;
                }

                // Reverse Dijkstra with bounded integer edge weights (Dial's algorithm).
                Relax(goal, goal, 0);
                int distance = 0;
                while (queued > 0)
                {
                    var bucket = buckets[distance % buckets.Length];
                    if (bucket.Count == 0) { distance++; continue; }
                    int id = bucket.Dequeue();
                    queued--;
                    if (cost[id] != distance) continue;
                    Relax(id - 1, id, distance + Straight);
                    Relax(id + 1, id, distance + Straight);
                    Relax(id - Stride, id, distance + Straight);
                    Relax(id + Stride, id, distance + Straight);
                    if (cost[id - 1] >= 0)
                    {
                        if (cost[id - Stride] >= 0) Relax(id - Stride - 1, id, distance + Diagonal);
                        if (cost[id + Stride] >= 0) Relax(id + Stride - 1, id, distance + Diagonal);
                    }
                    if (cost[id + 1] >= 0)
                    {
                        if (cost[id - Stride] >= 0) Relax(id - Stride + 1, id, distance + Diagonal);
                        if (cost[id + Stride] >= 0) Relax(id + Stride + 1, id, distance + Diagonal);
                    }
                }
                ready = true;
            }

            void Relax(int id, int from, int distance)
            {
                if (id != from) distance += extra[id];
                if (cost[id] <= distance) return;
                cost[id] = distance;
                parent[id] = from;
                buckets[distance % buckets.Length].Enqueue(id);
                queued++;
            }

            // Search up to 1.5 m, enough to leave a clearance band. Never jump
            // to a more distant component just because the closer one is sealed.
            int NearestOpen(int id)
            {
                int nearest = -1, best = 10;
                for (int dz = -3; dz <= 3; dz++)
                for (int dx = -3; dx <= 3; dx++)
                {
                    int d = dx * dx + dz * dz;
                    int x = id % Stride + dx, z = id / Stride + dz;
                    if (d > best || d > 9 || x < 1 || x > Size || z < 1 || z > Size) continue;
                    int cell = z * Stride + x;
                    if (cost[cell] < 0 || (d == best && cost[cell] >= cost[nearest])) continue;
                    nearest = cell;
                    best = d;
                }
                return nearest;
            }

            static bool Inside(Vector2 p) => p.x >= 1 && p.y >= 1 && p.x < Size + 1 && p.y < Size + 1;
            static int Index(Vector2 p) => (int)p.y * Stride + (int)p.x;
            static Vector2 Centre(int id) => new Vector2(id % Stride + .5f, id / Stride + .5f);

            internal bool Reachable(Vector2 p)
            {
                p -= new Vector2(left, bottom);
                if (!ready || !Inside(p)) return false;
                int distance = cost[Index(p)];
                return distance >= 0 && distance < int.MaxValue;
            }

            internal Vector3 Steer(Vector2 p, Vector2 goal, Vector3 forward)
            {
                if (!ready) return forward;
                var offset = new Vector2(left, bottom);
                p -= offset;
                goal -= offset;
                if (!Inside(p) || !Inside(goal) || (goal - p).sqrMagnitude < 1f) return forward;
                // Ignore a stale result after a teleport or re-enabling navigation.
                if (Mathf.Abs(goal.x - (Size / 2 + 1.5f)) > 12f ||
                    Mathf.Abs(goal.y - (Size / 2 + 1.5f)) > 12f) return forward;
                int id = Index(p);
                if (cost[id] == int.MaxValue || cost[id] == 0) return forward;
                if (cost[id] < 0)
                {
                    // A knockback or crowd correction may leave a body in the clearance margin.
                    int best = NearestOpen(id);
                    if (best < 0 || cost[best] == int.MaxValue) return forward;
                    return Direction(Centre(best) - p);
                }
                if (Clear(p, goal)) return forward;

                // Smooth stair steps by looking ahead along the same descending route.
                // Never interpolate across opposing routes or through a blocked corner.
                int step = parent[id];
                Vector2 aim = Centre(step);
                for (int i = 1; i < 5 && cost[step] > 0; i++)
                {
                    step = parent[step];
                    var candidate = Centre(step);
                    if (!Clear(p, candidate)) break;
                    aim = candidate;
                }
                return Direction(aim - p);
            }

            static Vector3 Direction(Vector2 d) => new Vector3(d.x, 0f, d.y).normalized;

            // Traverse the actual segment, including both side cells when crossing a corner.
            bool Clear(Vector2 a, Vector2 b)
            {
                int x = (int)a.x, z = (int)a.y, endX = (int)b.x, endZ = (int)b.y;
                int sx = b.x >= a.x ? 1 : -1, sz = b.y >= a.y ? 1 : -1;
                float dx = Mathf.Abs(b.x - a.x), dz = Mathf.Abs(b.y - a.y);
                float tx = (sx > 0 ? x + 1 - a.x : a.x - x) * dz;
                float tz = (sz > 0 ? z + 1 - a.y : a.y - z) * dx;
                while (x != endX || z != endZ)
                {
                    if (x != endX && (z == endZ || tx < tz))
                    {
                        x += sx;
                        tx += dz;
                    }
                    else if (z != endZ && (x == endX || tz < tx))
                    {
                        z += sz;
                        tz += dx;
                    }
                    else
                    {
                        if (cost[z * Stride + x + sx] < 0 || cost[(z + sz) * Stride + x] < 0) return false;
                        x += sx;
                        z += sz;
                        tx += dz;
                        tz += dx;
                    }
                    if (cost[z * Stride + x] < 0) return false;
                }
                return true;
            }
        }
    }
}
