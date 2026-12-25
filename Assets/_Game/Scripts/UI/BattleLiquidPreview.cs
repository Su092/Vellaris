using System.Collections.Generic;
using S.World;
using UnityEngine;
using UnityEngine.UI;

namespace S.UI
{
    // One material per battle HUD. Menus instantiated later pick it up on enable.
    internal sealed class BattleLiquidPreview : MonoBehaviour
    {
        LandscapeTonePreview preview;
        LandscapeDaylight daylight;
        readonly List<(Image image, Color original)> fills = new();
        readonly List<(Graphic label, Color original)> inks = new();
        Color accent;
        float hue;
        internal Material LiquidMaterial { get; private set; }

        internal void Bind(LandscapeDaylight map, LandscapeTonePreview tonePreview)
        {
            daylight = map;
            preview = tonePreview;
            Refresh();
        }

        internal static void BeforeOpen(Component owner)
        {
            if (owner.GetComponentInParent<BattleLiquidPreview>(true) is { } palette)
                palette.Refresh();
        }

        // Settings and settlement panels have painted fills without a separate animated surface.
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

        internal void RegisterInk(Graphic label)
        {
            inks.Add((label, label.color));
            ApplyInk(label, label.color);
        }

        void ApplyInk(Graphic label, Color original)
        {
            var ink = original;
            if (LiquidMaterial)
            {
                // Match the scene hue without making gold or mint too pale on a light button.
                Color.RGBToHSV(original, out _, out float saturation, out float value);
                ink = Color.HSVToRGB(hue, saturation, value);
                if (ink.grayscale > original.grayscale) ink *= original.grayscale / ink.grayscale;
            }
            // Preserve opacity independently of the scene hue.
            ink.a = label.color.a;
            label.color = ink;
        }

        void Refresh()
        {
            var next = preview ? preview.LiquidAccent : LandscapeDaylight.LiquidAccentFor(daylight);
            if (accent == next) return;
            accent = next;

            var previous = LiquidMaterial;
            LiquidMaterial = null;
            if (accent != Color.clear)
            {
                Color.RGBToHSV(accent, out hue, out _, out _);
                LiquidMaterial = new Material(Resources.Load<Shader>("BattleLiquidPreview"));
                LiquidMaterial.SetVector("_LiquidHue", Color.HSVToRGB(hue, 1f, 1f));
            }
            foreach (var surface in GetComponentsInChildren<StartMenuButtonSurface>(true))
                surface.ApplyLiquidMaterial(LiquidMaterial);
            foreach (var fill in fills)
                if (fill.image) ApplyFill(fill.image, fill.original);
            foreach (var ink in inks)
                if (ink.label) ApplyInk(ink.label, ink.original);
            if (previous) Destroy(previous);
        }

        void OnDestroy()
        {
            if (LiquidMaterial) Destroy(LiquidMaterial);
        }
    }
}
