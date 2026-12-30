using System.Collections;
using System.Collections.Generic;
using S.Battle;
using S.Core;
using S.Core.Balance;
using S.Infrastructure.Content;
using TwinEvent = S.Battle.InstrumentImpact.TwinEvent;
using S.Infrastructure.PhysicsQuery;
using UnityEngine;

namespace S.AppServices.SpecialAmmoServices
{
    internal sealed class MagnetFieldService
    {
        const float OrbitDegreesPerSecond = 120f;
        const float FishScale = .42f * .6f;
        // Offset from the pair's midpoint to the ivory model's local centre in the reference pose.
        static readonly Vector3 IvoryOffset = new Vector3(-.479f, .132f, 0f);
        const float RibbonWidth = .54f;
        const float FullPearlDiameter = .301f;
        const float FinalPearlDiameter = .049f;
        const float FoldTime = .2f;
        const int Enemies = 1 << BattleSession.EnemyLayer;

        sealed class Pole
        {
            public Shot shot;
            public string modelKey;
            public BattleEnemy enemy;
            public int generation;
            public GameObject marker, foldingFish;
            public float foldStart;
            public BoxCollider body;
            public Link activeLink;
            public float fishSince;
            public float expires;
            public bool resonating, attachedToEnemy;
            public bool HostAlive => !attachedToEnemy || (enemy && enemy.SpawnVersion == generation && enemy.Hp > 0f && enemy.isActiveAndEnabled);
            public bool Alive => marker && HostAlive;
            public bool Spent => resonating || activeLink != null || shot.Progress?.MagnetPaired == true;
            public Vector3 LinePoint, Rest;

            // Keep separate damage and visual anchors. Never follow a dead or recycled host.
            public void Refresh()
            {
                if (!attachedToEnemy || !HostAlive) return;
                LinePoint = enemy.Aim;
                if (!body) { Rest = LinePoint + Vector3.up * .235f; return; }
                var bounds = body.bounds;
                Rest = new Vector3(bounds.center.x, bounds.max.y + .55f, bounds.center.z);
            }
        }

        sealed class Link
        {
            public Pole a, b;
            public LineRenderer line;
            public float started, until, interval;
        }

        static readonly int Stroke = Shader.PropertyToID("_ResonanceStroke");
        readonly MaterialPropertyBlock strokeProperties = new MaterialPropertyBlock();
        static readonly int Poles = Shader.PropertyToID("_Poles");
        static readonly int Current = Shader.PropertyToID("_Current");
        readonly MaterialPropertyBlock currentProperties = new MaterialPropertyBlock();
        readonly List<Link> links = new List<Link>();
        readonly BattleSession game;
        readonly MonoBehaviour coroutineHost;
        readonly MagneticContactSampler contacts = new MagneticContactSampler();
        readonly List<Pole> poles = new List<Pole>(16);
        readonly Dictionary<BattleEnemy, int> visiblePoles = new Dictionary<BattleEnemy, int>(16);
        readonly Stack<Dictionary<BattleEnemy, float>> cooldownMapPool = new Stack<Dictionary<BattleEnemy, float>>(4);
        bool positive;

        bool Finished => game.Safe || game.Screen == ScreenState.Defeat || game.Screen == ScreenState.Victory;

        public MagnetFieldService(BattleSession game, MonoBehaviour coroutineHost)
        {
            this.game = game;
            this.coroutineHost = coroutineHost;
        }

        internal bool UpcomingPole => !positive;
        public bool NextPole() => positive = !positive;

