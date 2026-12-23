using UnityEngine;
using UnityEngine.UI;

namespace S
{
    internal sealed class SettingsTextSize : MonoBehaviour
    {
        // Serialized so Instantiate(label) inherits the original size, not its scaled value.
        [SerializeField] int original, applied, min, max;
        [SerializeField] bool bestFit;
        [SerializeField] int appliedScale;

        internal static int BaseSize(Text label) =>
            label.TryGetComponent<SettingsTextSize>(out var sizing) && sizing.original > 0 && label.fontSize == sizing.applied
                ? sizing.original : label.fontSize;

        internal void Apply(Text label, int scale)
        {
            if (original == 0 || label.fontSize != applied)
            {
                original = label.fontSize;
                if (applied == 0)
                {
                    bestFit = label.resizeTextForBestFit;
                    min = label.resizeTextMinSize;
                    max = label.resizeTextMaxSize;
                }
            }
            else if (scale == appliedScale) return;

            appliedScale = scale;
            applied = Mathf.Max(1, Mathf.RoundToInt(original * scale * .01f));
            label.fontSize = applied;
            bool fit = scale > 100 && (label.verticalOverflow == VerticalWrapMode.Truncate ||
                label.horizontalOverflow == HorizontalWrapMode.Wrap);
            label.resizeTextForBestFit = bestFit || fit;
            label.resizeTextMinSize = bestFit ? Mathf.Min(min, applied) : fit ? original : min;
            label.resizeTextMaxSize = scale == 100 ? max : bestFit
                ? Mathf.Max(label.resizeTextMinSize, Mathf.RoundToInt(max * scale * .01f)) : applied;
        }
    }
}
