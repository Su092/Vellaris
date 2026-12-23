#if UNITY_6000_6
using UnityEngine;
using UnityEngine.UI;

namespace S.UI
{
    // uGUI 2.6 clears the registry after assemblies load, even for buttons that
    // remain enabled in Prefab Mode. Their OnDisable still uses the old indices.
    // Derive only to access the protected registry without reflection.
    internal abstract class PrefabStageSelectableFix : Selectable
    {
        static Selectable[] previous;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void CaptureRegistry()
        {
            previous = allSelectableCount > 0 ? allSelectablesArray : null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSplashScreen)]
        static void RestoreRegistry()
        {
            var entries = previous;
            previous = null;
            if (entries == null || allSelectableCount != 0) return;

            // Keep the exact order. Each surviving Selectable retains its index.
            foreach (var entry in entries)
                if (!entry || !entry.isActiveAndEnabled) return;

            s_Selectables = entries;
            s_SelectableCount = entries.Length;
        }
    }
}
#endif
