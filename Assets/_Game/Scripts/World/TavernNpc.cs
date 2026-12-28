using S.Player;
using UnityEngine;

namespace S.World
{
    // Coordinates are offsets from the authored station in world XZ.
    [System.Serializable]
    internal sealed class TavernStation
    {
        public CapsuleCollider body;
        public TavernRole role;
        public Vector2 first, second;
        public Transform focus;
    }

    internal sealed class TavernNpc
    {
        readonly TavernStation station;
        readonly Transform root, bounce;
        readonly QingciLocomotion locomotion;
        readonly bool focusEnabled;
        readonly Vector3 home;
        readonly Quaternion forward;
        readonly TavernPerformance performance;
        readonly System.Random random;
        readonly float radius, height, speed;
        Vector3 start, end;
        float wait, travel, elapsed, pace, facing, turnRate;
        readonly float cycleLength;
        bool returning, side;
        internal float Spell => performance.Spell;
        internal Vector4 Footprint => new Vector4(root.position.x, root.position.y, root.position.z, 1 / (radius * radius));

        public TavernNpc(TavernStation station, QingciMotionSource source, TavernProps props = null)
        {
            this.station = station;
            root = station.body.transform;
            home = root.position;
            forward = root.rotation;
            height = station.body.height;
            radius = station.body.radius;
            random = new System.Random(System.Environment.TickCount ^ (int)station.role * 31337);
            speed = Mathf.Clamp(height * .55f, .28f, .57f);
            // The reference graph is the sole sampler. A second Animator on the
            // visible model would overwrite the retargeted pose during culling.
            root.GetComponent<Animator>().enabled = false;
            foreach (Transform child in root)
                if (child.name.StartsWith("Rig_", System.StringComparison.Ordinal))
                    bounce = child.Find("Root/Bounce");
            locomotion = source.BindVisitor(root, bounce, station.role, props);
            locomotion.ResetForSpawn(Range(0, 1), Range(0, 1), Range(.84f, 1.06f));
            performance = locomotion.Performance;
            cycleLength = Mathf.Clamp(height * .58f, .29f, .72f);
            focusEnabled = props != null || station.role != TavernRole.Cloud;
            side = random.Next(2) == 0;
            wait = Range(2.8f, 6.4f);
        }

        float Range(float a, float b) => Mathf.Lerp(a, b, (float)random.NextDouble());

        internal void Dispose() => locomotion.Dispose();

        bool Clear(Vector3 to, Vector3 viewer)
        {
            var path = to - root.position;
            float distance = path.magnitude;
            if (distance < .00001f) return true;
            var dir = path / distance;
            var nearest = root.position + dir * Mathf.Clamp(Vector3.Dot(viewer - root.position, dir), 0, distance);
            if ((viewer - nearest).sqrMagnitude < Mathf.Pow(radius + .56f, 2)) return false;
            // Cast from inside our own capsule. The small floor gap clears carpet and the bar plinth.
            var foot = root.position + Vector3.up * (radius + .035f);
            var top = root.position + Vector3.up * Mathf.Max(radius + .035f, height - radius);
            return !Physics.CapsuleCast(foot, top, radius, dir, distance + .025f,
                S.Battle.BattleSession.MapMask, QueryTriggerInteraction.Ignore);
        }

        void Choose(Vector3 viewer)
        {
            start = root.position;
            var offset = side ? station.first : station.second;
            end = returning ? home : home + new Vector3(offset.x, 0, offset.y) * Range(.74f, 1f);
            float extent = Vector3.Distance(start, end);
            if (extent < .02f || !Clear(end, viewer))
            {
                if (!returning) side = !side;
                wait = Range(1.5f, 3f);
                return;
            }
            travel = Mathf.Max(.83f, extent / speed);
            elapsed = 0;
        }

        void Move(float dt, Vector3 viewer)
        {
            pace = 0;
            if (station.first == Vector2.zero && station.second == Vector2.zero) return;
            if (travel <= 0)
            {
                if (performance.Busy) return;
                wait -= dt;
                if (wait <= 0) Choose(viewer);
                return;
            }
            elapsed += dt;
            float t = Mathf.Clamp01(elapsed / travel);
            float u = Mathf.SmoothStep(0, 1, t);
            var next = Vector3.Lerp(start, end, u);
            if (!Clear(next, viewer))
            {
                travel = 0;
                returning = (root.position - home).sqrMagnitude > .001f;
                wait = Range(1.25f, 2.3f);
                return;
            }
            root.position = next;
            pace = Mathf.Sin(t * Mathf.PI);
            if (t < 1) return;
            travel = 0;
            returning = !returning;
            if (!returning) side = !side;
            wait = Range(4.4f, 7.8f);
        }

        internal void Step(float dt, Vector3 viewer)
        {
            Vector3 target = viewer - root.position;
            performance.Observe(target.magnitude);
            var previous = root.position;
            Move(dt, viewer);
            float influence = performance.Greeting ? 1 : 0;
            bool conducting = station.role == TavernRole.Cloud && performance.Spell > .04f;
            if (focusEnabled && station.focus && !performance.Greeting)
            {
                target = station.focus.position - root.position;
                influence = .72f;
            }
            target.y = 0;
            float heading = Vector3.SignedAngle(forward * Vector3.forward, target, Vector3.up);
            if (Mathf.Abs(heading) > 130 && !performance.Greeting && !conducting) influence = 0;
            float look = Mathf.Clamp(heading, -60, 60) * influence;
            float turn = conducting ? Mathf.Clamp(heading * .69f, -96, 96) : look * .55f;
            if (travel > 0)
            {
                float walking = Vector3.SignedAngle(forward * Vector3.forward, end - start, Vector3.up);
                turn = Mathf.Lerp(turn, Mathf.Clamp(walking, -68, 68), pace);
            }
            // Accelerate into the glance and brake before the next held pose.
            if (dt > 0)
            {
                facing = Mathf.SmoothDampAngle(facing, turn, ref turnRate, travel > 0 ? .14f : .23f, 155f, dt);
                root.rotation = Quaternion.AngleAxis(facing, Vector3.up) * forward;
            }
            performance.Focus = look * .13f;
            performance.Attention = look * .28f;
            performance.Walking = travel > 0;
            var velocity = dt > 0 ? (root.position - previous) / dt : Vector3.zero;
            locomotion.StepGuest(dt, velocity, 0, cycleLength);
        }
    }
}
