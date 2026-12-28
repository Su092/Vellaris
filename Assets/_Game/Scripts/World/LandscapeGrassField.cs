using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace S.World
{
    [ExecuteAlways, DisallowMultipleComponent, RequireComponent(typeof(MeshFilter), typeof(MeshRenderer), typeof(LandscapePlayArea))]
    public sealed class LandscapeGrassField : MonoBehaviour
    {
        [SerializeField] Mesh tuft;
        [SerializeField] Material grassMaterial;
        [SerializeField] TextAsset plantedLayout;
        [SerializeField] Mesh[] plantedMeshes;
        [SerializeField] int seed = 307;
        [SerializeField, Min(0f), Tooltip("Grass beyond the movement boundary, in metres.")]
        float outerExtension = 16f;
        [SerializeField, Range(0f, 1f)] float coverage = 1f;
        [SerializeField, Range(.1f, 1f)] float bladeScale = 1f;
        const float TileSize = 12f;
        const int BatchSize = 511;
        static readonly int Night = Shader.PropertyToID("_Night");
        static readonly int BrushPoints = Shader.PropertyToID("_BrushPoints");
        static readonly int BrushCount = Shader.PropertyToID("_BrushCount");
        static readonly int BrushBounds = Shader.PropertyToID("_BrushBounds");
        const float BrushSpacing = .18f;
        const float BrushLifetime = .64f;
        const int BrushCapacity = 24; // Covers a full sprint trail. Match _BrushPoints in the shader.

        struct Batch
        {
            public Mesh mesh;
            public Bounds bounds;
            public Matrix4x4[] matrices;
        }

        readonly List<Batch> batches = new List<Batch>();
        readonly Plane[] planes = new Plane[6];
        readonly Vector4[] trail = new Vector4[BrushCapacity];
        readonly Vector4[] brushPoints = new Vector4[BrushCapacity];
        internal readonly GrassForces Forces = new GrassForces();
        int trailHead, trailCount;
        float brushRemainder;
        LandscapePlayArea area;
        MeshRenderer ground;
        MaterialPropertyBlock palette;
        Matrix4x4 lastTransform;
        float lastRadius;
        bool dirty;

        // Baked fields measure the union of tuft footprints on open terrain.
        public float RegionArea { get; private set; }
        public float PlantedArea { get; private set; }

        public void Configure(Mesh mesh, Material grass)
        {
            plantedLayout = null;
            plantedMeshes = null;
            tuft = mesh;
            grassMaterial = grass;
            dirty = true;
        }

        void OnEnable()
        {
            dirty = true;
            area = GetComponent<LandscapePlayArea>();
            ground = GetComponent<MeshRenderer>();
            palette = new MaterialPropertyBlock();
            Camera.onPreCull += Draw;
        }

        void OnDisable()
        {
            Camera.onPreCull -= Draw;
            batches.Clear();
            trailHead = trailCount = 0;
            brushRemainder = 0f;
            Forces.Clear();
        }

        // Sample actual travel at fixed spacing, even when a sprint crosses several points per frame.
        internal void Brush(Vector3 from, Vector3 to, float dt)
        {
            float length = new Vector2(to.x - from.x, to.z - from.z).magnitude;
            if (length < .0001f) return;
            float distance = BrushSpacing - brushRemainder;
            for (; distance <= length; distance += BrushSpacing)
            {
                float t = distance / length;
                Vector3 p = Vector3.Lerp(from, to, t);
                trail[trailHead] = new Vector4(p.x, p.y, p.z, Time.time - (1f - t) * dt);
                trailHead = (trailHead + 1) % BrushCapacity;
                trailCount = Mathf.Min(trailCount + 1, BrushCapacity);
            }
            brushRemainder = BrushSpacing - (distance - length);
        }

        void ApplyBrush()
        {
            float now = Time.time;
            Vector2 min = Vector2.positiveInfinity, max = Vector2.negativeInfinity;
            for (int i = 0; i < trailCount; i++)
            {
                Vector4 p = trail[(trailHead + BrushCapacity - 1 - i) % BrushCapacity];
                float age = (now - p.w) / BrushLifetime;
                if (age >= 1f)
                {
                    trailCount = i;
                    break;
                }
                // Compute the damped rebound once per sample, shared by every grass vertex.
                p.w = Mathf.Sin(age * Mathf.PI * 2.65f) * (1f - age) * (1f - age);
                brushPoints[i] = p;
                var xz = new Vector2(p.x, p.z);
                min = Vector2.Min(min, xz);
                max = Vector2.Max(max, xz);
            }
            palette.SetFloat(BrushCount, trailCount);
            if (trailCount == 0) return;
            palette.SetVectorArray(BrushPoints, brushPoints);
            // Include the shader's one-metre falloff around each contact.
            palette.SetVector(BrushBounds, new Vector4(min.x - 1f, min.y - 1f, max.x + 1f, max.y + 1f));
        }

        void OnValidate() => dirty = true;

        void Rebuild()
        {
            dirty = false;
            lastRadius = area.Radius;
            lastTransform = transform.localToWorldMatrix;
            batches.Clear();
            RegionArea = PlantedArea = 0f;
            if (plantedLayout)
            {
                LoadPlanting();
                return;
            }
            Mesh terrain = GetComponent<MeshFilter>().sharedMesh;
            if (!terrain) return;

            var tiles = new Dictionary<Vector2Int, List<Matrix4x4>>();
            var vertices = terrain.vertices;
            var normals = terrain.normals;
            var normalMatrix = lastTransform.inverse.transpose;
            for (int i = 0; i < vertices.Length; i++)
            {
                vertices[i] = lastTransform.MultiplyPoint3x4(vertices[i]);
                normals[i] = normalMatrix.MultiplyVector(normals[i]).normalized;
            }

            Vector2 centre = area.Centre;
            var indices = terrain.triangles;
            // Use one continuous size field on both sides of the play-area boundary.
            var sizeRandom = new System.Random(seed);
            var sizeOffset = new Vector2(sizeRandom.Next(100, 1000), sizeRandom.Next(100, 1000));
            // The fringe has its own random stream so adjusting it preserves the original field.
            var boundary = area.Boundary;
            PlantBand(false, lastRadius, seed);
            if (boundary == null && outerExtension > 0f)
                PlantBand(true, lastRadius + outerExtension, unchecked(seed + 1));

            void PlantBand(bool outside, float outerRadius, int bandSeed)
            {
                var random = new System.Random(bandSeed);
                float Next() => (float)random.NextDouble();
                for (int i = 0; i < indices.Length; i += 3)
                {
                    int ia = indices[i], ib = indices[i + 1], ic = indices[i + 2];
                    Vector3 a = vertices[ia], b = vertices[ib], c = vertices[ic];
                    Vector3 mid = (a + b + c) / 3f;
                    float midDistance = Vector2.Distance(new Vector2(mid.x, mid.z), centre);
                    float reach = Mathf.Max((a-mid).magnitude, Mathf.Max((b-mid).magnitude, (c-mid).magnitude));
                    if (midDistance - reach > outerRadius || (outside && midDistance + reach < lastRadius)) continue;

                    float slopeArea = .5f * Vector3.Cross(b-a, c-a).magnitude;
                    float noise = Mathf.PerlinNoise(mid.x * .09f, mid.z * .09f);
                    float expected = slopeArea * Mathf.Lerp(1.1f, 2.5f, noise) * coverage;
                    int count = Mathf.FloorToInt(expected + Next());
                    int inside = 0;
                    for (int j = 0; j < count; j++)
                    {
                        float u = Mathf.Sqrt((j + Next()) / count);
                        float v = Next();
                        Vector3 point = (1-u)*a + u*((1-v)*b + v*c);
                        var xz = new Vector2(point.x, point.z);
                        float distance = Vector2.Distance(xz, centre);
                        float clearance = outside ? distance - lastRadius : lastRadius - distance;
                        if (clearance < 0f || distance > outerRadius) continue;
                        if (outside)
                        {
                            float fringe = (outerRadius - distance) / (outerRadius - lastRadius);
                            if (Next() > Mathf.SmoothStep(0f, 1f, fringe * 2f)) continue;
                        }
                        if (boundary != null && !boundary.Contains(xz - centre, .16f)) continue;
                        inside++;
                        // Leave room for the billboard's maximum lateral sweep and the painted line.
                        float patch = Mathf.PerlinNoise(sizeOffset.x + xz.x * .10f, sizeOffset.y + xz.y * .10f);
                        float patchScale = Mathf.SmoothStep(.46f, 1.42f, Mathf.InverseLerp(.22f, .78f, patch));
                        float tuftScale = patchScale + Mathf.Lerp(-.018f, .018f, Next());
                        float scale = Mathf.Min(tuftScale * bladeScale, (clearance - .10f) / .7f);
                        if (scale < .12f) continue;
                        var key = Vector2Int.FloorToInt((xz-centre) / TileSize);
                        if (!tiles.TryGetValue(key, out var tile))
                        {
                            tile = new List<Matrix4x4>();
                            tiles.Add(key, tile);
                        }
                        Vector3 normal = (1-u)*normals[ia] + u*((1-v)*normals[ib] + v*normals[ic]);
                        var rotation = Quaternion.FromToRotation(Vector3.up, normal.normalized);
                        tile.Add(Matrix4x4.TRS(point - Vector3.up*.012f, rotation, Vector3.one*scale));
                    }
                    if (!outside)
                        RegionArea += midDistance + reach <= lastRadius ? slopeArea : slopeArea * inside / Mathf.Max(1, count);
                }
            }

            PlantedArea = RegionArea;
            foreach (var tile in tiles.Values)
            {
                for (int offset = 0; offset < tile.Count; offset += BatchSize)
                {
                    int length = Mathf.Min(tile.Count-offset, BatchSize);
                    var matrices = new Matrix4x4[length];
                    tile.CopyTo(offset, matrices, 0, length);
                    var bounds = new Bounds(matrices[0].GetColumn(3), Vector3.zero);
                    foreach (var matrix in matrices) bounds.Encapsulate((Vector3)matrix.GetColumn(3));
                    bounds.Expand(2f);
                    batches.Add(new Batch { mesh = tuft, matrices = matrices, bounds = bounds });
                }
            }
        }

        // GRP1 stores tile batches in ground-local space. Each point uses 9 bytes:
        // centimetre X/Z, millimetre Y, normal X/Z and uniform scale in hundredths.
        void LoadPlanting()
        {
            using var reader = new System.IO.BinaryReader(new System.IO.MemoryStream(plantedLayout.bytes, false));
            if (reader.ReadInt32() != 0x31505247) throw new System.IO.InvalidDataException("Unknown grass layout");
            RegionArea = reader.ReadSingle();
            PlantedArea = reader.ReadSingle();
            int count = reader.ReadInt32();
            for (int b = 0; b < count; b++)
            {
                int kind = reader.ReadByte();
                int length = reader.ReadUInt16();
                if (length < 1 || length > BatchSize || plantedMeshes == null ||
                    kind >= plantedMeshes.Length || !plantedMeshes[kind])
                    throw new System.IO.InvalidDataException("Invalid grass batch or unassigned mesh");
                var matrices = new Matrix4x4[length];
                var bounds = new Bounds();
                for (int i = 0; i < length; i++)
                {
                    var p = new Vector3(reader.ReadInt16() * .01f, reader.ReadInt16() * .001f, reader.ReadInt16() * .01f);
                    float x = reader.ReadSByte() / 127f, z = reader.ReadSByte() / 127f;
                    var n = new Vector3(x, Mathf.Sqrt(Mathf.Max(0f, 1f - x*x - z*z)), z);
                    float scale = reader.ReadByte() * .01f;
                    matrices[i] = lastTransform * Matrix4x4.TRS(p, Quaternion.FromToRotation(Vector3.up, n), Vector3.one * scale);
                    Vector3 world = matrices[i].GetColumn(3);
                    if (i == 0) bounds.center = world;
                    else bounds.Encapsulate(world);
                }
                bounds.Expand(2.4f * transform.lossyScale.magnitude / 1.73205f);
                batches.Add(new Batch { mesh = plantedMeshes[kind], matrices = matrices, bounds = bounds });
            }
        }

        void Draw(Camera camera)
        {
            if ((!tuft && !plantedLayout) || !grassMaterial || !ground || !area || !ground.enabled ||
                (camera.cullingMask & (1<<gameObject.layer))==0 || camera.cameraType==CameraType.Preview) return;
#if UNITY_EDITOR || BATTLE_FRAME_TRACE
            using var trace = new S.Battle.BattleFrameTrace.Span(S.Battle.FrameTask.GrassSubmit);
#endif
            if (dirty || lastRadius != area.Radius || lastTransform != transform.localToWorldMatrix) Rebuild();
            ground.GetPropertyBlock(palette);
            ApplyBrush();
            Forces.Upload(palette);
            if (!palette.HasFloat(Night)) palette.SetFloat(Night,ground.sharedMaterial.GetFloat(Night));
            var settings = new RenderParams(grassMaterial)
            {
                camera=camera, layer=gameObject.layer, matProps=palette,
                shadowCastingMode=ShadowCastingMode.Off, receiveShadows=false, lightProbeUsage=LightProbeUsage.Off
            };
            GeometryUtility.CalculateFrustumPlanes(camera, planes);
            foreach (var batch in batches)
            {
                if (!GeometryUtility.TestPlanesAABB(planes, batch.bounds)) continue;
                // Map-specific material blends the tips into the ground by 56 m.
                if (plantedLayout && !camera.orthographic &&
                    batch.bounds.SqrDistance(camera.transform.position) > 57f * 57f) continue;
                settings.worldBounds = batch.bounds;
                Graphics.RenderMeshInstanced(settings, batch.mesh, 0, batch.matrices);
            }
        }
    }
}
