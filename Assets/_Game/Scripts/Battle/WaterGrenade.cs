using System.Collections.Generic;
using S.Core;
using UnityEngine;
using UnityEngine.Pool;

namespace S.Battle
{
    public sealed class WaterGrenade : MonoBehaviour
    {
        const int ContactMask = BattleSession.MapMask | (1 << BattleSession.EnemyLayer);
        BattleSession session;
        WaterGrenadeRound round;
        Shot fired;
        readonly PartFlight flight = new PartFlight();
        readonly List<Collider> ignored = new List<Collider>();
        Rigidbody body;
        SphereCollider shell;
        MeshFilter visual;
        float blastRadius, gravity, expiresAt;
        Vector3 previous;
        ProjectileWake wake;
        bool armed;
        const float ReboundDuration = .18f;
        float reboundTime, compression;
        Vector3 reboundNormal;

        internal static ObjectPool<WaterGrenade> CreatePool(Material pigment)
        {
            WaterGrenade Create()
            {
                var go = new GameObject("Water grenade");
                go.layer = LayerMask.NameToLayer("Ignore Raycast");
                var grenade = go.AddComponent<WaterGrenade>();
                grenade.shell = go.AddComponent<SphereCollider>();
                grenade.shell.excludeLayers = ~ContactMask;
                grenade.body = go.AddComponent<Rigidbody>();
                grenade.body.mass = .35f;
                grenade.body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                grenade.body.interpolation = RigidbodyInterpolation.Interpolate;
                var art = new GameObject("Water bead", typeof(MeshFilter), typeof(MeshRenderer));
                art.transform.SetParent(go.transform, false);
                art.GetComponent<MeshRenderer>().sharedMaterial = pigment;
                grenade.visual = art.GetComponent<MeshFilter>();
                return grenade;
            }
            return new ObjectPool<WaterGrenade>(Create, g => g.gameObject.SetActive(true),
                g => g.gameObject.SetActive(false), g => Destroy(g.gameObject));
        }

        internal void Launch(BattleSession owner, WaterGrenadeRound ammo, Shot shot, Vector3 start, Vector3 direction, bool muzzle = true)
        {
            session = owner;
            fired = shot;
            flight.Reset();
            round = ammo;
            float scale = shot.Radius / .085f;
            float radius = round.size * scale;
            owner.Catalog.TryGetSpecialAmmo(shot.Kind, shot.Level, out var sp);
            blastRadius = sp.EffectRadius * shot.Area;
            gravity = sp.SecondaryRatio;
            shell.radius = radius;
            shell.sharedMaterial = round.contactMaterial;
            visual.sharedMesh = round.flight;
            visual.transform.localScale = Vector3.one * (radius * (1f + .06f * shot.VisualVariant));
            // A larger shell can overlap the ground at a low muzzle. Lift it before
            // testing cover so the sweep still stops it at intervening walls.
            // PhysX generates contacts at the sum of both contact offsets, even
            // before an overlap. Leave extra clearance for adjacent terrain triangles.
            float clearance = radius + shell.contactOffset + Physics.defaultContactOffset + .04f;
            if (muzzle && Physics.Raycast(start, Vector3.down, out var floor, clearance / .55f,
                BattleSession.MapMask, QueryTriggerInteraction.Ignore) && floor.normal.y > .55f)
            {
                float lift = clearance / floor.normal.y - floor.distance;
                if (lift > 0f) start += Vector3.up * lift;
            }
            Vector3 toMuzzle = start - owner.PlayerAimPosition;
            if (muzzle && Physics.SphereCast(owner.PlayerAimPosition, radius, toMuzzle.normalized, out var cover,
                toMuzzle.magnitude, BattleSession.MapMask, QueryTriggerInteraction.Ignore))
                start = cover.point + cover.normal * (radius + .002f);
            body.position = previous = start;
            body.rotation = Quaternion.LookRotation(direction);
            body.angularVelocity = Vector3.zero;
            body.linearVelocity = direction * shot.Speed + Vector3.up * sp.PrimaryRatio;
            body.WakeUp();
            reboundTime = compression = 0f;
            visual.transform.localRotation = Quaternion.identity;
            wake ??= new ProjectileWake(transform, owner.AmmoArt.EnergyStroke);
            wake.Begin(start, shot, false, radius);
            armed = true;
            expiresAt = Time.time + shot.Life;
        }

        void FixedUpdate()
        {
            if (!armed || !session.Playing) return;
            session.AmmoArt.Gusts?.Sweep(this, previous, body.position, shell.radius+.64f, 1.14f, Time.fixedDeltaTime);
            session.Combat.LeaveTrail(fired, previous, body.position);
            previous = body.position;
            if (fired.Trajectory != default)
                body.linearVelocity = flight.Step(session, fired, body.position, body.linearVelocity.normalized,
                    fired.Speed, Time.fixedDeltaTime) / Time.fixedDeltaTime;
            else body.AddForce(Physics.gravity * (gravity - 1f), ForceMode.Acceleration);
        }

