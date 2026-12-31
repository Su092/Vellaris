using System.Collections;
using System.Collections.Generic;
using S.Battle;
using S.Core;
using S.Infrastructure.PhysicsQuery;
using S.Infrastructure.Pooling;
using UnityEngine;
using UnityEngine.Pool;

namespace S.AppServices
{
    internal sealed class CombatResolver
    {
        const int EnemyMask = 1 << BattleSession.EnemyLayer;
        readonly BattleSession session;
        readonly BattleObjectFactory factory;
        readonly TrailService trails;

        public CombatResolver(BattleSession session, BattleObjectFactory factory)
        {
            this.session = session;
            this.factory = factory;
            trails = new TrailService(session, factory);
        }

        internal void Tick(float dt) => trails.Tick(dt);
        internal void LeaveTrail(Shot shot, Vector3 start, Vector3 end)
        {
            if (shot.TrailKey != null) trails.Append(shot, start, end);
        }

        public bool ApplySecondaryHit(BattleEnemy enemy, float amount, Part sourceFrame,
            DamageKind kind, Vector3 direction = default, int summonerId = 0, Vector3? reactionDirection = null)
        {
            if (!enemy) return false;
            int breaks = enemy.PracticeBreaks;
            if (!enemy.Hit(amount, direction, sourceFrame, kind, summonerId, reactionDirection: reactionDirection)) return false;
            bool killed = enemy.Hp <= 0f;
            session.Hud.ConfirmHit(killed);
            return killed || enemy.PracticeBreaks != breaks;
        }

        // Damage from a secondary effect can deliver the finishing blow, but does not spawn another copy of itself.
        internal void Secondary(Shot shot, BattleEnemy enemy, float amount, DamageKind kind,
            Vector3 direction = default, Vector3? reactionDirection = null)
        {
            if (ApplySecondaryHit(enemy, amount, shot.SourceFrame, kind, direction, shot.SummonerId, reactionDirection))
                OnKill(shot, enemy.Aim, direction);
        }

        internal void OnKill(Shot shot, Vector3 point, Vector3 direction)
        {
            var fx = shot.Effects;
            if (fx != null && fx.RefundChance > 0f && Random.value < fx.RefundChance)
            {
                var gun = session.SourceGun(shot.SourceFrame);
                if (gun != null) gun.Recover(Mathf.CeilToInt(gun.Capacity * fx.RefundRatio));
            }
            TriggerLinks(shot, point, Vector3.up, direction, false, true);
        }

