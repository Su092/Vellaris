using System.Collections.Generic;
using UnityEngine;

namespace S.Battle
{
    // Plan the next set of planar box positions together, then let PhysX resolve
    // their movement against the player and scenery in its usual simulation step.
    [DefaultExecutionOrder(50)]
    internal sealed class BattleCrowd : MonoBehaviour
    {
        internal sealed class Agent
        {
            public Rigidbody body;
            public bool braced;
            internal Vector3 intent, suggested, basedOn;
            internal EnemyFlowField.Layer layer;
            internal bool yielding, detour;
            internal float slotRadius;
            internal bool Close => slotRadius > 0;
            internal Vector2 velocity;
            internal float side, holdUntil;
            internal int order;
            internal void ResetPlan()
            {
                intent = suggested = basedOn = Vector3.zero;
                layer = null;
                yielding = detour = false;
                slotRadius = 0;
                side = holdUntil = 0;
            }
            public BoxCollider box;
            public Vector2 right, forward, centre, half, origin;
            public float y, halfHeight, width, depth;
            public float Left => centre.x - width;
        }

        readonly List<Agent> agents = new List<Agent>();
        BattleSession session;

        int sequence;
        float nextPlan;
        internal void Add(Agent a)
        {
            a.order = ++sequence;
            agents.Add(a);
        }
        internal void Remove(Agent a) => agents.Remove(a);
        static Vector2 Planar(Vector3 v) => new Vector2(v.x, v.z);

        void Awake() => session = GetComponent<BattleSession>();

        void FixedUpdate()
        {
            int count = agents.Count;
            if (count < 2)
            {
                if (count == 1)
                {
                    agents[0].basedOn = Vector3.zero;
                    agents[0].yielding = false;
                }
                return;
            }
            bool plan = session.steerEnemyCrowds && Time.fixedTime >= nextPlan;
            if (plan) nextPlan = Time.fixedTime + .099f;
            float dt = Time.fixedDeltaTime;
            for (int i = 0; i < count; i++)
            {
                var a = agents[i];
                var rotation = a.body.rotation;
                Vector3 centre = a.body.position + rotation * a.box.center;
                a.y = centre.y;
                a.halfHeight = a.box.size.y * .5f;
                a.half = Planar(a.box.size) * .5f;
                a.right = Planar(rotation * Vector3.right);
                a.forward = Planar(rotation * Vector3.forward);
                a.width = Mathf.Abs(a.right.x) * a.half.x + Mathf.Abs(a.forward.x) * a.half.y;
                a.depth = Mathf.Abs(a.right.y) * a.half.x + Mathf.Abs(a.forward.y) * a.half.y;
                a.origin = Planar(centre);
                a.centre = a.origin;
                if (plan) a.velocity = Planar(a.body.linearVelocity);
            }

            const float gap = .035f;
            for (int pass = 0; pass < 6; ++pass)
            {
                bool changed = false;
                InsertionSortByLeft(agents);
                if (plan && pass == 0)
                    for (int i = 0; i < count; i++) Plan(i);
                for (int i = 0; i < count; ++i)
                {
                    var a = agents[i];
                    for (int j = i + 1; j < count; ++j)
                    {
                        var b = agents[j];
                        if (b.Left > a.centre.x + a.width + gap) break;
                        if (Mathf.Abs(a.y - b.y) >= a.halfHeight + b.halfHeight) continue;
                        Vector2 delta = b.centre - a.centre;
                        if (Mathf.Abs(delta.y) >= a.depth + b.depth + gap) continue;
                        if (Mathf.Abs(delta.x) >= a.width + b.width + gap) continue;

                        float minDepth = float.PositiveInfinity;
                        Vector2 normal = default;
                        if (!TestAxis(a, b, delta, a.right, gap, ref minDepth, ref normal) ||
                            !TestAxis(a, b, delta, a.forward, gap, ref minDepth, ref normal) ||
                            !TestAxis(a, b, delta, b.right, gap, ref minDepth, ref normal) ||
                            !TestAxis(a, b, delta, b.forward, gap, ref minDepth, ref normal))
                            continue;
                        if (minDepth < .001f) continue;

                        if (a.braced && b.braced) continue;
                        Vector2 push = normal * ((a.braced || b.braced ? 1f : .5f) * minDepth);
                        if (!a.braced) a.centre -= push;
                        if (!b.braced) b.centre += push;
                        changed = true;
                    }
                }
                if (!changed) break;
            }

            for (int i = 0; i < count; i++)
            {
                var a = agents[i];
                Vector2 correction = Vector2.ClampMagnitude(a.centre - a.origin, 7f * dt);
                if (correction.sqrMagnitude < .000001f) continue;
                Vector3 pos = a.body.position;
                var target = session.ClampToMap(Planar(pos) + correction, Mathf.Min(a.half.x, a.half.y));
                var next = new Vector3(target.x, pos.y, target.y);
                if (a.layer == null || !a.layer.Clear(pos, next))
                {
                    // The solver may separate a packed row into the clearance margin,
                    // but a position correction must never push an actor through a wall.
                    Vector3 delta = next - pos;
                    float distance = delta.magnitude;
                    if (distance < .0001f || distance > 7f * dt + .01f ||
                        !BattleEnemy.SweepClear(a.body, a.box, session.ground, pos, delta / distance, distance)) continue;
                }
                a.body.position = next;
            }
        }

