using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace S.World.Editor
{
    public static class TavernVisibilityBake
    {
        public const string Path = "Assets/_Game/Res/Texture/Tavern/Shared/Tavern_Texture_Visibility.asset";
        const int Size = 256;

        [MenuItem("Tools/Tavern/Rebuild interior visibility")]
        public static void Bake()
        {
            var scene = SceneManager.GetActiveScene();
            if (Application.isPlaying || scene.name != "StartRoom_Scene_Interior")
                throw new System.InvalidOperationException("Open StartRoom_Scene_Interior in Edit Mode first.");

            var shader = Shader.Find("Hidden/Tavern/BakeVisibility");
            if (!shader) throw new System.InvalidOperationException("Missing visibility shader.");
            var lights = TavernInteriorLighting.Fixtures;
            var maps = new CubemapArray(Size, lights.Length, TextureFormat.RHalf, false, true)
            {
                name = "Tavern_Texture_Visibility", filterMode = FilterMode.Point
            };
            var camera = new GameObject("Tavern visibility bake", typeof(Camera)).GetComponent<Camera>();
            camera.gameObject.hideFlags = HideFlags.HideAndDontSave;
            camera.enabled = false;
            camera.scene = scene;
            camera.farClipPlane = 18;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(22, 22, 22);
            camera.SetReplacementShader(shader, "");
            var cube = new RenderTexture(Size, Size, 24, RenderTextureFormat.RHalf)
                { dimension = TextureDimension.Cube };
            var readback = new Texture2D(Size, Size, TextureFormat.RHalf, false, true);
            var previous = RenderTexture.active;
            // Bake room boundaries only. Furniture and characters cast independently at runtime.
            var hidden = new System.Collections.Generic.List<Renderer>();
            try
            {
                foreach (var root in scene.GetRootGameObjects())
                foreach (var r in root.GetComponentsInChildren<Renderer>())
                {
                    if (r.forceRenderingOff) continue;
                    var size = r.bounds.size;
                    if (r is MeshRenderer && (size.x > 9 || size.z > 9 || r.name == "Parlor" || r.name == "Hearth")) continue;
                    hidden.Add(r);
                    r.forceRenderingOff = true;
                }
                cube.Create();
                for (int i = 0; i < lights.Length; ++i)
                {
                    camera.transform.position = lights[i];
                    camera.nearClipPlane = i < 8 ? .24f : i == 19 ? .055f : .16f;
                    if (!camera.RenderToCubemap(cube))
                        throw new System.InvalidOperationException("Cubemap render failed for lamp " + i);
                    for (int face = 0; face < 6; ++face)
                    {
                        Graphics.SetRenderTarget(cube, 0, (CubemapFace)face);
                        readback.ReadPixels(new Rect(0, 0, Size, Size), 0, 0, false);
                        maps.SetPixelData(readback.GetRawTextureData<ushort>(), 0, (CubemapFace)face, i);
                    }
                }
                maps.Apply(false, true);
                var existing = AssetDatabase.LoadAssetAtPath<CubemapArray>(Path);
                if (existing)
                {
                    EditorUtility.CopySerialized(maps, existing);
                    EditorUtility.SetDirty(existing);
                }
                else AssetDatabase.CreateAsset(maps, Path);
                AssetDatabase.SaveAssets();
            }
            finally
            {
                foreach (var r in hidden) if (r) r.forceRenderingOff = false;
                RenderTexture.active = previous;
                Object.DestroyImmediate(readback);
                Object.DestroyImmediate(cube);
                Object.DestroyImmediate(camera.gameObject);
                if (!EditorUtility.IsPersistent(maps)) Object.DestroyImmediate(maps);
            }
        }
    }
}
