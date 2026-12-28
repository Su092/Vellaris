using S.Battle;
using S.Player;
using UnityEngine;

namespace S.UI
{
    // A guest keeps its own sofa while briefly standing beside it.
    internal sealed class TavernSeat
    {
        const float Windup = .21f, Flight = .56f, Landing = .31f;
        const float Gravity = 10.4f;
        static readonly float[] Lanes = { 0, -.33f, .33f, -.58f, .58f };
        readonly Transform chair;
        readonly System.Random random;
        readonly Vector3 cushion;
        Vector3 floor;
        float wait, elapsed;
        internal bool Seated { get; private set; } = true;
        internal bool Changing { get; private set; }
        internal bool Airborne => Changing && elapsed >= Windup && elapsed < Windup + Flight;
        internal bool FloorContact => Changing ? (Seated ? elapsed >= Windup + Flight : elapsed < Windup) : !Seated;
        internal Vector3 Position => Seated ? cushion : floor;

        internal TavernSeat(Transform chair, System.Random random)
        {
            this.chair = chair;
            this.random = random;
            cushion = chair.position + chair.forward * .306f + Vector3.up * .442f;
            wait = Range(9, 16);
        }

        float Range(float a, float b) => Mathf.Lerp(a, b, (float)random.NextDouble());

        // Probe beyond the lip, including the coffee table, other guests and the player.
        bool Clear(Vector3 point, Vector3 viewer)
        {
            if ((viewer - point).sqrMagnitude < .92f) return false;
            return !Physics.CheckCapsule(point + Vector3.up * .45f, point + Vector3.up * .86f,
                .40f, BattleSession.MapMask, QueryTriggerInteraction.Ignore);
        }

        bool FindLanding(Vector3 viewer)
        {
            foreach (float side in Lanes)
            {
                var point = chair.position + chair.forward * 1.16f + chair.right * side;
                if (!Physics.Raycast(point + Vector3.up * .32f, Vector3.down, out var hit, .52f,
                    BattleSession.MapMask, QueryTriggerInteraction.Ignore) || hit.normal.y < .93f) continue;
                if (Mathf.Abs(hit.point.y - chair.position.y) > .1f || !Clear(hit.point, viewer)) continue;
                floor = hit.point;
                return true;
            }
            return false;
        }

        internal void Bind(TavernPerformance motion) => motion.SeatMotion(Seated ? 1 : 0, 0, 0, false);

        // Return vertical velocity for the same airborne and touchdown springs as a player jump.
        internal float Tick(float dt, Transform slot, Vector3 viewer, bool speaking, TavernPerformance motion)
        {
            if (!Changing)
            {
                var target = chair.rotation;
                var toPlayer = Vector3.ProjectOnPlane(viewer - slot.position, Vector3.up);
                if ((speaking || motion.Greeting) && toPlayer.sqrMagnitude > .0001f)
                    target = Quaternion.RotateTowards(target, Quaternion.LookRotation(toPlayer), Seated ? 28 : 65);
                slot.rotation = Quaternion.RotateTowards(slot.rotation, target, 105f * dt);
                if (speaking) { wait = Mathf.Max(wait, 2); return 0; }
                wait -= dt;
                if (wait > 0 || motion.Busy || Quaternion.Angle(slot.rotation, chair.rotation) > 3) return 0;
                if (Seated && !FindLanding(viewer))
                {
                    wait = Range(1.6f, 3);
                    return 0;
                }
                elapsed = 0;
                Changing = true;
            }

            float before = elapsed;
            elapsed += dt;
            if (Seated && before < Windup && elapsed >= Windup && !Clear(floor, viewer))
            {
                // The player stepped into the landing area during anticipation.
                Changing = false;
                wait = 2;
                Bind(motion);
                return 0;
            }

            float t = Mathf.Clamp01((elapsed - Windup) / Flight);
            var from = Seated ? cushion : floor;
            var to = Seated ? floor : cushion;
            float launch = (to.y - from.y) / Flight + .5f * Gravity * Flight;
            slot.position = Vector3.Lerp(from, to, t) + Vector3.up * (.5f * Gravity * Flight * Flight * t * (1 - t));
            float gather = Mathf.Sin(Mathf.PI * Mathf.Clamp01(elapsed / Windup));
            float settle = Mathf.Sin(Mathf.PI * Mathf.Clamp01((elapsed - Windup - Flight) / Landing));
            float tuck = Mathf.Sin(Mathf.PI * t);
            float weight = Seated ? 1 - Mathf.SmoothStep(0, 1, t / .7f)
                : Mathf.SmoothStep(0, 1, (t - .38f) / .62f);
            if (elapsed >= Windup + Flight + Landing)
            {
                Seated = !Seated;
                Changing = false;
                slot.position = Position;
                wait = Seated ? Range(18, 30) : Range(2.6f, 4.2f);
            }
            motion.SeatMotion(weight, gather + .60f * settle, tuck, Changing);
            return Airborne ? launch - Gravity * Flight * t : 0;
        }
    }
}