        struct Neighbour
        {
            internal Vector2 offset, velocity;
            internal float space, risk;
        }

        // Reused for one plan at a time. Only the snapshot is read from neighbours,
        // never a suggestion already written in this planning pass.
        readonly Neighbour[] near = new Neighbour[6];
        const float Horizon = .4f;

        void Plan(int index)
        {
            var a = agents[index];
            Vector2 wish = Planar(a.intent);
            a.basedOn = Vector3.zero;
            a.yielding = false;
            if (a.braced || wish.sqrMagnitude < .001f || a.layer == null) return;
            float speed = wish.magnitude;
            Vector2 direct = wish / speed;
            Vector2 dir = a.Close ? AttackDirection(a, direct) : direct;
            if (dir != direct)
            {
                a.basedOn = new Vector3(direct.x, 0, direct.y);
                a.suggested = new Vector3(dir.x, 0, dir.y);
                wish = dir * speed;
            }
            int count = 0;
            // Sweep along the same X ordering as the separation pass. Narrow phase
            // uses vertical overlap, so enemies can pass underneath a high flyer.
            for (int j = index - 1; j >= 0; j--)
            {
                if (a.Left - agents[j].Left > 6f) break;
                Consider(a, agents[j], dir, wish, ref count);
            }
            for (int j = index + 1; j < agents.Count; j++)
            {
                if (agents[j].Left > a.centre.x + a.width + 2f) break;
                Consider(a, agents[j], dir, wish, ref count);
            }
            if (count == 0) return;
            float best = Risk(wish, count);
            if (best <= .02f) return;
            if (a.detour && best > .45f) a.layer.Congested(a.body.position + a.intent * Horizon);
            Vector2 pick = dir;
            Vector2 side = new Vector2(-dir.y, dir.x);
            Vector3 p = a.body.position;
            for (int choice = 0; choice < 6; choice++)
            {
                float sign = (choice & 1) == 0 ? 1 : -1;
                Vector2 option;
                float penalty;
                if (choice < 4)
                {
                    option = choice < 2 ? dir * .9063f + side * (sign * .4226f)
                        : dir * .6428f + side * (sign * .766f);
                    penalty = choice < 2 ? .10f : a.Close ? .19f : .36f;
                    if (a.side * sign < 0 && Time.fixedTime < a.holdUntil) penalty += .18f;
                }
                else
                {
                    // A single-file gap: brake behind the front actor. Preserve
                    // initiative near melee range to fan out around occupied slots.
                    option = choice == 4 ? dir * .76f : dir * .3f;
                    penalty = (choice == 4 ? .34f : .85f) + (a.Close ? .16f : 0);
                }
                if (penalty >= best) continue;
                float score = penalty + Risk(option * speed, count);
                if (score >= best) continue;
                if (choice < 4 && !a.layer.Clear(p, p + new Vector3(option.x, 0, option.y) *
                    Mathf.Max(.6f, speed * Horizon))) continue;
                best = score;
                pick = option;
            }
            if (pick == dir) return;
            float lateral = Vector2.Dot(pick, side);
            if (Mathf.Abs(lateral) > .1f)
            {
                a.side = Mathf.Sign(lateral);
                a.holdUntil = Time.fixedTime + .4f;
            }
            a.basedOn = new Vector3(direct.x, 0, direct.y);
            a.suggested = new Vector3(pick.x, 0, pick.y);
            a.yielding = pick.sqrMagnitude < .3f;
        }

