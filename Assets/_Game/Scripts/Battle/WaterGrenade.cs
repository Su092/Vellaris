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
        readonly System.Collections.Generic.List<Collider> ignored = new System.Collections.Generic.List<Collider>();
        Rigidbody body;
        SphereCollider shell;
        MeshFilter visual;
        float blastRadius, damage, expiresAt;
        bool armed;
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
            blastRadius = round.impactSize*scale;
            damage = shot.Damage;
            shell.radius = radius;
            shell.sharedMaterial = round.contactMaterial;
            visual.sharedMesh = round.flight;
            visual.transform.localScale = Vector3.one * radius;
            // Keep the sphere on the player's side of close cover, then let the solver resolve the contact.
            Vector3 toMuzzle = start - owner.PlayerAimPosition;
            if (muzzle && Physics.SphereCast(owner.PlayerAimPosition, radius, toMuzzle.normalized, out var cover,
                toMuzzle.magnitude, BattleSession.MapMask, QueryTriggerInteraction.Ignore))
                start = cover.point + cover.normal * (radius + .002f);
            body.position = start;
            body.rotation = Quaternion.LookRotation(direction);
            body.angularVelocity = Vector3.zero;
            body.linearVelocity = direction * (shot.Speed) + Vector3.up * 3f;
            body.WakeUp();
            reboundTime = compression = 0f;
            visual.transform.localRotation = Quaternion.identity;
            armed = true;
            // Reclaim out-of-bounds shots and grenades that come to rest on a prop.
            expiresAt = Time.time + shot.Life;
        }

        void FixedUpdate()
        {
            if (!armed) return;
            if (fired.Trajectory != default)
                body.linearVelocity = flight.Step(session,fired,body.position,body.linearVelocity.normalized,
                    fired.Speed,Time.fixedDeltaTime)/Time.fixedDeltaTime;
            else body.AddForce(Physics.gravity * (round.gravityMultiplier - 1f), ForceMode.Acceleration);
        }

        void OnCollisionEnter(Collision collision)
        {
            if (!armed || !session || collision.contactCount == 0) return;
            var contact = collision.GetContact(0);
            collision.collider.TryGetComponent<BattleEnemy>(out var actor);
            Vector3 dir = collision.relativeVelocity.normalized;
            if (Vector3.Dot(dir,contact.normal)>0) dir = -dir;
            // Bouncing contacts carry relay effects. The native grenade deals its damage on detonation.
            if (actor)
            {
                session.Contact(fired,actor,contact.point,contact.normal,dir,damage,false);
                if (ignored.Count < fired.Pierce)
                {
                    ignored.Add(collision.collider);
                    Physics.IgnoreCollision(shell,collision.collider,true);
                    body.linearVelocity = dir*collision.relativeVelocity.magnitude;
                    return;
                }
            }
            else session.Contact(fired,null,contact.point,contact.normal,dir,damage);
            if (collision.collider != session.ground)
            {
                reboundNormal = contact.normal;
                Vector3 incoming = collision.relativeVelocity;
                if (Vector3.Dot(incoming, reboundNormal) > 0f)
                    incoming = -incoming;
                bool soft = collision.collider.gameObject.layer == BattleSession.EnemyLayer;
                float retention = soft ? round.softSpeedRetention : round.hardSpeedRetention;
                Vector3 surfaceVelocity = collision.rigidbody ? collision.rigidbody.GetPointVelocity(contact.point) : Vector3.zero;
                body.linearVelocity = surfaceVelocity + Vector3.Reflect(incoming, reboundNormal) * retention;
                compression = Mathf.Clamp01(Mathf.Abs(Vector3.Dot(incoming, reboundNormal)) / 15f);
                reboundTime = .15f;
                return;
            }
            armed = false;
            // A continuous contact can be reported slightly inside the terrain on a fast descent.
            Vector3 point = contact.point, normal = contact.normal;
            float probe = shell.radius + Mathf.Abs(contact.separation) + .1f;
            if (session.ground.Raycast(new Ray(point + normal * probe, -normal), out var surface, probe * 2f))
            {
                point = surface.point;
                normal = surface.normal;
            }
            session.GrenadeSplashes.Get().Play(session, round, point, normal, blastRadius);
            foreach (var target in Physics.OverlapSphere(point, blastRadius, 1 << BattleSession.EnemyLayer, QueryTriggerInteraction.Ignore))
                if (target.TryGetComponent<BattleEnemy>(out var enemy))
                    session.Contact(fired,enemy,enemy.Aim,normal,dir,damage, impactDirection: enemy.Aim-point);
            session.Grenades.Release(this);
        }

        void OnDisable()
        {
            foreach (var c in ignored) if (c) Physics.IgnoreCollision(shell,c,false);
            ignored.Clear();
        }

        void Update()
        {
            if (!session) { Destroy(gameObject); return; }
            if (reboundTime > 0f)
            {
                reboundTime = Mathf.Max(0f, reboundTime - Time.deltaTime);
                float squash = 1f - .32f * compression * Mathf.SmoothStep(0f, 1f, reboundTime / .15f);
                float widen = 1f / Mathf.Sqrt(squash);
                visual.transform.rotation = Quaternion.Slerp(body.rotation, Quaternion.FromToRotation(Vector3.forward, reboundNormal), reboundTime / .15f);
                visual.transform.localScale = shell.radius * new Vector3(widen, widen, squash);
            }
            if (armed && Time.time >= expiresAt)
            {
                armed = false;
                session.Grenades.Release(this);
            }
        }
    }
}
