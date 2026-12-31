using System;
using System.Collections.Generic;
using S.Core;
using S.Core.Balance;
using UnityEngine;

namespace S.Battle
{
    // Each texel travels with a patch of the expanding front. Once blocked, that patch
    // stops both rendering and testing enemies for the remainder of this shot.
    internal sealed class HornWave
    {
        const int Grid = 21;
        const float FrontDepth = 1.15f;
        const int EnemyMask = 1 << BattleSession.EnemyLayer;
        static readonly int Mask = Shader.PropertyToID("_WaveMask");
        static readonly int Progress = Shader.PropertyToID("_Progress");
        static readonly int WavePhase = Shader.PropertyToID("_WavePhase");
        static readonly int WaveAge = Shader.PropertyToID("_WaveAge");
        static readonly int Curvature = Shader.PropertyToID("_FrontDepth");
        static readonly Vector3[] front = BuildFront();
        static readonly byte[] openDisc = BuildOpenDisc();
        static Texture2D sharedOpenMask;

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
        Texture2D dynamicMask;
        Collider[] contacts = new Collider[16];
        MeshRenderer renderer;
        BattleSession session;
        InstrumentRound round;
        Shot shot;
        Vector3 origin, forward, center;
        Quaternion rotation;
        readonly PartFlight flight = new PartFlight();
        float age, lifetime, baseRadius, speed, phase, expansionSpeed = .7f;
        int maxTargets = 5;
        bool maskDirty, hasOcclusion;
        float nextBreak;
        int edgeBreaks;

        static Vector3[] BuildFront()
        {
            var points = new Vector3[Grid * Grid];
            for (int i = 0; i < points.Length; i++)
            {
                float x = 2f * ((i % Grid + .5f) / Grid) - 1f;
                float y = 2f * ((i / Grid + .5f) / Grid) - 1f;
                points[i] = new Vector3(x, y, -FrontDepth * (x * x + y * y));
            }
            return points;
        }

        static byte[] BuildOpenDisc()
        {
            var disc = new byte[Grid * Grid];
            for (int i = 0; i < front.Length; i++)
            {
                var p = front[i];
                disc[i] = p.x * p.x + p.y * p.y <= 1f ? (byte)255 : (byte)0;
            }
            return disc;
        }

