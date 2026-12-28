using System.Collections;
using System.Collections.Generic;
using S.Core;
using S.Core.Balance;
using S.Infrastructure.PhysicsQuery;
using UnityEngine;
using UnityEngine.Rendering;

namespace S.Battle
{
    public sealed partial class BattleSession
    {
        const int TargetMask = 1 << EnemyLayer;
        readonly List<Transform> storedMarkers = new List<Transform>();
        float moveUntil, moveBonus;
        internal float MoveMultiplier => Time.time < moveUntil ? 1f + moveBonus : 1f;

        internal void GrantMovement(float bonus, float time)
        {
            moveBonus = bonus;
            moveUntil = Time.time + time;
        }

        internal GunRuntime SourceGun(Part frame) =>
            weaponConfigs.TryGetValue(frame, out var source) ? source.gun : null;

        void UpdateWeaponEffects()
        {
            int count = Gun.TakeFireworks();
            if (count == 0) return;
            var fx = Gun.Effects;
            float power = GunStats.For(EquippedFrame).Damage * fx.FireworkRatio * fx.DamageScale;
            var firework = Fragment(EquippedFrame, power, fx.FireworkSpeed, fx.FireworkLife * fx.Duration, fx.Area);
            firework.Trajectory = Part.Homing;
            LaunchRing(firework, PlayerAimPosition, count, true);
        }

        internal static Shot Fragment(Part source, float power, float speed, float life, float area) => new Shot
        {
            SourceFrame = source, Kind = Part.DewCore, Level = 1, Fragment = true,
            Damage = power, Speed = speed, Radius = .085f * area, Area = area, Duration = 1f,
            Burst = 1, Pellets = 1, Spread = 1f, Life = life, Range = speed * life
        };

        internal void LaunchRing(Shot shot, Vector3 center, int count, bool seek)
        {
            var origin = center;
            var available = UnityEngine.Pool.ListPool<BattleEnemy>.Get();
            if (seek)
            {
                using var scope = PhysicsQueryService.OverlapSphere(center, shot.Range, TargetMask);
                for (int i = 0; i < scope.Count; i++)
                    if (scope.Buffer[i].TryGetComponent<BattleEnemy>(out var enemy) && enemy.Hp > 0 &&
                        !Physics.Linecast(center, enemy.Aim, MapMask)) available.Add(enemy);
            }
            for (int i = 0; i < count; i++)
            {
                Vector3 axis = available.Count == 0 ? Quaternion.Euler(0f, i * 360f / count, 0f) * Vector3.forward
                    : (available[i % available.Count].Aim - origin).normalized;
                if (axis.sqrMagnitude < .001f) axis = Vector3.forward;
                BattleProjectile.Launch(this, origin, axis, shot, true,
                    initialTarget: available.Count > 0 ? available[i % available.Count] : null);
            }
            UnityEngine.Pool.ListPool<BattleEnemy>.Release(available);
        }

        void DrawStoredShots(int count)
        {
            while (storedMarkers.Count < count)
            {
                var bead = new GameObject("蓄阵弹位", typeof(MeshFilter), typeof(MeshRenderer));
                bead.transform.SetParent(transform, false);
                bead.GetComponent<MeshFilter>().sharedMesh = waterDrop.flight;
                var renderer = bead.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = white;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                storedMarkers.Add(bead.transform);
            }
            for (int i = 0; i < storedMarkers.Count; i++)
            {
                var bead = storedMarkers[i];
                if (bead.gameObject.activeSelf != (i < count)) bead.gameObject.SetActive(i < count);
                if (i >= count) continue;
                float angle = count == 1 ? 0f : Mathf.Lerp(-1.05f, 1.05f, i / (count - 1f));
                var cam = eyes.transform;
                bead.position = cam.position + cam.forward * 1.45f + cam.right * (1.25f * Mathf.Sin(angle))
                    + cam.up * (.6f * Mathf.Cos(angle) + .05f + .02f * Mathf.Sin(i + Time.time * 4f));
                bead.rotation = cam.rotation;
                bead.localScale = Vector3.one * .09f;
            }
        }

