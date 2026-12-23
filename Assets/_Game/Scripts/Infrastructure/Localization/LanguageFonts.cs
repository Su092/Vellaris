using UnityEngine;
using UnityEngine.UI;

namespace S
{
    // Keep the original numeric fonts. Both language families are embedded in the project.
    internal sealed class LanguageFonts : ScriptableObject
    {
        [SerializeField] Font chinese, latin;
        static LanguageFonts asset;
        internal static Font For(GameLanguage language)
        {
            if (!asset) asset = Resources.Load<LanguageFonts>("Localization/Fonts");
            return language == GameLanguage.English ? asset.latin : asset.chinese;
        }

        internal static void Apply(Text label) => label.font = For(Loc.Current);
    }
}
