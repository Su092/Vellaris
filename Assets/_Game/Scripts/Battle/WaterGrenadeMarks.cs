using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace S.Battle
{
    // The arena's static heightfield is also its collision mesh. Keep the source
    // triangles rather than approximating slopes with a single tangent plane.
    internal sealed class WaterGrenadeMarks
    {
        // One terrain cache and scratch buffer per battle pool, shared by all bursts.
        internal sealed class Ground
        {
            Mesh source;
            Matrix4x4 world;
            readonly List<Vector3> points = new();
            readonly List<int> indices = new();
            readonly Dictionary<Vector2Int,List<int>> cells = new();
            static int Cell(float value) => Mathf.FloorToInt(value / 8f);
            readonly HashSet<int> nearby = new();
            readonly Vector3[] a = new Vector3[10], b = new Vector3[10];
            readonly List<Vector3> vertices = new(1800);
            readonly List<Vector3> uv = new(1800);
            readonly List<Vector4> timing = new(1800);
            readonly List<Vector4> shapes = new(1800);
            readonly List<int> faces = new(3000);
            readonly System.Random rng = new System.Random();

            public float RandomRange(float lo, float hi) => Mathf.Lerp(lo, hi, (float)rng.NextDouble());

            public void Begin(MeshCollider terrain, Vector3 center, float radius)
            {
                vertices.Clear();
                uv.Clear();
                timing.Clear();
                shapes.Clear();
                faces.Clear();
                nearby.Clear();
                var mesh = terrain.sharedMesh;
                if (!mesh || !mesh.isReadable) return;
                var matrix = terrain.transform.localToWorldMatrix;
                if (source != mesh || world != matrix)
                {
                    source = mesh;
                    world = matrix;
                    mesh.GetVertices(points);
                    mesh.GetTriangles(indices, 0);
                    for (int i = 0; i < points.Count; ++i) points[i] = world.MultiplyPoint3x4(points[i]);
                    cells.Clear();
                    for (int i = 0; i < indices.Count; i += 3)
                    {
                        Vector3 p = points[indices[i]], q = points[indices[i+1]], r = points[indices[i+2]];
                        var bounds = new Bounds(p, Vector3.zero);
                        bounds.Encapsulate(q);
                        bounds.Encapsulate(r);
                        for (int x = Cell(bounds.min.x); x <= Cell(bounds.max.x); ++x)
                        for (int z = Cell(bounds.min.z); z <= Cell(bounds.max.z); ++z)
                        {
                            var key = new Vector2Int(x,z);
                            if (!cells.TryGetValue(key,out var bucket)) cells.Add(key,bucket = new List<int>());
                            bucket.Add(i);
                        }
                    }
                }
                // Query only the cells around this impact, once at spawn.
                for (int x = Cell(center.x-radius); x <= Cell(center.x+radius); ++x)
                for (int z = Cell(center.z-radius); z <= Cell(center.z+radius); ++z)
                    if (cells.TryGetValue(new Vector2Int(x,z),out var bucket)) nearby.UnionWith(bucket);
            }

            static bool Overlap(Vector3 p, Vector3 q, Vector3 r, Vector3 c, float h) =>
                Mathf.Min(p.x, Mathf.Min(q.x, r.x)) <= c.x+h && Mathf.Max(p.x, Mathf.Max(q.x, r.x)) >= c.x-h &&
                Mathf.Min(p.z, Mathf.Min(q.z, r.z)) <= c.z+h && Mathf.Max(p.z, Mathf.Max(q.z, r.z)) >= c.z-h;

            // Clip tiny footprints to their own squares to avoid full-triangle overdraw.
            static int Clip(Vector3[] input, int n, Vector3[] output, int axis, float limit, float sign)
            {
                if (n < 3) return 0;
                int written = 0;
                Vector3 prev = input[n-1];
                float d0 = (prev[axis] - limit) * sign;
                for (int i = 0; i < n; i++)
                {
                    var next = input[i];
                    float d1 = (next[axis] - limit) * sign;
                    if ((d0 < 0f) != (d1 < 0f))
                        output[written++] = Vector3.LerpUnclamped(prev, next, d0 / (d0 - d1));
                    if (d1 >= 0) output[written++] = next;
                    prev = next;
                    d0 = d1;
                }
                return written;
            }

            public float MainExtent { get; private set; }

            public void Stamp(Vector3 center, float radius, float start, float life, bool main)
            {
                // Include the blast crest at 100% even for smaller main marks.
                float h = radius * 1.03f;
                // Freeze one profile per footprint, including across triangle boundaries.
                // The damage ring always uses the unscaled world radius.
                float angle = RandomRange(0f, 2f * Mathf.PI);
                const float minMain = .75f, maxMain = .95f;
                float scale, variation;
                if (main)
                {
                    // Draw the trough and tip separately. A radius near either
                    // limit can no longer erase all the indentations.
                    float trough = RandomRange(minMain, minMain + .035f);
                    float tip = RandomRange(maxMain - .035f, maxMain);
                    scale = (tip + trough) * .5f;
                    variation = (tip - trough) * .5f;
                    MainExtent = radius * tip;
                }
                else
                {
                    scale = .745f * RandomRange(.9f, 1.1f);
                    variation = RandomRange(.67f, 1f);
                }
                var shape = new Vector4(scale, variation, Mathf.Cos(angle), Mathf.Sin(angle));
                var times = new Vector4(start, life, rng.Next(4), main ? 1 : 0);
                foreach (int i in nearby)
                {
                    a[0] = points[indices[i]];
                    a[1] = points[indices[i+1]];
                    a[2] = points[indices[i+2]];
                    if (!Overlap(a[0],a[1],a[2],center,h)) continue;
                    int n = Clip(a,3,b,0,center.x-h,1);
                    n = Clip(b,n,a,0,center.x+h,-1);
                    n = Clip(a,n,b,2,center.z-h,1);
                    n = Clip(b,n,a,2,center.z+h,-1);
                    int first = vertices.Count;
                    for (int j = 0; j < n; j++)
                    {
                        vertices.Add(a[j]);
                        uv.Add((a[j]-center)/radius);
                        timing.Add(times);
                        shapes.Add(shape);
                        if (j < 2) continue;
                        faces.Add(first);
                        faces.Add(first+j-1);
                        faces.Add(first+j);
                    }
                }
            }

            public void Upload(Mesh mesh)
            {
                mesh.Clear();
                mesh.SetVertices(vertices);
                mesh.SetUVs(0,uv);
                mesh.SetUVs(1,timing);
                mesh.SetUVs(2,shapes);
                mesh.SetTriangles(faces,0);
            }
        }

        static readonly int Age = Shader.PropertyToID("_WaterAge");
        static readonly int Atlas = Shader.PropertyToID("_MainTex");
        static readonly int Grey = Shader.PropertyToID("_PorcelainGrey");
        readonly Mesh mesh;
        readonly MeshRenderer renderer;
        readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();
        readonly Ground ground;

        public WaterGrenadeMarks(Transform root, Ground shared)
        {
            ground = shared;
            var obj = new GameObject("Lake ripples and ground drops");
            obj.transform.SetParent(root, false);
            mesh = new Mesh {name="B02 ground contact"};
            mesh.MarkDynamic();
            obj.AddComponent<MeshFilter>().sharedMesh = mesh;
            renderer = obj.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        public void Commit(Material material, Material porcelain)
        {
            renderer.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            ground.Upload(mesh);
            renderer.sharedMaterial = material;
            // Rebind on pool reuse. Sample() uploads this block with the current age.
            properties.Clear();
            if (porcelain)
            {
                if (porcelain.HasTexture(Atlas) && porcelain.GetTexture(Atlas) is Texture atlas)
                    properties.SetTexture(Atlas, atlas);
                if (porcelain.HasFloat(Grey)) properties.SetFloat(Grey, porcelain.GetFloat(Grey));
            }
            BattleImpactSplash.SetDewFinish(properties, airborne: false);
            renderer.enabled = material && mesh.vertexCount != 0;
        }

        public void Sample(float time)
        {
            properties.SetFloat(Age, time);
            renderer.SetPropertyBlock(properties);
        }

        public void Dispose() => Object.Destroy(mesh);
    }
}
