using System;
using System.Collections.Generic;
using S.Battle;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Random = UnityEngine.Random;

namespace S.World
{
    // One pooled dynamic mesh carries the main stain and the drops from a single burst.
    public sealed class EnemyInkSplash : MonoBehaviour
    {
        const int SurfaceLayer = 10;
        const int InkMask = Physics.DefaultRaycastLayers & ~((1 << BattleSession.EnemyLayer) | (1 << BattleSession.PlayerLayer));
        const int Sides = 32;
        const int Stride = Sides + 2;
        const int MaxDrops = 16;
        const int MaxPooledSplashes = 24;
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
            foreach (var filter in grove.GetComponentsInChildren<MeshFilter>())
            {
                if (!filter.sharedMesh || !filter.TryGetComponent<MeshRenderer>(out _)) continue;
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

        public static void Spawn(Transform source, Vector3 bodySize, Material material, BattleSession battle = null, MeshCollider terrain = null)
        {
            Create(source.gameObject.scene, source.position, bodySize, material, battle, terrain);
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

        static EnemyInkSplash Create(Scene scene, Vector3 origin, Vector3 bodySize, Material material, BattleSession battle, MeshCollider terrain)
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
            float startHeight = battle ? Mathf.Abs(bodySize.y) * .08f
                : Mathf.Max(0f, origin.y - ground.point.y) + Mathf.Abs(bodySize.y) * .42f;
            splash.Build(ground, bodySize, material, startHeight);
            return splash;
        }

        void EnsureMesh()
        {
            if (mesh) return;
            CacheTopology(MaxDrops);
            vertices = new Vector3[MaxDrops * Stride];
            mesh = new Mesh { name = "Burst drops and ground stains" };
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

        void Build(RaycastHit ground, Vector3 bodySize, Material material, float startHeight)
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
            int usedVertices = drops.Count * Stride;
            if (usedVertices < vertices.Length)
                Array.Clear(vertices, usedVertices, vertices.Length - usedVertices);
            mesh.SetSubMesh(0, new SubMeshDescriptor(0, drops.Count * Sides * 6), MeshUpdateFlags.DontRecalculateBounds);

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
            var indices = new int[count * Sides * 6];
            var colours = new Color32[count * Stride];
            int index = 0;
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

        void Deform(float time)
        {
#if UNITY_EDITOR || BATTLE_FRAME_TRACE
            using var trace = new BattleFrameTrace.Span(FrameTask.InkDeform);
#endif
            for (int i = 0; i < drops.Count; i++)
            {
                var d = drops[i];
                int first = i * Stride;
                if (time < d.flight * d.travelFraction)
                {
                    float t = time / d.flight;
                    Vector3 centre = Arc(d, t);
                    Vector3 velocity = (d.destination - d.start + Vector3.up * (4f * d.height * (1f - 2f * t))).normalized;
                    Vector3 side = Vector3.Cross(velocity, Vector3.up).normalized;
                    Vector3 other = Vector3.Cross(velocity, side);
                    vertices[first] = centre + velocity * d.width * .8f;
                    vertices[first + 1] = centre - velocity * d.width * 1.7f;
                    for (int k = 0; k < Sides; k++)
                        vertices[first + 2 + k] = centre + d.width * .50f * (side * Ring[k].x + other * Ring[k].y);
                }
                else
                {
                    float spread = Mathf.SmoothStep(.25f, 1f, (time - d.flight * d.travelFraction) / SpreadTime);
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
            }
            mesh.SetVertices(vertices, 0, vertices.Length, MeshUpdateFlags.DontRecalculateBounds);
        }

        void Update()
        {
            float previous = age;
            float dt = battle ? battle.EffectDeltaTime : Time.deltaTime;
            if (dt <= 0f) return;
            age += dt;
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
            if (moved || (previous < settleTime && (age >= nextDeform || age >= settleTime)))
            {
                Deform(age);
                receiverHasMoved |= moved;
                if (receiverHasMoved) mesh.RecalculateBounds();
                nextDeform = age + 1f / 30f;
            }
            float settledAge = (age - settleTime) / lifetimeScale;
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
            if (mesh) Destroy(mesh);
        }
    }
}
