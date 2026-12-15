using System.Collections;
using System.Collections.Generic;
using S.Battle;
using S.Core;
using S.Core.Balance;
using S.Infrastructure.Content;
using S.Infrastructure.PhysicsQuery;
using UnityEngine;

namespace S.AppServices.SpecialAmmoServices
{
    internal sealed class MagnetFieldService
    {
        const int Enemies = 1 << BattleSession.EnemyLayer;

        sealed class Pole
        {
            public Shot shot;
            public string modelKey;
            public BattleEnemy enemy;
            public int generation;
            public GameObject marker;
            public BoxCollider body;
            public float initialYaw;
            public Vector3 normal, anchor;
            public float attachedAt, expires;
            public bool spent, resonating, attachedToEnemy;
            public Vector3 Point => enemy ? enemy.transform.TransformPoint(anchor) : anchor;
            public bool HostAlive => !attachedToEnemy || (enemy && enemy.SpawnVersion == generation && enemy.Hp > 0f && enemy.isActiveAndEnabled);
            public bool Alive => marker && HostAlive;
            public Vector3 LinePoint => attachedToEnemy ? enemy.Aim : anchor + normal * .12f;
        }

        readonly BattleSession game;
        readonly MonoBehaviour coroutineHost;
        readonly MagneticContactSampler contacts = new MagneticContactSampler();
        readonly List<Pole> poles = new List<Pole>(16);
        readonly Dictionary<BattleEnemy, int> visiblePoles = new Dictionary<BattleEnemy, int>(16);
        readonly Stack<Dictionary<BattleEnemy, float>> cooldownMapPool = new Stack<Dictionary<BattleEnemy, float>>(4);
        readonly FocusRound focusImpact;
        bool positive;

        bool Finished => game.Safe || game.Screen == ScreenState.Defeat || game.Screen == ScreenState.Victory;

        public MagnetFieldService(BattleSession game, MonoBehaviour coroutineHost)
        {
            this.game = game;
            this.coroutineHost = coroutineHost;
            focusImpact = ContentCatalog.TuningForkRound;
        }

        public bool NextPole() => positive = !positive;

        public void Attach(Shot shot, BattleEnemy target, Vector3 point, Vector3 normal)
        {
            if (target && target.Hp <= 0f) return;
            GameDataCatalog.Current.TryGetSpecialAmmo(Part.Magnet, shot.Level, out var sp);
            float baseDuration = sp.Duration > 0f ? sp.Duration : shot.Level + 3f;
            float linkDist = sp.EffectRadius > 0f ? sp.EffectRadius : 6f;

            string label = shot.Positive ? "正极" : "负极";
            string key = shot.Positive ? "MagnetPositiveMark" : "MagnetNegativeMark";
            var mark = game.ObjectFactory.AcquirePooledModel(game.AmmoArt, game.ground.transform, key, label, point, Quaternion.identity, .45f);
            if (!mark)
            {
                mark = new GameObject(label);
                mark.transform.SetParent(game.ground.transform, false);
            }

            var pole = new Pole
            {
                shot = shot, modelKey = key, enemy = target,
                generation = target ? target.SpawnVersion : 0,
                anchor = target ? target.transform.InverseTransformPoint(point) : point,
                marker = mark, attachedAt = Time.time, attachedToEnemy = target,
                body = target ? target.GetComponent<BoxCollider>() : null,
                normal = normal, initialYaw = game.eyes.transform.eulerAngles.y,
                expires = Time.time + baseDuration * shot.Duration * (target ? 1f : .5f)
            };
            DrawPole(pole, false);
            poles.Add(pole);

            Pole match = null;
            float best = linkDist * shot.Area;
            for (int i = 0; i < poles.Count; i++)
            {
                var other = poles[i];
                if (other == pole || !other.Alive || other.spent || other.expires <= Time.time ||
                    other.shot.Positive == shot.Positive) continue;
                float distance = Vector3.Distance(point, other.Point);
                if (target && other.enemy == target) { match = other; break; }
                if (distance <= best) { match = other; best = distance; }
            }
            if (match == null) return;

            if (target && match.enemy == target)
            {
                pole.spent = match.spent = true;
                pole.resonating = match.resonating = true;
                coroutineHost.StartCoroutine(RunDualPole(pole, match, sp));
                return;
            }
            pole.spent = match.spent = true;
            for (int i = 0; i < poles.Count; i++)
            {
                var attached = poles[i];
                if (attached.enemy && (attached.enemy == target || attached.enemy == match.enemy))
                    attached.spent = true;
            }
            coroutineHost.StartCoroutine(RunMagneticLine(pole, match, sp));
        }

