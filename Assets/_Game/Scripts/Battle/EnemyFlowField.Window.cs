using System;
using System.Collections.Generic;
using UnityEngine;

namespace S.Battle
{
    internal sealed partial class EnemyFlowField
    {
        internal enum Route { Direct, Detour, Margin, Approach, Waiting, Outside, Disconnected }

        internal readonly struct Step
        {
            public readonly Route route;
            public readonly Vector3 direction;
            public Step(Route route, Vector3 direction = default)
            {
                this.route = route;
                this.direction = direction;
            }
        }

        internal sealed class Window
        {
            // A one-cell blocked rim makes all eight neighbour reads safe.
            internal const int DefaultSize = 192, MaxSlopeCost = 5;
            const int MaxExtra = MaxSlopeCost + 4;
            readonly int size, stride;
            readonly byte[] extra;
            const int Straight = 10, Diagonal = 14;
            readonly int[] cost, parent;
            readonly Queue<int>[] buckets = new Queue<int>[Diagonal + MaxExtra + 1];
            int left, bottom, queued;
            int[] frontier;
            bool[] visited;
            Vector2 builtFor;

            internal Window(int size = DefaultSize)
            {
                this.size = size;
                stride = size + 2;
                extra = new byte[stride * stride];
                cost = new int[extra.Length];
                parent = new int[extra.Length];
                for (int i = 0; i < buckets.Length; i++) buckets[i] = new Queue<int>(128);
            }

            // Seed with visible approach cells when the goal is too close to a wall.
            // All inputs are immutable until the worker has finished.
            internal void Build(bool[] open, int width, int goalX, int goalZ, byte[] slope = null,
                int[] goals = null, int goalCount = 0, bool wholeMap = false,
                bool[] passage = null, int entry = -1, int[] congestion = null, int busy = 0)
            {
                builtFor = new Vector2(goalX + .5f, goalZ + .5f);
                left = wholeMap ? -1 : goalX - size / 2 - 1;
                bottom = wholeMap ? -1 : goalZ - size / 2 - 1;
                Array.Fill(cost, -1);
                for (int z = 1; z <= size; z++)
                {
                    int row = bottom + z;
                    if ((uint)row >= (uint)width) continue;
                    for (int x = 1; x <= size; x++)
                    {
                        int col = left + x;
                        if ((uint)col < (uint)width && open[row * width + col])
                        {
                            int cell = z * stride + x;
                            cost[cell] = int.MaxValue;
                            extra[cell] = slope == null ? (byte)0 : slope[row * width + col];
                        }
                    }
                }

                // Slightly favour an empty branch at a fork. Even a packed
                // passage stays traversable when it is the only way around.
                for (int i = 0; i < busy; i++)
                {
                    int x = congestion[i] % width - left, z = congestion[i] / width - bottom;
                    if (x < 2 || z < 2 || x >= size || z >= size) continue;
                    for (int dz = -1; dz <= 1; dz++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int id = (z + dz) * stride + x + dx;
                            extra[id] = (byte)Math.Min(MaxExtra, extra[id] + 2);
                        }
                }
                if (goals == null)
                {
                    int goal = (goalZ - bottom) * stride + goalX - left;
                    if ((uint)goal < (uint)cost.Length && cost[goal] >= 0) Relax(goal, goal, 0);
                }
                else
                {
                    for (int i = 0; i < goalCount; i++)
                    {
                        int x = goals[i] % width - left, z = goals[i] / width - bottom;
                        if (x < 1 || z < 1 || x > size || z > size) continue;
                        int id = z * stride + x;
                        Relax(id, id, 0);
                    }
                }
                Propagate();
                if (wholeMap && passage != null && entry >= 0)
                    FindEntrances(passage, entry);
            }

            // Only after a full search confirms an island: follow player-sized
            // passages to the nearest entrance of each disconnected region. Seed
            // the ENEMY grid there. Never make a narrow cell traversable.
            void FindEntrances(bool[] passage, int entry)
            {
                const int range = 48, side = range * 2 + 1;
                frontier ??= new int[side * side];
                visited ??= new bool[side * side];
                Array.Clear(visited, 0, visited.Length);
                int cx = entry % size, cz = entry / size;
                int head = 0, tail = 0;
                visited[side * range + range] = true;
                frontier[tail++] = entry;
                while (head < tail)
                {
                    int at = frontier[head++];
                    int x = at % size, z = at / size;
                    int id = (z + 1) * stride + x + 1;
                    if (cost[id] == int.MaxValue)
                    {
                        Relax(id, id, 0);
                        Propagate();
                    }
                    for (int k = 0; k < 4; k++)
                    {
                        int nx = x + (k == 0 ? -1 : k == 1 ? 1 : 0);
                        int nz = z + (k == 2 ? -1 : k == 3 ? 1 : 0);
                        if ((uint)nx >= (uint)size || (uint)nz >= (uint)size) continue;
                        int dx = nx - cx, dz = nz - cz;
                        if (dx * dx + dz * dz > range * range) continue;
                        int cell = nz * size + nx, slot = (dz + range) * side + dx + range;
                        if (visited[slot] || !passage[cell]) continue;
                        visited[slot] = true;
                        frontier[tail++] = cell;
                    }
                }
            }

