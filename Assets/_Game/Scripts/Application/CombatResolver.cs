using System.Collections;
using S.Battle;
using S.Core;
using S.Core.Balance;
using S.Infrastructure.PhysicsQuery;
using S.Infrastructure.Pooling;
using S.Infrastructure.Scheduling;
using UnityEngine;

namespace S.AppServices
{
    internal sealed class CombatResolver
    {
        const int EnemyMask = 1 << BattleSession.EnemyLayer;

        readonly BattleSession session;
        readonly BattleObjectFactory factory;
        readonly BattleScheduler scheduler;

        public CombatResolver(BattleSession session, BattleObjectFactory factory, BattleScheduler scheduler)
        {
            this.session = session;
            this.factory = factory;
            this.scheduler = scheduler;
        }

        public bool ApplySecondaryHit(BattleEnemy enemy, float amount, Part sourceFrame, Vector3 direction = default)
        {
            if (!enemy) return false;
            int breaks = enemy.PracticeBreaks;
            if (!enemy.Hit(amount, direction, sourceFrame)) return false;
            bool killed = enemy.Hp <= 0f;
            session.Hud.ConfirmHit(killed);
            return killed || enemy.PracticeBreaks != breaks;
        }

        public void ApplyContact(Shot shot, BattleEnemy actor, Vector3 point, Vector3 normal, Vector3 dir,
            float damage, bool directDamage = true, Vector3? impactDirection = null)
        {
            if (!session.Playing) return;
            int breaks = actor ? actor.PracticeBreaks : 0;
            bool killed = false;

            if (actor && shot.Kind != Part.Palu && shot.Kind != Part.Gravity)
            {
                if (actor.Hp <= 0f || (directDamage && !actor.Hit(damage, impactDirection ?? dir, shot.SourceFrame)))
                    return;
                if (actor.Hp > 0f) actor.ApplyStatus(shot, damage);
                killed = actor.Hp <= 0f;
                if (directDamage || killed) session.Hud.ConfirmHit(killed);
            }

            if (shot.Kind != Part.Gravity && (shot.Blast > 0f || (actor && shot.Lightning > 0f)))
            {
                if (shot.Blast > 0f) session.ModifierArt.Blast(point, normal, 2f * shot.Area);
                BattleEnemy nearest = null;
                float best = float.PositiveInfinity;
                float radius = Mathf.Max(shot.Blast > 0f ? 2f : 0f, actor && shot.Lightning > 0f ? 5f : 0f) * shot.Area;

                using (var scope = PhysicsQueryService.OverlapSphere(point, radius, EnemyMask))
                {
                    for (int i = 0; i < scope.Count; i++)
                    {
                        var c = scope.Buffer[i];
                        if (!c.TryGetComponent<BattleEnemy>(out var target) || target.Hp <= 0f) continue;
                        float d = Vector3.Distance(point, c.ClosestPoint(point));
                        if (shot.Blast > 0f && d <= 2f * shot.Area)
                            ApplySecondaryHit(target, damage * shot.Blast, shot.SourceFrame, target.Aim - point);
                        if (target != actor && target.Hp > 0f && d < best)
                        {
                            nearest = target;
                            best = d;
                        }
                    }
                }
                if (actor && nearest && shot.Lightning > 0f)
                {
                    session.ModifierArt.Lightning(point, nearest.Aim, nearest.BodyRadius);
                    ApplySecondaryHit(nearest, damage * shot.Lightning, shot.SourceFrame, nearest.Aim - point);
                }
                if (actor && actor.Hp <= 0f) killed = true;
            }

            if (shot.Kind == Part.Magnet) session.SpecialAmmoService.Attach(shot, actor, point, normal);
            if (shot.Kind == Part.Palu && !actor && normal.y > .45f) session.SpecialAmmoService.Summon(shot, point);
            if (shot.Kind == Part.Gravity) session.StartCoroutine(RunGravityWell(shot, point, damage, dir));

            if (shot.ReturnDamage > 0f)
            {
                var back = shot;
                back.Damage *= shot.ReturnDamage;
                back.ReturnDamage = 0f;
                back.Trajectory = default;
                Vector3 backDir = (session.PlayerAimPosition - point).normalized;
                if (back.Kind == Part.ChargeLaser)
                    session.SpecialAmmoService.BeginLaser(back, point + normal * .05f, backDir, false, null, false);
                else
                    session.LaunchProjectile(back, point + normal * (back.Radius + .02f), backDir, false, false);
            }

            TriggerLinks(shot, point, normal, dir, onImpact: true,
                killed: killed || (actor && actor.PracticeBreaks != breaks));
        }

