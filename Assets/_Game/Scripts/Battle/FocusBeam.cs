using System;
using S.Core;
using UnityEngine;

namespace S.Battle
{
    public sealed class FocusBeam : MonoBehaviour
    {
        const int HitMask = BattleSession.MapMask | (1 << BattleSession.EnemyLayer);
        Collider[] nearby = new Collider[32];
        MeshFilter mesh;
        MeshRenderer surface;
        BattleEnemy locked;
        Vector3 homingDirection;
        float lockStarted, driftRadius;

        internal void StopBeam()
        {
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
            int count;
            while ((count = Physics.OverlapSphereNonAlloc(origin, range, nearby, 1 << BattleSession.EnemyLayer,
                       QueryTriggerInteraction.Ignore)) == nearby.Length)
                Array.Resize(ref nearby, nearby.Length * 2);

            BattleEnemy best = null;
            float bestScore = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                if (!nearby[i].TryGetComponent<BattleEnemy>(out var enemy)
                    || !InWindow(session, enemy, origin, range, halfWindow, out float score)
                    || score >= bestScore || !Visible(session, origin, enemy, enemy.Aim)) continue;
                best = enemy;
                bestScore = score;
            }
            return best;
        }

        Vector3 TrackingPoint(BattleSession session, Vector3 origin, float range)
        {
            float t = Time.time - lockStarted;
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
            var target = shot.Trajectory == Part.Homing ? session.Track(locked,length) :
                assist && settings && shot.Trajectory == default ? FindLock(session, origin, length, settings.lockWindow * .5f) : null;
            if (target && target != locked)
            {
                lockStarted = Time.time;
                Vector3 extents = target.GetComponent<BoxCollider>().bounds.extents;
                driftRadius = Mathf.Min(.18f, .35f * Mathf.Min(extents.x, Mathf.Min(extents.y, extents.z)));
            }
            locked = target;
            if (shot.Trajectory == Part.Guidance) dir = session.Aim(origin,length);
            if (shot.Trajectory == Part.Orbit) dir = Quaternion.AngleAxis(Time.time*shot.OrbitSpeed/PartFlight.OrbitRadius*Mathf.Rad2Deg,Vector3.up)*session.transform.forward;
            if (shot.Trajectory == Part.Homing)
            {
                Vector3 desired = locked ? TrackingPoint(session, origin, length) - origin : dir;
                Vector3 previous = homingDirection == Vector3.zero ? dir : homingDirection;
                dir = PartFlight.TurnTowards(previous, desired, Time.deltaTime);
                homingDirection = dir;
            }
            else
            {
                homingDirection = Vector3.zero;
                if (locked) dir = (TrackingPoint(session, origin, length) - origin).normalized;
            }
            bool burst = false;
            bool contact = Physics.Raycast(origin, dir, out var hit, length, HitMask, QueryTriggerInteraction.Ignore);
            if (contact && shot.Pierce > 0)
            {
                var contacts = Physics.RaycastAll(origin,dir,length,HitMask,QueryTriggerInteraction.Ignore);
                Array.Sort(contacts,(a,b) => a.distance.CompareTo(b.distance));
                int left = shot.Pierce;
                for (int i = 0; i < contacts.Length; i++)
                {
                    hit = contacts[i];
                    if (!hit.collider.TryGetComponent<BattleEnemy>(out var through) || left-- == 0 || i == contacts.Length-1) break;
                    if (pulse)
                    {
                        bool extra = through.CountFocusHit();
                        session.Contact(shot,through,hit.point,hit.normal,dir,shot.Damage*(extra ? 1+shot.FocusBurstRatio : 1));
                        if (extra) session.InstrumentImpacts.Get().Play(session,round,hit.point,hit.normal,1.4f,through);
                    }
                }
            }
            BattleEnemy actor = null;
            if (contact)
            {
                length = hit.distance;
                hit.collider.TryGetComponent(out actor);
            }
            if (pulse && contact)
            {
                burst = actor && actor.Hp > 0 && actor.CountFocusHit();
                session.Contact(shot,actor,hit.point,hit.normal,dir,shot.Damage*(burst ? 1+shot.FocusBurstRatio : 1));
                session.InstrumentImpacts.Get().Play(session, round, hit.point, hit.normal, burst ? 1.4f : 1f, actor);
            }
            float width = round.size * shot.Radius / .085f * (burst ? .72f : 1f);
            transform.SetPositionAndRotation(origin, Quaternion.LookRotation(dir));
            transform.localScale = new Vector3(width, width, length);
        }
    }
}
