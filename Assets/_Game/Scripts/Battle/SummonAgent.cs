using System.Collections.Generic;
using S.Core;
using S.Core.Balance;
using S.Infrastructure.PhysicsQuery;
using UnityEngine;

namespace S.Battle
{
    internal sealed class SummonAgent
    {
        const int EnemyMask = 1 << BattleSession.EnemyLayer;
        int MaxStacks => Mathf.RoundToInt(cfg.Duration);
        internal const float Windup = .31f;
        // The wind-up occupies the last part of the cooldown. Wait for a target
        // before starting it, even if the skill has been ready for a while.
        internal const float ChargeTime = 1.8f;
        internal const float Exhaustion = 1.5f;
        const float DashRange = 10f, DashDuration = 1.8f;
        internal const float DashSpeed = DashRange / DashDuration;
        readonly BattleSession game;
        readonly SpecialAmmoRow cfg;
        readonly Part kind;
        readonly Shot attack, skill;
        readonly float interval, reach, orbitSpeed;
        internal Vector3 OrbitSlot { get; private set; }
        internal float Size => attack.Area;
        readonly Transform root;
        readonly SummonMotion motion;
        DashStrokes dashStrokes;
        readonly List<BattleEnemy> dashHits;
        BattleEnemy target;
        Vector3 heading, orbitCentre;
        double remainingLife;
        float searchIn, attackIn, dashIn, windup, dashLeft, exhausted;
        bool bracing;
        internal ChainItem Core { get; }
        internal int Id { get; }
        internal double RemainingLife => remainingLife;
        internal int Stacks { get; private set; }
        internal float Hp { get; private set; }
        internal bool Alive => Hp > 0f && root;
        internal Vector3 Position => root.position;
        internal float HitRadius => Size * (kind == Part.PufferCore ? Mathf.Lerp(.21f, .43f, Fill) : .34f);
        internal Vector3 Aim => root.position + Vector3.up * Size * (kind == Part.PufferCore ? .61f : .34f);
        float Fill => Stacks / (float)MaxStacks;
        internal SummonAgent(BattleSession session, Transform models, int id, in Shot shot, in SpecialAmmoRow config, Vector3 point)
        {
            game = session;
            Core = shot.SummonCore;
            Id = id;
            kind = shot.Kind;
            remainingLife = kind switch
            {
                Part.RamCore => 30f,
                Part.PufferCore => 50f,
                Part.MushroomCore => 20f,
                _ => throw new System.ArgumentOutOfRangeException(nameof(shot))
            };
            cfg = config;
            Hp = cfg.ExtraParam;
            if (shot.SourceFrame == Part.CrescentStaffFrame)
                Hp *= 1f + session.Catalog.GetWeapon(shot.SourceFrame).PassiveValue;
            attack = shot.SummonAttack(id, cfg);
            if (kind != Part.MushroomCore) skill = shot.SummonAttack(id, cfg, special: true);
            interval = cfg.TickInterval / Mathf.Max(1f, shot.SummonRate);
            reach = cfg.EffectRadius * Size;
            orbitSpeed = shot.SummonOrbitSpeed;
            orbitCentre = session.transform.position;
            if (orbitSpeed > 0f)
                OrbitSlot = PartFlight.SummonOrbitOffset(point - orbitCentre, game.transform.forward, 0f);
            root = new GameObject(kind.ToString()).transform;
            root.position = point;
            root.localScale = Vector3.one * Size;
            root.rotation = session.transform.rotation;
            motion = new SummonMotion(session, root, models, kind, id, shot.VisualVariant);
            attackIn = interval;
            dashIn = cfg.Duration;
            if (kind == Part.RamCore) dashHits = new List<BattleEnemy>();
        }

        internal void Remove()
        {
            Hp = 0f;
            motion.Dispose();
            dashStrokes?.Dispose();
            dashStrokes = null;
            if (root) Object.Destroy(root.gameObject);
        }

        internal void Hurt(float damage, Vector3 direction = default)
        {
            if (!Alive || damage <= 0 || !game.Playing || game.BattleFinished) return;
            motion.Hit(direction);
            if (kind == Part.PufferCore && ++Stacks >= MaxStacks) { Explode(); return; }
            Hp -= damage;
            if (Hp <= 0f)
            {
                game.ModifierArt.Ring(Aim, Vector3.up, .38f, .18f);
                Remove();
            }
        }