        bool LaunchCore(Shot shot, Vector3 origin, Vector3 direction, bool muzzle)
        {
            if (!Catalog.TryGetSpecialAmmo(shot.Kind, shot.Level, out var spec)) return false;
            switch (shot.Kind)
            {
                case Part.SeedCore:
                    var aim = Quaternion.LookRotation(direction);
                    if (muzzle) PearPetalEffects.Flash(AmmoArt, MuzzleEffectPoint(origin, direction, .05f), aim);
                    for (int i = 0; i < spec.MaxCount; i++)
                    {
                        var axis = PearPetalEffects.Direction(aim, i, spec.MaxCount, spec.ExtraParam);
                        var piece = shot;
                        piece.StartFlight();
                        piece.ChildIndex = i;
                        BattleProjectile.Launch(this, origin, axis, piece, true);
                    }
                    return true;
                case Part.Bubble:
                    StartCoroutine(FloatBubble(shot, spec, origin, direction));
                    return true;
                case Part.Meteor:
                    StartCoroutine(DropMeteor(shot, spec, origin, direction, muzzle));
                    return true;
                case Part.TwinLeaf:
                    var pair = new TwinContacts();
                    for (int i = 0; i < spec.MaxCount; i++)
                    {
                        var leaf = shot;
                        leaf.StartFlight();
                        leaf.ChildIndex = i;
                        BattleProjectile.Launch(this, origin, direction, leaf, true, null, pair);
                    }
                    return true;
                default: return false;
            }
        }

        internal void SplitOnHit(Shot shot, Vector3 point, Vector3 normal, BattleEnemy host, float damage)
        {
            var fx = shot.Effects;
            // A fresh round keeps damage attribution, without copying links or hit effects.
            // Preserve shard flight independently of the slower DewCore round.
            const float shardSpeed = 64f, shardLifetime = .75f;
            var child = Fragment(shot.SourceFrame, damage * fx.SplitRatio, shardSpeed,
                shardLifetime * shot.Duration, shot.Area);
            child.SummonerId = shot.SummonerId;
            var origin = host ? point : point + normal * (child.Radius + .025f);
            var ignore = host ? host.GetComponent<Collider>() : null;
            using var rental = UnityEngine.Pool.ListPool<BattleEnemy>.Get(out var targets);
            if (host) targets.Add(host);
            int first = targets.Count;
            for (int i = 0; i < fx.SplitCount; i++)
            {
                var next = Combat.Nearest(origin, fx.SplitRadius, targets);
                if (!next) break;
                targets.Add(next);
            }

            // Give distinct nearby enemies priority, then share any remaining rounds.
            int available = targets.Count - first;
            float phase = available == 0 ? Random.Range(0f, 360f) : 0f;
            var tangent = Vector3.ProjectOnPlane(Vector3.forward, normal).normalized;
            if (tangent.sqrMagnitude < .001f) tangent = Vector3.right;
            for (int i = 0; i < fx.SplitCount; ++i)
            {
                var target = available > 0 ? targets[first + i % available] : null;
                Vector3 direction = target ? target.Aim - origin : Vector3.zero;
                if (direction.sqrMagnitude < .0001f)
                {
                    // Spread around the surface instead of firing back into the ground.
                    float yaw = phase + i * 360f / fx.SplitCount + Random.Range(-fx.SplitJitter, fx.SplitJitter);
                    direction = Quaternion.AngleAxis(yaw, normal) * tangent + normal * .15f;
                }
                // Keep rounds sharing a target visibly separate until they converge.
                var start = origin;
                if (target && available < fx.SplitCount)
                {
                    int copies = 1 + (fx.SplitCount - 1 - i % available) / available;
                    float lane = i / available - .5f * (copies - 1);
                    Vector3 side = Vector3.Cross(normal, direction).normalized;
                    if (side.sqrMagnitude < .001f) side = tangent;
                    var offset = side * (lane * child.Radius * 2.5f);
                    if (lane != 0f && !Physics.Linecast(origin, origin + offset, MapMask, QueryTriggerInteraction.Ignore))
                        start += offset;
                }
                child.Trajectory = target ? Part.Split : default;
                BattleProjectile.Launch(this, start, direction.normalized, child, true, initialTarget: target, ignore: ignore);
            }
        }

        internal void ScatterButterflies(Shot shot, Vector3 point, Vector3 dir, BattleEnemy host)
        {
            if (!Catalog.TryGetSpecialAmmo(Part.Butterfly, shot.Level, out var sp)) return;
            shot.Damage = shot.FromBase(sp.PrimaryRatio);
            shot.Fragment = true;
            shot.Trajectory = Part.Homing;
            shot.ReturnDamage = 0;
            shot.Pellets = shot.Burst = 1;
            shot.Radius *= .65f;
            shot.Speed = sp.SecondaryRatio;
            shot.Life = sp.Duration;
            shot.Range = ButterflyFlight.TravelBudget(shot.Speed, shot.Life);
            var origin = point - dir * (shot.Radius + .05f);
            var away = Vector3.ProjectOnPlane(-dir, Vector3.up).normalized;
            if (away.sqrMagnitude < .01f) away = Vector3.forward;
            for (int i = 0; i < sp.MaxCount; i++)
            {
                float yaw = sp.ExtraParam * (i / (float)Mathf.Max(1, sp.MaxCount - 1) - .5f);
                var axis = Quaternion.AngleAxis(yaw, Vector3.up) * away;
                axis = ButterflyFlight.LaunchHeading(axis, i);
                shot.ChildIndex = i;
                if (shot.TrailKey != null) shot.TrailKey = new object();
                BattleProjectile.Launch(this, origin, axis, shot, true, initialTarget: host, butterflyRange: sp.EffectRadius);
            }
        }