        IEnumerator RunDualPole(Pole a, Pole b, SpecialAmmoRow sp)
        {
            float start = Time.time;
            float until = Mathf.Min(a.expires, b.expires);
            const float mergeTime = .12f, ignitionTime = .035f, dropTime = .09f;
            const float sequenceTime = mergeTime + ignitionTime + dropTime;
            float landing = Mathf.Min(start + sequenceTime, until);
            var crown = contacts.Sample(a.enemy, Vector3.up, a.enemy.Aim);
            var head = crown.Position;
            var offsetA = a.marker.transform.position - head;
            var offsetB = b.marker.transform.position - head;
            var rotA = a.marker.transform.rotation;
            var rotB = b.marker.transform.rotation;
            var facing = Quaternion.Euler(0f, game.eyes.transform.eulerAngles.y, 0f);
            a.marker.SetActive(true);
            b.marker.SetActive(true);
            GameObject orb = null;

            while (!Finished && a.Alive && b.Alive && Time.time < landing)
            {
                float phase = Mathf.InverseLerp(start, landing, Time.time) * sequenceTime;
                head = crown.Position;
                if (phase < mergeTime)
                {
                    DrawMerge(a, offsetA, rotA, head, facing, phase / mergeTime);
                    DrawMerge(b, offsetB, rotB, head, facing, phase / mergeTime);
                }
                else
                {
                    if (!orb)
                    {
                        a.marker.SetActive(false);
                        b.marker.SetActive(false);
                        orb = game.ObjectFactory.AcquirePooledModel(game.AmmoArt, game.ground.transform,
                            "MagnetLightningOrb", "共鸣闪电球", head, facing, .60f);
                    }
                    if (orb)
                    {
                        float fall = Mathf.Clamp01((phase - mergeTime - ignitionTime) / dropTime);
                        float charge = Mathf.Clamp01((phase - mergeTime) / ignitionTime);
                        float height = Mathf.Lerp(.85f, .19f, fall * fall);
                        float turn = 22f + (phase - mergeTime) * 650f;
                        var pose = orb.transform;
                        pose.SetPositionAndRotation(head + Vector3.up * height, facing * Quaternion.Euler(11f, turn, 7f));
                        float size = Mathf.Lerp(.46f, .60f, Mathf.Sin(charge * Mathf.PI * .5f));
                        pose.localScale = new Vector3(1f - .12f * fall, 1f + .19f * fall, 1f - .12f * fall) * size;
                    }
                }
                yield return null;
            }

            if (orb) game.ObjectFactory.ReleasePooledModel("MagnetLightningOrb", orb);
            if (a.marker) a.marker.SetActive(false);
            if (b.marker) b.marker.SetActive(false);
            if (Finished || !a.Alive || !b.Alive) yield break;

            MagneticImpact(a.enemy, crown, Vector3.up, 1.9f);
            float interval = sp.TickInterval > 0f ? sp.TickInterval : .5f;
            float dmgRatio = (sp.PrimaryRatio > 0f ? sp.PrimaryRatio : .20f) / .45f;
            int ticks = Mathf.FloorToInt((until - start + .0001f) / interval);
            for (int i = 0; i < ticks; i++)
            {
                float next = landing + i * interval;
                while (Time.time + .0001f < next && !Finished && a.Alive && b.Alive) yield return null;
                if (Finished || !a.Alive || !b.Alive) yield break;
                if (i > 0) MagneticImpact(a.enemy, crown, Vector3.up, .94f);
                game.Combat.ApplySecondaryHit(a.enemy, a.shot.Damage * dmgRatio, a.shot.SourceFrame);
            }
        }

