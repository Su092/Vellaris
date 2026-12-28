using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Pool;
using S.Core;
using S.Core.Balance;
using S.Infrastructure.PhysicsQuery;
using System.Collections.Generic;

namespace S.Battle
{
    public sealed class BattleProjectile : MonoBehaviour
    {
        BattleSession session;
        Shot shot;
        bool friendly;
        float remaining, lifetime;
        Vector3 forward, offset;
        float age;
        bool active;
        TwinContacts twins;
        SpecialAmmoRow spec;
        readonly HashSet<Collider> contacts = new HashSet<Collider>();
        readonly PartFlight flight = new PartFlight();
        WaterDropRound payload;
        LineRenderer dewTail;
        bool dew;
        Renderer wings;
        LanceEffects.Wake lanceWake;
        ButterflyFlight butterfly;
        bool searching;
        GravityFieldParticles gravityTrail;
        Vector3 tailEnd;
        Vector3 arcVelocity;
        float arcGravity;
        bool twinBall;
        TwinLeafEffects.Wake leafWake;

        void StartArc(Vector3 start)
        {
            // Aim the low arc through the reticle contact, then sweep the actual curve, including cover.
            float speed = shot.Speed;
            int mask = BattleSession.MapMask | (1 << BattleSession.EnemyLayer);
            float distance = Physics.Raycast(start, forward, out var hit, shot.Range, mask, QueryTriggerInteraction.Ignore)
                ? hit.distance : Mathf.Min(shot.Range, 8f);
            arcGravity = Mathf.Min(115f, .72f * speed * speed / Mathf.Max(1f, distance * (1f + forward.y)));
            float a = speed * speed - arcGravity * distance * forward.y;
            float b = arcGravity * distance;
            float time = distance * Mathf.Sqrt(2f / Mathf.Max(.001f, a + Mathf.Sqrt(Mathf.Max(0f, a*a - b*b))));
            arcVelocity = (forward * distance + Vector3.up * (.5f * arcGravity * time * time)).normalized * speed;
        }

        Vector3 ArcStep(float dt)
        {
            var delta = Vector3.down * (arcGravity * dt);
            var step = (arcVelocity + .5f * delta) * dt;
            arcVelocity += delta;
            return step;
        }

        // Follow only the distance already flown. No detached trail survives a pool release.
        void StartDewTail(Vector3 start)
        {
            if (!dewTail)
            {
                var node = new GameObject("Dew wake");
                node.transform.SetParent(transform, false);
                dewTail = node.AddComponent<LineRenderer>();
                dewTail.useWorldSpace = true;
                dewTail.shadowCastingMode = ShadowCastingMode.Off;
                dewTail.receiveShadows = false;
                dewTail.sharedMaterial = session.AmmoArt.EnergyStroke;
                dewTail.startWidth = .043f;
                dewTail.endWidth = 0f;
                dewTail.startColor = new Color(1, 1, 1, .86f);
                dewTail.endColor = new Color(1, 1, 1, 0f);
            }
            dewTail.sharedMaterial = twinBall ? session.AmmoArt.ParticleBrush : session.AmmoArt.EnergyStroke;
            Color tint = twinBall && !shot.Positive ? new Color(.21f,.14f,.26f,.9f) : new Color(1,.97f,.87f,.86f);
            dewTail.startColor = tint;
            tint.a = 0f;
            dewTail.endColor = tint;
            dewTail.startWidth = (twinBall ? .031f : .043f) * (1f + .14f * shot.VisualVariant);
            dewTail.enabled = false;
            dewTail.positionCount = 2;
            tailEnd = start;
        }

        void UpdateDewTail(Vector3 head, Vector3 direction)
        {
            var delta = head - tailEnd;
            float length = 1.1f + .24f * shot.VisualVariant;
            if (delta.sqrMagnitude > length * length) tailEnd = head - delta.normalized * length;
            var root = head - direction * (shot.Radius * (twinBall ? .40f : 1.7f));
            dewTail.enabled = Vector3.Dot(root - tailEnd, direction) > .001f;
            dewTail.SetPosition(0, root);
            dewTail.SetPosition(1, tailEnd);
        }

        Quaternion LeafOrbit(out Vector3 radial)
        {
            // Returning leaves keep their orientation without a second muzzle offset.
            float phase = shot.ChildIndex * 180f;
            if (twins != null) phase += twins.LaunchPhase + age * spec.SecondaryRatio * 360f;
            var frame = Quaternion.LookRotation(forward) * Quaternion.AngleAxis(phase, Vector3.forward);
            const float launchFraction = .1f, spreadSeconds = .3f;
            float spread = Mathf.Lerp(launchFraction, 1f, age / spreadSeconds);
            radial = twins == null ? Vector3.zero : frame * Vector3.right * (spec.EffectRadius * shot.Area * spread);
            return frame;
        }