        internal bool BattleFinished => Safe || Screen == ScreenState.Victory || Screen == ScreenState.Defeat;

        IEnumerator FloatBubble(Shot shot, SpecialAmmoRow spec, Vector3 origin, Vector3 direction)
        {
            var flight = new PartFlight();
            var next = new Dictionary<BattleEnemy, float>();
            var bubble = AmmoArt.Dew.Acquire(origin, shot.Radius, shot.VisualVariant);
            direction = BubbleFlight.Heading(direction, transform.forward);
            var point = origin;
            float time = 0f;
            while (time < shot.Life && !BattleFinished)
            {
                yield return null;
                if (!Playing) continue;
                float dt = Mathf.Min(Time.deltaTime, shot.Life - time);
                time += dt;
                var step = flight.Step(this, shot, point, direction, shot.Speed, dt);
                direction = BubbleFlight.Heading(step, direction);
                Vector3 last = point;
                if (BubbleFlight.Advance(ground, ref point, ref direction, step.magnitude,
                    shot.Radius, time, dt, out var floorContact, out var impact))
                    bubble.Press(time, impact);
                AmmoArt.Gusts?.Sweep(bubble, last, point, shot.Radius+.43f, .76f, dt);
                Combat.LeaveTrail(shot, last, point);
                using var nearby = PhysicsQueryService.OverlapSphere(point, shot.Radius, TargetMask);
                for (int i = 0; i < nearby.Count; i++)
                {
                    if (!nearby.Buffer[i].TryGetComponent<BattleEnemy>(out var e) || e.Hp <= 0 ||
                        next.TryGetValue(e, out float ready) && time < ready) continue;
                    next[e] = time + spec.TickInterval;
                    bubble.Press(time, e.Aim - point);
                    var surface = nearby.Buffer[i].ClosestPoint(point);
                    var outward = point - surface;
                    AmmoArt.Dew.Hit(surface, outward.sqrMagnitude > .00001f ? outward.normalized : -direction, shot.Radius);
                    Contact(shot, e, e.Aim, -direction, direction, shot.Damage);
                    if (!e.IsDead && !e.PracticeTarget) e.PushOutward(Vector3.ProjectOnPlane(direction, Vector3.up).normalized,
                        spec.SecondaryRatio * (1f + (shot.Effects?.Knockback ?? 0f)));
                }
                bubble.Pose(point, time, floorContact);
                if (time < shot.Life) AmmoArt.Brush.Bubble(point, shot.Radius, time, floorContact.w);
            }
            AmmoArt.Dew.Release(bubble);
            if (!Playing) yield break;
            float radius = spec.EffectRadius * shot.Area;
            AmmoArt.Dew.Pop(point, radius);
            Combat.AreaImpact(shot, point, Vector3.up, direction, radius, shot.FromBase(spec.PrimaryRatio));
        }