            void Propagate()
            {
                // Reverse Dijkstra with bounded integer edge weights (Dial's algorithm).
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
                    Relax(id - stride, id, distance + Straight);
                    Relax(id + stride, id, distance + Straight);
                    if (cost[id - 1] >= 0)
                    {
                        if (cost[id - stride] >= 0) Relax(id - stride - 1, id, distance + Diagonal);
                        if (cost[id + stride] >= 0) Relax(id + stride - 1, id, distance + Diagonal);
                    }
                    if (cost[id + 1] >= 0)
                    {
                        if (cost[id - stride] >= 0) Relax(id - stride + 1, id, distance + Diagonal);
                        if (cost[id + stride] >= 0) Relax(id + stride + 1, id, distance + Diagonal);
                    }
                }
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

            // Prefer the same side of a wall. The caller sweeps the real box before
            // taking any step from an inflated obstacle margin.
            int NearestOpen(int id, int range)
            {
                int nearest = -1, best = range * range + 1;
                for (int dz = -range; dz <= range; dz++)
                    for (int dx = -range; dx <= range; dx++)
                    {
                        int d = dx * dx + dz * dz;
                        int x = id % stride + dx, z = id / stride + dz;
                        if (d > best || x < 1 || x > size || z < 1 || z > size) continue;
                        int cell = z * stride + x;
                        if (cost[cell] < 0 || (d == best && (nearest < 0 || cost[cell] >= cost[nearest]))) continue;
                        nearest = cell;
                        best = d;
                    }
                return nearest;
            }

            bool Inside(Vector2 p) => p.x >= 1 && p.y >= 1 && p.x < size + 1 && p.y < size + 1;
            int Index(Vector2 p) => (int)p.y * stride + (int)p.x;
            Vector2 Centre(int id) => new Vector2(id % stride + .5f, id / stride + .5f);
            Vector2 Offset => new Vector2(left, bottom);
            internal bool Stale(Vector2 goal) => (goal - builtFor).sqrMagnitude > 12 * 12;

            internal int Cost(Vector2 p)
            {
                p -= Offset;
                return Inside(p) ? cost[Index(p)] : -1;
            }

            internal bool ClearSegment(Vector2 from, Vector2 to)
            {
                from -= Offset;
                to -= Offset;
                return Inside(from) && Inside(to) && cost[Index(from)] >= 0 && Clear(from, to);
            }

            internal Step Guide(Vector2 p, Vector2 goal, Vector3 forward, int margin = 3)
            {
                if (Stale(goal)) return new Step(Route.Waiting);
                p -= Offset;
                goal -= Offset;
                if (!Inside(p) || !Inside(goal)) return new Step(Route.Outside);
                int id = Index(p);
                if (cost[id] == int.MaxValue) return new Step(Route.Disconnected);
                if (cost[id] < 0)
                {
                    int best = NearestOpen(id, margin);
                    if (best < 0 || cost[best] == int.MaxValue) return new Step(Route.Disconnected);
                    return new Step(Route.Margin, Direction(Centre(best) - p));
                }
                if (Clear(p, goal)) return new Step(Route.Direct, forward);
                if (cost[id] == 0) return new Step(Route.Approach, forward);

                // Look ahead on a single descending path. Never blend across opposite
                // directions at a fork or cut through the inside of a corner.
                int step = parent[id];
                Vector2 aim = Centre(step);
                for (int i = 1; i < 5 && cost[step] > 0; i++)
                {
                    step = parent[step];
                    var candidate = Centre(step);
                    if (!Clear(p, candidate)) break;
                    aim = candidate;
                }
                return new Step(Route.Detour, Direction(aim - p));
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
                        if (cost[z * stride + x + sx] < 0 || cost[(z + sz) * stride + x] < 0) return false;
                        x += sx;
                        z += sz;
                        tx += dz;
                        tz += dx;
                    }
                    if (cost[z * stride + x] < 0) return false;
                }
                return true;
            }
        }
    }
}