        static void DrawMerge(Pole pole, Vector3 startOffset, Quaternion startRotation, Vector3 head, Quaternion facing, float t)
        {
            float join = Mathf.SmoothStep(0f, 1f, t);
            float sign = pole.shot.Positive ? 1f : -1f;
            var flare = facing * Vector3.right * (sign * .19f * Mathf.Sin(t * Mathf.PI));
            var offset = Vector3.Lerp(startOffset, Vector3.up * .85f, join) + flare;
            var pose = pole.marker.transform;
            pose.SetPositionAndRotation(head + offset, Quaternion.Slerp(startRotation, facing, join));
            pose.localScale = Vector3.one * Mathf.Lerp(.45f, .24f, join);
        }

        void MagneticImpact(BattleEnemy enemy, MagneticContactSampler.Contact point, Vector3 normal, float size) =>
            game.InstrumentImpacts.Get().Play(game, focusImpact, point.Position, normal, size, enemy, magneticBone: point.Bone);

        void Discharge(Vector3 point, float size)
        {
            var view = game.eyes.transform.position - point;
            game.AmmoArt.Play("MagnetDischarge", point, SpecialAmmoPresentation.OnSurface(view), size, .22f, .34f, 1.5f);
        }

        IEnumerator RunMagneticLine(Pole a, Pole b, SpecialAmmoRow sp)
        {
            var line = game.ObjectFactory.CreateTransientLine(coroutineHost.transform, "磁力线", .09f * a.shot.Area, game.AmmoArt.EnergyStroke);
            int nodes = sp.MaxCount > 2 ? sp.MaxCount : 13;
            line.positionCount = nodes;
            line.numCornerVertices = 2;

            float started = Time.time;
            float baseWireLife = sp.ExtraParam > 0f ? sp.ExtraParam : 2f;
            float until = started + baseWireLife * a.shot.Duration;
            float interval = sp.TickInterval > 0f ? sp.TickInterval : .5f;
            float dmgRatio = (sp.SecondaryRatio > 0f ? sp.SecondaryRatio : .35f) / .45f;

            var ready = cooldownMapPool.Count > 0 ? cooldownMapPool.Pop() : new Dictionary<BattleEnemy, float>(8);
            ready.Clear();
            Vector3 lastFrom = a.Point, lastTo = b.Point;

            try
            {
                while (Time.time < until && !Finished && a.HostAlive && b.HostAlive)
                {
                    Vector3 from = a.LinePoint, to = b.LinePoint;
                    lastFrom = from;
                    lastTo = to;
                    float age = Time.time - started;
                    float flutter = Mathf.PerlinNoise(age * 13.7f, 1.71f);
                    line.startWidth = line.endWidth = (.046f + .047f * flutter) * a.shot.Area;
                    Vector3 axis = (to - from).normalized;
                    Vector3 side = Vector3.Cross(axis, game.eyes.transform.forward);
                    if (side.sqrMagnitude < .001f) side = Vector3.Cross(axis, game.eyes.transform.up);
                    side.Normalize();
                    Vector3 up = Vector3.Cross(axis, side);
                    float span = Vector3.Distance(from, to);
                    float amplitude = Mathf.Min(.14f * a.shot.Area, span * .055f);

                    for (int i = 0; i < nodes; i++)
                    {
                        float t = (float)i / (nodes - 1);
                        float bend = 4f * t * (1f - t) * amplitude;
                        float kink = 2f * Mathf.PerlinNoise(i * 1.37f + 1.2f, age * 12f) - 1f;
                        float drift = Mathf.Sin(i * 1.85f - age * 16f);
                        var stroke = Vector3.Lerp(from, to, t) + bend * (side * (1.45f * kink + .31f * drift) + up * .42f * drift);
                        if (!a.attachedToEnemy && !b.attachedToEnemy)
                            stroke += 4f * t * (1f - t) * (.18f * Vector3.Slerp(a.normal, b.normal, t) +
                                .15f * Mathf.Sin(t * 2f * Mathf.PI) * game.eyes.transform.right);
                        line.SetPosition(i, stroke);
                    }

                    if (game.Playing)
                    {
                        using var scope = PhysicsQueryService.OverlapCapsule(from, to, .12f * a.shot.Area, Enemies);
                        for (int i = 0; i < scope.Count; i++)
                        {
                            var c = scope.Buffer[i];
                            if (!c.TryGetComponent<BattleEnemy>(out var e)) continue;
                            if (ready.TryGetValue(e, out float nextReady) && nextReady > Time.time) continue;
                            ready[e] = Time.time + interval;
                            float along = Mathf.Clamp(Vector3.Dot(c.bounds.center - from, axis), 0f, span);
                            Vector3 hit = from + axis * along;
                            Vector3 view = (game.eyes.transform.position - hit).normalized;
                            var surface = contacts.Sample(e, view, hit);
                            MagneticImpact(e, surface, view, 1.35f);
                            game.Combat.ApplySecondaryHit(e, a.shot.Damage * dmgRatio, a.shot.SourceFrame);
                        }
                    }
                    yield return null;
                }
            }
            finally
            {
                ready.Clear();
                cooldownMapPool.Push(ready);
            }

            if (game.Playing)
            {
                Discharge(lastFrom, .29f);
                Discharge(lastTo, .29f);
            }
            game.ObjectFactory.ReleaseTransient(line.gameObject);
        }

