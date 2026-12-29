using UnityEngine;

namespace S.World
{
    // Keeps the range independent from the tavern's global cel-light band.
    [ExecuteAlways, DisallowMultipleComponent, DefaultExecutionOrder(1000)]
    public sealed class TavernRangeLightingIsolation : MonoBehaviour
    {
        static readonly int LightBand = Shader.PropertyToID("_TavernLightBand");
        Renderer[] renderers;
        MaterialPropertyBlock properties;

        void OnEnable()
        {
            Refresh();
            Apply();
        }

        void OnTransformChildrenChanged() => Refresh();

        void LateUpdate() => Apply();

        void Refresh()
        {
            renderers = GetComponentsInChildren<Renderer>(true);
            properties ??= new MaterialPropertyBlock();
        }

        void Apply()
        {
            if (renderers == null) Refresh();
            foreach (var renderer in renderers)
            {
                if (!renderer) continue;
                renderer.GetPropertyBlock(properties);
                properties.SetFloat(LightBand, 0f);
                renderer.SetPropertyBlock(properties);
            }
        }
    }
}
