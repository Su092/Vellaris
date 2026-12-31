using UnityEngine;
using Route = S.Battle.EnemyFlowField.Route;

namespace S.Battle
{
    public sealed partial class BattleEnemy
    {
        struct Pursuit
        {
            internal int frame;
            internal Vector3 sample, checkedDirection, steer;
            internal float expected, elapsed, stalled, retryAfter, hold, nextProbe;
            internal bool blocked;
        }

        Pursuit pursuit;
        static readonly RaycastHit[] sweepHits = new RaycastHit[16];
        static readonly float[] turns = { 35, -35, 70, -70, 100, -100, 135, -135, 180 };

        void ResetNavigation()
        {
            pursuit = default;
            crowdAgent.ResetPlan();
        }

        // Only the ordinary chase enters here. Boss telegraphs, charges, knockback,
        // strafes and summon aggro keep their own target and motion rules.
        void Pursue(EnemyFlowField.Layer layer, Vector3 p, Vector3 forward, float distance, float dt)
        {
#if UNITY_EDITOR || BATTLE_FRAME_TRACE
            using var trace = new BattleFrameTrace.Span(FrameTask.MoveEnemy);
#endif
            Vector3 goal = session.transform.position;
            float pace = speed * Mathf.Lerp(1f, status.MoveSpeedScale, controlScale);
            if (pursuit.frame != Time.frameCount - 1 || crowdAgent.layer != layer)
            {
                ResetNavigation();
                pursuit.sample = p;
                crowdAgent.layer = layer;
            }
            pursuit.frame = Time.frameCount;
            var step = layer.Guide(p, goal, forward);
            var dir = step.direction;
            bool waiting = step.route == Route.Waiting || step.route == Route.Outside;
            bool near = step.route == Route.Margin || step.route == Route.Approach;
            bool displaced = knockbackVelocity.sqrMagnitude > 0f || status.PullVelocity(p).sqrMagnitude > 0f;
            if (displaced)
            {
                ResetNavigation();
                desiredVelocity = dir * pace;
                return;
            }

            // While a map is being generated, advance only over a verified segment.
            // A disconnected island must not blindly press against the wall.
            if (waiting) dir = forward;
            if (step.route == Route.Disconnected)
            {
                if (layer.Cost(p) >= 0)
                {
                    ResetNavigation();
                    return;
                }
                near = true;
            }

            float look = Mathf.Max(.32f, pace * .25f);
            if (near)
            {
                // Verify the final segment against the real box. When the player
                // stands deep inside a slit, hold the reachable mouth instead of
                // oscillating across the edge of the clearance mask.
                bool canClose = distance < reach + layer.body.radius + 1.5f &&
                    !Physics.Linecast(Aim, AttackAim, BattleSession.MapMask, QueryTriggerInteraction.Ignore) &&
                    CanSweep(p, forward, Mathf.Max(.05f, distance - reach + .03f));
                if (canClose) dir = forward;
                else if (step.route == Route.Approach) return;
            }

            float now = Time.time;
            if (session.recoverStalledEnemies && !waiting && !crowdAgent.yielding && pace > .01f)
                ObserveTravel(layer, p, pace, dt);
            else
            {
                pursuit.sample = p;
                pursuit.expected = pursuit.elapsed = pursuit.stalled = 0f;
            }

            bool check = now >= pursuit.nextProbe || Vector3.Dot(dir, pursuit.checkedDirection) < .93f;
            if (check)
            {
                // Probe immediately on entry, then spread the next sweeps of a pack
                // over six physics intervals instead of repeating them in sync.
                pursuit.nextProbe = now + (pursuit.nextProbe == 0f ? .02f * (1 + crowdAgent.order % 6) : .12f);
                pursuit.checkedDirection = dir;
                pursuit.blocked = dir.sqrMagnitude < .01f || !SweepClear(motor, box, session.ground, p, dir, look, layer);
            }
            if (waiting && pursuit.blocked) return;

            if (session.recoverStalledEnemies && pursuit.stalled >= 1.6f && now >= pursuit.retryAfter &&
                layer.TryRecover(p, dir, out var recovery))
            {
                pursuit.retryAfter = now + 1f;
                if (recovery != Vector3.zero && CanSweep(p, recovery, look))
                {
                    pursuit.steer = recovery;
                    pursuit.hold = now + .6f;
                }
            }
            if (now < pursuit.hold)
            {
                if (CanSweep(p, pursuit.steer, look)) dir = pursuit.steer;
                else pursuit.hold = 0;
            }
            if (now >= pursuit.hold && (pursuit.blocked || pursuit.stalled >= .8f))
            {
                if (!session.recoverStalledEnemies) return;
                var turn = EscapeDirection(layer, p, dir == Vector3.zero ? forward : dir, look);
                if (turn == Vector3.zero) return;
                pursuit.steer = dir = turn;
                pursuit.hold = now + .48f;
            }

            desiredVelocity = dir * pace;
            if (!session.steerEnemyCrowds || waiting || near || now < pursuit.hold) return;
            crowdAgent.intent = desiredVelocity;
            crowdAgent.detour = step.route == Route.Detour;
            crowdAgent.slotRadius = spec.role == EnemyRole.Melee && !crowdAgent.detour && distance < reach + 3f
                ? reach - .08f : 0;
            if (Vector3.Dot(crowdAgent.basedOn, dir) > .9f)
                desiredVelocity = crowdAgent.suggested * pace;
        }