        // Choose a free melee angle only when the direct slot is occupied.
        // Never delay a valid attack: the attack test precedes all chase logic.
        Vector2 AttackDirection(Agent a, Vector2 dir)
        {
            Vector2 target = Planar(session.transform.position);
            Vector2 side = new Vector2(-dir.y, dir.x);
            Vector3 p = a.body.position;
            float own = Mathf.Min(a.half.x, a.half.y);
            for (int i = 0; i < 5; i++)
            {
                float sign = (a.side != 0 ? a.side : a.order % 2 == 0 ? 1 : -1) * (i % 2 == 1 ? 1 : -1);
                Vector2 radial = i == 0 ? dir : i <= 2 ? dir * .819f + side * (sign * .574f)
                    : dir * .342f + side * (sign * .94f);
                Vector2 slot = target - radial * a.slotRadius;
                bool taken = false;
                foreach (var b in agents)
                {
                    if (b == a || Mathf.Abs(a.y - b.y) >= a.halfHeight + b.halfHeight) continue;
                    float gap = own + Mathf.Min(b.half.x, b.half.y) + .08f;
                    if ((b.origin - slot).sqrMagnitude >= gap * gap) continue;
                    taken = true;
                    break;
                }
                if (taken) continue;
                if (i == 0) return dir;
                var destination = new Vector3(slot.x, p.y, slot.y);
                if (a.layer.Clear(p, destination) && a.layer.Clear(destination, session.transform.position))
                    return (slot - Planar(p)).normalized;
            }
            return dir;
        }

        void Consider(Agent a, Agent b, Vector2 dir, Vector2 wish, ref int count)
        {
            if (Mathf.Abs(a.y - b.y) >= a.halfHeight + b.halfHeight) return;
            Vector2 d = b.origin - a.origin;
            float along = Vector2.Dot(d, dir);
            if (along < -.05f || Mathf.Abs(d.y) > a.depth + b.depth + 2f) return;
            float distance = d.magnitude;
            if (distance < .001f) return;
            Vector2 normal = d / distance;
            float space = Project(a, normal) + Project(b, normal) + .035f;
            Vector2 relative = wish - b.velocity;
            float closest = Mathf.Clamp(Vector2.Dot(d, relative) / Mathf.Max(.001f, relative.sqrMagnitude), 0, Horizon);
            float risk = space - (d - relative * closest).magnitude;
            if (risk <= -.12f) return;
            // In a merge the larger body has priority. Break equal-size ties
            // deterministically, so two approaching actors do not both stop.
            if (!b.braced && b.intent.sqrMagnitude > .001f && Vector2.Dot(b.intent, d) < 0 &&
                (a.half.sqrMagnitude > b.half.sqrMagnitude + .02f ||
                 Mathf.Abs(a.half.sqrMagnitude - b.half.sqrMagnitude) <= .02f && a.order < b.order)) return;
            int slot = count;
            if (count == near.Length)
            {
                slot = 0;
                for (int i = 1; i < count; i++) if (near[i].risk < near[slot].risk) slot = i;
                if (near[slot].risk >= risk) return;
            }
            else count++;
            near[slot] = new Neighbour { offset = d, velocity = b.velocity, space = space, risk = risk };
        }

        float Risk(Vector2 velocity, int count)
        {
            float score = 0;
            for (int i = 0; i < count; i++)
            {
                ref var n = ref near[i];
                Vector2 v = velocity - n.velocity;
                float t = Mathf.Clamp(Vector2.Dot(n.offset, v) / Mathf.Max(.001f, v.sqrMagnitude), .05f, Horizon);
                float intrusion = n.space - (n.offset - v * t).magnitude;
                if (intrusion > 0) score += intrusion * 2.4f;
            }
            return score;
        }

        static void InsertionSortByLeft(List<Agent> list)
        {
            int n = list.Count;
            for (int i = 1; i < n; i++)
            {
                var key = list[i];
                float keyLeft = key.Left;
                int j = i - 1;
                while (j >= 0 && list[j].Left > keyLeft)
                {
                    list[j + 1] = list[j];
                    j--;
                }
                list[j + 1] = key;
            }
        }

        static bool TestAxis(Agent a, Agent b, Vector2 delta, Vector2 axis, float gap,
            ref float minDepth, ref Vector2 normal)
        {
            float distance = Vector2.Dot(delta, axis);
            float span = Project(a, axis) + Project(b, axis);
            float overlap = span + gap - Mathf.Abs(distance);
            if (overlap <= 0f) return false;
            if (overlap < minDepth)
            {
                minDepth = overlap;
                normal = distance >= 0f ? axis : -axis;
            }
            return true;
        }

        static float Project(Agent a, Vector2 axis) =>
            a.half.x * Mathf.Abs(Vector2.Dot(a.right, axis)) + a.half.y * Mathf.Abs(Vector2.Dot(a.forward, axis));
    }
}