        public void TriggerLinks(Shot shot, Vector3 point, Vector3 normal, Vector3 dir, bool onImpact, bool killed)
        {
            if (!session.Playing || shot.Links == null) return;
            for (int i = 0; i < shot.Links.Length; i++)
            {
                var link = shot.Links[i];
                bool killRelay = link.KillChance > 0f;
                if (killRelay ? !killed || Random.value >= link.KillChance : !onImpact) continue;
                var right = link.Right;
                right.Damage *= link.DamageScale;
                if (killRelay && shot.Kind == Part.Gravity && right.Kind == Part.Gravity && right.Burst > 1)
                {
                    int total = right.Burst;
                    right.Burst = 1;
                    scheduler.ScheduleGravityRain(right, point, Random.Range(0f, 2f * Mathf.PI), total);
                }
                else
                {
                    session.Emit(right, point + normal * (right.Radius + .02f), dir, false, false);
                }
            }
        }

        public void EmitGravityRainStep(Shot singleShot, Vector3 center, float phase, int index, int totalCount)
        {
            if (!session.Playing) return;
            float offsetRadius = 2.4f;
            if (GameDataCatalog.Current.TryGetSpecialAmmo(Part.Gravity, singleShot.Level, out var sp) && sp.SecondaryRatio > 0f)
                offsetRadius = sp.SecondaryRatio;
            float angle = phase + index * (2f * Mathf.PI / totalCount);
            Vector3 offset = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * offsetRadius;
            Vector3 at = session.GroundBelow(center + offset);
            session.Emit(singleShot, at + Vector3.up * 2.8f, Vector3.down, false, false);
        }

        IEnumerator RunGravityWell(Shot shot, Vector3 point, float damage, Vector3 direction)
        {
            GameDataCatalog.Current.TryGetSpecialAmmo(Part.Gravity, shot.Level, out var sp);
            float baseLife = sp.Duration > 0f ? sp.Duration : (shot.Level == 1 ? 3f : shot.Level == 2 ? 3.5f : 4.5f);
            float ratio = sp.PrimaryRatio > 0f ? sp.PrimaryRatio : (shot.Level == 1 ? .30f : shot.Level == 2 ? .45f : .60f);
            float baseRadius = sp.EffectRadius > 0f ? sp.EffectRadius : 3f;
            float pullSpeed = sp.ExtraParam > 0f ? sp.ExtraParam : 3f;

            float life = baseLife * shot.Duration;
            float tick = damage * ratio;
            Vector3 visualPoint = point + Vector3.up * .024f;
            float radius = baseRadius * shot.Area;
            float size = .64f * shot.Area;

            var core = factory.AcquirePooledModel(session.AmmoArt, session.ground.transform,
                "GravityWellCore", "引力弹黑洞", visualPoint, Quaternion.identity, size);
            var field = factory.AcquireGravityField(session.ground.transform, visualPoint, radius,
                session.AmmoArt.ParticleBrush, session.AmmoArt.BrushQuad);

            float age = 0f;
            int next = 1;
            while (age < life && !session.Safe && session.Screen != ScreenState.Victory && session.Screen != ScreenState.Defeat)
            {
                yield return null;
                if (!session.Playing) continue;
                float dt = Mathf.Min(Time.deltaTime, life - age);
                age += dt;
                float shape = Mathf.Lerp(.22f, 1f, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(age / .18f))) *
                              Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((life - age) / .21f));
                if (core)
                {
                    core.transform.localScale = Vector3.one * (size * shape);
                    core.transform.position = visualPoint + Vector3.up * (size * (.34f + .045f * Mathf.Sin(age * 6f)) * shape);
                    core.transform.rotation = Quaternion.Euler(0f, age * 235f, 0f);
                }
                int ticks = Mathf.Max(0, Mathf.FloorToInt(age + .00001f) - next + 1);
                next += ticks;
                field.Draw(age, shape, ticks > 0);

                using (var scope = PhysicsQueryService.OverlapSphere(point, radius, EnemyMask))
                {
                    for (int i = 0; i < scope.Count; i++)
                    {
                        if (!scope.Buffer[i].TryGetComponent<BattleEnemy>(out var e)) continue;
                        e.PullToward(point, pullSpeed);
                        if (ticks > 0 && ApplySecondaryHit(e, ticks * tick, shot.SourceFrame))
                            TriggerLinks(shot, e.Aim, Vector3.up, direction, onImpact: false, killed: true);
                    }
                }
            }
            factory.ReleasePooledModel("GravityWellCore", core);

            float tail = 0f;
            while (tail < .33f && !session.Safe && session.Screen != ScreenState.Victory && session.Screen != ScreenState.Defeat)
            {
                yield return null;
                if (!session.Playing) continue;
                tail += Time.deltaTime;
                field.Draw(age + tail, 0f, false);
            }
            factory.ReleaseGravityField(field);
        }
    }
}