        public static void Launch(BattleSession session, Vector3 start, Vector3 direction, Shot shot, bool friendly, WaterDropRound payload = null, TwinContacts twins = null, BattleEnemy initialTarget = null,
            Collider ignore = null, float butterflyRange = 0f)
        {
#if UNITY_EDITOR || BATTLE_FRAME_TRACE
            using var trace = new BattleFrameTrace.Span(FrameTask.Shot);
#endif
            var pool = friendly ? session.FriendlyShots : session.EnemyShots;
            var p = pool.Get();
            p.transform.SetPositionAndRotation(start, Quaternion.LookRotation(direction));
            // This transform carries only the mesh. Sweep and contact always use shot.Radius.
            float visualScale = friendly ? 1f + .075f * shot.VisualVariant : 1f;
            p.transform.localScale = Vector3.one * (shot.Radius * 2f * visualScale);
            p.session = session;
            p.shot = shot;
            p.payload = payload ? payload : session.WaterDrop;
            p.friendly = friendly;
            p.active = true;
            p.contacts.Clear();
            if (ignore) p.contacts.Add(ignore);
            p.twins = twins;
            p.age = 0f;
            p.offset = Vector3.zero;
            p.forward = direction.normalized;
            if (twins != null || shot.Kind == Part.Lance)
                session.Catalog.TryGetSpecialAmmo(shot.Kind, shot.Level, out p.spec);
            var filter = p.GetComponent<MeshFilter>();
            var surface = p.GetComponent<Renderer>();
            p.searching = butterflyRange > 0f;
            if (friendly && shot.Kind == Part.Lance)
                p.lanceWake = session.AmmoArt.Lances.Begin(filter, surface, start, shot.Radius, shot.VisualVariant);
            else if (friendly && shot.Kind == Part.Butterfly)
            {
                p.wings = surface;
                var art = session.AmmoArt.Butterflies;
                art.Bind(filter, surface, p.searching);
                art.Fly(surface, p.searching, shot.ChildIndex, 0f, shot.Life, shot.VisualVariant);
                if (p.searching)
                {
                    p.butterfly ??= new ButterflyFlight();
                    p.butterfly.Begin(start, initialTarget, shot.ChildIndex, butterflyRange);
                }
            }
            else if (friendly && session.AmmoArt.TryFlight(shot, out var model, out var pigment))
            {
                filter.sharedMesh = model;
                surface.sharedMaterial = pigment;
            }
            else
            {
                // A special projectile can be followed by an ordinary water drop from the same pool.
                filter.sharedMesh = p.payload.flight;
                surface.sharedMaterial = friendly && !(shot.Kind == Part.Magnet && !shot.Positive)
                    ? session.white : session.black;
            }
            if (friendly && shot.Kind == Part.TwinLeaf)
            {
                p.transform.localScale *= 1.16f;
                var orbit = p.LeafOrbit(out p.offset);
                p.transform.position = start + p.offset;
                p.leafWake = session.AmmoArt.Leaves.Begin(p.transform.position, shot.ChildIndex);
                p.leafWake.Bind(surface, orbit, shot.VisualVariant);
            }
            if (friendly && shot.Kind == Part.SeedCore)
                PearPetalEffects.Pose(p.transform, shot.ChildIndex, shot.Radius, 0f, shot.Life, shot.VisualVariant);
            p.dew = friendly && shot.Kind == Part.DewCore && !shot.Fragment;
            p.twinBall = friendly && shot.Kind == Part.Magnet;
            // Vary only the visible drop length, keeping the existing sweep and launch axis.
            if (p.dew) p.transform.localScale = Vector3.Scale(p.transform.localScale,
                new Vector3(1f, 1f, 1f + .14f * shot.VisualVariant));
            if (p.twinBall) p.transform.localScale *= .5f;
            if (p.dew || p.twinBall || p.searching) p.StartDewTail(start);
            if (p.searching) p.dewTail.startWidth = .026f;
            if (friendly && shot.SummonCore != null ||
                p.twinBall && shot.Trajectory != Part.Orbit && shot.Trajectory != Part.Homing && shot.Trajectory != Part.Split)
                p.StartArc(start);
            else p.arcGravity = 0f;
            if (friendly && shot.Kind == Part.Gravity)
            {
                // Shrink the rendered sphere only. The sweep continues to use shot.Radius.
                p.transform.localScale *= .68f;
                p.gravityTrail ??= new GravityFieldParticles(p.transform, start, 1f,
                    session.AmmoArt.ParticleBrush, session.AmmoArt.BrushQuad, flight: true);
                p.gravityTrail.Fly(0f);
            }
            p.flight.Reset(p.searching ? null : initialTarget);
            p.remaining = shot.Range;
            p.lifetime = shot.Life > 0f ? shot.Life : shot.Range / Mathf.Max(.01f, shot.Speed);
        }

