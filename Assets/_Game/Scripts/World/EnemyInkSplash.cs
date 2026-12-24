using System;
using System.Collections.Generic;
using S.Battle;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Random = UnityEngine.Random;

namespace S.World
{
    // One pooled effect owns the posed shell, small scraps and single ground stain.
    public sealed class EnemyInkSplash : MonoBehaviour
    {
        const int SurfaceLayer = 10;
        const int InkMask = Physics.DefaultRaycastLayers & ~((1 << BattleSession.EnemyLayer) | (1 << BattleSession.PlayerLayer));
        const int Sides = 32;
        const int Stride = Sides + 2;
        const int MaxDrops = 16;
        const int ScrapCount = 5;
        const int ScrapStride = 7;
        const int ScrapStart = MaxDrops * Stride;
        const float ScrapDuration = .5f;
        // Two folded panels and a V-shaped tear. The splash shader culls back faces.
        static readonly int[] ScrapFace = { 0, 1, 2, 2, 1, 3, 2, 3, 5, 2, 5, 4, 5, 3, 6 };
        static readonly int ScrapIndices = ScrapCount * ScrapFace.Length * 2;
        const int MaxPooledSplashes = 24;
        const float InkDelay = .135f;
        const float SpreadTime = 0.13f;
        const float HoldTime = 2.4f;
        const float FadeTime = .96f;
        static readonly int Opacity = Shader.PropertyToID("_Opacity");

        static RaycastHit[] contacts = new RaycastHit[16];
        static readonly Stack<EnemyInkSplash> IdlePool = new Stack<EnemyInkSplash>(MaxPooledSplashes);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetPool() => IdlePool.Clear();

        struct Drop
        {
            public Vector3 start, landing, destination, normal;
            public float flight, travelFraction, height, width;
            public bool attached;
            public Transform receiver;
            public Matrix4x4 bind, previous;
        }

        struct Scrap
        {
            public Vector3 direction;
            public int parent;
            public float distance, rise, length, spin, phase, duration;
        }

        readonly Scrap[] scraps = new Scrap[ScrapCount];
        EnemyRupture shell;
        bool hasShell;
        float burstHeight, flightEnd;
        bool scrapsVisible;

        static readonly Vector2[] Ring = MakeRing();

