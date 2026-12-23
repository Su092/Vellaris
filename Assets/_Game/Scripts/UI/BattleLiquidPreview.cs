using System.Collections.Generic;
using S.World;
using UnityEngine;
using UnityEngine.UI;

namespace S.UI
{
    // Lives on the test HUD only. Menus instantiated later pick up the current material on enable.
    internal sealed class BattleLiquidPreview : MonoBehaviour
    {
        LandscapeTonePreview preview;
        readonly List<(Image image, Color original)> fills = new();
        Color accent;
        internal Material LiquidMaterial { get; private set; }

        internal void Bind(LandscapeTonePreview source)
        {
            preview = source;
            Refresh();
        }

        // Settings artwork has a painted fill without a separate animated surface.
        internal void RegisterFill(Image image)
        {
            fills.Add((image, image.color));
            ApplyFill(image, image.color);
        }

        void ApplyFill(Image image, Color original)
        {
            image.material = LiquidMaterial;
            // Remove the panel's baked-in rose tint without brightening the text background.
            float light = original.grayscale;
            image.color = LiquidMaterial ? new Color(light, light, light, original.a) : original;
        }

        void LateUpdate() => Refresh();

        void Refresh()
        {
            var next = preview ? preview.LiquidAccent : Color.clear;
            if (accent == next) return;
            accent = next;

            var previous = LiquidMaterial;
            LiquidMaterial = null;
            if (accent != Color.clear)
            {
                Color.RGBToHSV(accent, out float hue, out _, out _);
                LiquidMaterial = new Material(Resources.Load<Shader>("BattleLiquidPreview"));
                LiquidMaterial.SetVector("_LiquidHue", Color.HSVToRGB(hue, 1f, 1f));
            }
            foreach (var surface in GetComponentsInChildren<StartMenuButtonSurface>(true))
                surface.ApplyLiquidMaterial(LiquidMaterial);
            foreach (var fill in fills)
                if (fill.image) ApplyFill(fill.image, fill.original);
            if (previous) Destroy(previous);
        }

        void OnDestroy()
        {
            if (LiquidMaterial) Destroy(LiquidMaterial);
        }
    }
}