        internal void Tick(float dt)
        {
            if (dt <= 0f) return;
            remainingLife -= dt;
            if (remainingLife <= 0f)
            {
                game.ModifierArt.Ring(Aim, Vector3.up, .38f * Size, .18f);
                Remove();
                return;
            }
            var previous = Position;
            bool rushing = dashLeft > 0f;
            if (orbitSpeed > 0f)
            {
                // Keep the slot moving even when blocked or committed to a ram attack.
                OrbitSlot = PartFlight.SummonOrbitOffset(OrbitSlot, game.transform.forward, orbitSpeed * dt);
                if (!rushing && windup <= 0f) Orbit(dt);
                orbitCentre = game.transform.position;
            }
            searchIn -= dt;
            dashIn -= dt;
            attackIn -= dt;
            if (exhausted > 0f)
            {
                exhausted = Mathf.Max(0f, exhausted - dt);
                if (exhausted < .0001f) exhausted = 0f;
            }
            else if (dashLeft > 0f) Dash(dt);
            else if (bracing)
            {
                if (target && target.isActiveAndEnabled && !target.IsDead)
                {
                    var aim = Vector3.ProjectOnPlane(target.Aim - Position, Vector3.up);
                    if (aim.sqrMagnitude > .0001f) heading = aim.normalized;
                }
                root.rotation = Quaternion.RotateTowards(root.rotation, Quaternion.LookRotation(heading), dt * 640f);
                if (dashIn <= .0001f)
                {
                    bracing = false;
                    dashIn = cfg.Duration;
                    dashLeft = DashRange;
                    rushing = true;
                    dashStrokes ??= new DashStrokes(root, game, true);
                    root.rotation = Quaternion.LookRotation(heading);
                    Dash(dt);
                }
            }
            else if (windup > 0f)
            {
                windup = Mathf.Max(0, windup - dt);
                if (windup <= 0f)
                {
                    motion.Attack();
                    game.ModifierArt.Ring(Position + Vector3.up * .07f, Vector3.up, reach, .22f);
                    Strike(reach, attack);
                }
            }
            else
            {
                if (searchIn <= 0f || (target && target.IsDead))
                {
                    target = game.Combat.Nearest(Aim, 40f);
                    searchIn = .14f;
                }
                bool found = target && target.isActiveAndEnabled && !target.IsDead;
                Vector3 delta = (found ? target.Aim : game.transform.position) - Position;
                delta.y = 0f;
                float distance = delta.magnitude;
                Vector3 dir = distance > .001f ? delta / distance : root.forward;
                if (!found && orbitSpeed > 0f && (Position - previous).sqrMagnitude > .00001f)
                    dir = Vector3.ProjectOnPlane(Position - previous, Vector3.up).normalized;
                if ((found || distance > 2f) && dir.sqrMagnitude > .0001f)
                    root.rotation = Quaternion.RotateTowards(root.rotation, Quaternion.LookRotation(dir), dt * 640f);

                if (found && kind == Part.RamCore && dashIn <= ChargeTime + .0001f)
                {
                    heading = dir;
                    bracing = true;
                    dashIn = Mathf.Max(dashIn, ChargeTime - dt);
                }
                else
                {
                    if (orbitSpeed <= 0f)
                    {
                        float stop = !found ? 2f : kind == Part.RamCore ? 1.1f : kind == Part.MushroomCore ? 5.2f : .64f;
                        float retreat = !found ? 0f : kind == Part.MushroomCore ? -.8f : -.35f;
                        var drive = dir * Mathf.Clamp((distance - stop) * 3f, retreat, 1f) + game.Summons.Separation(this);
                        if (drive.sqrMagnitude > .003f)
                        {
                            float speed = kind == Part.RamCore ? 3.8f : 3.05f;
                            Move(Vector3.ClampMagnitude(drive, 1f) * (speed * dt), false);
                        }
                    }
                    if (attackIn <= (kind == Part.RamCore ? Mathf.Min(Windup, interval) : 0f) + .0001f)
                    {
                        if (kind == Part.RamCore && found && distance <= reach && dashIn > ChargeTime + Windup)
                        {
                            windup = Mathf.Max(.0001f, Mathf.Min(Windup, interval) - dt);
                            attackIn = Mathf.Max(attackIn, windup) + interval;
                        }
                        else if (kind == Part.MushroomCore && found && distance <= attack.Range)
                        {
                            FireWave();
                            attackIn = Mathf.Max(-dt, attackIn) + interval;
                            motion.Attack();
                        }
                        else if (kind == Part.PufferCore)
                        {
                            attackIn = Mathf.Max(-dt, attackIn) + interval;
                            motion.Attack();
                            Strike(reach, attack);
                            if (Stacks >= MaxStacks) { Explode(); return; }
                        }
                    }
                }
            }
            if (Alive)
            {
                bool aiming = target && target.isActiveAndEnabled && !target.IsDead;
                var step = Position - previous;
                dashStrokes?.Tick(game.eyes, Position, .485f, step / dt, rushing, false, dt);
                if (kind == Part.RamCore && aiming)
                    aiming = Vector3.ProjectOnPlane(target.Aim - Position, Vector3.up).sqrMagnitude <= reach * reach;
                float charge = bracing ? Mathf.Clamp01(1f - dashIn / ChargeTime) : 0f;
                // Skip the preview of a slam that the charge will preempt.
                float nextStrike = kind == Part.RamCore && dashIn - ChargeTime <= attackIn ? 0f : attackIn;
                motion.Sample(dt, step, windup, nextStrike, rushing, aiming,
                    kind == Part.PufferCore ? Fill : 0f, charge, rushing ? 0f : exhausted);
            }
        }

