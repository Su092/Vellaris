using System.Collections.Generic;
using S.Core;
using UnityEngine;

namespace S.Battle
{
    // A null source denotes the player. Remember hits during a taunt and during
    // the switch lock, even if there is no further damage when the timer expires.
    internal struct SummonThreat
    {
        SummonAgent current, forced, last;
        float forceLeft, switchLeft;
        internal int Priority => forceLeft > 0f && forced?.Alive == true ? 100 : 0;
        internal SummonAgent Target => current?.Alive == true ? current : null;
        internal void Record(SummonAgent source)
        {
            last = source;
            Resolve();
        }
        internal void Force(SummonAgent ram, float scale)
        {
            if (ram?.Alive != true) return;
            forced = ram;
            forceLeft = 4f * scale;
            Resolve();
        }
        internal void Tick(float dt)
        {
            switchLeft = Mathf.Max(0f, switchLeft - dt);
            forceLeft = Mathf.Max(0f, forceLeft - dt);
            Resolve();
        }
        void Resolve()
        {
            if (current != null && !current.Alive) { current = null; switchLeft = 0f; }
            if (last != null && !last.Alive) last = null;
            if (Priority == 0) forced = null;
            var next = forced ?? last;
            if (switchLeft > .00001f || next == current) return;
            current = next;
            switchLeft = .5f;
        }
    }

    internal sealed class BattleSummons
    {
        readonly BattleSession game;
        readonly List<SummonAgent> agents = new List<SummonAgent>();
        GameObject models;
        int serial;
        internal IReadOnlyList<SummonAgent> Active => agents;

        internal BattleSummons(BattleSession game) { this.game = game; }

        internal SummonAgent Find(int id)
        {
            foreach (var agent in agents)
                if (agent.Id == id && agent.Alive) return agent;
            return null;
        }

        internal void OnImpact(in Shot shot, Vector3 point, Vector3 normal)
        {
            if (shot.SummonCore == null || game.BattleFinished || !game.Playing ||
                !game.HasSummonCore(shot.SummonCore) ||
                !game.Catalog.TryGetSpecialAmmo(shot.Kind, shot.Level, out var spec)) return;
            int limit = spec.MaxCount;
            if (shot.SourceFrame == Part.CrescentStaffFrame)
                limit += game.Catalog.GetWeapon(shot.SourceFrame).PassiveCount;
            if (limit <= 0) return;
            int count = 0, shortest = -1;
            for (int i = 0; i < agents.Count; ++i)
            {
                var a = agents[i];
                if (!a.Alive || a.Core != shot.SummonCore) continue;
                ++count;
                // Spawn order breaks ties in favor of replacing the oldest.
                if (shortest < 0 || a.RemainingLife < agents[shortest].RemainingLife) shortest = i;
            }
            var replaced = count >= limit ? agents[shortest] : null;

            if (!models) models = Resources.Load<GameObject>("SpecialAmmo/Battle_Prefab_Summons");
            float size = shot.Area;
            Vector3 at;
            if (shot.SummonOrbitSpeed <= 0f)
                at = ImpactSpawn(game.GroundBelow(point + normal * (.44f * size)), size, replaced);
            else if (!TryOrbitSpawn(point, size, replaced, out at))
                at = ImpactSpawn(game.GroundBelow(game.transform.position), size, replaced);

            var next = new SummonAgent(game, models.transform, ++serial, shot, spec, at);
            if (replaced != null)
            {
                replaced.Remove();
                agents.RemoveAt(shortest);
            }
            agents.Add(next);
            game.ModifierArt.Ring(at + Vector3.up * .06f, Vector3.up, .48f * size, .22f);
        }