        bool HitTarget(Shot shot, BattleEnemy target, Vector3 point, Vector3 dir, float amount, bool direct, bool suppressSplit = false,
            GravityFieldParticles gravity = null, Vector3? reactionDirection = null)
        {
            if (!target || target.IsDead || target.Hp <= 0f || !session.Playing) return false;
            int breaks = target.PracticeBreaks;
            var kind = DamageKind.Direct;
            var fx = shot.Effects;
            if (shot.Kind == Part.FocusCore && target.CountFocusHit(shot))
            {
                amount *= 1f + shot.FocusBurstRatio;
                session.ModifierArt.FocusBurst(point, dir);
                session.AmmoArt.Gusts?.Wave(point, 2f * shot.Area, 1f, .17f);
            }
            if (fx != null)
            {
                amount *= fx.DistanceFactor(Vector3.Distance(session.PlayerAimPosition, target.Aim));
                var focus = shot.SourceFrame == Part.FocusCore ? session.SourceGun(shot.SourceFrame) : null;
                float chance = fx.CriticalChance + (target.Frozen ? fx.FrozenChance : 0f) + (focus?.LuckyBonus ?? 0f);
                bool critical = chance >= 1f || chance > 0f && Random.value < chance;
                if (direct) focus?.RecordLuckyHit(critical);
                if (critical)
                {
                    kind = DamageKind.Critical;
                    amount *= 2f + fx.CriticalBonus;
                    if (fx.CriticalRefund > 0)
                        session.SourceGun(shot.SourceFrame)?.LuckyRefund(fx.CriticalRefund, fx.RefundCooldown);
                }
            }
            if (direct && !target.Hit(amount, dir, shot.SourceFrame, kind, shot.SummonerId, shot.PassiveButterfly, reactionDirection)) return false;
            gravity?.Hit(point);
            if (fx?.MoveBonus > 0f) session.GrantMovement(fx.MoveBonus, fx.MoveTime * shot.Duration);
            if (target.Hp > 0f)
            {
                target.ApplyStatus(shot, amount);
                if (fx?.Knockback > 0f && !target.IsDead) target.Bowl(shot, dir);
            }
            bool killed = target.IsDead || target.PracticeBreaks != breaks;
            if (direct || killed) session.Hud.ConfirmHit(target.IsDead);
            if (killed) OnKill(shot, point, dir);
            else if (target.IsBoss) TriggerLinks(shot, point, -dir, dir, false, false, target);
            if (direct && !suppressSplit && shot.CanSplit)
            {
                // A bouncing shot shares one fragment's damage across its initial split.
                bool bounces = fx.Bounces > 0 || (shot.IsBeam && fx.BeamHops > 0);
                session.SplitOnHit(shot, point, Vector3.up, target, bounces ? amount / fx.SplitCount : amount);
            }
            if (shot.Kind == Part.Butterfly && !shot.Fragment)
                session.ScatterButterflies(shot, point, dir, target);
            return true;
        }

        // SummonAgent filters walls, counts puffer stacks and tracks each dash victim.
        // A dash makes individual contacts. A slam or pulse has just one impact.
        internal bool SummonHit(in Shot attack, BattleEnemy target, Vector3 direction, bool dash)
        {
            var point = target.Aim;
            // Ordinary melee should not acquire projectile recoil without a knockback part.
            var dir = attack.Effects?.Knockback > 0f ? direction : Vector3.zero;
            if (!HitTarget(attack, target, point, dir, attack.Damage, true, suppressSplit: !dash, reactionDirection: direction)) return false;
            if (dash) Impact(attack, target, point, Vector3.up, direction, attack.Damage);
            Chain(attack, target, point, attack.Damage);
            return true;
        }

        public void ApplyContact(Shot shot, BattleEnemy actor, Vector3 point, Vector3 normal, Vector3 dir,
            float damage, bool directDamage = true, Vector3? impactDirection = null, FocusBeam beam = null)
        {
            if (!session.Playing) return;
            if (actor && actor.Hp <= 0f) return;
            if (shot.Kind == Part.Gravity && session.Catalog.TryGetSpecialAmmo(shot.Kind, shot.Level, out var well))
            {
                AreaImpact(shot, point, normal, dir, well.EffectRadius * shot.Area, damage);
                return;
            }
            float brushRadius = Mathf.Clamp(.53f + shot.Radius * 3f, .55f, 1.4f);
            session.AmmoArt.Gusts?.Wave(point, brushRadius, shot.Fragment ? .48f : .79f, .12f);
            if (actor) HitTarget(shot, actor, point, impactDirection ?? dir, damage, directDamage);
            if (!actor && normal.y > 0f && shot.CanSplit)
                session.SplitOnHit(shot, point, normal, null, damage);
            Impact(shot, actor, point, normal, dir, damage);
            if (actor) Chain(shot, actor, point, damage, beam);
            ReturnOnce(shot, point, normal);
        }

