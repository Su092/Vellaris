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
        public static void Launch(BattleSession session, Vector3 start, Vector3 direction, Shot shot, bool friendly, WaterDropRound payload = null, TwinContacts twins = null, BattleEnemy initialTarget = null,
            Collider ignore = null)
        {
#if UNITY_EDITOR || BATTLE_FRAME_TRACE
            using var trace = new BattleFrameTrace.Span(FrameTask.Shot);
#endif
            var pool = friendly ? session.FriendlyShots : session.EnemyShots;
            var p = pool.Get();
            p.transform.SetPositionAndRotation(start, Quaternion.LookRotation(direction));
            p.transform.localScale = Vector3.one * (shot.Radius * 2f);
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
            if (!friendly) session.InkShots.Add(p);
            if (twins != null || shot.Kind == Part.Lance)
                session.Catalog.TryGetSpecialAmmo(shot.Kind, shot.Level, out p.spec);
            var filter = p.GetComponent<MeshFilter>();
            var surface = p.GetComponent<Renderer>();
            if (friendly && session.AmmoArt.TryFlight(shot, out var model, out var pigment))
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
            p.flight.Reset(initialTarget);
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
            if (!friendly) session.InkShots.Remove(this);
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
            age += dt;
            Vector3 start = transform.position;
            Vector3 step = flight.Step(session, shot, start - offset, forward, shot.Speed, dt);
            float travel = step.magnitude;
            if (travel > .00001f)
            {
                forward = step / travel;
                if (shot.Trajectory != Part.Orbit && travel > remaining) step = forward * remaining;
                if (twins != null)
                {
                    float phase = age * spec.SecondaryRatio * 360f + shot.ChildIndex * 180f;
                    Vector3 next = Quaternion.LookRotation(forward) * Quaternion.Euler(0f, 0f, phase)
                        * Vector3.right * (spec.EffectRadius * shot.Area);
                    step += next - offset;
                    offset = next;
                }
                Vector3 dir = step.normalized;
                if (dir.sqrMagnitude > 0f)
                {
                    transform.rotation = Quaternion.LookRotation(dir);
                    if (Sweep(start, dir, step.magnitude)) { Retire(); return; }
                    transform.position = start + step;
                    if (friendly) session.Combat.LeaveTrail(shot, start, transform.position);
                }
            }
            if (shot.Trajectory != Part.Orbit) remaining -= travel;
            lifetime -= dt;
            if (remaining > 0f && lifetime > 0f) return;
            if (friendly)
            {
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
                if (!Physics.SphereCast(start, shot.Radius, dir, out var first, travel, mask, QueryTriggerInteraction.Ignore))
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
            if (!friendly || shot.Kind != Part.Gravity)
                payload.Splash(session, hit, dir, shot.Radius, friendly && !(shot.Kind == Part.Magnet && !shot.Positive)
                    ? session.white : session.black);
            if (!friendly)
            {
                if (hit.collider.gameObject.layer == BattleSession.PlayerLayer) session.DamagePlayer(shot.Damage);
                return false;
            }
            hit.collider.TryGetComponent<BattleEnemy>(out var enemy);
            int initial = enemy ? enemy.PracticeBreaks : 0;
            float amount = shot.Damage;
            if (enemy && twins != null && twins.Pair(enemy, shot.ChildIndex)) amount += shot.FromBase(spec.PrimaryRatio);
            session.Contact(shot, enemy, hit.point, hit.normal, dir, amount);
            return enemy && (enemy.IsDead || initial != enemy.PracticeBreaks);
        }
    }
}