        public void Attach(Shot shot, BattleEnemy target, Vector3 point, Vector3 normal)
        {
            game.InstrumentImpacts.Get().PlayTwin(game, TwinEvent.Direct, point, normal, target, null,
                shot.Positive, shot.Positive);
            Shards(point, normal, shot.Positive, false);
            if ((target && target.Hp <= 0f) || shot.Progress?.MagnetPaired == true) return;
            GameDataCatalog.Current.TryGetSpecialAmmo(Part.Magnet, shot.Level, out var sp);

            string label = shot.Positive ? "正极" : "负极";
            string key = shot.Positive ? "TwinIvory" : "TwinInk";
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
                LinePoint = point + normal * .12f,
                Rest = point + normal * .40f + Vector3.up * .235f,
                marker = mark, fishSince = Time.time, attachedToEnemy = target,
                body = target ? target.GetComponent<BoxCollider>() : null,
                expires = Time.time + sp.Duration * shot.Duration
            };
            pole.Refresh();
            DrawPole(pole);
            poles.Add(pole);

            // Prefer an opposite mark on this host, then the closest free opposite mark.
            Pole partner = null;
            float best = sp.EffectRadius * shot.Area;
            for (int i = poles.Count - 2; i >= 0; i--)
            {
                var other = poles[i];
                if (!other.Alive || other.Spent || other.expires <= Time.time || other.shot.Positive == shot.Positive) continue;
                if (target && other.enemy == target) { partner = other; break; }
                other.Refresh();
                float distance = Vector3.Distance(pole.LinePoint, other.LinePoint);
                if (distance <= .05f || distance > best || (distance == best && partner != null)) continue;
                best = distance;
                partner = other;
            }
            if (partner == null) return;

            // A piercing shot can leave more than one mark. Consume the whole flight before
            // the first damage tick can synchronously create another contact.
            if (shot.Progress != null) shot.Progress.MagnetPaired = true;
            if (partner.shot.Progress != null) partner.shot.Progress.MagnetPaired = true;
            if (target && partner.enemy == target)
            {
                pole.resonating = partner.resonating = true;
                coroutineHost.StartCoroutine(RunDualPole(pole, partner, sp));
            }
            else coroutineHost.StartCoroutine(RunMagneticLine(pole, partner, sp));
        }