        void Impact(Shot shot, BattleEnemy actor, Vector3 point, Vector3 normal, Vector3 dir, float damage,
            GravityFieldParticles gravity = null)
        {
            if (shot.Blast > 0f)
                Explode(shot, point, (shot.Effects?.BlastRadius ?? 2.5f) * shot.Area, damage * shot.Blast);
            var fx = shot.Effects;
            if (fx?.PullRadius > 0f)
            {
                float radius = fx.PullRadius * shot.Area;
                session.ModifierArt.Ring(point, normal, radius, fx.PullCooldown);
                session.AmmoArt.Gusts?.Wave(point, radius, -1.05f);
                using var scope = PhysicsQueryService.OverlapSphere(point, radius, EnemyMask);
                for (int i = 0; i < scope.Count; i++)
                    if (scope.Buffer[i].TryGetComponent<BattleEnemy>(out var e))
                        e.PullPulse(point, fx.PullSpeed, fx.PullCooldown);
            }
            if (shot.Kind == Part.Magnet) session.SpecialAmmoService.Attach(shot, actor, point, normal);
            if (shot.Kind == Part.Gravity) session.StartCoroutine(RunGravityWell(shot, point, damage, gravity));
            TriggerLinks(shot, point, normal, dir, true, false);
        }

        public void AreaImpact(Shot shot, Vector3 point, Vector3 normal, Vector3 dir, float radius, float damage)
        {
            if (!session.Playing) return;
            // One propagation per impact, even if several targets share the same damage sphere.
            if (shot.Kind != Part.Gravity && shot.Kind != Part.GrenadeCore)
                session.AmmoArt.Gusts?.Wave(point, radius, shot.Kind == Part.Meteor ? 1.55f : 1.12f,
                    shot.Kind == Part.Meteor ? .24f : .31f);
            var gravity = shot.Kind == Part.Gravity ? OpenField(point, radius, shot.Area) : null;
            using var scope = PhysicsQueryService.OverlapSphere(point, radius, EnemyMask);
            bool chained = false;
            for (int i = 0; i < scope.Count; i++)
            {
                if (!scope.Buffer[i].TryGetComponent<BattleEnemy>(out var e) || e.IsDead) continue;
                var axis = e.Aim - point;
                HitTarget(shot, e, e.Aim, axis.sqrMagnitude > .001f ? axis.normalized : dir, damage, true, suppressSplit: true, gravity: gravity);
                if (chained) continue;
                chained = true;
                Chain(shot, e, e.Aim, damage);
            }
            FinishArea(shot, point, normal, dir, damage, gravity);
        }

        internal void FinishArea(Shot shot, Vector3 point, Vector3 normal, Vector3 dir, float damage,
            GravityFieldParticles gravity = null)
        {
            // The detonation is one impact even when the area contains several actors.
            if (shot.CanSplit)
                session.SplitOnHit(shot, point, normal, null, damage / shot.Effects.SplitCount);
            Impact(shot, null, point, normal, dir, damage, gravity);
            ReturnOnce(shot, point, normal);
        }

        internal void Explode(Shot shot, Vector3 point, float radius, float damage)
        {
            session.ModifierArt.Blast(point, Vector3.up, radius);
            session.AmmoArt.Gusts?.Wave(point, radius, 1.21f);
            using var scope = PhysicsQueryService.OverlapSphere(point, radius, EnemyMask);
            for (int i = 0; i < scope.Count; i++)
                if (scope.Buffer[i].TryGetComponent<BattleEnemy>(out var target))
                    Secondary(shot, target, damage, DamageKind.Blast, target.Aim - point);
        }

        internal BattleEnemy Nearest(Vector3 from, float radius, List<BattleEnemy> excluded = null, BattleEnemy ignore = null)
        {
            using var scope = PhysicsQueryService.OverlapSphere(from, radius, EnemyMask);
            BattleEnemy best = null;
            float distance = float.PositiveInfinity;
            for (int i = 0; i < scope.Count; i++)
            {
                if (!scope.Buffer[i].TryGetComponent<BattleEnemy>(out var e) || e.IsDead || e.Hp <= 0f ||
                    e == ignore || excluded != null && excluded.Contains(e)) continue;
                float d = (e.Aim - from).sqrMagnitude;
                if (d >= distance || Physics.Linecast(from, e.Aim, BattleSession.MapMask, QueryTriggerInteraction.Ignore)) continue;
                best = e;
                distance = d;
            }
            return best;
        }

