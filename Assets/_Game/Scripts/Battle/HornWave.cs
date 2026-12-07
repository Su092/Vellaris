using System;
using System.Collections.Generic;
using UnityEngine;
using S.Core;

namespace S.Battle
{
    // Each texel travels with a patch of the expanding front. Once blocked, that patch
    // stops both rendering and testing enemies for the remainder of this shot.
    internal sealed class HornWave
    {
        const int Grid = 21;
        const int MaxTargets = 5;
        const float ExpansionSpeed = 0.7f; // Radius increase in metres per second.
        // The authored bowl is 0.16 units deep at unit radius.
        const float MeshDepth = .16f;
        const float FrontDepth = 1.15f;
        const int EnemyMask = 1 << BattleSession.EnemyLayer;
        static readonly int Mask = Shader.PropertyToID("_WaveMask");
        static readonly int Progress = Shader.PropertyToID("_Progress");
        static readonly int WavePhase = Shader.PropertyToID("_WavePhase");
        static readonly Vector3[] front = BuildFront();

        struct Candidate
        {
            public Collider collider;
            public BattleEnemy enemy;
            public float fraction;
            public Vector3 point, normal;
        }

        readonly List<Candidate> candidates = new List<Candidate>(8);
        readonly HashSet<BattleEnemy> struck = new HashSet<BattleEnemy>();
        readonly byte[] visible = new byte[Grid * Grid];
        readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();
        readonly Texture2D mask = new Texture2D(Grid, Grid, TextureFormat.R8, false, true)
        { name = "Horn wave visibility", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        Collider[] contacts = new Collider[16];
        MeshRenderer renderer;
        BattleSession session;
        InstrumentRound round;
        Shot shot;
        Vector3 origin, forward, center;
        Quaternion rotation;
        readonly PartFlight flight = new PartFlight();
        float age, lifetime, baseRadius, speed, phase;
        bool maskDirty;

        static Vector3[] BuildFront()
        {
            var points = new Vector3[Grid * Grid];
            for (int i = 0; i < points.Length; i++)
            {
                float x = 2f * ((i % Grid + .5f) / Grid) - 1f;
                float y = 2f * ((i / Grid + .5f) / Grid) - 1f;
                points[i] = new Vector3(x, y, -FrontDepth * (x*x + y*y));
            }
            return points;
        }

        public void Begin(BattleSession owner, InstrumentRound ammo, Shot fired, MeshRenderer surface)
        {
            session = owner;
            round = ammo;
            shot = fired;
            renderer = surface;
            origin = surface.transform.position;
            rotation = surface.transform.rotation;
            forward = surface.transform.forward;
            center = origin;
            flight.Reset();
            age = 0f;
            lifetime = shot.Life;
            phase = UnityEngine.Random.Range(0f, 95f);
            speed = shot.Speed;
            baseRadius = 1.05f * round.size * shot.Radius / .085f;
            struck.Clear();
            float radius = Radius(0);
            bool nearCover = Physics.CheckSphere(origin, radius * Mathf.Sqrt(1f + FrontDepth * FrontDepth), BattleSession.MapMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < front.Length; i++)
            {
                var p = front[i];
                bool inside = p.x*p.x + p.y*p.y <= 1f;
                bool blocked = inside && nearCover && Physics.Linecast(origin, origin + rotation * (radius * p),
                    BattleSession.MapMask, QueryTriggerInteraction.Ignore);
                visible[i] = inside && !blocked ? (byte)255 : (byte)0;
            }
            maskDirty = true;
            Pose();
        }

        float Radius(float time) => baseRadius * .24f + ExpansionSpeed * time;

        void Pose()
        {
            renderer.transform.position = center;
            renderer.transform.localScale = new Vector3(1f, 1f, FrontDepth / MeshDepth) * Radius(age);
            if (maskDirty)
            {
                mask.SetPixelData(visible, 0);
                mask.Apply(false, false);
                maskDirty = false;
            }
            properties.SetTexture(Mask, mask);
            properties.SetFloat(Progress, age / lifetime);
            properties.SetFloat(WavePhase, phase + age * 5.2f);
            renderer.SetPropertyBlock(properties);
        }

        public bool Advance(float dt)
        {
            float endTime = Mathf.Min(lifetime, age + dt);
            bool stopped = false;
            while (age < endTime && !stopped)
            {
                // Sweep the expanding face in short intervals, including during a slow frame.
                stopped = AdvanceTo(Mathf.Min(endTime, age + 1f / 30f));
            }
            Pose();
            return stopped || age >= lifetime;
        }

        bool AdvanceTo(float nextTime)
        {
            Vector3 delta = flight.Step(session,shot,center,forward,speed,nextTime-age);
            if (delta.sqrMagnitude > 0 && shot.Trajectory != default)
            {
                forward = delta.normalized;
                rotation = Quaternion.LookRotation(forward);
                renderer.transform.rotation = rotation;
            }
            bool stopped = Physics.Linecast(center, center + delta, out var wall, BattleSession.MapMask,
                QueryTriggerInteraction.Ignore);
            if (stopped)
            {
                nextTime = Mathf.Lerp(age, nextTime, wall.distance / Mathf.Max(.000001f, delta.magnitude));
                delta = wall.point - center;
            }

            float radius = Radius(nextTime);
            float depth = radius * FrontDepth;
            Vector3 local = Quaternion.Inverse(rotation) * delta;
            Vector3 centre = center + (delta - forward * depth) * .5f;
            Vector3 half = new Vector3(radius + Mathf.Abs(local.x) * .5f, radius + Mathf.Abs(local.y) * .5f,
                (Mathf.Abs(local.z) + depth) * .5f + .001f);
            int count;
            while ((count = Physics.OverlapBoxNonAlloc(centre, half, contacts, rotation,
                       EnemyMask | BattleSession.MapMask, QueryTriggerInteraction.Ignore)) == contacts.Length)
                Array.Resize(ref contacts, contacts.Length * 2);
            if (count > 0 && delta.sqrMagnitude > 0f)
                Sweep(center, delta, Radius(age), radius, count);
            if (stopped) session.Contact(shot,null,wall.point,wall.normal,forward,shot.Damage);
            center += delta;
            age = nextTime;
            return stopped || struck.Count >= MaxTargets + shot.Pierce;
        }

        void Sweep(Vector3 start, Vector3 travel, float oldRadius, float newRadius, int count)
        {
            candidates.Clear();
            bool map = false;
            for (int i = 0; i < count; i++)
            {
                var c = contacts[i];
                if (c.gameObject.layer != BattleSession.EnemyLayer) { map = true; continue; }
                if (c.TryGetComponent<BattleEnemy>(out var enemy) && enemy.Hp > 0f && !struck.Contains(enemy))
                    candidates.Add(new Candidate { collider = c, enemy = enemy, fraction = float.PositiveInfinity });
            }
            if (!map && candidates.Count == 0) return;
            for (int i = 0; i < front.Length; i++)
            {
                if (visible[i] == 0) continue;
                Vector3 offset = rotation * front[i];
                Vector3 from = start + offset * oldRadius;
                Vector3 delta = travel + offset * (newRadius - oldRadius);
                float length = delta.magnitude;
                var ray = new Ray(from, delta / length);
                float clear = length;
                if (map && Physics.Raycast(ray, out var block, length, BattleSession.MapMask, QueryTriggerInteraction.Ignore))
                {
                    visible[i] = 0;
                    maskDirty = true;
                    clear = block.distance;
                }
                for (int j = 0; j < candidates.Count; j++)
                {
                    var c = candidates[j];
                    if (c.fraction == 0f || clear <= 0f) continue;
                    if ((c.collider.ClosestPoint(from) - from).sqrMagnitude < 1e-10f)
                    {
                        c.fraction = 0f;
                        c.point = from;
                        c.normal = -forward;
                    }
                    else if (c.collider.Raycast(ray, out var hit, Mathf.Min(clear, length * c.fraction)))
                    {
                        c.fraction = hit.distance / length;
                        c.point = hit.point;
                        c.normal = hit.normal;
                    }
                    else continue;
                    candidates[j] = c;
                }
            }
            candidates.Sort(CompareHits);
            foreach (var c in candidates)
            {
                if (float.IsInfinity(c.fraction) || struck.Count >= MaxTargets + shot.Pierce) break;
                if (!struck.Add(c.enemy)) continue;
                session.Contact(shot,c.enemy,c.point,c.normal,forward,shot.Damage);
                session.InstrumentImpacts.Get().Play(session, round, c.point, c.normal, shot.Radius / .085f, c.enemy);
            }
        }

        static int CompareHits(Candidate a, Candidate b) => a.fraction.CompareTo(b.fraction);

        public void Dispose() => UnityEngine.Object.Destroy(mask);
    }
}