        bool TryOrbitSpawn(Vector3 impact, float size, SummonAgent replaced, out Vector3 at)
        {
            var centre = game.transform.position;
            var radial = PartFlight.SummonOrbitOffset(impact - centre, game.transform.forward, 0f);
            // Anchor the search to the rotating formation, including a slot about to be vacated.
            foreach (var a in agents)
                if (a.Alive && a.OrbitSlot != Vector3.zero) { radial = a.OrbitSlot; break; }

            at = default;
            float best = -1f;
            const int samples = 32;
            for (int i = 0; i < samples; ++i)
            {
                // Check quarter turns first so most candidates need no physics queries.
                int index = (i % 4) * (samples / 4) + i / 4;
                Vector3 offset = Quaternion.AngleAxis(index * (360f / samples), Vector3.up) * radial;
                float gap = float.PositiveInfinity;
                foreach (var a in agents)
                {
                    if (!a.Alive || a == replaced || a.OrbitSlot == Vector3.zero) continue;
                    gap = Mathf.Min(gap, (offset - a.OrbitSlot).sqrMagnitude);
                }
                if (gap <= best + .001f) continue;
                var p = centre + offset;
                var xz = new Vector2(p.x, p.z);
                if ((game.ClampToMap(xz, .27f * size) - xz).sqrMagnitude > .0001f ||
                    !game.ground.Raycast(new Ray(p + Vector3.up * 3f, Vector3.down), out var floor, 12f)) continue;
                if (Physics.Linecast(centre + Vector3.up, floor.point + Vector3.up * (.42f * size),
                    BattleSession.MapMask, QueryTriggerInteraction.Ignore) || !Free(floor.point, size, replaced)) continue;
                at = floor.point;
                best = gap;
                if (float.IsPositiveInfinity(gap)) break;
            }
            return best >= 0f;
        }

        bool Free(Vector3 at, float size, SummonAgent replaced)
        {
            if (Physics.CheckSphere(at + Vector3.up * (.42f * size), .27f * size,
                BattleSession.MapMask, QueryTriggerInteraction.Ignore)) return false;
            foreach (var a in agents)
            {
                if (a == replaced || !a.Alive) continue;
                float spacing = .34f * (a.Size + size);
                if ((at - a.Position).sqrMagnitude < spacing * spacing) return false;
            }
            return true;
        }

        Vector3 ImpactSpawn(Vector3 spawn, float size, SummonAgent replaced)
        {
            var at = spawn;
            // Fan out overlapping spawns on the visible side of the impact.
            for (int j = 0; j < 14; ++j)
            {
                if (j > 0)
                {
                    var dir = Quaternion.AngleAxis((j + serial) * 137.508f, Vector3.up) * Vector3.forward;
                    at = game.GroundBelow(spawn + dir * ((.72f + .075f * j) * size));
                }
                if (Physics.Linecast(spawn + Vector3.up * .46f, at + Vector3.up * .46f, BattleSession.MapMask)) continue;
                if (Free(at, size, replaced)) return at;
            }
            return spawn;
        }

        internal Vector3 Separation(SummonAgent self)
        {
            Vector3 push = Vector3.zero;
            foreach (var a in agents)
            {
                if (a == self || !a.Alive) continue;
                Vector3 d = self.Position - a.Position;
                d.y = 0;
                float spacing = .345f * (self.Size + a.Size);
                if (d.sqrMagnitude < spacing * spacing)
                    push += d.sqrMagnitude < .00001f ? (a.Id < self.Id ? Vector3.right : Vector3.left)
                        : d.normalized * (spacing - d.magnitude) * 2f;
            }
            return push;
        }

        internal void Tick(float dt)
        {
            for (int i = agents.Count - 1; i >= 0; --i)
            {
                var a = agents[i];
                if (a.Alive && game.HasSummonCore(a.Core)) a.Tick(dt);
                else a.Remove();
                if (!a.Alive) agents.RemoveAt(i);
            }
        }

        // Limit the sweep to the first player/map collision so a summon behind
        // a wall can never intercept a projectile. No extra physics layer needed.
        internal bool Intercept(Vector3 from, Vector3 dir, float travel, float radius, float damage)
        {
            SummonAgent nearest = null;
            foreach (var a in agents)
            {
                if (!a.Alive) continue;
                Vector3 delta = a.Aim - from;
                float along = Vector3.Dot(delta, dir);
                float r = radius + a.HitRadius;
                float h2 = r * r - (delta.sqrMagnitude - along * along);
                if (h2 < 0f) continue;
                float h = Mathf.Sqrt(h2);
                if (along + h < 0 || along - h > travel) continue;
                travel = Mathf.Max(0, along - h);
                nearest = a;
            }
            if (nearest == null) return false;
            nearest.Hurt(damage, dir);
            return true;
        }

        internal void Blast(Vector3 point, float radius, float damage)
        {
            for (int i = agents.Count - 1; i >= 0; i--)
            {
                var a = agents[i];
                if (a.Alive && (point - a.Aim).sqrMagnitude <= radius * radius &&
                    !Physics.Linecast(point, a.Aim, BattleSession.MapMask)) a.Hurt(damage, a.Aim - point);
            }
        }

        internal void Clear()
        {
            foreach (var a in agents) a.Remove();
            agents.Clear();
        }
    }
}