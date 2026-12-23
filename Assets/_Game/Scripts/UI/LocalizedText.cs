using UnityEngine;
using UnityEngine.UI;

namespace S
{
    // Bind by stable key, never by the current text. Hidden prefab instances catch up on enable.
    [DisallowMultipleComponent, RequireComponent(typeof(Text))]
    internal sealed class LocalizedText : MonoBehaviour
    {
        [SerializeField] string key;
        [SerializeField] Image lettering;
        Text label;

        void OnEnable()
        {
            Loc.Changed += Refresh;
            Refresh();
        }

        void OnDisable() => Loc.Changed -= Refresh;

        void Refresh()
        {
            if (string.IsNullOrEmpty(key)) return;
            if (!label) label = GetComponent<Text>();
            Draw(label, key, lettering);
        }

        internal static void Bind(Text label, string id, Image art = null)
        {
            if (!label.TryGetComponent(out LocalizedText binding))
                binding = label.gameObject.AddComponent<LocalizedText>();
            binding.key = id;
            binding.lettering = art;
            binding.Refresh();
        }

        internal static void Bind(Transform root, string path, string id) =>
            Bind(root.Find(path).GetComponent<Text>(), id);

        internal static void Button(Button button, string id)
        {
            var image = button.transform.Find("Lettering");
            var text = button.GetComponentInChildren<Text>(true);
            if (image && text.resizeTextForBestFit)
                text.fontSize = text.resizeTextMaxSize = 46;
            Bind(text, id, image ? image.GetComponent<Image>() : null);
        }

        // For baked captions without a Text sibling, reuse the sprite's position and hit target.
        internal static void Art(Image image, string id, int size, Color? tint = null)
        {
            var existing = image.transform.Find("Translation");
            Text text;
            if (existing) text = existing.GetComponent<Text>();
            else
            {
                text = new GameObject("Translation", typeof(RectTransform)).AddComponent<Text>();
                var rect = text.rectTransform;
                rect.SetParent(image.transform, false);
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                text.alignment = TextAnchor.MiddleCenter;
                text.raycastTarget = false;
                text.color = tint ?? image.color;
                text.fontSize = text.resizeTextMaxSize = size;
                text.resizeTextMinSize = Mathf.Max(12, size / 2);
                text.resizeTextForBestFit = true;
            }
            Bind(text, id, image);
        }

        internal static void Draw(Text label, string id, Image art = null)
        {
            LanguageFonts.Apply(label);
            label.text = Loc.T(id);
            if (!art) return;
            bool original = Loc.Current == GameLanguage.Simplified;
            var color = art.color;
            color.a = original ? 1f : 0f;
            art.color = color;
            label.enabled = !original;
        }
    }
}
