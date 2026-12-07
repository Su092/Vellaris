using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Pool;
using S.Core;

namespace S.Battle
{
    public sealed class InstrumentProjectile : MonoBehaviour
    {
        const int EnemyMask = 1 << BattleSession.EnemyLayer;
        readonly HashSet<BattleEnemy> struck = new HashSet<BattleEnemy>();
        HornWave horn;
        readonly PartFlight flight = new PartFlight();
        float lifetime;
        MeshRenderer surface;
        static readonly Collider[] fanBuffer = new Collider[96];
        MeshFilter mesh;
        BattleSession session;
        InstrumentRound round;
        Shot shot;
        Vector3 velocity, origin;
        float travelled, scale;

        internal static ObjectPool<InstrumentProjectile> CreatePool(Material material)
        {
            InstrumentProjectile Create()
            {
                var go = new GameObject("Instrument projectile", typeof(MeshFilter), typeof(MeshRenderer));
                var surface = go.GetComponent<MeshRenderer>();
                surface.sharedMaterial = material;
                var projectile = go.AddComponent<InstrumentProjectile>();
                projectile.surface = surface;
                projectile.mesh = go.GetComponent<MeshFilter>();
                return projectile;
            }
            return new ObjectPool<InstrumentProjectile>(Create, p => p.gameObject.SetActive(true),
                p => p.gameObject.SetActive(false), p => Destroy(p.gameObject));
        }

        internal void Launch(BattleSession owner, InstrumentRound ammo, Shot fired, Vector3 start, Vector3 direction)
        {
            session = owner;
            round = ammo;
            shot = fired;
            origin = start;
            velocity = direction * (shot.Speed);
            scale = shot.Radius / .085f;
            travelled = 0;
            lifetime = shot.Range/velocity.magnitude;
            flight.Reset();
            struck.Clear();
            mesh.sharedMesh = round.flight;
            transform.SetPositionAndRotation(start, Quaternion.LookRotation(direction));
            var hornRound = ammo as HornRound;
            surface.sharedMaterial = hornRound && hornRound.flightMaterial ? hornRound.flightMaterial : owner.white;
            surface.SetPropertyBlock(null);
            if (round.pattern == InstrumentPattern.Horn)
            {
                if (horn == null) horn = new HornWave();
                horn.Begin(owner, ammo, fired, surface);
                return;
            }
            transform.localScale = Vector3.one * (round.pattern == InstrumentPattern.Bell ? .01f : round.size * scale);
        }

        internal static void Burst(BattleSession game, InstrumentRound round, Shot shot, Vector3 point, Vector3 outward)
        {
            float scale = shot.Radius / .085f;
            game.InstrumentImpacts.Get().Play(game, round, point, outward, scale);
        }

        internal static bool Hit(BattleSession game, BattleEnemy enemy, float amount, Part sourceFrame, Vector3 direction = default)
        {
            if (!enemy.Hit(amount, direction, sourceFrame)) return false;
            bool killed = enemy.Hp <= 0;
            game.Hud.ConfirmHit(killed);
            return killed;
        }

        void Update()
        {
            if (!session) { Destroy(gameObject); return; }
            if (!session.Playing) return;
            float dt = Time.deltaTime;
            if (round.pattern == InstrumentPattern.Bell) { AdvanceFan(dt); return; }
            if (round.pattern == InstrumentPattern.Horn)
            {
                if (horn.Advance(dt)) session.InstrumentShots.Release(this);
                return;
            }
            dt = Mathf.Min(dt,lifetime);
            lifetime -= dt;
            Vector3 step = flight.Step(session,shot,transform.position,transform.forward,velocity.magnitude,dt);
            if (step.sqrMagnitude < 1e-10f && lifetime <= 0) { session.InstrumentShots.Release(this); return; }
            if (step.sqrMagnitude < 1e-10f) return;
            Vector3 dir = step.normalized;
            float distance = Mathf.Min(step.magnitude, shot.Range - travelled);
            float radius = round.size * scale * .45f;
            const int mask = EnemyMask | BattleSession.MapMask;
            if (flight.Sweep(transform.position,radius,dir,distance,mask,shot.Pierce,Contact))
            {
                session.InstrumentShots.Release(this);
                return;
            }
            transform.position += dir * distance;
            transform.rotation = Quaternion.LookRotation(dir);
            travelled += distance;
            if (lifetime <= 0 || travelled >= shot.Range)
                session.InstrumentShots.Release(this);
        }

        void Contact(RaycastHit hit, Vector3 dir)
        {
            hit.collider.TryGetComponent<BattleEnemy>(out var enemy);
            // An overlapping sweep can report a zero contact point.
            if (hit.distance <= 0) hit.point = hit.collider.ClosestPoint(transform.position);
            if (hit.normal.sqrMagnitude < .01f) hit.normal = -dir;
            round.ImpactAt(session, shot, hit, dir);
            session.Contact(shot,enemy,hit.point,hit.normal,dir,shot.Damage);
        }

        void OnDestroy() => horn?.Dispose();

        void AdvanceFan(float dt)
        {
            float previous = travelled;
            travelled = Mathf.Min(previous + velocity.magnitude * dt, shot.Range);
            Vector3 axis = transform.forward;
            if (shot.Trajectory != default)
            {
                var step = flight.Step(session,shot,origin+axis*previous,axis,velocity.magnitude,dt);
                if (step.sqrMagnitude > 0) axis = step.normalized;
                transform.rotation = Quaternion.LookRotation(axis);
            }
            bool blocked = Physics.Raycast(origin + axis * previous, axis, out var wall,
                travelled - previous, BattleSession.MapMask, QueryTriggerInteraction.Ignore);
            if (blocked) travelled = previous + wall.distance;
            transform.localScale = Vector3.one * travelled;
            var candidates = fanBuffer;
            int count = Physics.OverlapSphereNonAlloc(origin, travelled, candidates, EnemyMask, QueryTriggerInteraction.Ignore);
            if (count == candidates.Length)
            {
                candidates = Physics.OverlapSphere(origin, travelled, EnemyMask, QueryTriggerInteraction.Ignore);
                count = candidates.Length;
            }
            for (int i = 0; i < count; i++)
            {
                var collider = candidates[i];
                if (!collider.TryGetComponent<BattleEnemy>(out var enemy) || struck.Contains(enemy)) continue;
                Vector3 point = collider.ClosestPoint(origin);
                Vector3 local = Quaternion.Inverse(transform.rotation) * (point - origin);
                if (local.z < 0 || Mathf.Abs(local.x) > local.z*shot.Spread*shot.Area || local.magnitude + .6f < previous) continue;
                if (Mathf.Abs(local.y) > 1.0f * scale || Physics.Linecast(origin, point, BattleSession.MapMask)) continue;
                struck.Add(enemy);
                enemy.SlowFor(2f*shot.Duration);
                session.Contact(shot,enemy,point,-axis,axis,shot.Damage);
                Burst(session, round, shot, point, -transform.forward);
            }
            if (blocked)
            {
                Burst(session,round,shot,wall.point,wall.normal);
                session.Contact(shot,null,wall.point,wall.normal,axis,shot.Damage);
            }
            if (blocked || travelled >= shot.Range) session.InstrumentShots.Release(this);
        }
    }
}