        void DrawPole(Pole pole, bool both)
        {
            float age = Time.time - pole.attachedAt;
            float sign = pole.shot.Positive ? 1f : -1f;
            Vector3 anchor;
            Quaternion rotation;
            if (pole.body)
            {
                var bounds = pole.body.bounds;
                float bob = .045f * Mathf.Sin(age * 3.8f + sign * .45f);
                anchor = new Vector3(bounds.center.x, bounds.max.y + .38f + bob, bounds.center.z);
                if (both)
                {
                    var side = Vector3.ProjectOnPlane(game.eyes.transform.right, Vector3.up).normalized;
                    anchor += side * (sign * .275f);
                }
                rotation = Quaternion.Euler(0f, pole.initialYaw + sign * (18f + age * 112f), 0f);
            }
            else
            {
                anchor = pole.Point + pole.normal * .060f;
                rotation = SpecialAmmoPresentation.OnSurface(pole.normal) * Quaternion.Euler(90f, 0f, 0f);
            }
            float appear = 1f + .15f * Mathf.Exp(-age * 11f) * Mathf.Sin(age * 24f);
            float vanish = Mathf.SmoothStep(0f, 1f, (pole.expires - Time.time) / .16f);
            pole.marker.transform.SetPositionAndRotation(anchor, rotation);
            pole.marker.transform.localScale = Vector3.one * (.45f * appear * vanish);
        }

        public void TickLateUpdate()
        {
            visiblePoles.Clear();
            for (int i = poles.Count - 1; i >= 0; i--)
            {
                var pole = poles[i];
                if (pole.Alive && Time.time <= pole.expires && !Finished)
                {
                    if (pole.enemy && !pole.resonating)
                    {
                        visiblePoles.TryGetValue(pole.enemy, out int mask);
                        visiblePoles[pole.enemy] = mask | (pole.shot.Positive ? 1 : 2);
                    }
                    continue;
                }
                if (pole.marker)
                {
                    if (pole.Alive && game.Playing && !pole.spent) Discharge(pole.Point, .23f);
                    game.ObjectFactory.ReleasePooledModel(pole.modelKey, pole.marker);
                    pole.marker = null;
                }
                poles.RemoveAt(i);
            }

            for (int i = poles.Count - 1; i >= 0; i--)
            {
                var pole = poles[i];
                if (pole.resonating) continue;
                bool both = false;
                if (pole.enemy)
                {
                    int mask = visiblePoles[pole.enemy];
                    int drawn = pole.shot.Positive ? 4 : 8;
                    bool show = (mask & drawn) == 0;
                    if (pole.marker.activeSelf != show) pole.marker.SetActive(show);
                    if (!show) continue;
                    visiblePoles[pole.enemy] = mask | drawn;
                    both = (mask & 3) == 3;
                }
                DrawPole(pole, both);
            }
        }
    }
}