        static Texture2D GetSharedOpenMask()
        {
            if (sharedOpenMask) return sharedOpenMask;
            sharedOpenMask = new Texture2D(Grid, Grid, TextureFormat.R8, false, true)
            {
                name = "Horn wave open visibility",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            sharedOpenMask.SetPixelData(openDisc, 0);
            sharedOpenMask.Apply(false, true);
            return sharedOpenMask;
        }

        public void Begin(BattleSession owner, InstrumentRound ammo, Shot fired, MeshRenderer surface)
        {
            session = owner;
            round = ammo;
            shot = fired;
            renderer = surface;
            // Allow for all three vertex-deformed bands behind the leading tip.
            renderer.localBounds = new Bounds(Vector3.back * .55f, new Vector3(2.1f, 2.1f, 1.5f));
            properties.SetFloat(Curvature, FrontDepth);
            edgeBreaks = 0;
            nextBreak = 0f;
            origin = surface.transform.position;
            rotation = surface.transform.rotation;
            forward = surface.transform.forward;
            center = origin;
            flight.Reset();
            age = 0f;
            lifetime = shot.Life;
            phase = UnityEngine.Random.Range(0f, 95f);
            speed = shot.Speed;

            GameDataCatalog.Current.TryGetSpecialAmmo(shot.Kind, shot.Level, out var cfg);
            expansionSpeed = cfg.EffectRadius * shot.Area;
            maxTargets = cfg.MaxCount > 0 ? cfg.MaxCount + shot.Pierce : int.MaxValue;
            baseRadius = 1.05f * round.size * shot.Radius / .085f;
            struck.Clear();
            float radius = Radius(0f);
            bool nearCover = Physics.CheckSphere(origin, radius * Mathf.Sqrt(1f + FrontDepth * FrontDepth),
                BattleSession.MapMask, QueryTriggerInteraction.Ignore);

            Buffer.BlockCopy(openDisc, 0, visible, 0, openDisc.Length);
            hasOcclusion = false;
            maskDirty = false;
            if (nearCover)
            {
                for (int i = 0; i < front.Length; i++)
                {
                    if (visible[i] == 0) continue;
                    if (Physics.Linecast(origin, origin + rotation * (radius * front[i]),
                        BattleSession.MapMask, QueryTriggerInteraction.Ignore))
                    {
                        visible[i] = 0;
                        hasOcclusion = true;
                        maskDirty = true;
                    }
                }
            }
            Pose();
        }

        float Radius(float time) => baseRadius * .24f + expansionSpeed * time;

        void Pose()
        {
            renderer.transform.position = center;
            renderer.transform.localScale = Vector3.one * Radius(age);
            Texture2D activeMask;
            if (!hasOcclusion)
            {
                activeMask = GetSharedOpenMask();
            }
            else
            {
                if (!dynamicMask)
                {
                    dynamicMask = new Texture2D(Grid, Grid, TextureFormat.R8, false, true)
                    {
                        name = "Horn wave visibility",
                        wrapMode = TextureWrapMode.Clamp,
                        filterMode = FilterMode.Bilinear
                    };
                }
                if (maskDirty)
                {
                    dynamicMask.SetPixelData(visible, 0);
                    dynamicMask.Apply(false, false);
                    maskDirty = false;
                }
                activeMask = dynamicMask;
            }
            properties.SetTexture(Mask, activeMask);
            properties.SetFloat(Progress, age / lifetime);
            properties.SetFloat(WaveAge, age);
            properties.SetFloat(WavePhase, phase + age * (5.2f + shot.VisualVariant * 1.55f));
            renderer.SetPropertyBlock(properties);
        }

        public bool Advance(float dt)
        {
            float endTime = Mathf.Min(lifetime, age + dt);
            bool stopped = false;
            while (age < endTime && !stopped)
                stopped = AdvanceTo(Mathf.Min(endTime, age + 1f / 30f));
            Pose();
            if (stopped || age >= lifetime) session.Combat.ReturnOnce(shot, center, -forward);
            return stopped || age >= lifetime;
        }

        bool AdvanceTo(float nextTime)
        {
            Vector3 delta = flight.Step(session, shot, center, forward, speed, nextTime - age);
            if (delta.sqrMagnitude > 0f && shot.Trajectory != default)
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
            int count = S.Infrastructure.PhysicsQuery.PhysicsQueryService.OverlapBox(
                centre, half, rotation, EnemyMask | BattleSession.MapMask, ref contacts);
            if (count > 0 && delta.sqrMagnitude > 0f)
                Sweep(center, delta, Radius(age), radius, count, stopped);
            if (stopped)
            {
                session.Contact(shot, null, wall.point, wall.normal, forward, shot.Damage);
                BreakAt(wall, true);
            }
            session.AmmoArt.Gusts?.Sweep(this, center, center + delta, Mathf.Min(1.65f, radius+.42f), .86f, nextTime-age);
            session.Combat.LeaveTrail(shot, center, center + delta);
            center += delta;
            age = nextTime;
            return stopped || struck.Count >= maxTargets;
        }

        void Sweep(Vector3 start, Vector3 travel, float oldRadius, float newRadius, int count, bool stopped)
        {
            candidates.Clear();
            bool map = false;
            for (int i = 0; i < count; i++)
            {
                var c = contacts[i];
                if (c.gameObject.layer != BattleSession.EnemyLayer) { map = true; continue; }
                if (c.TryGetComponent<BattleEnemy>(out var enemy) && enemy.Hp > 0f &&
                    !ReferenceEquals(enemy, shot.SplitHost) && !struck.Contains(enemy))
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
                    hasOcclusion = true;
                    maskDirty = true;
                    clear = block.distance;
                    if (!stopped && edgeBreaks < 2 && age >= nextBreak && Mathf.Abs(block.normal.y) < .75f)
                        BreakAt(block, false);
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
            for (int i = 0; i < candidates.Count; i++)
            {
                var c = candidates[i];
                if (float.IsInfinity(c.fraction) || struck.Count >= maxTargets) break;
                if (!struck.Add(c.enemy)) continue;
                session.Contact(shot, c.enemy, c.point, c.normal, forward, shot.Damage);
                shot.AfterPierce();
                session.InstrumentImpacts.Get().Play(session, round, c.point, c.normal, shot.Radius / .085f, c.enemy);
            }
        }

        void BreakAt(RaycastHit hit, bool terminal)
        {
            if (!terminal) edgeBreaks++;
            nextBreak = age + .14f;
            float extent = Mathf.Clamp(Radius(age) * (terminal ? .86f : .42f), .16f, .84f);
            session.InstrumentImpacts.Get().PlayHornBreak(session, round, hit.point, hit.normal, extent);
        }

        static int CompareHits(Candidate a, Candidate b) => a.fraction.CompareTo(b.fraction);

        public void Dispose()
        {
            if (dynamicMask) UnityEngine.Object.Destroy(dynamicMask);
        }
    }
}
