using UnityEngine;

namespace S.World
{
    [RequireComponent(typeof(Camera)), DisallowMultipleComponent]
    public sealed class TavernInteriorLighting : MonoBehaviour
    {
        // xyz is the world-space lamp position, w is its coverage radius.
        // The bake and the live shader share this order. Rebuild visibility after moving a fixture.
        public static readonly Vector4[] Fixtures =
        {
            new(-1.5f, 4.85f, -1.1f, 6.4f),
            new(-2.98f, 3.32f, 6.38f, 3.91f),
            new(5.45f, 3.43f, 3.72f, 4.25f),
            new(12.91f, 3.4f, 2.3f, 4.56f),
            new(-.55f, 3.7f, -8.48f, 3.28f),
            new(-3.93f, 8.38f, 7.53f, 4.88f),
            new(5.52f, 8.36f, -1.88f, 5.2f),
            new(-.43f, 8.1f, -7.44f, 4.95f),
            new(-2.076f, 1.6f, -9.07f, 1.85f),
            new(.69f, 1.63f, -8.92f, 1.85f),
            new(-1.91f, 1.62f, -1.88f, 2.06f),
            new(.916f, 1.62f, -1.763f, 2.06f),
            new(-5.32f, 2.53f, -5.12f, 2.6f),
            new(7.28f, 2.39f, 6.77f, 2.45f),
            new(7.28f, 2.39f, 1.76f, 2.45f),
            new(-1.01f, 1.83f, 7.6f, 2.01f),
            new(-5.24f, 1.83f, 7.6f, 2.01f),
            new(4.44f, 3.3f, 8.3f, 3.35f),
            new(13.35f, 2.24f, -2.56f, 2.8f),
            new(13.35f, .895f, 3.74f, 3.24f),
            new(.65f, 2.12f, 7.92f, 2.64f)
        };

        [SerializeField] CubemapArray visibility;
        [SerializeField] Transform roomLights;

        const string Keyword = "TAVERN_INTERIOR";
        static readonly int FixtureId = Shader.PropertyToID("_TavernFixtures");
        static readonly int VisibilityId = Shader.PropertyToID("_TavernVisibility");
        Light[] lights;
        int[] masks;
        bool bound, previousKeyword;
        Texture previousVisibility;

        void Start()
        {
            if (!visibility || visibility.cubemapCount != Fixtures.Length || !roomLights || SystemInfo.graphicsShaderLevel < 46 ||
                !SystemInfo.supportsCubemapArrayTextures)
                return;

            var range = FindFirstObjectByType<TavernRangeLightingIsolation>();
            if (!range) return;
            // Keep the source lamps for character light directions and the legacy fallback.
            // Their additive passes would otherwise reintroduce the overlapping floor spots.
            var all = new System.Collections.Generic.List<Light>();
            roomLights.GetComponentsInChildren(true, all);
            all.AddRange(range.GetComponentsInChildren<Light>(true));
            lights = all.ToArray();
            masks = new int[lights.Length];
        }

        void OnPreCull()
        {
            if (lights == null || bound) return;
            for (int i = 0; i < lights.Length; ++i)
            {
                if (!lights[i]) continue;
                masks[i] = lights[i].cullingMask;
                lights[i].cullingMask = 0;
            }
            previousKeyword = Shader.IsKeywordEnabled(Keyword);
            previousVisibility = Shader.GetGlobalTexture(VisibilityId);
            Shader.SetGlobalVectorArray(FixtureId, Fixtures);
            Shader.SetGlobalTexture(VisibilityId, visibility);
            Shader.EnableKeyword(Keyword);
            bound = true;
        }

        void OnPostRender()
        {
            if (!bound) return;
            if (!previousKeyword) Shader.DisableKeyword(Keyword);
            Shader.SetGlobalTexture(VisibilityId, previousVisibility);
            for (int i = 0; i < lights.Length; ++i)
                if (lights[i]) lights[i].cullingMask = masks[i];
            bound = false;
        }

        void OnDisable() => OnPostRender();
    }
}