        void Chain(Shot shot, BattleEnemy actor, Vector3 start, float damage, FocusBeam beam = null)
        {
            var fx = shot.Effects;
            if (fx == null) return;
            int hops = fx.Bounces + (shot.IsBeam ? fx.BeamHops : 0);
            if (hops == 0 && fx.LightningHops == 0) return;
            using var rental = ListPool<BattleEnemy>.Get(out var visited);
            for (int pass = 0; pass < 2; pass++)
            {
                bool lightning = pass == 1;
                if (lightning && fx.LightningHops == 0) break;
                int count = lightning ? fx.LightningHops + fx.BeamHops : hops;
                float radius = (lightning ? fx.ChainRadius : Mathf.Max(fx.BounceRadius,
                    shot.IsBeam ? fx.ChainRadius : 0f)) * shot.Area;
                Vector3 point = start;
                visited.Clear();
                visited.Add(actor);
                for (int i = 0; i < count && session.Playing; i++)
                {
                    var next = Nearest(point, radius, visited);
                    if (!next) break;
                    visited.Add(next);
                    var to = next.Aim;
                    var dir = (to - point).normalized;
                    if (dir.sqrMagnitude < .001f) dir = Vector3.forward;
                    // Reuse the damage chain's exact recipients. Visual updates never deal extra hits.
                    if (lightning || !shot.IsBeam)
                        session.ModifierArt.Lightning(point, to, next.BodyRadius);
                    else if (beam)
                        beam.AddBounce(actor, next, i == 0);
                    else if (shot.Kind == Part.ChargeLaser)
                        session.SpecialAmmoService.LaserBounce(shot, visited[i], next, point);
                    if (lightning)
                        Secondary(shot, next, damage * shot.Lightning * (shot.IsBeam ? 1f : 1f + fx.BeamBonus),
                            DamageKind.Lightning, dir);
                    else
                    {
                        HitTarget(shot, next, to, dir, damage, true, suppressSplit: true);
                        Impact(shot, next, to, -dir, dir, damage);
                    }
                    point = to;
                }
            }
        }

        internal void ReturnOnce(Shot shot, Vector3 point, Vector3 normal)
        {
            if (shot.Returned || shot.ReturnDamage <= 0f || shot.Progress?.Returned == true) return;
            if (shot.Progress != null) shot.Progress.Returned = true;
            shot.Damage *= shot.ReturnDamage;
            shot.ReturnDamage = 0f;
            shot.Returned = true;
            shot.SplitHost = null;
            shot.Burst = shot.Pellets = 1;
            var origin = point + normal * (shot.Radius + .025f);
            var dir = (session.PlayerAimPosition - origin).normalized;
            if (dir.sqrMagnitude < .00001f) return;
            // A shard or leaf returns as one projectile. An echo from a landing must travel back,
            // not schedule a second meteor at the very same point.
            if (shot.Kind == Part.SeedCore || shot.Kind == Part.TwinLeaf || shot.Kind == Part.Meteor)
            {
                if (shot.Kind == Part.Meteor && session.Catalog.TryGetSpecialAmmo(shot.Kind, shot.Level, out var fall))
                {
                    shot.Speed = fall.ExtraParam;
                    shot.Life = shot.Range / shot.Speed;
                }
                shot.StartFlight();
                BattleProjectile.Launch(session, origin, dir, shot, true);
                return;
            }
            session.Emit(shot, origin, dir, false, false);
        }