        void Orbit(float dt)
        {
            Vector3 radial = Position - orbitCentre;
            radial.y = 0f;
            float travel = orbitSpeed * dt;
            Vector3 step = game.transform.position - orbitCentre;
            step.y = 0f;
            // A clear path takes exactly one arc step. Allow bounded catch-up after a detour.
            step += Vector3.ClampMagnitude(OrbitSlot - radial, 1.5f * travel);
            step += game.Summons.Separation(this) * travel;
            Move(step, false);
        }

        void Dash(float dt)
        {
            float remaining = Mathf.Min(dashLeft, dt * DashSpeed);
            while (remaining > .00001f)
            {
                float step = Mathf.Min(.28f, remaining);
                bool clear = Move(heading * step, true);
                Strike(.62f * Size, skill, dash: true);
                remaining -= step;
                dashLeft = clear ? Mathf.Max(0f, dashLeft - step) : 0f;
                if (!clear) break;
            }
            if (dashLeft <= .0001f)
            {
                dashLeft = searchIn = 0f;
                dashHits.Clear();
                exhausted = Exhaustion;
            }
        }

        bool Move(Vector3 step, bool dash)
        {
            float length = step.magnitude;
            if (length < .000001f) return true;
            Vector3 dir = step / length;
            if (Physics.SphereCast(Aim, .19f * Size, dir, out var hit, length, BattleSession.MapMask, QueryTriggerInteraction.Ignore)
                && hit.collider != game.ground)
            {
                if (dash) return false;
                Vector3 tangent = Vector3.Cross(Vector3.up, hit.normal).normalized;
                if (orbitSpeed > 0f)
                {
                    // Slide toward the advancing slot, checking the slide against adjoining walls.
                    step = Vector3.Project(step, tangent);
                    if (step.sqrMagnitude < .00000001f) return false;
                    if (Physics.SphereCast(Aim, .19f * Size, step.normalized, out var corner, step.magnitude,
                        BattleSession.MapMask, QueryTriggerInteraction.Ignore) && corner.collider != game.ground)
                        step = step.normalized * Mathf.Max(0f, corner.distance - .001f);
                }
                else step = tangent * (Vector3.Dot(tangent, dir) < 0f ? -length : length);
            }
            Vector3 next = Position + step;
            var p = game.ClampToMap(new Vector2(next.x, next.z), .27f * Size);
            var floor = game.GroundBelow(new Vector3(p.x, next.y + .45f, p.y));
            if (Mathf.Abs(floor.y - Position.y) > .8f) return false;
            root.position = floor;
            return (new Vector2(next.x, next.z) - p).sqrMagnitude < .0001f;
        }

        void Strike(float radius, in Shot hit, bool dash = false, bool explosion = false)
        {
            bool connected = false;
            using var nearby = PhysicsQueryService.OverlapSphere(Aim, radius, EnemyMask);
            for (int i = 0; i < nearby.Count; i++)
            {
                if (!nearby.Buffer[i].TryGetComponent<BattleEnemy>(out var enemy) || enemy.IsDead ||
                    (dash && dashHits.Contains(enemy)) || Physics.Linecast(Aim, enemy.Aim, BattleSession.MapMask)) continue;
                var dir = dash ? heading : Vector3.ProjectOnPlane(enemy.Aim - Aim, Vector3.up).normalized;
                if (dir.sqrMagnitude < .0001f) dir = root.forward;
                if (!game.Combat.SummonHit(hit, enemy, dir, dash)) continue;
                connected = true;
                if (dash)
                {
                    dashHits.Add(enemy);
                    if (!enemy.IsDead)
                    {
                        enemy.PushOutward(heading, 2.5f * (1f + (hit.Effects?.Knockback ?? 0f)));
                        enemy.Taunt(this);
                    }
                }
                if (kind == Part.PufferCore && !explosion && ++Stacks >= MaxStacks) break;
            }
            if (connected && !dash)
                game.Combat.FinishArea(hit, Aim, Vector3.up, root.forward, hit.Damage);
        }

        void Explode()
        {
            if (!Alive) return;
            float radius = 3f * Size;
            game.ModifierArt.Blast(Position + Vector3.up * .1f, Vector3.up, radius);
            Strike(radius, skill, explosion: true);
            Remove();
        }

        void FireWave()
        {
            var dir = (target.Aim - Aim).normalized;
            if (dir.sqrMagnitude < .001f) dir = root.forward;
            // Emit starts a fresh flight, including its own return guard and trail.
            game.Emit(attack, Aim, dir, false, false);
        }
    }
}