        IEnumerator RunDualPole(Pole a, Pole b, SpecialAmmoRow sp)
        {
            double start = Time.timeAsDouble;
            const float mergeTime = .65f, ignitionTime = .10f, dropTime = .25f;
            const float sequenceTime = mergeTime + ignitionTime + dropTime;
            double landing = start + sequenceTime;
            // The pair has already been consumed. Keep it alive through landing, even on a last-frame hit.
            a.expires = b.expires = (float)landing;
            var crown = contacts.Sample(a.enemy, Vector3.up, a.enemy.Aim);
            SetLinkedForm(a, false);
            SetLinkedForm(b, false);
            float initialAngle = SwimAngle(Time.time - b.fishSince) + 18f * b.shot.VisualVariant;
            a.marker.SetActive(true);
            b.marker.SetActive(true);
            var skinA = a.marker.GetComponent<MeshRenderer>();
            var skinB = b.marker.GetComponent<MeshRenderer>();
            GameObject orb = null;

            while (!Finished && a.Alive && b.Alive && Time.timeAsDouble + .00001 < landing)
            {
                float phase = (float)(Time.timeAsDouble - start);
                // Keep the orbit above the collider. Only the descent follows the animated contact.
                var head = crown.Position;
                b.Refresh();
                var pivot = b.Rest;
                if (phase < mergeTime)
                {
                    float t = phase / mergeTime;
                    float join = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.68f, 1f, t));
                    float angle = initialAngle + 120f * phase + 642f * t * t;
                    var spin = game.eyes.transform.rotation * Quaternion.AngleAxis(-angle, Vector3.forward);
                    float scale = FishScale * Mathf.Lerp(1f + .095f * Mathf.SmoothStep(0f, 1f, t * 3f), .32f, join);
                    // The two fish take staggered strokes, quickening until the final tuck.
                    float beat = 2f * Mathf.PI * (1.5f * t + .85f * t * t);
                    float drive = Mathf.SmoothStep(0f, 1f, t / .15f) * (1f - join);
                    // One shared radius. The two strokes affect orientation and fins only.
                    var offset = spin * (IvoryOffset * (FishScale * (1f - join)));
                    if (!a.shot.Positive) offset = -offset;
                    DrawTurningFish(a, skinA, pivot + offset, spin, scale, beat, drive);
                    DrawTurningFish(b, skinB, pivot - offset, spin, scale, beat, drive);
                    game.AmmoArt.Brush.Fish(pivot, offset, t, a.shot.Positive);
                    game.AmmoArt.Brush.Fish(pivot, -offset, t, b.shot.Positive);
                }
                else
                {
                    var facing = game.eyes.transform.rotation;
                    if (!orb)
                    {
                        a.marker.SetActive(false);
                        b.marker.SetActive(false);
                        orb = game.ObjectFactory.AcquirePooledModel(game.AmmoArt, game.ground.transform,
                            "TwinResonance", "黑白共鸣球", head, facing, .60f);
                    }
                    if (orb)
                    {
                        float fall = Mathf.Clamp01((phase - mergeTime - ignitionTime) / dropTime);
                        float charge = Mathf.Clamp01((phase - mergeTime) / ignitionTime);
                        var apex = pivot + Vector3.up * Mathf.SmoothStep(0f, .30f, charge);
                        var position = Vector3.Lerp(apex, head + Vector3.up * .19f, fall * fall);
                        float turn = 22f + (phase - mergeTime) * (650f + 95f * a.shot.VisualVariant);
                        var pose = orb.transform;
                        pose.SetPositionAndRotation(position, facing * Quaternion.Euler(11f, turn, 7f));
                        float size = Mathf.Lerp(.18f, .60f, Mathf.Sin(charge * Mathf.PI * .5f));
                        pose.localScale = new Vector3(1f - .12f * fall, 1f + .19f * fall, 1f - .12f * fall) * size;
                        game.AmmoArt.Brush.Drop(position, pose.localScale.y * .53f,
                            (phase - mergeTime) / (ignitionTime + dropTime), fall);
                    }
                }
                yield return null;
            }

            if (orb) game.ObjectFactory.ReleasePooledModel("TwinResonance", orb);
            if (a.marker) a.marker.SetActive(false);
            if (b.marker) b.marker.SetActive(false);
            if (Finished || !a.Alive || !b.Alive) yield break;

            game.AmmoArt.Gusts?.Wave(crown.Position, 2.6f, 1.08f);
            Shards(crown.Position, Vector3.up, true, true);
            game.InstrumentImpacts.Get().PlayTwin(game, TwinEvent.Resonance, crown.Position,
                Vector3.up, a.enemy, crown.Bone, a.shot.Positive, b.shot.Positive);
            game.Combat.Secondary(a.shot, a.enemy, a.shot.FromBase(sp.PrimaryRatio), DamageKind.Magnet,
                reactionDirection: a.enemy.Aim - crown.Position);
        }

        static float SwimAngle(float age) => OrbitDegreesPerSecond * age - 8f * Mathf.Sin(age * (4f * Mathf.PI / 3f));

        void DrawTurningFish(Pole pole, MeshRenderer skin, Vector3 center, Quaternion spin,
            float scale, float beat, float drive)
        {
            float stroke = beat + (pole.shot.Positive ? 0f : 1.7f);
            float sweep = Mathf.Sin(stroke);
            var pose = pole.marker.transform;
            pose.SetPositionAndRotation(center, spin * Quaternion.Euler(11f * drive * sweep,
                180f, 10f * drive * Mathf.Cos(stroke)));
            pose.localScale = Vector3.one * scale;
            if (!skin) return;
            strokeProperties.SetVector(Stroke, new Vector4(drive, stroke, 0f, 0f));
            skin.SetPropertyBlock(strokeProperties);
        }

        void ReleaseFold(Pole pole)
        {
            if (!pole.foldingFish) return;
            game.ObjectFactory.ReleasePooledModel(pole.shot.Positive ? "TwinIvory" : "TwinInk", pole.foldingFish);
            pole.foldingFish = null;
        }

        void SetLinkedForm(Pole pole, bool linked)
        {
            string key = pole.shot.Positive
                ? (linked ? "TwinIvoryBall" : "TwinIvory")
                : (linked ? "TwinInkBall" : "TwinInk");
            if (pole.modelKey == key) return;
            var old = pole.marker;
            var next = game.ObjectFactory.AcquirePooledModel(game.AmmoArt, game.ground.transform,
                key, old.name, pole.Rest, Quaternion.identity, .38f);
            if (!next) return;
            if (linked)
            {
                pole.foldStart = Time.time;
                pole.foldingFish = old;
                old.name = "游鱼收拢";
            }
            else
            {
                ReleaseFold(pole);
                game.ObjectFactory.ReleasePooledModel(pole.modelKey, old);
                pole.fishSince = Time.time;
            }
            pole.marker = next;
            pole.modelKey = key;
        }

        void Shards(Vector3 point, Vector3 normal, bool ivory, bool burst)
        {
            int count = burst ? 7 : 3;
            var surface = SpecialAmmoPresentation.OnSurface(normal);
            for (int i = 0; i < count; i++)
            {
                float angle = i * 2.4f + Time.time;
                var dir = surface * new Vector3(Mathf.Cos(angle), .24f + (i % 3) * .31f, Mathf.Sin(angle));
                bool white = burst ? i % 2 == 0 : ivory;
                game.AmmoArt.Play(white ? "IvoryShard" : "InkShard", point, Quaternion.LookRotation(dir),
                    burst ? .048f : .027f, burst ? .28f : .17f, .65f, 1f,
                    dir * ((burst ? .64f : .32f) * (.72f + .14f * (i % 4))), new Vector3(38f, 0f, 0f));
            }
        }

        IEnumerator RunMagneticLine(Pole a, Pole b, SpecialAmmoRow sp)
        {
            float started = Time.time;
            var line = game.ObjectFactory.AcquirePooledLine(coroutineHost.transform, "磁力线", RibbonWidth * a.shot.Area, game.AmmoArt.TwinLink);
            line.positionCount = Mathf.Max(25, sp.MaxCount);
            float until = started + sp.ExtraParam * a.shot.Duration;
            a.expires = b.expires = until;
            float interval = sp.TickInterval;
            var link = new Link { a = a, b = b, line = line, started = started, until = until, interval = interval };
            a.activeLink = b.activeLink = link;
            links.Add(link);
            float damage = a.shot.FromBase(sp.SecondaryRatio);
            var ready = cooldownMapPool.Count > 0 ? cooldownMapPool.Pop() : new Dictionary<BattleEnemy, float>(8);
            ready.Clear();

            try
            {
                while (Time.time < until && !Finished)
                {
                    a.Refresh();
                    b.Refresh();
                    Vector3 from = a.LinePoint, to = b.LinePoint;
                    float span = Vector3.Distance(from, to);
                    Vector3 axis = (to - from).normalized;
                    if (game.Playing)
                    {
                        using var scope = PhysicsQueryService.OverlapCapsule(from, to, .12f * a.shot.Area, Enemies);
                        for (int i = 0; i < scope.Count; i++)
                        {
                            var c = scope.Buffer[i];
                            if (!c.TryGetComponent<BattleEnemy>(out var e) || e.Hp <= 0f) continue;
                            if (ready.TryGetValue(e, out float nextReady) && nextReady > Time.time) continue;
                            ready[e] = Time.time + interval;
                            float along = Mathf.Clamp(Vector3.Dot(c.bounds.center - from, axis), 0f, span);
                            Vector3 hit = from + axis * along;
                            // The new endpoint already has its direct-hit flash on the first tick.
                            if (e != a.enemy || Time.time > started)
                            {
                                Vector3 view = (game.eyes.transform.position - hit).normalized;
                                var surface = contacts.Sample(e, view, hit);
                                game.InstrumentImpacts.Get().PlayTwin(game, TwinEvent.Link, surface.Position,
                                    view, e, surface.Bone, a.shot.Positive, b.shot.Positive);
                            }
                            game.Combat.Secondary(a.shot, e, damage, DamageKind.Magnet, reactionDirection: e.Aim - hit);
                        }
                    }
                    yield return null;
                }
            }
            finally
            {
                ready.Clear();
                cooldownMapPool.Push(ready);
                links.Remove(link);
                if (line) line.SetPropertyBlock(null);
                game.ObjectFactory.ReleasePooledLine(line);
            }
        }

        static Vector3 RibbonEnd(Pole pole) =>
            pole.marker && pole.marker.activeSelf ? pole.marker.transform.position : pole.Rest;

        static float FoldEnd(float start, float until) => start + Mathf.Min(FoldTime, (until - start) * .5f);

        static float PearlDiameter(float foldedAt, float until)
        {
            float remaining = Mathf.Clamp01((until - Time.time) / Mathf.Max(.001f, until - foldedAt));
            return Mathf.Lerp(FinalPearlDiameter, FullPearlDiameter, remaining);
        }

        void DrawLink(Link link)
        {
            Vector3 from = RibbonEnd(link.a), to = RibbonEnd(link.b);
            float span = Vector3.Distance(from, to);
            float age = Time.time - link.started;
            float fade = Mathf.SmoothStep(.3f, 1f, age / .09f) * Mathf.SmoothStep(0f, 1f, (link.until - Time.time) / .12f);
            var line = link.line;
            currentProperties.SetVector(Current, new Vector4(age, Mathf.Max(.01f, link.interval), span, fade));
            float widthScale = PearlDiameter(FoldEnd(link.started, link.until), link.until) / FullPearlDiameter;
            currentProperties.SetVector(Poles, new Vector4(link.a.shot.Positive ? 1f : 0f, link.b.shot.Positive ? 1f : 0f, RibbonWidth, widthScale));
            line.SetPropertyBlock(currentProperties);
            // A loose arc, tied to the moving beads. The collision capsule still uses LinePoint.
            float spanFactor = Mathf.SmoothStep(0f, 1f, span / 2.4f);
            float sag = spanFactor * (link.a.attachedToEnemy && link.b.attachedToEnemy ? .205f : .105f);
            float amplitude = .105f * spanFactor;
            float phase = age * (6.4f + .9f * link.a.shot.VisualVariant) + .32f * Mathf.Sin(age * 4.5f);
            for (int i = 0; i < line.positionCount; i++)
            {
                float t = (float)i / (line.positionCount - 1);
                float bow = 4f * t * (1f - t);
                float drift = amplitude * Mathf.Sin(t * 7.1f - phase);
                line.SetPosition(i, Vector3.Lerp(from, to, t) + Vector3.up * (bow * (drift - sag)));
            }
        }

        void DrawPole(Pole pole)
        {
            var link = pole.activeLink;
            SetLinkedForm(pole, link != null);
            float age = Time.time - pole.fishSince;
            float appear = Mathf.SmoothStep(.45f, 1f, age / .12f);
            float vanish = Mathf.SmoothStep(0f, 1f, (pole.expires - Time.time) / .18f);
            float fold = 0f;
            var fish = pole.marker;
            if (link != null)
            {
                // Start the pearl inside the turn and let it take over the silhouette.
                float foldedAt = FoldEnd(pole.foldStart, link.until);
                fold = Mathf.InverseLerp(pole.foldStart, foldedAt, Time.time);
                float growth = Mathf.SmoothStep(.025f, 1f, fold);
                var pose = pole.marker.transform;
                float diameter = growth * PearlDiameter(foldedAt, link.until);
                pose.localScale = Vector3.one * (diameter / game.AmmoArt.TwinSphereDiameter);
                // Sway around the visual anchor only. Keep the damage segment fixed.
                float elapsed = Mathf.Max(0f, Time.time - foldedAt);
                float swing = elapsed * 14f + .4f * Mathf.Sin(elapsed * 5f) + (pole.shot.Positive ? 0f : 2.4f);
                float radius = diameter * .20f * Mathf.SmoothStep(0f, 1f, elapsed / .11f);
                pose.position = pole.Rest + radius * (game.eyes.transform.right * Mathf.Sin(swing)
                    + Vector3.up * (.38f * Mathf.Sin(swing * 2f + .6f)));
                if (fold >= 1f) ReleaseFold(pole);
                fish = pole.foldingFish;
                if (!fish) return;
            }
            float angle = SwimAngle(age) + 18f * pole.shot.VisualVariant + 135f * fold * fold;
            var spin = game.eyes.transform.rotation * Quaternion.AngleAxis(-angle, Vector3.forward);
            float tuck = Mathf.SmoothStep(0f, 1f, fold);
            float lift = .024f * Mathf.Sin(age * (4f * Mathf.PI / 3f)) * (1f - tuck);
            float scale = FishScale * appear * vanish * (1f - tuck);
            var offset = spin * (IvoryOffset * (pole.shot.Positive ? scale : -scale));
            fish.transform.SetPositionAndRotation(pole.Rest + Vector3.up * lift + offset,
                spin * Quaternion.Euler(0f, 180f, 0f));
            fish.transform.localScale = Vector3.one * scale;
            if (link != null)
                pole.marker.transform.position = Vector3.Lerp(fish.transform.position, pole.Rest, tuck);
        }

        public void TickLateUpdate()
        {
            visiblePoles.Clear();
            for (int i = poles.Count - 1; i >= 0; i--)
            {
                var pole = poles[i];
                bool linked = pole.activeLink != null;
                bool unusedCopy = !linked && !pole.resonating && pole.Spent;
                if (pole.marker && (linked || pole.HostAlive) && !unusedCopy && Time.time <= pole.expires && !Finished)
                {
                    pole.Refresh();
                    if (pole.enemy && pole.HostAlive && !pole.resonating)
                    {
                        visiblePoles.TryGetValue(pole.enemy, out int mask);
                        if (pole.activeLink != null) mask |= pole.shot.Positive ? 1 : 2;
                        visiblePoles[pole.enemy] = mask;
                    }
                    continue;
                }
                ReleaseFold(pole);
                if (pole.marker)
                {
                    if (pole.resonating && pole.marker.TryGetComponent<MeshRenderer>(out var skin))
                        skin.SetPropertyBlock(null);
                    game.ObjectFactory.ReleasePooledModel(pole.modelKey, pole.marker);
                    pole.marker = null;
                }
                poles.RemoveAt(i);
            }

            for (int i = poles.Count - 1; i >= 0; i--)
            {
                var pole = poles[i];
                if (pole.resonating) continue;
                if (pole.enemy && pole.HostAlive)
                {
                    int mask = visiblePoles[pole.enemy];
                    int drawn = pole.shot.Positive ? 4 : 8;
                    int connected = pole.shot.Positive ? 1 : 2;
                    bool show = (mask & drawn) == 0 && ((mask & connected) == 0 || pole.activeLink != null);
                    if (pole.marker.activeSelf != show) pole.marker.SetActive(show);
                    if (!show)
                    {
                        ReleaseFold(pole);
                        continue;
                    }
                    visiblePoles[pole.enemy] = mask | drawn;
                }
                else if (!pole.marker.activeSelf) pole.marker.SetActive(true);
                DrawPole(pole);
                bool linked = pole.activeLink != null;
                var pose = pole.marker.transform;
                float size = linked ? pose.localScale.x : pose.localScale.x / FishScale;
                game.AmmoArt.Brush.Marker(pose.position, pole.shot.Positive,
                    Time.time - (linked ? pole.activeLink.started : pole.fishSince), size, linked);
            }
            foreach (var link in links) DrawLink(link);
        }
    }
}