        void TriggerLinks(Shot shot, Vector3 point, Vector3 normal, Vector3 dir, bool impact, bool killed,
            BattleEnemy boss = null)
        {
            if (!session.Playing || shot.Links == null || shot.Links.Length == 0) return;
            foreach (var link in shot.Links)
            {
                if (!link.Available(shot)) continue;
                if (link.OnKill)
                {
                    if (!killed && (!boss || !boss.RelayReady(link))) continue;
                }
                else if (!impact) continue;
                var right = link.Emit(shot);
                if (dir.sqrMagnitude < .001f) dir = session.transform.forward;
                session.Emit(right, point + normal * (right.Radius + .02f), dir.normalized, false, false);
            }
        }

        GravityFieldParticles OpenField(Vector3 point, float radius, float areaScale)
        {
            // Project presentation only. Damage and suction still query the actual impact sphere.
            var ground = session.ground;
            var bounds = ground.bounds;
            var above = new Vector3(point.x, bounds.max.y + 1f, point.z);
            bool found = ground.Raycast(new Ray(above, Vector3.down), out var hit, bounds.size.y + 2f);
            var field = factory.AcquireGravityField(ground.transform, found ? hit.point : point, radius,
                session.AmmoArt.ParticleBrush, session.AmmoArt.BrushQuad);
            field.BindSurface(session.AmmoArt, ground, found, areaScale);
            return field;
        }

        IEnumerator RunGravityWell(Shot shot, Vector3 point, float damage, GravityFieldParticles field)
        {
            if (!session.Catalog.TryGetSpecialAmmo(Part.Gravity, shot.Level, out var sp))
            {
                factory.ReleaseGravityField(field);
                yield break;
            }
            float life = sp.Duration * shot.Duration;
            float tick = damage * sp.PrimaryRatio;
            float pullSpeed = sp.ExtraParam;
            float radius = sp.EffectRadius * shot.Area;
            field ??= OpenField(point, radius, shot.Area);
            session.ReserveGravitySite(field, point, shot.Area);
            var core = factory.AcquirePooledModel(session.AmmoArt, session.ground.transform,
                "GravityWellCore", "引力黑洞", point, Quaternion.identity, .64f * shot.Area);
            float age = 0f;
            int next = 1;
            field.Variant = shot.VisualVariant;
            var orb = core.transform;
            try
            {
                field.Draw(orb, session.eyes.transform, age, 0f);
                while (age < life && !session.Safe && session.Screen != ScreenState.Victory && session.Screen != ScreenState.Defeat)
                {
                    yield return null;
                    if (!session.Playing) continue;
                    float dt = Mathf.Min(Time.deltaTime, life - age);
                    age += dt;
                    int ticks = Mathf.Max(0, Mathf.FloorToInt((age + .00001f) / sp.TickInterval) - next + 1);
                    next += ticks;
                    if (ticks > 0) field.Pulse(age);
                    using (var scope = PhysicsQueryService.OverlapSphere(point, radius, EnemyMask))
                    {
                        for (int i = 0; i < scope.Count; i++)
                        {
                            if (!scope.Buffer[i].TryGetComponent<BattleEnemy>(out var e)) continue;
                            e.PullToward(point, pullSpeed);
                            if (ticks > 0)
                            {
                                if (!e.IsDead && tick > 0f) field.Hit(e.Aim);
                                Secondary(shot, e, ticks * tick, DamageKind.Gravity, reactionDirection: point - e.Aim);
                            }
                        }
                    }
                    field.Draw(orb, session.eyes.transform, age, 0f);
                }

                // The final tick still has a visible core. Only visuals run during collapse.
                float tail = 0f;
                while (tail < GravityFieldParticles.CollapseTime && !session.Safe &&
                       session.Screen != ScreenState.Victory && session.Screen != ScreenState.Defeat)
                {
                    yield return null;
                    if (!session.Playing) continue;
                    tail += Time.deltaTime;
                    field.Draw(orb, session.eyes.transform, age, tail);
                }
            }
            finally
            {
                session.ReleaseGravitySite(field);
                factory.ReleasePooledModel("GravityWellCore", core);
                factory.ReleaseGravityField(field);
            }
        }
    }
}