        static Vector2[] MakeRing()
        {
            var ring = new Vector2[Sides];
            for (int i = 0; i < Sides; i++)
            {
                float angle = i * 2f * Mathf.PI / Sides;
                ring[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            }
            return ring;
        }

        static readonly int[][] Triangles = new int[MaxDrops + 1][];
        static readonly Color32[][] Colours = new Color32[MaxDrops + 1][];
        readonly List<Drop> drops = new List<Drop>(MaxDrops);
        readonly List<Vector3> footprints = new List<Vector3>(MaxDrops * Sides);
        MaterialPropertyBlock properties;
        Mesh mesh;
        MeshRenderer surface;
        Vector3[] vertices;
        float age, settleTime, lifetimeScale, nextDeform;
        BattleSession battle;
        bool receiverHasMoved;

        public static void PrepareScenery(Transform grove)
        {
            var wind = grove.GetComponent<LandscapeTumbleweeds>();
            foreach (var filter in grove.GetComponentsInChildren<MeshFilter>())
            {
                if (!filter.sharedMesh || !filter.TryGetComponent<MeshRenderer>(out _)) continue;
                if (wind && wind.IsRolling(filter)) continue;
                if (filter.TryGetComponent<MeshCollider>(out var existing) && existing.sharedMesh == filter.sharedMesh) continue;
                if (filter.transform.Find("Ink Surface")) continue;
                var proxy = new GameObject("Ink Surface") { layer = SurfaceLayer };
                proxy.transform.SetParent(filter.transform, false);
                var collider = proxy.AddComponent<MeshCollider>();
                collider.excludeLayers = ~0;
                collider.sharedMesh = filter.sharedMesh;
            }
        }

        public static void Prewarm(MeshCollider terrain, Vector3 at, Material material)
        {
            if (!terrain || !material || !terrain.Raycast(new Ray(at + Vector3.up * 32f, Vector3.down), out var ground, 80f))
                return;
            var random = Random.state;
            EnemyInkSplash ink = null;
            var target = RenderTexture.GetTemporary(32, 32, 16);
            try
            {
                CacheTopology(MaxDrops);
                ink = Create(terrain.gameObject.scene, ground.point, Vector3.one, material, null, terrain);
                if (!ink || !ink.mesh) return;
                ink.surface.enabled = false;
                ink.Deform(.3f);
                ink.Deform(1f);
                using var cmd = new CommandBuffer { name = "Pre-render ink splash" };
                var camera = Matrix4x4.TRS(Vector3.up * 3f, Quaternion.Euler(90f, 0f, 0f), Vector3.one);
                var view = Matrix4x4.Scale(new Vector3(1f, 1f, -1f)) * camera.inverse;
                var projection = GL.GetGPUProjectionMatrix(Matrix4x4.Ortho(-1f, 1f, -1f, 1f, .05f, 6f), true);
                cmd.SetRenderTarget(target);
                cmd.ClearRenderTarget(true, true, Color.clear);
                cmd.SetViewProjectionMatrices(view, projection);
                cmd.DrawMesh(ink.mesh, Matrix4x4.identity, material, 0, 0);
                Graphics.ExecuteCommandBuffer(cmd);
            }
            finally
            {
                RenderTexture.ReleaseTemporary(target);
                if (ink) ink.ReleaseToPool();
                Random.state = random;
            }
        }

        public static Vector3 MeasureBody(Transform model, SkinnedMeshRenderer body)
        {
            var meshBounds = body.sharedMesh.bounds;
            var toModel = model.worldToLocalMatrix * body.transform.localToWorldMatrix;
            var bounds = new Bounds(toModel.MultiplyPoint3x4(meshBounds.center), Vector3.zero);
            for (int i = 0; i < 8; i++)
            {
                var signs = new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f);
                bounds.Encapsulate(toModel.MultiplyPoint3x4(meshBounds.center + Vector3.Scale(meshBounds.extents, signs)));
            }
            return bounds.size;
        }

        public static void Spawn(Transform source, Vector3 bodySize, Material material, BattleSession battle = null, MeshCollider terrain = null,
            SkinnedMeshRenderer body = null)
        {
            Create(source.gameObject.scene, source.position, bodySize, material, battle, terrain, body);
        }

        static EnemyInkSplash Acquire(Scene scene, Vector3 position)
        {
            while (IdlePool.Count > 0)
            {
                var reused = IdlePool.Pop();
                if (!reused) continue;
                if (reused.gameObject.scene != scene)
                    SceneManager.MoveGameObjectToScene(reused.gameObject, scene);
                reused.transform.position = position;
                reused.gameObject.SetActive(true);
                return reused;
            }
            var go = new GameObject("Enemy Ink Splash");
            if (go.scene != scene) SceneManager.MoveGameObjectToScene(go, scene);
            go.transform.position = position;
            return go.AddComponent<EnemyInkSplash>();
        }

        void ReleaseToPool()
        {
            battle = null;
            drops.Clear();
            footprints.Clear();
            if (IdlePool.Count >= MaxPooledSplashes)
            {
                Destroy(gameObject);
                return;
            }
            gameObject.SetActive(false);
            IdlePool.Push(this);
        }

