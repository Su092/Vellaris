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
            var spawn = game.GroundBelow(point + normal * (.44f * size));
            var at = spawn;
            bool valid = false;
            // Fan out overlapping spawns on the visible side of the impact.
            for (int j = 0; j < 14; ++j)
            {
                if (j > 0)
                {
                    var dir = Quaternion.AngleAxis((j + serial) * 137.508f, Vector3.up) * Vector3.forward;
                    at = game.GroundBelow(spawn + dir * ((.72f + .075f * j) * size));
                }
                if (Physics.Linecast(spawn + Vector3.up * .46f, at + Vector3.up * .46f, BattleSession.MapMask)) continue;
                if (Physics.CheckSphere(at + Vector3.up * (.42f * size), .27f * size, BattleSession.MapMask, QueryTriggerInteraction.Ignore)) continue;
                bool free = true;
                foreach (var a in agents)
                {
                    if (a == replaced) continue;
                    float spacing = .34f * (a.Size + size);
                    if (a.Alive && (at - a.Position).sqrMagnitude < spacing * spacing) { free = false; break; }
                }
                if (free) { valid = true; break; }
            }
            if (!valid) at = spawn;
            var next = new SummonAgent(game, models.transform, ++serial, shot, spec, at);
            if (replaced != null)
            {
                replaced.Remove();
                agents.RemoveAt(shortest);
            }
            agents.Add(next);
            game.ModifierArt.Ring(at + Vector3.up * .06f, Vector3.up, .48f * size, .22f);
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