        // The mouse controls the centre reticle. Its square is sized in screen-height units
        // so horizontal and vertical distances use the same scale at any aspect ratio.
        BattleEnemy MeteorTarget()
        {
            const float pointerRange = 55f;
            const float nearbyRange = 35f;
            const float halfSide = 1f / 8f;
            Vector3 player = PlayerAimPosition;
            var cameraTransform = eyes.transform;
            BattleEnemy pointed = null, nearby = null;
            float bestScreen = float.PositiveInfinity, bestRange = float.PositiveInfinity;
            float nearest = nearbyRange * nearbyRange;
            using var scope = PhysicsQueryService.OverlapSphere(player, pointerRange, TargetMask);
            for (int i = 0; i < scope.Count; i++)
            {
                if (!scope.Buffer[i].TryGetComponent<BattleEnemy>(out var enemy) ||
                    !enemy.isActiveAndEnabled || enemy.IsDead || enemy.Hp <= 0f) continue;
                Vector3 aim = enemy.Aim;
                var offset = aim - player;
                float rangeSq = offset.sqrMagnitude;
                if (rangeSq > pointerRange * pointerRange) continue;

                // A falling meteor can also protect the player's sides and back.
                if (rangeSq <= nearest)
                {
                    nearby = enemy;
                    nearest = rangeSq;
                }
                if (Vector3.Dot(offset, cameraTransform.forward) <= 0f) continue;
                Vector3 uv = eyes.WorldToViewportPoint(aim);
                if (uv.z <= 0f || uv.x < 0f || uv.x > 1f || uv.y < 0f || uv.y > 1f) continue;
                float x = (uv.x - .5f) * eyes.aspect;
                float y = uv.y - .5f;
                if (Mathf.Abs(x) > halfSide || Mathf.Abs(y) > halfSide) continue;
                float screenSq = x*x + y*y;
                if (screenSq > bestScreen || (screenSq == bestScreen && rangeSq >= bestRange)) continue;
                if (Physics.Linecast(cameraTransform.position, aim, MapMask, QueryTriggerInteraction.Ignore)) continue;
                pointed = enemy;
                bestScreen = screenSq;
                bestRange = rangeSq;
            }
            return pointed ? pointed : nearby;
        }

        IEnumerator DropMeteor(Shot shot, SpecialAmmoRow spec, Vector3 origin, Vector3 direction, bool muzzle,
            float? customRadius = null)
        {
            Vector3 target = origin;
            bool missed = false;
            if (muzzle)
            {
                var locked = MeteorTarget();
                if (locked) target = locked.Aim;
                else
                {
                    missed = !Physics.Raycast(origin, direction, out var hit, shot.Range, TargetMask | MapMask);
                    target = missed ? origin + direction * shot.Range : hit.point;
                }
            }
            // A missed skyward ray can end more than 9 metres above the terrain.
            target = missed ? PhysicsQueryService.ProjectToGround(ground, target, 3f, shot.Range + 12f) : GroundBelow(target);
            float radius = (customRadius ?? spec.EffectRadius) * shot.Area;
            float duration = spec.Duration;
            float height = spec.PrimaryRatio;
            float initialSpeed = spec.SecondaryRatio;
            // Solve h = v0*t + a*t*t/2 once. Evaluate from elapsed game time to avoid integration drift.
            float acceleration = 2f * (height - initialSpeed * duration) / (duration * duration);
            // Vary only the visible fruit. Trail modifiers still sample the original trajectory.
            int variant = shot.VisualVariant;
            float shownHeight = height * (1f + .10f * variant);
            float shownSpeed = initialSpeed * (1f + .15f * variant);
            float shownAcceleration = 2f * (shownHeight - shownSpeed * duration) / (duration * duration);
            var cast = AmmoArt.Meteors.Begin(target, radius, shownHeight, variant);
            double elapsed = 0;
            var last = target + Vector3.up * height;
            while (elapsed < duration && !BattleFinished)
            {
                yield return null;
                if (BattleFinished) break;
                if (!Playing) continue;
                elapsed += Time.deltaTime;
                if (duration - elapsed < 1e-7) elapsed = duration;
                float t = (float)elapsed;
                float remaining = t >= duration ? 0f : height - (initialSpeed + .5f * acceleration * t) * t;
                var next = target + Vector3.up * Mathf.Max(0f, remaining);
                float shown = t >= duration ? 0f : shownHeight - (shownSpeed + .5f * shownAcceleration * t) * t;
                cast.Move(target + Vector3.up * Mathf.Max(0f, shown));
                Combat.LeaveTrail(shot, last, next);
                last = next;
            }
            bool landed = elapsed >= duration && Playing && !BattleFinished;
            cast.End(landed);
            if (!landed) yield break;
            Combat.AreaImpact(shot, target, Vector3.up, direction, radius, shot.Damage);
        }
    }

    // One pair per trigger, never shared by subsequent shots or by pooled projectiles.
    public sealed class TwinContacts
    {
        readonly Dictionary<BattleEnemy, int> hits = new Dictionary<BattleEnemy, int>();
        // Both leaves sample the slower muzzle once, then orbit at the ammo's own rate.
        const double MuzzlePeriodSeconds = 1.4;
        internal readonly float LaunchPhase = (float)((Time.timeAsDouble / MuzzlePeriodSeconds % 1.0) * 360.0);

        internal bool Pair(BattleEnemy target, int leaf)
        {
            hits.TryGetValue(target, out int mask);
            int next = mask | (1 << leaf);
            hits[target] = next;
            return mask != 3 && next == 3;
        }
    }
}