        static EnemyInkSplash Create(Scene scene, Vector3 origin, Vector3 bodySize, Material material, BattleSession battle, MeshCollider terrain, SkinnedMeshRenderer body = null)
        {
#if UNITY_EDITOR || BATTLE_FRAME_TRACE
            if (BattleFrameTrace.Mode == "noInk") return null;
            using var trace = new BattleFrameTrace.Span(FrameTask.InkBuild);
#endif
            if (!material || bodySize.sqrMagnitude <= 0f) return null;
            var ray = new Ray(origin + Vector3.up * 2f, Vector3.down);
            RaycastHit ground;
            if (battle) terrain = battle.ground;
            bool found = terrain ? terrain.Raycast(ray, out ground, 8f)
                : Physics.Raycast(ray, out ground, 8f, InkMask, QueryTriggerInteraction.Ignore);
            if (!found) return null;

            var splash = Acquire(scene, ground.point);
            splash.battle = battle;
            // In battle the silhouette collapses at the contact point before the splash.
            splash.burstHeight = Mathf.Abs(bodySize.y) * .42f;
            if (!battle) splash.burstHeight += Mathf.Max(0f, origin.y - ground.point.y);
            float startHeight = battle ? Mathf.Abs(bodySize.y) * .08f : splash.burstHeight;
            splash.Build(ground, bodySize, material, startHeight, body);
            return splash;
        }

        void EnsureMesh()
        {
            if (mesh) return;
            CacheTopology(MaxDrops);
            vertices = new Vector3[ScrapStart + ScrapCount * ScrapStride];
            mesh = new Mesh { name = "Burst scraps, drops and ground stains" };
            mesh.MarkDynamic();
            mesh.vertices = vertices;
            mesh.colors32 = Colours[MaxDrops];
            mesh.SetTriangles(Triangles[MaxDrops], 0, false);

            gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            surface = gameObject.AddComponent<MeshRenderer>();
            surface.shadowCastingMode = ShadowCastingMode.Off;
            surface.receiveShadows = false;
            properties = new MaterialPropertyBlock();
        }

