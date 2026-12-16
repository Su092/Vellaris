using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace S.World
{
    /// <summary>Projects the static grove along the arena sun, retaining each caster's palette origin.</summary>
    [ExecuteAlways, DisallowMultipleComponent, RequireComponent(typeof(Light))]
    public sealed class LandscapeShadowLight : MonoBehaviour
    {
        [SerializeField] MeshRenderer ground;
        [SerializeField] Transform grove;
        [SerializeField] Shader stampShader;
        // Optional indoor geometry uses the same atlas without joining the grove's material swap.
        [SerializeField] Transform interior;
        [SerializeField] MeshRenderer[] interiorFloors = System.Array.Empty<MeshRenderer>();

        const int Resolution = 2048;
        const int TileSize = 256;
        const int SamplesPerAxis = 4;
        const int TileCount = Resolution / TileSize;
        static readonly int Tile = Shader.PropertyToID("_ArenaShadowTile");
        static readonly int TileSource = Shader.PropertyToID("_ArenaShadowTileSource");
        static readonly int SampleOffset = Shader.PropertyToID("_ArenaShadowSampleOffset");
        static readonly int Map = Shader.PropertyToID("_ArenaShadowMap");
        static readonly int ProjectionRect = Shader.PropertyToID("_ArenaShadowRect");
        static readonly int Ray = Shader.PropertyToID("_ArenaShadowRay");
        static readonly int Height = Shader.PropertyToID("_ArenaShadowHeight");
        static readonly int Radii = Shader.PropertyToID("_ArenaShadowRadii");
        static readonly int Active = Shader.PropertyToID("_ArenaShadowEnabled");

        MaterialPropertyBlock receiver;
        RenderTexture atlas;
        Material stamp;
        MeshRenderer paletteSource;
        Light sun;
        // World-space rotation authored for the day, night and walk-test scenes.
        static readonly Quaternion SunRotation = Quaternion.LookRotation(new Vector3(.55f, -.82f, .4f));
        Matrix4x4 groveMatrix, interiorMatrix;
        Vector4 mappedRect;
        Vector2 previousRadii;
        bool needsRefresh = true;
        bool installed;

        public void Configure(MeshRenderer surface, Transform obstacles, Shader projector)
        {
            ground = surface;
            grove = obstacles;
            stampShader = projector;
            RefreshCasters();
            Apply();
        }

        // Call after editing meshes or individual transforms in the static grove.
        public void RefreshCasters() => needsRefresh = true;

        void LockSunRotation()
        {
            if (!transform.rotation.Equals(SunRotation))
                transform.rotation = SunRotation;
        }

        void OnEnable()
        {
            LockSunRotation();
            RefreshCasters();
        }
        void OnValidate() => RefreshCasters();
        void LateUpdate() => Apply();

        void Apply()
        {
            LockSunRotation();
            if (!ground || !grove || !stampShader) return;
            if (!sun) sun = GetComponent<Light>();
            Vector3 direction = transform.forward;
            if (!sun.enabled || sun.type != LightType.Directional)
            {
                ClearReceiver();
                return;
            }

            bool redraw = needsRefresh || !atlas || !atlas.IsCreated()
                || groveMatrix != grove.localToWorldMatrix
                || (interior && interiorMatrix != interior.localToWorldMatrix);
            if (redraw)
            {
                Vector2 slope = new Vector2(direction.x, direction.z) / -direction.y;
                if (!RenderCasters(slope))
                {
                    ClearReceiver();
                    return;
                }
                groveMatrix = grove.localToWorldMatrix;
                if (interior) interiorMatrix = interior.localToWorldMatrix;
                needsRefresh = false;
            }

            Material palette = paletteSource ? paletteSource.sharedMaterial : null;
            if (!palette) return;
            Vector2 radii = new Vector2(palette.GetFloat("_NearRadius"),palette.GetFloat("_FarRadius"));
            if (installed && !redraw && radii == previousRadii) return;
            receiver ??= new MaterialPropertyBlock();
            BindShadow(ground, direction, radii);
            foreach (var floor in interiorFloors)
                if (floor) BindShadow(floor, direction, radii);
            previousRadii = radii;
            installed = true;
        }

        void BindShadow(MeshRenderer surface, Vector3 direction, Vector2 radii)
        {
            surface.GetPropertyBlock(receiver);
            receiver.SetTexture(Map,atlas);
            receiver.SetVector(ProjectionRect,mappedRect);
            receiver.SetVector(Ray,new Vector4(direction.x / -direction.y,direction.z / -direction.y,0,0));
            receiver.SetVector(Radii,new Vector4(radii.x,radii.y,0,0));
            receiver.SetFloat(Active,1);
            surface.SetPropertyBlock(receiver);
        }

        struct CasterMesh
        {
            public Mesh mesh;
            public Matrix4x4 matrix;
            public Rect footprint;
        }

        bool RenderCasters(Vector2 slope)
        {
            var renderers = new List<MeshRenderer>();
            grove.GetComponentsInChildren(renderers);
            int groveCount = renderers.Count;
            if (interior) renderers.AddRange(interior.GetComponentsInChildren<MeshRenderer>());
            Vector2 low = Vector2.one * float.PositiveInfinity;
            Vector2 high = Vector2.one * float.NegativeInfinity;
            float bottom = float.PositiveInfinity, top = float.NegativeInfinity;
            var casters = new List<CasterMesh>(renderers.Count);
            paletteSource = null;
            for (int i = 0; i < renderers.Count; ++i)
            {
                var caster = renderers[i];
                if (i >= groveCount && System.Array.IndexOf(interiorFloors, caster) >= 0) continue;
                if (!caster.enabled || !caster.TryGetComponent<MeshFilter>(out var filter) || !filter.sharedMesh) continue;
                if (i < groveCount) paletteSource = caster;
                Bounds b = caster.bounds;
                Vector2 center = new Vector2(b.center.x,b.center.z) + b.center.y * slope;
                Vector2 extent = new Vector2(b.extents.x,b.extents.z)
                    + b.extents.y * new Vector2(Mathf.Abs(slope.x),Mathf.Abs(slope.y));
                casters.Add(new CasterMesh
                {
                    mesh = filter.sharedMesh,
                    matrix = caster.localToWorldMatrix,
                    footprint = Rect.MinMaxRect(center.x-extent.x,center.y-extent.y,center.x+extent.x,center.y+extent.y)
                });
                low = Vector2.Min(low,center-extent);
                high = Vector2.Max(high,center+extent);
                bottom = Mathf.Min(bottom,b.min.y);
                top = Mathf.Max(top,b.max.y);
            }
            if (!paletteSource) return false;

            low -= Vector2.one;
            high += Vector2.one;
            mappedRect = new Vector4(low.x,low.y,1f/(high.x-low.x),1f/(high.y-low.y));
            if (!atlas)
            {
                atlas = new RenderTexture(Resolution,Resolution,0,RenderTextureFormat.ARGBHalf,RenderTextureReadWrite.Linear)
                {
                    name = "Arena caster positions", hideFlags = HideFlags.HideAndDontSave,
                    wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear,
                    useMipMap = true, autoGenerateMips = false, anisoLevel = 4
                };
            }
            if (!atlas.IsCreated() && !atlas.Create()) return false;
            if (!stamp) stamp = new Material(stampShader) { hideFlags = HideFlags.HideAndDontSave };
            stamp.SetVector(Ray,new Vector4(slope.x,slope.y,0,0));
            stamp.SetVector(Height,new Vector4(bottom-1,1f/(top-bottom+2),0,0));

            // Resolve one supersampled tile at a time. Only the resolved atlas survives a refresh.
            int sampleSize = TileSize * SamplesPerAxis;
            RenderTexture sample = RenderTexture.GetTemporary(sampleSize,sampleSize,24,
                RenderTextureFormat.ARGBHalf,RenderTextureReadWrite.Linear);
            sample.filterMode = FilterMode.Bilinear;
            sample.wrapMode = TextureWrapMode.Clamp;
            try
            {
                using var commands = new CommandBuffer { name = "Resolve arena shadow coverage" };
                commands.SetRenderTarget(atlas);
                commands.ClearRenderTarget(false,true,Color.clear);
                var draw = new MaterialPropertyBlock();
                var resolve = new MaterialPropertyBlock();
                resolve.SetTexture(TileSource,sample);
                resolve.SetFloat(SampleOffset,1f/sampleSize);
                Vector2 size = (high-low)/TileCount;
                for (int y=0; y<TileCount; ++y)
                for (int x=0; x<TileCount; ++x)
                {
                    var bounds = new Rect(low + Vector2.Scale(new Vector2(x,y),size),size);
                    draw.SetVector(ProjectionRect,new Vector4(bounds.xMin,bounds.yMin,1f/size.x,1f/size.y));
                    bool populated = false;
                    foreach (var caster in casters)
                    {
                        if (!bounds.Overlaps(caster.footprint)) continue;
                        if (!populated)
                        {
                            commands.SetRenderTarget(sample);
                            commands.ClearRenderTarget(true,true,Color.clear);
                            populated = true;
                        }
                        for (int sub=0; sub<caster.mesh.subMeshCount; ++sub)
                            commands.DrawMesh(caster.mesh,caster.matrix,stamp,sub,0,draw);
                    }
                    if (!populated) continue;
                    resolve.SetVector(Tile,new Vector4(x,y,1,1)/TileCount);
                    commands.SetRenderTarget(atlas,RenderBufferLoadAction.Load,RenderBufferStoreAction.Store);
                    commands.DrawProcedural(Matrix4x4.identity,stamp,1,MeshTopology.Triangles,6,1,resolve);
                }
                commands.GenerateMips(atlas);
                Graphics.ExecuteCommandBuffer(commands);
            }
            finally
            {
                RenderTexture.ReleaseTemporary(sample);
            }
            return true;
        }

        void ClearReceiver()
        {
            if (!installed) return;
            if (ground) ClearShadow(ground);
            foreach (var floor in interiorFloors)
                if (floor) ClearShadow(floor);
            installed = false;
        }

        void ClearShadow(MeshRenderer surface)
        {
            surface.GetPropertyBlock(receiver);
            receiver.SetFloat(Active,0);
            receiver.SetTexture(Map,Texture2D.blackTexture);
            surface.SetPropertyBlock(receiver);
        }

        void OnDisable()
        {
            ClearReceiver();
            if (atlas) atlas.Release();
            if (Application.isPlaying)
            {
                if (atlas) Destroy(atlas);
                if (stamp) Destroy(stamp);
            }
            else
            {
                if (atlas) DestroyImmediate(atlas);
                if (stamp) DestroyImmediate(stamp);
            }
            atlas = null;
            stamp = null;
        }
    }
}