        void ObserveTravel(EnemyFlowField.Layer layer, Vector3 p, float pace, float dt)
        {
            pursuit.elapsed += dt;
            pursuit.expected += dt * pace;
            if (pursuit.elapsed < .8f) return;
            // Re-read BOTH endpoints on this same field. Backing out of a U is
            // progress even though distance to the player temporarily increases.
            int before = layer.Cost(pursuit.sample), after = layer.Cost(p);
            bool better = after >= 0 && after < int.MaxValue && (before < 0 || after < before);
            var delta = p - pursuit.sample;
            delta.y = 0;
            bool stopped = delta.sqrMagnitude < .04f * pursuit.expected * pursuit.expected;
            if (better || !stopped && Vector3.Dot(delta, pursuit.checkedDirection) > .2f * pursuit.expected)
                pursuit.stalled = 0;
            else pursuit.stalled += pursuit.elapsed;
            pursuit.sample = p;
            pursuit.elapsed = pursuit.expected = 0f;
        }

        Vector3 EscapeDirection(EnemyFlowField.Layer layer, Vector3 p, Vector3 dir, float look)
        {
            Vector3 best = Vector3.zero;
            float score = float.NegativeInfinity;
            int start = layer.Cost(p);
            foreach (float angle in turns)
            {
                Vector3 test = Quaternion.Euler(0, angle, 0) * dir;
                Vector3 next = p + test * Mathf.Max(.75f, look);
                if (!CanSweep(p, test, look + .1f)) continue;
                int cost = layer.Cost(next);
                if (cost == int.MaxValue) continue;
                float value = Vector3.Dot(dir, test) + .3f * Vector3.Dot(pursuit.steer, test);
                if (cost < 0) value -= 2;
                else if (start >= 0 && start != int.MaxValue) value += (start - cost) * .04f;
                if (value <= score) continue;
                score = value;
                best = test;
            }
            return best;
        }

        bool CanSweep(Vector3 p, Vector3 dir, float distance) =>
            SweepClear(motor, box, session.ground, p, dir, distance);

        internal static bool SweepClear(Rigidbody motor, BoxCollider box, MeshCollider terrain,
            Vector3 p, Vector3 dir, float distance, EnemyFlowField.Layer layer = null)
        {
            Quaternion q = motor.rotation;
            int count = Physics.BoxCastNonAlloc(p + q * box.center, box.size * .49f, dir, sweepHits,
                q, distance, BattleSession.MapMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var hit = sweepHits[i];
                if (hit.collider == terrain || hit.collider is CharacterController) continue;
                if (Vector3.Dot(hit.normal, dir) >= -.001f) continue;
                layer?.Encounter(hit.collider);
                return false;
            }
            return count < sweepHits.Length;
        }
    }
}
