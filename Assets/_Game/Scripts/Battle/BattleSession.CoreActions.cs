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
        internal readonly HashSet<BattleProjectile> InkShots = new HashSet<BattleProjectile>();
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
                    // Stratify the spray across the cone so each piece has its own collision sweep.
                    for (int i = 0; i < spec.MaxCount; i++)
                    {
                        float yaw = ((i + .5f) / spec.MaxCount - .5f) * spec.ExtraParam;
                        var axis = Quaternion.AngleAxis(yaw, Vector3.up) * direction;
                        axis = Quaternion.AngleAxis((i % 3 - 1) * spec.ExtraParam * .09f, Vector3.Cross(axis, Vector3.up)) * axis;
                        var piece = shot;
                        piece.StartFlight();
                        BattleProjectile.Launch(this, origin, axis, piece, true);
                    }
                    return true;
                case Part.Bubble:
                    StartCoroutine(FloatBubble(shot, spec, origin, direction));
                    return true;
                case Part.Meteor:
                    StartCoroutine(DropMeteor(shot, spec, origin, direction, muzzle));
                    return true;
                case Part.MoonSlash:
                    StartCoroutine(SweepMoon(shot, spec, origin, direction));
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
            shot.Life = sp.Duration * shot.Duration;
            shot.Range = shot.Life * shot.Speed;
            using var pool = UnityEngine.Pool.ListPool<BattleEnemy>.Get(out var others);
            using (var scope = PhysicsQueryService.OverlapSphere(point, shot.Range, TargetMask))
            {
                for (int j = 0; j < scope.Count; j++)
                    if (scope.Buffer[j].TryGetComponent<BattleEnemy>(out var other) && !other.IsDead &&
                        other != host && !Physics.Linecast(point, other.Aim, MapMask)) others.Add(other);
            }
            for (int i = 0; i < sp.MaxCount; i++)
            {
                float yaw = sp.ExtraParam * (i / (float)Mathf.Max(1, sp.MaxCount - 1) - .5f);
                var target = others.Count != 0 ? others[i % others.Count] : host;
                Vector3 goal = target && !target.IsDead ? (target.Aim - point).normalized : dir;
                var axis = Quaternion.AngleAxis(yaw, Vector3.up) * goal;
                if (shot.TrailKey != null) shot.TrailKey = new object();
                var origin = point - dir * (shot.Radius + .05f);
                BattleProjectile.Launch(this, origin, axis, shot, true, initialTarget: target);
            }
        }

        bool BattleFinished => Safe || Screen == ScreenState.Victory || Screen == ScreenState.Defeat;

        IEnumerator FloatBubble(Shot shot, SpecialAmmoRow spec, Vector3 origin, Vector3 direction)
        {
            var flight = new PartFlight();
            var next = new Dictionary<BattleEnemy, float>();
            var bubble = ObjectFactory.AcquirePooledModel(AmmoArt, ground.transform, "GravityProjectile",
                "浮泡", origin, Quaternion.identity, shot.Radius * 2f);
            var point = origin;
            float time = 0f;
            bool stopped = false;
            while (time < shot.Life && !BattleFinished)
            {
                yield return null;
                if (!Playing) continue;
                float dt = Mathf.Min(Time.deltaTime, shot.Life - time);
                time += dt;
                if (!stopped)
                {
                    var step = flight.Step(this, shot, point, direction, shot.Speed, dt);
                    if (step.sqrMagnitude > 0) direction = step.normalized;
                    stopped = Physics.SphereCast(point, shot.Radius, direction, out var wall, step.magnitude, MapMask);
                    Vector3 last = point;
                    point += stopped ? direction * wall.distance : step;
                    Combat.LeaveTrail(shot, last, point);
                }
                if (bubble)
                {
                    bubble.transform.position = point;
                    bubble.transform.localScale = Vector3.one * (2f * shot.Radius * (1f + .05f * Mathf.Sin(time * 7f)));
                }
                using var nearby = PhysicsQueryService.OverlapSphere(point, shot.Radius, TargetMask);
                for (int i = 0; i < nearby.Count; i++)
                {
                    if (!nearby.Buffer[i].TryGetComponent<BattleEnemy>(out var e) || e.Hp <= 0 ||
                        next.TryGetValue(e, out float ready) && time < ready) continue;
                    next[e] = time + spec.TickInterval;
                    Contact(shot, e, e.Aim, -direction, direction, shot.Damage);
                    if (!e.IsDead && !e.PracticeTarget) e.PushOutward(Vector3.ProjectOnPlane(direction, Vector3.up).normalized,
                        spec.SecondaryRatio * (1f + (shot.Effects?.Knockback ?? 0f)));
                }
            }
            ObjectFactory.ReleasePooledModel("GravityProjectile", bubble);
            if (!Playing) yield break;
            float radius = spec.EffectRadius * shot.Area;
            ModifierArt.Blast(point, Vector3.up, radius);
            Combat.AreaImpact(shot, point, Vector3.up, direction, radius, shot.FromBase(spec.PrimaryRatio));
        }

        IEnumerator DropMeteor(Shot shot, SpecialAmmoRow spec, Vector3 origin, Vector3 direction, bool muzzle)
        {
            Vector3 target = origin;
            if (muzzle)
            {
                target = Physics.Raycast(origin, direction, out var hit, shot.Range, TargetMask | MapMask)
                    ? hit.point : origin + direction * shot.Range;
                if (shot.Trajectory == Part.Homing && Track(null, shot.Range) is BattleEnemy locked) target = locked.Aim;
            }
            target = GroundBelow(target);
            float radius = spec.EffectRadius * shot.Area;
            var ring = ObjectFactory.AcquirePooledLine(ground.transform, "陨星预警", .08f, AmmoArt.EnergyStroke);
            ring.positionCount = 33;
            for (int i = 0; i < 33; i++)
                ring.SetPosition(i, target + Vector3.up * .06f + Quaternion.Euler(0f, i * 11.25f, 0f) * Vector3.forward * radius);
            var meteor = ObjectFactory.AcquirePooledModel(AmmoArt, ground.transform, "GravityProjectile",
                "陨星", target + Vector3.up * (spec.Duration * spec.ExtraParam), Quaternion.identity, radius * .42f);
            float left = spec.Duration;
            while (left > 0f && !BattleFinished)
            {
                yield return null;
                if (!Playing) continue;
                var last = target + Vector3.up * (left * spec.ExtraParam);
                left = Mathf.Max(0f, left - Time.deltaTime);
                var next = target + Vector3.up * (left * spec.ExtraParam);
                if (meteor) meteor.transform.position = next;
                Combat.LeaveTrail(shot, last, next);
            }
            ObjectFactory.ReleasePooledLine(ring);
            ObjectFactory.ReleasePooledModel("GravityProjectile", meteor);
            if (!Playing) yield break;
            ModifierArt.Blast(target, Vector3.up, radius);
            Combat.AreaImpact(shot, target, Vector3.up, direction, radius, shot.Damage);
        }

        IEnumerator SweepMoon(Shot shot, SpecialAmmoRow spec, Vector3 origin, Vector3 direction)
        {
            var struck = new HashSet<BattleEnemy>();
            var line = ObjectFactory.AcquirePooledLine(ground.transform, "月斩", .24f * shot.Area, AmmoArt.EnergyStroke);
            line.positionCount = 21;
            float half = Mathf.Min(175f, spec.ExtraParam * .5f * shot.Area);
            float edge = Mathf.Cos(half * Mathf.Deg2Rad);
            float reach = spec.EffectRadius * shot.Area;
            float age = 0f;
            var previous = origin;
            bool orbit = shot.Trajectory == Part.Orbit;
            var clear = UnityEngine.Pool.ListPool<BattleProjectile>.Get();
            while (age < shot.Life && !BattleFinished)
            {
                yield return null;
                if (!Playing) continue;
                age += Time.deltaTime;
                if (orbit) origin = PlayerAimPosition;
                if (shot.Trajectory == Part.Homing && Track(null, reach) is BattleEnemy lockOn)
                    direction = (lockOn.Aim - origin).normalized;
                Vector3 axis = orbit ? Quaternion.AngleAxis(age * shot.OrbitSpeed / reach * Mathf.Rad2Deg,
                    Vector3.up) * direction : direction;
                axis = Vector3.ProjectOnPlane(axis, Vector3.up).normalized;
                if (axis.sqrMagnitude < .01f) axis = transform.forward;
                float radius = reach * Mathf.Clamp01(age / Mathf.Max(.01f, spec.EffectRadius / shot.Speed));
                for (int i = 0; i < 21; i++)
                    line.SetPosition(i, origin + Quaternion.AngleAxis((i / 10f - 1f) * half, Vector3.up) * axis * radius);
                var tip = origin + axis * radius;
                Combat.LeaveTrail(shot, previous, tip);
                previous = tip;
                bool InSector(Vector3 point)
                {
                    var delta = point - origin;
                    return Mathf.Abs(delta.y) < 2f * shot.Area && delta.sqrMagnitude <= radius * radius &&
                        Vector3.Dot(axis, Vector3.ProjectOnPlane(delta, Vector3.up).normalized) >= edge &&
                        !Physics.Linecast(origin, point, MapMask);
                }
                using var scope = PhysicsQueryService.OverlapSphere(origin, radius, TargetMask);
                for (int i = 0; i < scope.Count; i++)
                {
                    var c = scope.Buffer[i];
                    if (!c.TryGetComponent<BattleEnemy>(out var e) || struck.Contains(e) || !InSector(c.ClosestPoint(origin))) continue;
                    struck.Add(e);
                    Contact(shot, e, e.Aim, -axis, axis, shot.Damage);
                    shot.AfterPierce();
                }
                clear.Clear();
                foreach (var ink in InkShots)
                    if (ink && InSector(ink.transform.position)) clear.Add(ink);
                foreach (var ink in clear) ink.Retire();
            }
            UnityEngine.Pool.ListPool<BattleProjectile>.Release(clear);
            ObjectFactory.ReleasePooledLine(line);
            if (Playing) Combat.ReturnOnce(shot, previous, -direction);
        }
    }

    // One pair per trigger, never shared by subsequent shots or by pooled projectiles.
    public sealed class TwinContacts
    {
        readonly Dictionary<BattleEnemy, int> hits = new Dictionary<BattleEnemy, int>();
        internal bool Pair(BattleEnemy target, int leaf)
        {
            hits.TryGetValue(target, out int mask);
            int next = mask | (1 << leaf);
            hits[target] = next;
            return mask != 3 && next == 3;
        }
    }
}
