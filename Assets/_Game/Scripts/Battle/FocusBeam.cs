using System.Collections.Generic;
using S.Core;
using S.Core.Balance;
using S.Infrastructure.PhysicsQuery;
using UnityEngine;

namespace S.Battle
{
    public sealed class FocusBeam : MonoBehaviour
    {
        internal const float TrackingDegreesPerSecond = 300f;
        const int HitMask = BattleSession.MapMask | (1 << BattleSession.EnemyLayer);
        MeshFilter mesh;
        MeshRenderer surface;
        BattleEnemy locked;
        Vector3 homingDirection;
        float lockStarted, driftRadius;

        // Keep one reusable mesh per hop. Each pierced enemy starts its own chain.
        sealed class Link
        {
            internal BattleEnemy Source, Target;
            internal bool First;
            internal MeshRenderer Surface;
        }
        readonly List<Link> links = new();
        int linkCount;

        internal void AddBounce(BattleEnemy source, BattleEnemy target, bool first)
        {
            if (linkCount == links.Count)
            {
                var go = new GameObject("Focus bounce", typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(transform.parent, false);
                go.GetComponent<MeshFilter>().sharedMesh = mesh.sharedMesh;
                var renderer = go.GetComponent<MeshRenderer>();
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                links.Add(new Link { Surface = renderer });
            }
            var link = links[linkCount++];
            link.Source = source;
            link.Target = target;
            link.First = first;
        }

        void ShowBounces(BattleEnemy source, Vector3 point, float width, bool pulse)
        {
            bool broken = false;
            for (int i = 0; i < linkCount; i++)
            {
                var link = links[i];
                if (link.Source != source) continue;
                if (link.First) broken = false;
                if (broken) continue;
                if (!link.Target || !pulse && (link.Target.IsDead || !link.Target.isActiveAndEnabled ||
                    Physics.Linecast(point, link.Target.Aim, BattleSession.MapMask, QueryTriggerInteraction.Ignore)))
                {
                    broken = true;
                    continue;
                }
                Vector3 delta = link.Target.Aim - point;
                if (delta.sqrMagnitude > .000001f)
                {
                    var segment = link.Surface;
                    segment.sharedMaterial = surface.sharedMaterial;
                    segment.transform.SetPositionAndRotation(point, Quaternion.LookRotation(delta));
                    segment.transform.localScale = new Vector3(width, width, delta.magnitude);
                    segment.enabled = true;
                }
                point = link.Target.Aim;
            }
        }

        void OnDestroy()
        {
            foreach (var link in links)
                if (link.Surface) Destroy(link.Surface.gameObject);
        }

        internal void StopBeam()
        {
            foreach (var link in links) link.Surface.enabled = false;
            linkCount = 0;
            locked = null;
            homingDirection = Vector3.zero;
            gameObject.SetActive(false);
        }

        bool InWindow(BattleSession session, BattleEnemy enemy, Vector3 origin, float range,
            Vector2 halfWindow, out float score)
        {
            score = float.PositiveInfinity;
            if (!enemy || !enemy.gameObject.activeInHierarchy || enemy.Hp <= 0f) return false;
            var camera = session.eyes;
            Vector3 offset = enemy.Aim - origin;
            if (offset.sqrMagnitude > range * range || Vector3.Dot(offset, camera.transform.forward) <= 0f) return false;
            Vector3 screen = camera.WorldToViewportPoint(enemy.Aim);
            float x = screen.x - .5f, y = screen.y - .5f;
            if (screen.z < camera.nearClipPlane || Mathf.Abs(x) > halfWindow.x || Mathf.Abs(y) > halfWindow.y) return false;
            score = x * x * camera.aspect * camera.aspect + y * y;
            return true;
        }

        static bool Visible(BattleSession session, Vector3 origin, BattleEnemy enemy, Vector3 aim)
        {
            if (Physics.Linecast(session.eyes.transform.position, aim, out var sight, HitMask, QueryTriggerInteraction.Ignore)
                && sight.collider.gameObject != enemy.gameObject) return false;
            return Physics.Linecast(origin, aim, out var hit, HitMask, QueryTriggerInteraction.Ignore)
                && hit.collider.gameObject == enemy.gameObject;
        }

        BattleEnemy FindLock(BattleSession session, Vector3 origin, float range, Vector2 halfWindow)
        {
            if (InWindow(session, locked, origin, range, halfWindow, out _) && Visible(session, origin, locked, locked.Aim))
                return locked;

            BattleEnemy best = null;
            float bestScore = float.PositiveInfinity;
            using (var scope = PhysicsQueryService.OverlapSphere(origin, range, 1 << BattleSession.EnemyLayer))
            {
                for (int i = 0; i < scope.Count; i++)
                {
                    if (!scope.Buffer[i].TryGetComponent<BattleEnemy>(out var enemy)
                        || !InWindow(session, enemy, origin, range, halfWindow, out float score)
                        || score >= bestScore || !Visible(session, origin, enemy, enemy.Aim)) continue;
                    best = enemy;
                    bestScore = score;
                }
            }
            return best;
        }

        Vector3 TrackingPoint(BattleSession session, Vector3 origin, float range)
        {
            // Quicker, tighter motion around the lock point even without the homing part.
            float t = (Time.time - lockStarted) * 1.6f;
            float x = .68f * Mathf.Sin(4.1f * t) + .32f * Mathf.Sin(7.3f * t);
            float y = .61f * Mathf.Sin(3.2f * t) - .39f * Mathf.Sin(6.1f * t);
            Vector2 offset = Vector2.ClampMagnitude(new Vector2(x, y), 1f) * driftRadius;
            Transform view = session.eyes.transform;
            Vector3 center = locked.Aim;
            Vector3 point = center + view.right * offset.x + view.up * offset.y;
            if ((point - origin).sqrMagnitude <= range * range && Visible(session, origin, locked, point))
                return point;
            return center;
        }

        internal void Trace(BattleSession session, InstrumentRound round, Shot shot, Vector3 origin, Vector3 dir,
            bool pulse, bool assist)
        {
            if (!mesh)
            {
                mesh = gameObject.AddComponent<MeshFilter>();
                surface = gameObject.AddComponent<MeshRenderer>();
                surface.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            var settings = round as FocusRound;
            gameObject.SetActive(true);
            mesh.sharedMesh = round.flight;
            surface.sharedMaterial = settings && settings.beamMaterial ? settings.beamMaterial : session.white;
            float length = shot.Range;
            var target = shot.Trajectory == Part.Homing ? session.Track(locked, length) :
                assist && settings && shot.Trajectory == default ? FindLock(session, origin, length, settings.lockWindow * .5f) : null;
            if (target && target != locked)
            {
                lockStarted = Time.time;
                Vector3 extents = target.GetComponent<BoxCollider>().bounds.extents;
                driftRadius = Mathf.Min(.12f, .25f * Mathf.Min(extents.x, Mathf.Min(extents.y, extents.z)));
            }
            locked = target;
            if (shot.Trajectory == Part.Orbit)
                dir = Quaternion.AngleAxis(Time.time * shot.OrbitSpeed / PartFlight.OrbitRadius * Mathf.Rad2Deg, Vector3.up) * session.transform.forward;
            if (shot.Trajectory == Part.Homing)
            {
                Vector3 desired = locked ? TrackingPoint(session, origin, length) - origin : dir;
                Vector3 previous = homingDirection == Vector3.zero ? dir : homingDirection;
                dir = PartFlight.TurnTowards(previous, desired, Time.deltaTime, TrackingDegreesPerSecond);
                homingDirection = dir;
            }
            else
            {
                homingDirection = Vector3.zero;
                if (locked) dir = (TrackingPoint(session, origin, length) - origin).normalized;
            }

            float baseSize = GameDataCatalog.Current.GetAmmo(Part.FocusCore, shot.Level).BaseRadius;
            float width = round.size * shot.Radius / baseSize * (1f + .16f * shot.VisualVariant);
            foreach (var link in links) link.Surface.enabled = false;
            if (pulse) linkCount = 0;
            using (var scope = PhysicsQueryService.SphereCastSorted(origin, shot.Radius, dir, length, HitMask))
            {
                int left = shot.Pierce;
                for (int i = 0; i < scope.Count; i++)
                {
                    var hit = scope.Buffer[i];
                    hit.collider.TryGetComponent<BattleEnemy>(out var actor);
                    if (actor && (actor.IsDead || ReferenceEquals(actor, shot.SplitHost))) continue;
                    if (pulse)
                    {
                        session.Contact(shot, actor, hit.point, hit.normal, dir, shot.Damage, beam: this);
                        session.InstrumentImpacts.Get().Play(session, round, hit.point, hit.normal, 1f + .16f * shot.VisualVariant, actor);
                    }
                    if (actor && linkCount > 0) ShowBounces(actor, origin + dir * hit.distance, width, pulse);
                    if (!actor || left-- <= 0)
                    {
                        length = hit.distance;
                        break;
                    }
                    shot.AfterPierce();
                }
            }
            if (pulse)
            {
                var end = origin + dir * length;
                session.AmmoArt.Gusts?.Sweep(null, origin, end, .50f+shot.Radius, .71f, 0f);
                session.Combat.LeaveTrail(shot, origin, end);
                session.Combat.ReturnOnce(shot, end, -dir);
            }
            transform.SetPositionAndRotation(origin, Quaternion.LookRotation(dir));
            transform.localScale = new Vector3(width, width, length);
        }
    }
}
