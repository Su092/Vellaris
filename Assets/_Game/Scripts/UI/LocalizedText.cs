using UnityEngine;
using UnityEngine.UI;

namespace S
{
    // Bind by stable key, never by the current text. Hidden prefab instances catch up on enable.
    [DisallowMultipleComponent, RequireComponent(typeof(Text))]
    internal sealed class LocalizedText : MonoBehaviour
    {
        [SerializeField] string key;
        [SerializeField] bool buttonFont;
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
            if (buttonFont) LanguageFonts.ApplyButton(label);
            else LanguageFonts.Apply(label);
            label.text = Loc.T(key);
        }

        internal static void Bind(Text label, string id, bool buttonFont = false)
        {
            if (!label.TryGetComponent(out LocalizedText binding))
                binding = label.gameObject.AddComponent<LocalizedText>();
            binding.key = id;
            binding.buttonFont = buttonFont;
            binding.Refresh();
        }

        internal static void Bind(Transform root, string path, string id) =>
            Bind(root.Find(path).GetComponent<Text>(), id);

        internal static void Button(Button button, string id) =>
            Bind(button.GetComponentInChildren<Text>(true), id, buttonFont: true);
    }
}