        void Build(RaycastHit ground, Vector3 bodySize, Material material, float startHeight, SkinnedMeshRenderer body)
        {
#if UNITY_EDITOR || BATTLE_FRAME_TRACE
            var inkFootprints = new BattleFrameTrace.Span(FrameTask.InkFootprints);
#endif
            drops.Clear();
            footprints.Clear();
            age = 0f;
            settleTime = 0f;
            nextDeform = 0f;
            receiverHasMoved = false;

            float bodyWidth = Mathf.Abs(bodySize.x);
            float depth = Mathf.Abs(bodySize.z);
            float height = Mathf.Abs(bodySize.y);
            hasShell = body && body.sharedMesh && body.sharedMaterial;
            float radius = .65f * Mathf.Max(bodyWidth, depth) + .20f * Mathf.Min(bodyWidth, depth);
            Vector3 start = Vector3.up * startHeight;
            var palette = ground.collider.GetComponent<LandscapeDayNight>();
            var grove = palette ? palette.ObstacleGroup : null;
            int count = Random.Range(10, 16);
            float angleOffset = Random.value * 2f * Mathf.PI;
            for (int i = 0; i <= count; i++)
            {
                bool central = i == 0;
                float angle = angleOffset + (i + Random.Range(-.4f, .4f)) * 2f * Mathf.PI / count;
                Vector3 direction = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                float distance = central ? 0f : radius * Random.Range(.38f, 1f);
                Vector3 probe = ground.point + direction * distance;
                if (!Project(ground.collider, probe, out var contact)) continue;

                float width = radius * (central ? .35f : Random.Range(.045f, .105f));
                Vector3 destination = contact.point - transform.position + contact.normal * .012f;
                var drop = new Drop
                {
                    start = central ? Vector3.zero : start,
                    destination = destination,
                    flight = central ? 0f : Random.Range(.24f, .49f),
                    height = height * Random.Range(.16f, .50f),
                    travelFraction = 1f,
                    width = width
                };
                if (!central && TraceArc(drop, ground.collider, grove, out var surfaceHit, out float fraction))
                {
                    contact = surfaceHit;
                    drop.travelFraction = fraction;
                    drop.attached = contact.collider != ground.collider;
                    if (drop.attached)
                    {
                        drop.receiver = contact.collider.transform;
                        drop.bind = drop.receiver.worldToLocalMatrix * transform.localToWorldMatrix;
                        drop.previous = drop.receiver.localToWorldMatrix;
                    }
                }
                drop.normal = contact.normal;
                drop.landing = contact.point - transform.position + contact.normal * .012f;
                drops.Add(drop);
                settleTime = Mathf.Max(settleTime, drop.flight * drop.travelFraction + SpreadTime);
                float stretch = central ? 1.08f : Random.Range(1.05f, 1.55f);
                int lobes = central ? Random.Range(3, 5) : 2;
                float fullness = central ? .14f : .035f;
                float lobePhase = Random.value * 2f * Mathf.PI;
                float biasPhase = Random.value * 2f * Mathf.PI;
                Vector3 along = Vector3.ProjectOnPlane(direction, contact.normal);
                if (along.sqrMagnitude < .001f) along = Vector3.ProjectOnPlane(Vector3.up, contact.normal);
                along.Normalize();
                Vector3 across = Vector3.Cross(contact.normal, along);
                for (int k = 0; k < Sides; k++)
                {
                    float theta = k * (2f * Mathf.PI / Sides);
                    float edge = 1f + fullness * (Mathf.Cos(lobes * theta + lobePhase)
                        + .55f * Mathf.Cos((lobes - 1) * theta + biasPhase));
                    Vector3 offset = width * edge * (along * (Ring[k].x * stretch) + across * Ring[k].y);
                    Vector3 rim = contact.point + Vector3.ProjectOnPlane(offset, contact.normal) + contact.normal * .012f;
                    if (central && Project(ground.collider, contact.point + offset, out var edgeHit))
                        rim = edgeHit.point + edgeHit.normal * .012f;
                    if (drop.attached)
                    {
                        float margin = width * 1.8f + .025f;
                        var ray = new Ray(contact.point + offset + contact.normal * margin, -contact.normal);
                        rim = contact.collider.Raycast(ray, out var face, 2f * margin) && Vector3.Dot(face.normal, contact.normal) > .3f
                            ? face.point + face.normal * .012f : contact.point + contact.normal * .012f;
                    }
                    footprints.Add(rim - transform.position);
                }
            }
#if UNITY_EDITOR || BATTLE_FRAME_TRACE
            inkFootprints.Dispose();
#endif
            if (drops.Count == 0)
            {
                ReleaseToPool();
                return;
            }

#if UNITY_EDITOR || BATTLE_FRAME_TRACE
            var inkMesh = new BattleFrameTrace.Span(FrameTask.InkMesh);
#endif
            lifetimeScale = Random.Range(.85f, 1.15f);
            EnsureMesh();
            Array.Clear(vertices, 0, vertices.Length);
            ShowScraps(true);

            var bounds = new Bounds(Vector3.zero, Vector3.zero);
            for (int i = 0; i < footprints.Count; i++) bounds.Encapsulate(footprints[i]);
            for (int i = 0; i < drops.Count; i++)
            {
                var d = drops[i];
                bounds.Encapsulate(d.start);
                bounds.Encapsulate(d.landing + Vector3.up * d.height);
                bounds.Encapsulate(d.start + Vector3.up * d.height);
            }
            bounds.Expand(radius * 1.4f);
            // Reuse the splash phase without drawing more values from the gameplay RNG.
            float size = Mathf.Max(height, .62f * Mathf.Max(bodyWidth, depth));
            if (hasShell)
            {
                shell ??= new EnemyRupture(transform);
                shell.Capture(body, transform, size, angleOffset);
            }
            if (hasShell) settleTime += InkDelay;
            flightEnd = 0f;
            for (int i = 0; i < ScrapCount; i++)
            {
                float phase = angleOffset + i * 2.4f;
                float angle = angleOffset + i * (2f * Mathf.PI / ScrapCount) + .15f * Mathf.Sin(phase);
                var s = new Scrap
                {
                    direction = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)),
                    distance = size * (.74f + .12f * Mathf.Sin(phase)),
                    rise = size * (.40f + .17f * Mathf.Cos(phase)),
                    length = size * (.145f + .032f * Mathf.Cos(phase * 2f)),
                    phase = phase,
                    spin = (i % 2 == 0 ? 1f : -1f) * (390f + 100f * Mathf.Sin(phase)),
                    duration = ScrapDuration - .025f * ((3 * i) % ScrapCount)
                };
                if (hasShell)
                {
                    // Two pairs peel away to either side, the last flap folds into one scrap.
                    s.parent = i / 2;
                    float fan = i == 4 ? 0f : (i % 2 == 0 ? -37f : 37f);
                    s.direction = Quaternion.AngleAxis(fan, Vector3.up) * shell.Direction(s.parent);
                    s.distance *= .63f;
                    s.rise *= .62f;
                }
                float delay = hasShell ? EnemyRupture.Split(s.parent) : 0f;
                flightEnd = Mathf.Max(flightEnd, delay + s.duration);
                scraps[i] = s;
                var extent = Vector3.one * s.length;
                var end = s.direction * s.distance;
                if (hasShell)
                {
                    var pivot = shell.Centre(s.parent, EnemyRupture.End);
                    bounds.Encapsulate(pivot + end + extent + Vector3.up * s.rise);
                    bounds.Encapsulate(pivot + end - extent);
                }
                bounds.Encapsulate(Vector3.Min(Vector3.zero, end) - extent);
                bounds.Encapsulate(Vector3.Max(Vector3.zero, end) + Vector3.up * (burstHeight + s.rise) + extent);
            }
            mesh.bounds = bounds;
#if UNITY_EDITOR || BATTLE_FRAME_TRACE
            inkMesh.Dispose();
            var inkSurface = new BattleFrameTrace.Span(FrameTask.InkSurface);
#endif
            surface.sharedMaterial = material;
            surface.enabled = true;
            properties.SetFloat(Opacity, 1f);
            surface.SetPropertyBlock(properties);
#if UNITY_EDITOR || BATTLE_FRAME_TRACE
            inkSurface.Dispose();
#endif
            Deform(0f);
        }

        static void CacheTopology(int count)
        {
            if (Triangles[count] != null) return;
            var indices = new int[ScrapIndices + count * Sides * 6];
            var colours = new Color32[ScrapStart + ScrapCount * ScrapStride];
            int index = 0;
            for (int i = 0; i < ScrapCount; i++)
            {
                int v = ScrapStart + i * ScrapStride;
                // Reuse the palette's ink highlight on the outside of the fold.
                colours[v + 2] = colours[v + 3] = colours[v + 4] = Color.white;
                for (int j = 0; j < ScrapFace.Length; j += 3)
                {
                    int a = v + ScrapFace[j], b = v + ScrapFace[j + 1], c = v + ScrapFace[j + 2];
                    indices[index++] = a; indices[index++] = b; indices[index++] = c;
                    indices[index++] = a; indices[index++] = c; indices[index++] = b;
                }
            }
            for (int i = 0; i < count; i++)
            {
                int top = i * Stride;
                colours[top] = Color.white;
                for (int k = 0; k < Sides; k++)
                {
                    int a = top + 2 + k, b = top + 2 + (k + 1) % Sides;
                    indices[index++] = top; indices[index++] = a; indices[index++] = b;
                    indices[index++] = top + 1; indices[index++] = b; indices[index++] = a;
                }
            }
            Triangles[count] = indices;
            Colours[count] = colours;
        }

        static Vector3 Arc(Drop d, float t) =>
            Vector3.Lerp(d.start, d.destination, t) + Vector3.up * (4f * d.height * t * (1f - t));

        bool TraceArc(Drop drop, Collider ground, Transform grove, out RaycastHit hit, out float fraction)
        {
            const int segments = 5;
            Vector3 previous = transform.position + drop.start;
            hit = default;
            fraction = 1f;
            for (int step = 1; step <= segments; step++)
            {
                Vector3 next = transform.position + Arc(drop, step / (float)segments);
                Vector3 segment = next - previous;
                float length = segment.magnitude;
                if (length < .0001f) continue;
                var ray = new Ray(previous, segment / length);
                int count;
                while ((count = Physics.RaycastNonAlloc(ray, contacts, length, InkMask, QueryTriggerInteraction.Ignore)) == contacts.Length)
                    Array.Resize(ref contacts, contacts.Length * 2);

                float nearest = float.PositiveInfinity;
                for (int i = 0; i < count; i++)
                {
                    var h = contacts[i];
                    if (h.distance >= nearest) continue;
                    var c = h.collider;
                    if (c != ground && c.gameObject.layer != SurfaceLayer)
                    {
                        if (c.GetComponentInParent<BattleEnemy>() || c.GetComponentInParent<EnemyModelPreview>()) continue;
                        if (grove && c.transform.IsChildOf(grove) && !(c is MeshCollider)) continue;
                        if (!c.GetComponentInParent<Renderer>() && !c.GetComponentInChildren<Renderer>()) continue;
                    }
                    nearest = h.distance;
                    hit = h;
                }
                if (nearest < float.PositiveInfinity)
                {
                    fraction = (step - 1 + nearest / length) / segments;
                    return true;
                }
                previous = next;
            }
            return false;
        }

        static bool Project(Collider ground, Vector3 point, out RaycastHit hit) =>
            ground.Raycast(new Ray(point + Vector3.up * 2f, Vector3.down), out hit, 4f);

        void ShowScraps(bool visible)
        {
            scrapsVisible = visible;
            // Skip the scrap indices once the flight ends, leaving just the original decals.
            int start = visible ? 0 : ScrapIndices;
            mesh.SetSubMesh(0, new SubMeshDescriptor(start, ScrapIndices - start + drops.Count * Sides * 6),
                MeshUpdateFlags.DontRecalculateBounds);
        }

        void DeformScraps(float time)
        {
            if (hasShell && scrapsVisible) shell.Sample(time);
            if (time >= flightEnd)
            {
                if (scrapsVisible) ShowScraps(false);
                return;
            }
            for (int i = 0; i < ScrapCount; i++)
            {
                var s = scraps[i];
                int v = ScrapStart + i * ScrapStride;
                float delay = hasShell ? EnemyRupture.Split(s.parent) : 0f;
                if (time <= delay && hasShell) continue;
                float t = Mathf.Clamp01((time - delay) / s.duration);
                // Quick outward snap, then drag and a loose flutter as the scrap falls.
                float travel = 1f - (1f - t) * (1f - t) * (1f - t);
                if (hasShell) travel *= Mathf.SmoothStep(.22f, 1f, t / .24f);
                float flutter = Mathf.Sin(s.phase + 11f * t);
                Vector3 origin = hasShell ? shell.Centre(s.parent, time)
                    : Vector3.up * burstHeight + s.direction * (.16f * s.distance);
                Vector3 p = origin + s.direction * (s.distance * (hasShell ? 1f : .84f) * travel)
                    + Vector3.up * (4f * s.rise * t * (1f - t) - origin.y * t * t);
                float length = s.length * (1f - Mathf.SmoothStep(0f, 1f, (t - .6f) / .4f));
                if (hasShell)
                {
                    float unfurl = Mathf.SmoothStep(0f, 1f, (time - delay) / .07f);
                    length *= unfurl * Mathf.SmoothStep(1.45f, 1f, t / .52f);
                }
                var rotation = Quaternion.LookRotation(s.direction) *
                    Quaternion.Euler(-32f + s.spin * (.55f * travel + .45f * t), 22f * flutter, s.phase * Mathf.Rad2Deg + 210f * t);
                Vector3 along = rotation * Vector3.forward * length;
                Vector3 across = rotation * Vector3.right * length;
                Vector3 curl = rotation * Vector3.up * (length * (.19f + .09f * flutter));
                vertices[v]     = p - .44f * along - .19f * across + curl;
                vertices[v + 1] = p - .32f * along + .14f * across + curl;
                vertices[v + 2] = p - .26f * across;
                vertices[v + 3] = p + .28f * across;
                vertices[v + 4] = p + .56f * along - .19f * across + curl;
                vertices[v + 5] = p + .22f * along + .07f * across + .35f * curl;
                vertices[v + 6] = p + .41f * along + .30f * across + curl;
            }
        }

        void Deform(float time)
        {
#if UNITY_EDITOR || BATTLE_FRAME_TRACE
            using var trace = new BattleFrameTrace.Span(FrameTask.InkDeform);
#endif
            for (int i = 0; i < drops.Count; i++)
            {
                var d = drops[i];
                int first = i * Stride;
                // Offset the whole footprint sequence until the large pieces lift away.
                float landed = time - d.flight * d.travelFraction - (hasShell ? InkDelay : 0f);
                if (landed < 0f) continue;
                float spread = Mathf.SmoothStep(0f, 1f, landed / SpreadTime);
                vertices[first] = d.landing + d.normal * .006f;
                vertices[first + 1] = d.landing;
                for (int k = 0; k < Sides; k++)
                    vertices[first + 2 + k] = Vector3.Lerp(d.landing, footprints[i * Sides + k], spread);
                if (d.attached)
                {
                    var follow = d.receiver ? transform.worldToLocalMatrix * d.receiver.localToWorldMatrix * d.bind : Matrix4x4.zero;
                    for (int k = 0; k < Stride; ++k)
                        vertices[first + k] = follow.MultiplyPoint3x4(vertices[first + k]);
                }
            }
            DeformScraps(time);
            mesh.SetVertices(vertices, 0, vertices.Length, MeshUpdateFlags.DontRecalculateBounds);
        }

        void Update()
        {
            float previous = age;
            float dt = battle ? battle.EffectDeltaTime : Time.deltaTime;
            if (dt <= 0f) return;
            float speed = hasShell ? EnemyRupture.FragmentSpeed : 1f;
            age += dt * speed;
            bool moved = false;
            for (int i = 0; i < drops.Count; i++)
            {
                var d = drops[i];
                if (!d.attached) continue;
                var matrix = d.receiver ? d.receiver.localToWorldMatrix : Matrix4x4.zero;
                if (d.previous == matrix) continue;
                d.previous = matrix;
                drops[i] = d;
                moved = true;
            }
            float animationEnd = Mathf.Max(settleTime, flightEnd);
            if (moved || (previous < animationEnd && (age >= nextDeform || age >= animationEnd)))
            {
                Deform(age);
                receiverHasMoved |= moved;
                if (receiverHasMoved) mesh.RecalculateBounds();
                nextDeform = age + (hasShell && age < EnemyRupture.End ? 1f / 60f : 1f / 30f);
            }
            // Keep the map stain's hold and fade durations in real effect seconds.
            float settledAge = (age - settleTime) / (lifetimeScale * speed);
            float fade = (settledAge - HoldTime) / FadeTime;
            if (fade <= 0f) return;
            if (fade >= 1f)
            {
                ReleaseToPool();
                return;
            }
            properties.SetFloat(Opacity, 1f - Mathf.SmoothStep(0f, 1f, fade));
            surface.SetPropertyBlock(properties);
        }

        void OnDestroy()
        {
            shell?.Dispose();
            if (mesh) Destroy(mesh);
        }
    }
}
