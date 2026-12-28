using UnityEngine;

namespace S.Player
{
    // Share the room's geometry and materials, without copying its colliders or scripts.
    [System.Serializable]
    internal sealed class TavernProps
    {
        [SerializeField] MeshFilter cup, tea, book, mug;

        internal Transform Create(Transform body, bool reading, bool tankard)
        {
            var source = reading ? book : tankard ? mug : cup;
            if (!source) return null;
            var pivot = new GameObject(reading ? "Reading" : tankard ? "Tankard" : "Teacup").transform;
            pivot.SetParent(body, false);
            Copy(source, pivot);
            if (source == cup && tea) Copy(tea, pivot);
            return pivot;
        }

        static void Copy(MeshFilter source, Transform pivot)
        {
            var part = new GameObject(source.name);
            part.transform.SetParent(pivot, false);
            part.transform.localScale = source.transform.lossyScale;
            part.AddComponent<MeshFilter>().sharedMesh = source.sharedMesh;
            var renderer = part.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = source.GetComponent<MeshRenderer>().sharedMaterials;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
    }
}
