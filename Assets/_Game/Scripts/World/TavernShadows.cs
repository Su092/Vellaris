using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace S.World
{
    // Directional silhouettes are independent of the coverage of the room lights.
    [RequireComponent(typeof(Camera)), DisallowMultipleComponent]
    public sealed class TavernShadows : MonoBehaviour
    {
        [SerializeField] Shader casterShader;
        [SerializeField, Range(0, .5f)] float strength = .235f;
        [SerializeField, Range(1, 1.5f)] float edgeWidth = 1.45f;

        const string Keyword = "TAVERN_SHADOWS";
        static readonly int Furniture = Shader.PropertyToID("_TavernFurniture");
        static readonly int Moving = Shader.PropertyToID("_TavernMoving");
        static readonly int Settings = Shader.PropertyToID("_TavernShadowParams");
        static readonly int Floor = Shader.PropertyToID("_CasterFloor");

        readonly struct Caster
        {
            public readonly Renderer Renderer;
            public readonly int Parts;

            public Caster(Renderer renderer, Mesh mesh)
            {
                Renderer = renderer;
                Parts = mesh.subMeshCount;
            }
        }

        readonly List<Caster> fixedProps = new();
        readonly List<Caster> actors = new();
        Matrix4x4[] matrices;
        Material material;
        RenderTexture furniture, moving;
        CommandBuffer commands;
        Texture oldFurniture, oldMoving;
        Vector4 oldSettings;
        bool bound, previousKeyword;

        void Initialize()
        {
            commands = new CommandBuffer { name = "Tavern silhouettes" };
            material = new Material(casterShader) { hideFlags = HideFlags.HideAndDontSave };
            int size = Mathf.Min(3072, SystemInfo.maxTextureSize);
            furniture = Map("Tavern furniture", size);
            moving = Map("Tavern actors", size);

            // Visitors, their LODs and the player rig are instantiated during Awake/Start.
            foreach (var root in gameObject.scene.GetRootGameObjects())
            {
                foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                {
                    var skin = r as SkinnedMeshRenderer;
                    if (!skin && !(r is MeshRenderer)) continue;
                    var mesh = skin ? skin.sharedMesh : r.GetComponent<MeshFilter>()?.sharedMesh;
                    if (!mesh || r.name.Contains("Curtain") || r.name.EndsWith("_Far")) continue;
                    var b = r.bounds;
                    if (b.size.x > 9 || b.size.z > 9 || b.size.y > 4.3f || b.max.y < .05f) continue;
                    if ((b.min.y > 3 && b.max.y < 4.45f) || b.min.y > 7.4f) continue;
                    var surface = r.sharedMaterial;
                    if (!surface) continue;
                    var name = surface.shader.name;
                    if (name != "S/Arena/Tavern" && name != "S/Battle/Player Ink" &&
                        name != "S/StartRoom/Archive Crystal Orb") continue;
                    var list = skin || name != "S/Arena/Tavern" ? actors : fixedProps;
                    list.Add(new Caster(r, mesh));
                }
            }
            matrices = new Matrix4x4[fixedProps.Count];
        }

        static RenderTexture Map(string name, int size) =>
            new(size, size, 0, RenderTextureFormat.RHalf, RenderTextureReadWrite.Linear)
            {
                name = name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Point
            };

        static bool Active(Renderer r) => r && r.enabled && !r.forceRenderingOff && r.gameObject.activeInHierarchy;

        bool Changed()
        {
            bool dirty = !furniture.IsCreated();
            for (int i = 0; i < fixedProps.Count; ++i)
            {
                var r = fixedProps[i].Renderer;
                var matrix = Active(r) ? r.localToWorldMatrix : Matrix4x4.zero;
                if (matrices[i] == matrix) continue;
                matrices[i] = matrix;
                dirty = true;
            }
            return dirty;
        }

        void Draw(RenderTexture target, List<Caster> casters)
        {
            if (!target.IsCreated() && !target.Create()) return;
            commands.Clear();
            commands.SetRenderTarget(target);
            commands.ClearRenderTarget(false, true, Color.clear);
            int lastFloor = -1;
            foreach (var caster in casters)
            {
                var r = caster.Renderer;
                if (!Active(r)) continue;
                int floor = r.bounds.center.y >= 4.28f ? 1 : 0;
                if (floor != lastFloor) commands.SetGlobalFloat(Floor, floor);
                lastFloor = floor;
                for (int i = 0; i < caster.Parts; ++i)
                    commands.DrawRenderer(r, material, i, 0);
            }
            Graphics.ExecuteCommandBuffer(commands);
        }

        void OnPreCull()
        {
            if (bound || strength <= 0 || SystemInfo.graphicsShaderLevel < 46 || !casterShader || !casterShader.isSupported ||
                !SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RHalf)) return;
            if (!material) Initialize();
            if (Changed()) Draw(furniture, fixedProps);
            Draw(moving, actors);
            if (!furniture.IsCreated() || !moving.IsCreated()) return;
            previousKeyword = Shader.IsKeywordEnabled(Keyword);
            Shader.EnableKeyword(Keyword);
            oldSettings = Shader.GetGlobalVector(Settings);
            oldFurniture = Shader.GetGlobalTexture(Furniture);
            oldMoving = Shader.GetGlobalTexture(Moving);
            Shader.SetGlobalTexture(Furniture, furniture);
            Shader.SetGlobalTexture(Moving, moving);
            Shader.SetGlobalVector(Settings, new Vector4(furniture.width, strength, edgeWidth, .035f));
            bound = true;
        }

        void OnPostRender()
        {
            if (!bound) return;
            if (!previousKeyword) Shader.DisableKeyword(Keyword);
            Shader.SetGlobalVector(Settings, oldSettings);
            Shader.SetGlobalTexture(Furniture, oldFurniture);
            Shader.SetGlobalTexture(Moving, oldMoving);
            bound = false;
        }

        void OnDisable()
        {
            OnPostRender();
            commands?.Release();
            commands = null;
            fixedProps.Clear();
            actors.Clear();
            Object.Destroy(material);
            Object.Destroy(furniture);
            Object.Destroy(moving);
            material = null;
            furniture = moving = null;
        }
    }
}