        internal static ObjectPool<T> CreatePool<T>(string name, Material material, Mesh mesh = null) where T : Component
        {
            T Create()
            {
#if UNITY_EDITOR || BATTLE_FRAME_TRACE
                using var trace = new BattleFrameTrace.Span(FrameTask.OrbCreate);
#endif
                GameObject go;
                MeshRenderer renderer;
                if (mesh)
                {
                    go = new GameObject(name);
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    renderer = go.AddComponent<MeshRenderer>();
                }
                else
                {
                    go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    go.name = name;
                    var collider = go.GetComponent<Collider>();
                    collider.enabled = false;
                    Destroy(collider);
                    renderer = go.GetComponent<MeshRenderer>();
                }
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                return go.AddComponent<T>();
            }
            return new ObjectPool<T>(Create, item => item.gameObject.SetActive(true),
                item => item.gameObject.SetActive(false), item => Destroy(item.gameObject), maxSize: 64);
        }

        internal void Retire()
        {
            if (!active) return;
            active = false;
            if (lanceWake != null)
            {
                lanceWake.Finish();
                lanceWake = null;
            }
            if (leafWake != null)
            {
                leafWake.Finish();
                leafWake = null;
            }
            if (wings)
            {
                wings.SetPropertyBlock(null);
                wings = null;
            }
            if (searching) butterfly.Clear();
            if (dewTail && (dew || twinBall || searching))
            {
                dewTail.enabled = false;
                dewTail.positionCount = 0;
            }
            if (friendly && shot.Kind == Part.Gravity) gravityTrail?.Deactivate();
            searching = false;
            dew = false;
            twins = null;
            shot = default;
            contacts.Clear();
            (friendly ? session.FriendlyShots : session.EnemyShots).Release(this);
        }

        void Update()
        {
            if (!active || !session.Playing) return;
#if UNITY_EDITOR || BATTLE_FRAME_TRACE
            using var trace = new BattleFrameTrace.Span(FrameTask.ProjectileStep);
#endif
            float dt = Mathf.Min(lifetime, Time.deltaTime);
            // Absorb sub-microsecond drift in the last step instead of holding a stationary tail.
            if ((dew || wings || lanceWake != null || shot.Kind == Part.SeedCore) && dt > 0f && lifetime - dt < .000002f) dt = lifetime;
            age += dt;
            Vector3 start = transform.position;
            Vector3 step = searching ? butterfly.Step(start, forward, shot.Speed, age, dt)
                : arcGravity > 0f ? ArcStep(dt) : flight.Step(session, shot, start - offset, forward, shot.Speed, dt);
            float travel = step.magnitude;
            if (travel > .00001f)
            {
                forward = step / travel;
                if (shot.Trajectory != Part.Orbit && travel > remaining) step = forward * remaining;
                Quaternion orbit = Quaternion.identity;
                if (twins != null)
                {
                    orbit = LeafOrbit(out var next);
                    step += next - offset;
                    offset = next;
                }
                Vector3 dir = step.normalized;
                if (dir.sqrMagnitude > 0f)
                {
                    transform.rotation = Quaternion.LookRotation(dir);
                    if (Sweep(start, dir, step.magnitude)) { Retire(); return; }
                    transform.position = start + step;
                    lanceWake?.Follow(transform.position, dir, shot.Radius, age);
                    if (leafWake != null)
                    {
                        if (twins == null) orbit = LeafOrbit(out _);
                        leafWake.Pose(age, orbit);
                        leafWake.SampleRoot(transform);
                    }
                    if (friendly && shot.Kind == Part.SeedCore)
                        PearPetalEffects.Pose(transform, shot.ChildIndex, shot.Radius, age, lifetime - dt, shot.VisualVariant);
                    if (wings) session.AmmoArt.Butterflies.Fly(wings, searching, shot.ChildIndex, age, lifetime - dt, shot.VisualVariant);
                    if (searching)
                    {
                        tailEnd = Vector3.MoveTowards(transform.position, tailEnd, .21f);
                        dewTail.SetPosition(0, transform.position);
                        dewTail.SetPosition(1, tailEnd);
                        dewTail.startWidth = .026f * Mathf.Clamp01((lifetime - dt) / .15f);
                        dewTail.enabled = true;
                    }
                    if (dew || twinBall) UpdateDewTail(transform.position, dir);
                    if (friendly && shot.Kind == Part.Gravity) gravityTrail?.Fly(age);
                    if (friendly) session.Combat.LeaveTrail(shot, start, transform.position);
                }
            }
            if (shot.Trajectory != Part.Orbit) remaining -= travel;
            lifetime -= dt;
            if (remaining > 0f && lifetime > 0f) return;
            if (friendly)
            {
                if (lanceWake != null)
                    session.AmmoArt.Lances.Drop(transform.position, forward, shot.Radius, lanceWake.Defeats);
                if (shot.Kind == Part.Gravity && contacts.Count == 0)
                    session.Contact(shot, null, transform.position, Vector3.up, forward, shot.Damage);
                else session.Combat.ReturnOnce(shot, transform.position, -forward);
            }
            Retire();
        }

