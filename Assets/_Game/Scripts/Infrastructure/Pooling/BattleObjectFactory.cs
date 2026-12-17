using System;
using System.Collections.Generic;
using S.Battle;
using UnityEngine;
using UnityEngine.Pool;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace S.Infrastructure.Pooling
{
    internal sealed class BattleObjectFactory : IDisposable
    {
        struct ActiveBeamPulse
        {
            public FocusBeam Beam;
            public float Remaining;
        }

        public ObjectPool<BattleProjectile> FriendlyShots { get; }
        public ObjectPool<BattleProjectile> EnemyShots { get; }
        public ObjectPool<WaterGrenade> Grenades { get; }
        public ObjectPool<WaterGrenadeSplash> GrenadeSplashes { get; }
        public ObjectPool<InstrumentProjectile> InstrumentShots { get; }
        public ObjectPool<InstrumentImpact> InstrumentImpacts { get; }
        public ObjectPool<BattleImpactSplash> ImpactSplashes { get; }
        public ObjectPool<BattleHeartPickup> Hearts { get; }
        public ObjectPool<BattlePickup> Crystals { get; }
        public ObjectPool<BattleMagnetPickup> Magnets { get; } = BattleMagnetPickup.CreatePool();

        readonly Transform ownerRoot;
        readonly Stack<FocusBeam> idleBeamPulses = new Stack<FocusBeam>(8);
        readonly List<ActiveBeamPulse> activeBeamPulses = new List<ActiveBeamPulse>(8);
        readonly Stack<LineRenderer> idleLines = new Stack<LineRenderer>(16);
        readonly Stack<GravityFieldParticles> idleGravityFields = new Stack<GravityFieldParticles>(8);
        readonly Dictionary<string, Stack<GameObject>> idleSpecialModels = new Dictionary<string, Stack<GameObject>>(StringComparer.Ordinal);

        public BattleObjectFactory(Transform ownerRoot, Material white, Material black, Mesh waterDropFlight,
            Material heartCandyMat, Mesh heartCandyMesh, Material crystalMat, Mesh dewPearlMesh)
        {
            this.ownerRoot = ownerRoot;
            FriendlyShots = BattleProjectile.CreatePool<BattleProjectile>("White shot", white, waterDropFlight);
            EnemyShots = BattleProjectile.CreatePool<BattleProjectile>("Black shot", black, waterDropFlight);
            Grenades = WaterGrenade.CreatePool(white);
            GrenadeSplashes = WaterGrenadeSplash.CreatePool();
            InstrumentShots = InstrumentProjectile.CreatePool(white);
            InstrumentImpacts = InstrumentImpact.CreatePool(white);
            ImpactSplashes = BattleImpactSplash.CreatePool();
            Hearts = BattleProjectile.CreatePool<BattleHeartPickup>("Heart Candy", heartCandyMat, heartCandyMesh);
            Crystals = BattleProjectile.CreatePool<BattlePickup>("Experience", crystalMat, dewPearlMesh);
        }

        public FocusBeam AcquireBeamPulse(float duration = .07f)
        {
            FocusBeam pulse = null;
            while (idleBeamPulses.Count > 0 && !pulse)
                pulse = idleBeamPulses.Pop();
            if (!pulse)
            {
                var go = new GameObject("Beam pulse");
                go.transform.SetParent(ownerRoot, true);
                pulse = go.AddComponent<FocusBeam>();
            }
            pulse.gameObject.SetActive(true);
            activeBeamPulses.Add(new ActiveBeamPulse { Beam = pulse, Remaining = duration });
            return pulse;
        }

        public void TickBeamPulses(float dt)
        {
            if (activeBeamPulses.Count == 0 || dt <= 0f) return;
            for (int i = activeBeamPulses.Count - 1; i >= 0; i--)
            {
                var p = activeBeamPulses[i];
                if (!p.Beam) { activeBeamPulses.RemoveAt(i); continue; }
                p.Remaining -= dt;
                if (p.Remaining <= 0f)
                {
                    p.Beam.StopBeam();
                    idleBeamPulses.Push(p.Beam);
                    activeBeamPulses.RemoveAt(i);
                }
                else activeBeamPulses[i] = p;
            }
        }

        public LineRenderer AcquirePooledLine(Transform parent, string label, float width, Material material)
        {
            LineRenderer line = null;
            while (idleLines.Count > 0 && !line)
                line = idleLines.Pop();
            if (!line)
            {
                line = new GameObject(label).AddComponent<LineRenderer>();
                line.shadowCastingMode = ShadowCastingMode.Off;
                line.receiveShadows = false;
            }
            line.gameObject.name = label;
            if (line.transform.parent != parent) line.transform.SetParent(parent, false);
            line.sharedMaterial = material;
            line.numCornerVertices = 0;
            line.positionCount = 2;
            line.startWidth = line.endWidth = width;
            line.widthMultiplier = 1f;
            line.gameObject.SetActive(true);
            line.enabled = true;
            return line;
        }

        public void ReleasePooledLine(LineRenderer line)
        {
            if (!line) return;
            line.enabled = false;
            line.gameObject.SetActive(false);
            idleLines.Push(line);
        }

        public LineRenderer CreateTransientLine(Transform parent, string label, float width, Material material)
        {
            var line = new GameObject(label).AddComponent<LineRenderer>();
            line.transform.SetParent(parent, false);
            line.sharedMaterial = material;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.positionCount = 2;
            line.startWidth = line.endWidth = width;
            return line;
        }

        public GameObject AcquirePooledModel(SpecialAmmoPresentation art, Transform parent, string key, string label,
            Vector3 point, Quaternion rotation, float size)
        {
            if (idleSpecialModels.TryGetValue(key, out var stack))
            {
                while (stack.Count > 0)
                {
                    var reused = stack.Pop();
                    if (!reused) continue;
                    reused.name = label;
                    if (reused.transform.parent != parent) reused.transform.SetParent(parent, false);
                    reused.transform.SetPositionAndRotation(point, rotation);
                    reused.transform.localScale = Vector3.one * size;
                    reused.SetActive(true);
                    return reused;
                }
            }
            return art.Model(key, label, point, rotation, size);
        }

        public void ReleasePooledModel(string key, GameObject instance)
        {
            if (!instance) return;
            instance.SetActive(false);
            if (!idleSpecialModels.TryGetValue(key, out var stack))
            {
                stack = new Stack<GameObject>(8);
                idleSpecialModels.Add(key, stack);
            }
            stack.Push(instance);
        }

        public GravityFieldParticles AcquireGravityField(Transform parent, Vector3 point, float radius, Material brush, Mesh stroke)
        {
            while (idleGravityFields.Count > 0)
            {
                var field = idleGravityFields.Pop();
                if (!field.IsAlive) continue;
                field.Rebind(parent, point, radius);
                return field;
            }
            return new GravityFieldParticles(parent, point, radius, brush, stroke);
        }

        public void ReleaseGravityField(GravityFieldParticles field)
        {
            if (field == null || !field.IsAlive) return;
            field.Deactivate();
            idleGravityFields.Push(field);
        }

        public void ReleaseTransient(GameObject obj)
        {
            if (obj) Object.Destroy(obj);
        }

        public void Dispose()
        {
            foreach (var p in activeBeamPulses) if (p.Beam) Object.Destroy(p.Beam.gameObject);
            activeBeamPulses.Clear();
            while (idleBeamPulses.Count > 0) { var b = idleBeamPulses.Pop(); if (b) Object.Destroy(b.gameObject); }
            while (idleLines.Count > 0) { var l = idleLines.Pop(); if (l) Object.Destroy(l.gameObject); }
            while (idleGravityFields.Count > 0) idleGravityFields.Pop().Dispose();
            foreach (var stack in idleSpecialModels.Values)
                while (stack.Count > 0) { var go = stack.Pop(); if (go) Object.Destroy(go); }
            idleSpecialModels.Clear();
        }
    }
}
