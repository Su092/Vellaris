using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace S.Battle
{
    // Static scenery is sampled on the main thread. Each body profile shares one
    // rolling flow field, independent of mob count. Workers only read arrays.
    internal sealed partial class EnemyFlowField
    {
        internal const float Cell = .5f, Clearance = 1.1f;
        const float Refresh = .2f;
        readonly Vector2 origin;
        readonly int width;
        readonly MeshCollider ground;
        readonly Bounds terrain;
        readonly float[] height;
        float[] clearance;
        readonly byte[] slope;
        int[] nearScenery;
        readonly Collider[] contacts = new Collider[12];
        readonly List<Layer> layers = new();
        readonly Dictionary<EnemySpec, Layer> bySpec = new();
        readonly Layer regular;
        Layer passageFallback;
        bool preparePassage;
        bool[] passageCells;
        int nextBake, nextBuild;
        Vector2 playerGrid;
        // Scratch is shared by all layers on the main thread. A 25 x 25 search
        // covers 6 m around a stalled actor without a per-enemy path allocation.
        const int Span = 25, Middle = Span / 2;
        readonly int[] queue = new int[Span * Span];
        readonly int[] first = new int[Span * Span];
        int recoveryFrame, attempts;

        internal readonly struct Profile
        {
            internal readonly float radius, low, high;
            internal Profile(float radius, float low, float high)
            {
                this.radius = radius;
                this.low = low;
                this.high = high;
            }

            // 0.238 m player capsule plus skin. Used only to locate the mouth of
            // a narrow passage, never for moving or placing an enemy.
            internal static Profile Passage => new Profile(.263f, .15f, 1.26f);
            internal static Profile Regular => new Profile(Clearance, .025f, 1.85f);

            internal static Profile From(EnemySpec spec)
            {
                var rest = spec.restBounds;
                var half = rest.extents * BattleEnemy.BoxScale;
                // Facing is independent of travel. Include all four corners and the
                // offset from the pivot, even while the rigidbody is turning.
                float r = new Vector2(Mathf.Abs(rest.center.x) + half.x, Mathf.Abs(rest.center.z) + half.z).magnitude;
                bool air = spec.hoverHeight > 0f;
                float y = spec.hoverHeight + .015f + rest.extents.y;
                float low = y - half.y - (air ? .2f : 0f);
                float high = y + half.y + (air ? .18f : 0f);
                // Short bodies can use the outside lanes of a doorway without
                // compromising clearance for taller or wider monsters.
                if (!air && r <= .46f && high <= 1.5f) return new Profile(.46f, .025f, 1.5f);
                if (!air && r <= .6f && high <= 1.5f) return new Profile(.6f, .025f, 1.5f);
                if (!air && r <= Clearance && high <= 1.85f) return Regular;
                if (!air && r <= 1.9f && high <= 2.75f) return new Profile(1.9f, .025f, 2.75f);
                // Both current bosses share one large ground profile. Flying bands
                // preserve the different wing heights, including attack dives.
                return air
                    ? new Profile(Mathf.Ceil(r * 10f) * .1f, Mathf.Floor(low * 10f) * .1f, Mathf.Ceil(high * 10f) * .1f)
                    : new Profile(Mathf.Max(Clearance, Mathf.Ceil(r * 4f) * .25f), .025f, Mathf.Ceil(high * 4f) * .25f);
            }
        }

        public EnemyFlowField(MeshCollider ground, Vector2 centre, float radius, bool useCache = true)
        {
            this.ground = ground;
            terrain = ground.bounds;
            width = Mathf.CeilToInt(2f * radius / Cell);
            origin = centre - Vector2.one * (width * Cell * .5f);
            height = new float[width * width];
            slope = new byte[height.Length];
            Array.Fill(height, float.NaN);
            var area = ground.GetComponent<S.World.LandscapePlayArea>();
            boundary = area ? area.Boundary : null;
            this.centre = centre;
            this.radius = radius;
            scenery = Physics.OverlapBox(terrain.center, terrain.extents + Vector3.up * 5f,
                Quaternion.identity, BattleSession.MapMask, QueryTriggerInteraction.Ignore);
            if (useCache && area) ReadCache();
#if BATTLE_FRAME_TRACE
            Debug.Log($"Enemy navigation {ground.gameObject.scene.name}: {(HasCache ? "cached" : "sampling")}");
#endif
            masks.TryGetValue(Profile.Passage, out passageCells);
            regular = For(Profile.Regular);
        }

        readonly S.World.LandscapeFootprint boundary;
        readonly Vector2 centre;
        readonly float radius;
        readonly Collider[] scenery;

        void PrepareSampling()
        {
            if (clearance != null) return;
            clearance = new float[width * width];
            for (int i = 0; i < clearance.Length; i++)
            {
                var local = Point(i) - centre;
                clearance[i] = boundary != null ? boundary.Clearance(local) : radius - local.magnitude;
            }

            // Deduplicate overlapping scenery AABBs (especially the large meshes
            // in Map08). No terrain rays or overlap queries on open plains.
            var marked = new bool[clearance.Length];
            foreach (var obstacle in scenery)
            {
                if (!IsScenery(obstacle)) continue;
                var b = obstacle.bounds;
                const float scan = 3.75f;
                int left = Mathf.Max(0, X(b.min.x - scan)), right = Mathf.Min(width - 1, X(b.max.x + scan));
                int bottom = Mathf.Max(0, Z(b.min.z - scan)), top = Mathf.Min(width - 1, Z(b.max.z + scan));
                for (int z = bottom; z <= top; z++)
                    for (int x = left; x <= right; x++)
                        marked[z * width + x] = true;
            }
            var near = new List<int>();
            for (int i = 0; i < marked.Length; i++)
                if (marked[i] && clearance[i] > 0) near.Add(i);
            nearScenery = near.ToArray();
        }

        bool IsScenery(Collider obstacle) => obstacle && obstacle != ground && !obstacle.attachedRigidbody &&
            !(obstacle is CharacterController);

        int X(float x) => Mathf.FloorToInt((x - origin.x) / Cell);
        int Z(float z) => Mathf.FloorToInt((z - origin.y) / Cell);
        Vector2 Point(int id) => origin + new Vector2(id % width + .5f, id / width + .5f) * Cell;
        Vector2 Grid(Vector3 p) => (new Vector2(p.x, p.z) - origin) / Cell;
        internal bool Uses(MeshCollider terrainCollider) => ground == terrainCollider;

        float Height(int id, bool computeSlope = false)
        {
            if (!float.IsNaN(height[id])) return height[id];
            var point = Point(id);
            var start = new Vector3(point.x, terrain.max.y + 1, point.y);
            if (!ground.Raycast(new Ray(start, Vector3.down), out var hit, terrain.size.y + 2f))
                return height[id] = float.NegativeInfinity;
            if (computeSlope && !HasCache) slope[id] = (byte)Mathf.Clamp(Mathf.RoundToInt((1f - hit.normal.y) * 800f), 0, Window.MaxSlopeCost);
            return height[id] = hit.point.y;
        }

        bool Blocked(int id, Profile body)
        {
            var p = Point(id);
            float y = Height(id, true);
            if (!float.IsFinite(y)) return true;
            float pad = body.radius + Cell * .5f;
            var half = new Vector3(pad, (body.high - body.low) * .5f, pad);
            var centre = new Vector3(p.x, y + (body.high + body.low) * .5f, p.y);
            int count = Physics.OverlapBoxNonAlloc(centre, half, contacts, Quaternion.identity,
                BattleSession.MapMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (contacts[i] != ground && !contacts[i].attachedRigidbody && !(contacts[i] is CharacterController))
                    return true;
            return count == contacts.Length;
        }

        internal Layer For(EnemySpec spec)
        {
            if (!bySpec.TryGetValue(spec, out var layer))
            {
                if (spec.restBounds.size == Vector3.zero)
                    throw new InvalidOperationException("Measure the enemy before selecting a navigation profile.");
                bySpec.Add(spec, layer = For(Profile.From(spec)));
            }
            layer.Request();
            return layer;
        }

        internal Layer For(Profile profile)
        {
            foreach (var layer in layers)
            {
                var shape = layer.body;
                if (shape.radius == profile.radius && shape.low == profile.low && shape.high == profile.high)
                {
                    layer.Request();
                    return layer;
                }
            }
            var created = new Layer(this, profile);
            layers.Add(created);
            return created;
        }

        public void Tick(Vector3 player, float now)
        {
            playerGrid = Grid(player);
            // Bound the combined first-use cost of all profiles, rather than running
            // an entire series of MeshCollider queries on the first boss frame.
            long deadline = Stopwatch.GetTimestamp() + Stopwatch.Frequency / 500;
            for (int i = 0; i < layers.Count; i++)
            {
                if (nextBake >= layers.Count) nextBake = 0;
                layers[nextBake++].Bake(deadline);
                if (Stopwatch.GetTimestamp() >= deadline) break;
            }
            if (preparePassage && passageCells == null && Stopwatch.GetTimestamp() < deadline)
            {
                passageFallback ??= new Layer(this, Profile.Passage);
                passageFallback.Bake(deadline);
                if (passageFallback.Sampled) passageCells = passageFallback.open;
            }
            // Stagger refreshes after a teleport or a wave with many body sizes.
            // Completed work is always published, even with no launch slots left.
#if UNITY_WEBGL && !UNITY_EDITOR
            int slots = 1;
#else
            int slots = 2;
#endif
            int start = nextBuild;
            for (int i = 0; i < layers.Count; i++)
            {
                int index = (start + i) % layers.Count;
                if (!layers[index].Tick(player, now, slots > 0)) continue;
                slots--;
                nextBuild = index + 1;
            }
        }

        internal bool Reachable(Vector3 position) => regular.Reachable(position);
        internal Step Guide(Vector3 position, Vector3 player, Vector3 forward) =>
            regular.Guide(position, player, forward);

        internal sealed class Layer
        {
            internal readonly Profile body;
            readonly EnemyFlowField map;
            internal readonly bool[] open;
            readonly int[] goals = new int[32];
            readonly int[] pressure = new int[64], snapshot = new int[64];
            int busy;
            float lastPressure, nextPressure;
            bool wasBusy;
            // Only obstacles actually encountered after the static sample participate.
            // Rebuild this overlay after a worker has released its previous snapshot.
            readonly List<(Collider obstacle, Bounds bounds)> changes = new();
            bool[] overlay;
            bool dirty;
            float nextCheck;
            bool[] Passable => changes.Count == 0 ? open : overlay ?? open;
            Window current, spare, distant;
            Task pending;
            Vector2 requested, globalRequested;
            float nextRefresh, nextGlobal;
            bool used = true, expand, buildingGlobal, failed;
            int baked;
            internal bool Sampled { get; private set; }
            internal int Version { get; private set; }
            // A full-map search can wait for a launch slot. Callers awaiting a
            // reachability answer must include that wait in the request lifetime.
            internal bool Building => pending != null || expand;
            internal bool Ready => current != null && !dirty && !current.Stale(map.playerGrid);

            internal Layer(EnemyFlowField map, Profile body)
            {
                this.map = map;
                this.body = body;
                if (map.masks.TryGetValue(body, out open))
                {
                    Sampled = true;
                    return;
                }
                map.PrepareSampling();
                open = new bool[map.clearance.Length];
                for (int i = 0; i < open.Length; i++) open[i] = map.clearance[i] >= body.radius;
            }

            internal void Request() => used = true;

            internal void Congested(Vector3 point)
            {
                float now = Time.fixedTime;
                if (lastPressure != now) busy = 0;
                lastPressure = now;
                int x = map.X(point.x), z = map.Z(point.z);
                if (busy < pressure.Length && (uint)x < (uint)map.width && (uint)z < (uint)map.width)
                    pressure[busy++] = z * map.width + x;
            }

            internal void Encounter(Collider obstacle)
            {
                if (!obstacle || !Sampled || obstacle == map.ground || obstacle is CharacterController) return;
                if (!obstacle.attachedRigidbody && Array.IndexOf(map.scenery, obstacle) >= 0) return;
                for (int i = 0; i < changes.Count; i++) if (changes[i].obstacle == obstacle) return;
                changes.Add((obstacle, obstacle.bounds));
                dirty = true;
            }

            bool UpdateObstacles(float now)
            {
                if (!dirty && (changes.Count == 0 || now < nextCheck)) return false;
                nextCheck = now + .25f;
                for (int i = changes.Count - 1; i >= 0; i--)
                {
                    var (c, b) = changes[i];
                    if (!c || !c.enabled || !c.gameObject.activeInHierarchy || c.isTrigger ||
                        (BattleSession.MapMask & (1 << c.gameObject.layer)) == 0)
                    {
                        changes.RemoveAt(i);
                        dirty = true;
                    }
                    else if ((c.bounds.center - b.center).sqrMagnitude + (c.bounds.extents - b.extents).sqrMagnitude > .04f)
                    {
                        changes[i] = (c, c.bounds);
                        dirty = true;
                    }
                }
                if (!dirty) return false;
                dirty = false;
                if (changes.Count > 0)
                {
                    overlay ??= new bool[open.Length];
                    Array.Copy(open, overlay, open.Length);
                    foreach (var change in changes)
                    {
                        var b = change.bounds;
                        float pad = body.radius + Cell * .5f;
                        int left = Mathf.Max(0, map.X(b.min.x - pad)), right = Mathf.Min(map.width - 1, map.X(b.max.x + pad));
                        int lower = Mathf.Max(0, map.Z(b.min.z - pad)), upper = Mathf.Min(map.width - 1, map.Z(b.max.z + pad));
                        for (int z = lower; z <= upper; z++)
                            for (int x = left; x <= right; x++) overlay[z * map.width + x] = false;
                    }
                }
                distant = null;
                return true;
            }

            internal void Bake(long deadline)
            {
                if (Sampled) return;
                while (baked < map.nearScenery.Length)
                {
                    int id = map.nearScenery[baked++];
                    if (open[id] && map.Blocked(id, body)) open[id] = false;
                    if ((baked & 63) == 0 && Stopwatch.GetTimestamp() >= deadline) break;
                }
                Sampled = baked == map.nearScenery.Length;
            }

            internal bool Tick(Vector3 player, float now, bool mayStart)
            {
                if (failed || !Sampled) return false;
                if (pending != null)
                {
                    if (!pending.IsCompleted) return false;
                    if (pending.IsFaulted)
                    {
                        Debug.LogException(pending.Exception);
                        failed = true;
                        return false;
                    }
                    pending = null;
                    if (!buildingGlobal)
                    {
                        (current, spare) = (spare, current);
                        Version++;
                    }
                }
                if (!mayStart || !used && !expand) return false;
                used = false;

                Vector2 target = map.Grid(player);
                bool changed = UpdateObstacles(now);
                if (now - lastPressure > .22f) busy = 0;
                bool refresh = changed || current == null || current.Stale(target) ||
                    now >= nextPressure && (busy > 1 || wasBusy) ||
                    now >= nextRefresh && (target - requested).sqrMagnitude >= 1f;
                if (expand) map.preparePassage = true;
                if (!changed && expand && current != null && !current.Stale(target) &&
                    map.passageCells != null &&
                    (distant == null || distant.Stale(target) ||
                     now >= nextGlobal && (target - globalRequested).sqrMagnitude >= 4f))
                {
                    expand = false;
                    globalRequested = target;
                    nextGlobal = now + 1f;
                    distant ??= new Window(map.width);
                    StartBuild(distant, player, true);
                }
                else if (refresh)
                {
                    requested = target;
                    nextRefresh = now + Refresh;
                    nextPressure = now + .65f;
                    wasBusy = busy > 1;
                    spare ??= new Window();
                    StartBuild(spare, player, false);
                }
                else
                {
                    expand = false;
                    return false;
                }
                return true;
            }

            void StartBuild(Window buffer, Vector3 player, bool full)
            {
                buildingGlobal = full;
                int x = map.X(player.x), z = map.Z(player.z);
                int count = FindGoals(x, z, player);
                int width = map.width;
                var costs = map.slope;
                var cells = Passable;
                int countBusy = busy > 1 && !full ? busy : 0;
                Array.Copy(pressure, snapshot, countBusy);
                bool[] passage = full && changes.Count == 0 ? map.passageCells : null;
                int entry = passage != null ? FindEntry(passage, player, x, z) : -1;
#if UNITY_WEBGL && !UNITY_EDITOR
                buffer.Build(cells, width, x, z, costs, goals, count, full, passage, entry, snapshot, countBusy);
                pending = Task.CompletedTask;
#else
                pending = Task.Run(() => buffer.Build(cells, width, x, z, costs, goals, count, full, passage, entry, snapshot, countBusy));
#endif
            }

            int FindEntry(bool[] passage, Vector3 player, int x, int z)
            {
                int nearest = -1, best = 10;
                for (int dz = -3; dz <= 3; dz++)
                    for (int dx = -3; dx <= 3; dx++)
                    {
                        int d = dx * dx + dz * dz;
                        if (d >= best || (uint)(x + dx) >= (uint)map.width || (uint)(z + dz) >= (uint)map.width) continue;
                        int id = (z + dz) * map.width + x + dx;
                        if (!passage[id]) continue;
                        if (d == 0) return id;
                        var centre = map.Point(id);
                        float y = map.Height(id);
                        if (!float.IsFinite(y) || Physics.Linecast(player + Vector3.up * .7f,
                            new Vector3(centre.x, y + .7f, centre.y), BattleSession.MapMask, QueryTriggerInteraction.Ignore)) continue;
                        best = d;
                        nearest = id;
                    }
                return nearest;
            }

            int FindGoals(int x, int z, Vector3 player)
            {
                int w = map.width;
                var cells = Passable;
                if ((uint)x < (uint)w && (uint)z < (uint)w && cells[z * w + x])
                {
                    goals[0] = z * w + x;
                    return 1;
                }

                // A narrow alley may have two entrances. Keep the nearest visible
                // point on each ray, never the opposite side of a closed wall.
                int count = 0;
                Vector3 aim = player + Vector3.up * 1.2f;
                for (int i = 0; i < goals.Length; i++)
                {
                    float a = i * (Mathf.PI * 2 / goals.Length);
                    var ray = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                    for (int r = 1; r <= 24; r++)
                    {
                        int gx = x + Mathf.RoundToInt(ray.x * r), gz = z + Mathf.RoundToInt(ray.y * r);
                        if ((uint)gx >= (uint)w || (uint)gz >= (uint)w) break;
                        int id = gz * w + gx;
                        if (!cells[id]) continue;
                        var p = map.Point(id);
                        float y = map.Height(id);
                        if (!float.IsFinite(y)) continue;
                        var from = new Vector3(p.x, y + (body.low + body.high) * .5f, p.y);
                        if (!Physics.Linecast(from, aim, BattleSession.MapMask, QueryTriggerInteraction.Ignore))
                            goals[count++] = id;
                        break;
                    }
                }
                return count;
            }

            internal bool Reachable(Vector3 position)
            {
                Request();
                if (!Ready) return false;
                var p = map.Grid(position);
                int cost = current.Cost(p);
                if (!Open(p)) return false;
                if (cost >= 0 && cost < int.MaxValue) return true;
                return Expanded(map.playerGrid)?.Cost(p) is int d && d >= 0 && d < int.MaxValue;
            }

            Window Expanded(Vector2 target)
            {
                expand = true;
                if (distant == null || buildingGlobal && pending != null || distant.Stale(target)) return null;
                return distant;
            }

            internal Step Guide(Vector3 position, Vector3 player, Vector3 forward)
            {
                Request();
                if (current == null) return new Step(Route.Waiting);
                var p = map.Grid(position);
                var target = map.Grid(player);
                int margin = Mathf.CeilToInt(body.radius / Cell) + 2;
                Step result = current.Guide(p, target, forward, margin);
                if (result.route != Route.Outside && result.route != Route.Disconnected) return result;
                var large = Expanded(target);
                return large != null ? large.Guide(p, target, forward, margin) : result;
            }

            // False means deferred for the next frame. An exhausted search returns
            // true with no direction so the caller can apply a retry cooldown.
            internal bool TryRecover(Vector3 position, Vector3 blocked, out Vector3 direction)
            {
                direction = Vector3.zero;
                if (map.recoveryFrame != Time.frameCount)
                {
                    map.recoveryFrame = Time.frameCount;
                    map.attempts = 0;
                }
                if (map.attempts >= 2 || current == null) return false;
                map.attempts++;
                var queue = map.queue;
                var first = map.first;
                Array.Fill(first, -1);
                int centre = Middle * Span + Middle;
                int head = 0, tail = 0;
                first[centre] = queue[tail++] = centre;
                Vector2 start = map.Grid(position);
                int baseCost = current.Cost(start);
                var bad = new Vector2(blocked.x, blocked.z);
                while (head < tail && head < 320)
                {
                    int id = queue[head++];
                    var at = new Vector2(id % Span - Middle, id / Span - Middle);
                    int cost = current.Cost(start + at);
                    if (at.sqrMagnitude >= 4 && cost >= 0 && cost < int.MaxValue &&
                        (baseCost < 0 || cost + 5 < baseCost))
                    {
                        int step = first[id];
                        direction = new Vector3(step % Span - Middle, 0, step / Span - Middle);
                        break;
                    }
                    for (int n = 0; n < 4; n++)
                    {
                        int dx = n == 0 ? -1 : n == 1 ? 1 : 0;
                        int dz = n == 2 ? -1 : n == 3 ? 1 : 0;
                        var offset = at + new Vector2(dx, dz);
                        if (offset.sqrMagnitude > Middle * Middle) continue;
                        int next = id + dz * Span + dx;
                        if (first[next] != -1) continue;
                        if (offset.sqrMagnitude <= 4 && Vector2.Dot(offset, bad) > .5f) continue;
                        int target = current.Cost(start + offset);
                        if (target < 0 || target == int.MaxValue) continue;
                        first[next] = id == centre ? next : first[id];
                        queue[tail++] = next;
                    }
                }
                return true;
            }

            bool Open(Vector2 p) => p.x >= 0 && p.y >= 0 && p.x < map.width && p.y < map.width &&
                Passable[(int)p.y * map.width + (int)p.x];

            bool GlobalReady => distant != null && !(buildingGlobal && pending != null) && !distant.Stale(map.playerGrid);

            internal int Cost(Vector3 p)
            {
                var cell = map.Grid(p);
                int cost = current?.Cost(cell) ?? -1;
                return (cost < 0 || cost == int.MaxValue) && GlobalReady ? distant.Cost(cell) : cost;
            }

            internal bool Clear(Vector3 a, Vector3 b)
            {
                if (current == null) return false;
                var from = map.Grid(a);
                var to = map.Grid(b);
                return current.ClearSegment(from, to) || GlobalReady && distant.ClearSegment(from, to);
            }
        }
    }
}