        bool Sweep(Vector3 start, Vector3 dir, float travel)
        {
            int mask = BattleSession.MapMask | (1 << (friendly ? BattleSession.EnemyLayer : BattleSession.PlayerLayer));
            if (!friendly || shot.Pierce == 0 && shot.Kind != Part.Lance && contacts.Count == 0)
            {
                bool blocked = Physics.SphereCast(start, shot.Radius, dir, out var first, travel, mask, QueryTriggerInteraction.Ignore);
                if (!friendly && session.Summons.Intercept(start, dir, blocked ? first.distance : travel, shot.Radius, shot.Damage))
                    return true;
                if (!blocked)
                    return false;
                Contact(first, dir);
                if (friendly) session.Combat.LeaveTrail(shot, start, first.point);
                return true;
            }
            using var scope = PhysicsQueryService.SphereCastSorted(start, shot.Radius, dir, travel, mask);
            for (int i = 0; i < scope.Count; i++)
            {
                var hit = scope.Buffer[i];
                if (!contacts.Add(hit.collider)) continue;
                bool killed = Contact(hit, dir);
                if (lanceWake != null)
                {
                    bool targetHit = hit.collider.gameObject.layer == BattleSession.EnemyLayer;
                    if (!targetHit || (!killed && shot.Pierce == 0)) lanceWake.Sample(hit.point);
                    if (targetHit)
                    {
                        if (killed) lanceWake.Empower();
                        session.AmmoArt.Lances.Impact(hit.point, hit.normal, shot.Radius, killed, false);
                    }
                    else session.AmmoArt.Lances.Stick(hit, dir, shot.Radius, lanceWake.Defeats);
                }
                if (hit.collider.gameObject.layer == BattleSession.EnemyLayer)
                {
                    bool lance = killed && shot.Kind == Part.Lance;
                    if (lance) shot.Damage *= 1f + spec.PrimaryRatio;
                    if (lance || shot.Pierce > 0)
                    {
                        if (!lance) shot.Pierce--;
                        shot.AfterPierce();
                        continue;
                    }
                }
                session.Combat.LeaveTrail(shot, start, hit.point);
                return true;
            }
            return false;
        }

        bool Contact(RaycastHit hit, Vector3 dir)
        {
            if (friendly && shot.Kind == Part.SeedCore)
                session.AmmoArt.PetalHit(hit.point, hit.normal, shot.ChildIndex, shot.Radius);
            else if (!friendly || shot.Kind != Part.Gravity && !twinBall && leafWake == null && !wings && lanceWake == null)
                payload.Splash(session, hit, dir, shot.Radius, friendly && !(shot.Kind == Part.Magnet && !shot.Positive)
                    ? session.white : session.black, dew: dew);
            if (!friendly)
            {
                if (session.Snow && hit.collider == session.ground) session.Snow.Impact(hit.point, shot.Radius * 2.2f);
                if (hit.collider.gameObject.layer == BattleSession.PlayerLayer) session.DamagePlayer(shot.Damage);
                return false;
            }
            hit.collider.TryGetComponent<BattleEnemy>(out var enemy);
            if (wings && !shot.Fragment && enemy)
                session.AmmoArt.Butterflies.BloomAt(hit.point + hit.normal * .06f, dir, shot.Radius);
            int initial = enemy ? enemy.PracticeBreaks : 0;
            float amount = shot.Damage;
            bool combined = enemy && twins != null && twins.Pair(enemy, shot.ChildIndex);
            if (combined) amount += shot.FromBase(spec.PrimaryRatio);
            if (leafWake != null)
            {
                leafWake.Sample(hit.point);
                session.AmmoArt.Leaves.Impact(hit.point + hit.normal * .025f, shot.ChildIndex, combined);
            }
            if (shot.SummonCore != null) session.Summons.OnImpact(shot, hit.point, hit.normal);
            session.Contact(shot, enemy, hit.point, hit.normal, dir, amount);
            return enemy && (enemy.IsDead || initial != enemy.PracticeBreaks);
        }
    }
}