        void OnCollisionEnter(Collision collision)
        {
            if (!armed || !session || collision.contactCount == 0) return;
            var contact = collision.GetContact(0);
            collision.collider.TryGetComponent<BattleEnemy>(out var actor);
            Vector3 dir = collision.relativeVelocity.normalized;
            if (Vector3.Dot(dir, contact.normal) > 0f) dir = -dir;
            if (actor && ignored.Count < fired.Pierce)
            {
                session.Contact(fired, actor, contact.point, contact.normal, dir, fired.Damage);
                fired.AfterPierce();
                ignored.Add(collision.collider);
                Physics.IgnoreCollision(shell, collision.collider, true);
                body.linearVelocity = dir * collision.relativeVelocity.magnitude;
                return;
            }
            if (!actor && collision.collider != session.ground && contact.normal.y < .55f)
            {
                reboundNormal = contact.normal;
                Vector3 incoming = collision.relativeVelocity;
                if (Vector3.Dot(incoming, reboundNormal) > 0f) incoming = -incoming;
                float retention = round.hardSpeedRetention;
                Vector3 surfaceVelocity = collision.rigidbody ? collision.rigidbody.GetPointVelocity(contact.point) : Vector3.zero;
                body.linearVelocity = surfaceVelocity + Vector3.Reflect(incoming, reboundNormal) * retention;
                compression = Mathf.Clamp01(Mathf.Abs(Vector3.Dot(incoming, reboundNormal)) / 15f);
                reboundTime = ReboundDuration;
                if (round.wallSpray)
                {
                    var state = Random.state;
                    session.ImpactSplashes.Get().Burst(session, contact.point, reboundNormal,
                        Vector3.ProjectOnPlane(incoming.normalized, reboundNormal), .25f,
                        shell.radius * (.68f + .42f * compression), session.white, round.wallSpray, null, .65f);
                    Random.state = state;
                }
                return;
            }

            Vector3 point = contact.point, normal = contact.normal;
            float probe = shell.radius + Mathf.Abs(contact.separation) + .1f;
            if (!actor && session.ground.Raycast(new Ray(point + normal * probe, -normal), out var surface, probe * 2f))
            {
                point = surface.point;
                normal = surface.normal;
            }
            Detonate(point, normal, dir);
        }

        void Detonate(Vector3 point, Vector3 normal, Vector3 dir)
        {
            armed = false;
            session.Combat.LeaveTrail(fired, previous, point);
            if (session.Snow) session.Snow.Impact(point, blastRadius, true);
            session.GrenadeSplashes.Get().Play(session, round, point, normal, blastRadius);
            session.Combat.AreaImpact(fired, point, normal, dir, blastRadius, fired.Damage);
            session.Grenades.Release(this);
        }

        void OnDisable()
        {
            wake?.End();
            for (int i = 0; i < ignored.Count; i++)
                if (ignored[i]) Physics.IgnoreCollision(shell, ignored[i], false);
            ignored.Clear();
        }

        void Update()
        {
            if (!session) { Destroy(gameObject); return; }
            if (reboundTime > 0f)
            {
                reboundTime = Mathf.Max(0f, reboundTime - Time.deltaTime);
                float t = 1f - reboundTime / ReboundDuration;
                float press = 1f - Mathf.SmoothStep(0f, 1f, t / (.48f + .065f * fired.VisualVariant));
                float spring = Mathf.SmoothStep(0f, 1f, (t - .35f) / .27f) * (1f - Mathf.SmoothStep(0f, 1f, (t - .62f) / .38f));
                float squash = 1f + compression * (1f + .21f * fired.VisualVariant) * (.12f * spring - .48f * press);
                float widen = 1f / Mathf.Sqrt(squash);
                visual.transform.rotation = Quaternion.Slerp(body.rotation, Quaternion.FromToRotation(Vector3.forward, reboundNormal), 1f - Mathf.SmoothStep(0f, 1f, (t - .6f) / .4f));
                visual.transform.localScale = shell.radius * (1f + .06f * fired.VisualVariant) * new Vector3(widen, widen, squash);
            }
            if (armed && session.Playing && Time.time < expiresAt)
                wake?.Follow(transform.position, Time.deltaTime, 1f - .54f * reboundTime / ReboundDuration);
            if (armed && session.Playing && Time.time >= expiresAt)
                Detonate(body.position, Vector3.up, body.linearVelocity.normalized);
        }
    }
}
