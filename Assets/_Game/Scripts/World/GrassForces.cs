using UnityEngine;

namespace S.World
{
    // World-space forcing for the rooted, instanced vegetation. No gameplay colliders or global state.
    internal sealed class GrassForces
    {
        // Reserve the larger impulses independently of pellet traffic. Keep in sync with Grass Cards.
        const int Paths = 18, Waves = 12, Fields = 5, Capacity = Paths + Waves + Fields;
        const float Settle = .56f;
        static readonly int Count = Shader.PropertyToID("_GustCount");
        static readonly int Bounds = Shader.PropertyToID("_GustBounds");
        static readonly int Start = Shader.PropertyToID("_GustA");
        static readonly int End = Shader.PropertyToID("_GustB");
        static readonly int Profile = Shader.PropertyToID("_GustShape");

        struct Gust
        {
            internal Vector3 a, b;
            internal float first, last, radius, strength, spread, until;
            internal int mode;
            internal object owner;
        }

        readonly Gust[] gusts = new Gust[Capacity];
        readonly Vector4[] starts = new Vector4[Capacity], ends = new Vector4[Capacity], profiles = new Vector4[Capacity];
        int pathHead;

        internal void Clear()
        {
            System.Array.Clear(gusts, 0, Capacity);
            pathHead = 0;
        }

        // Only merge adjacent, nearly collinear segments. Age is interpolated along the actual flight.
        internal void Sweep(object owner, Vector3 a, Vector3 b, float radius, float strength, float dt)
        {
            float now = Time.time;
            var step = b - a;
            if (step.sqrMagnitude < .000001f || radius <= .001f || strength <= 0f) return;
            if (owner != null)
            {
                for (int j = 1; j <= Paths; j++)
                {
                    int i = (pathHead+Paths-j)%Paths;
                    ref var path = ref gusts[i];
                    if (!ReferenceEquals(path.owner,owner) || now-path.first > .17f || now-path.last > dt+.025f ||
                        (path.b-a).sqrMagnitude > .0004f || (b-path.a).sqrMagnitude > 32f ||
                        Vector3.Dot((path.b-path.a).normalized,step.normalized) < .986f) continue;
                    path.b = b;
                    path.last = now;
                    path.until = now+Settle;
                    path.radius = radius;
                    path.strength = strength;
                    return;
                }
            }
            gusts[pathHead] = new Gust { a = a, b = b, first = now - dt, last = now, radius = radius,
                strength = strength, until = now + Settle, owner = owner };
            pathHead = (pathHead+1)%Paths;
        }

        // Positive force spreads outward. Negative force draws blades inward.
        internal void Wave(Vector3 point, float radius, float strength, float spread = .22f)
        {
            if (radius <= .001f) return;
            float now = Time.time;
            int next = -1;
            float oldest = float.MaxValue;
            for (int i = Paths; i < Paths+Waves; i++)
            {
                ref var g = ref gusts[i];
                if (g.until <= now) { next = i; break; }
                // A stray droplet cannot evict a main wave still travelling across the ground.
                if (g.radius > 1.35f && radius <= 1.35f && now < g.first+g.spread+.12f) continue;
                if (g.first < oldest) { oldest = g.first; next = i; }
            }
            if (next == -1) return;
            gusts[next] = new Gust { mode = 1, a = point, b = point, first = now, last = now, radius = radius,
                strength = strength, spread = spread, until = now + spread + Settle };
        }

        internal void Hold(object owner, Vector3 point, float radius, float strength)
        {
            if (radius < .02f) return;
            float now = Time.time;
            int slot = Paths+Waves;
            for (int i = slot; i < Capacity; i++)
            {
                if (ReferenceEquals(owner,gusts[i].owner)) { slot = i; break; }
                if (gusts[i].until < gusts[slot].until) slot = i;
            }
            gusts[slot] = new Gust { mode = 2, owner = owner, a = point, b = point, first = now, last = now,
                radius = radius, strength = strength, until = now+.31f };
        }

        internal void Upload(MaterialPropertyBlock block)
        {
            float now = Time.time;
            int n = 0;
            var min = Vector2.positiveInfinity;
            var max = Vector2.negativeInfinity;
            for (int i = 0; i < Capacity; i++)
            {
                ref var g = ref gusts[i];
                if (g.until <= now) { g.owner = null; continue; }
                starts[n] = new Vector4(g.a.x, g.a.y, g.a.z, now-g.first);
                ends[n] = new Vector4(g.b.x, g.b.y, g.b.z, now-g.last);
                profiles[n] = new Vector4(g.radius, g.strength, g.mode, g.spread);
                var a = new Vector2(g.a.x,g.a.z);
                var b = new Vector2(g.b.x,g.b.z);
                min = Vector2.Min(min,Vector2.Min(a,b)-Vector2.one*g.radius);
                max = Vector2.Max(max,Vector2.Max(a,b)+Vector2.one*g.radius);
                n++;
            }
            block.SetFloat(Count,n);
            if (n == 0) return;
            block.SetVector(Bounds,new Vector4(min.x,min.y,max.x,max.y));
            block.SetVectorArray(Start,starts);
            block.SetVectorArray(End,ends);
            block.SetVectorArray(Profile,profiles);
        }
    }
}
