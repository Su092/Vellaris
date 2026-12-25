using UnityEngine;
using UnityEngine.UI;

namespace S
{
    // Keep the original numeric fonts. Both language families are embedded in the project.
    internal sealed class LanguageFonts : ScriptableObject
    {
        [SerializeField] Font chinese, latin, button;
        static LanguageFonts asset;
        static LanguageFonts Fonts => asset ? asset : (asset = Resources.Load<LanguageFonts>("Localization/Fonts"));

        internal static Font For(GameLanguage language) =>
            language == GameLanguage.English ? Fonts.latin : Fonts.chinese;

        internal static void ApplyButton(Text label)
        {
            label.font = Fonts.button;
            label.fontStyle = FontStyle.Normal;
        }

        internal static void Apply(Text label) => label.font = For(Loc.Current);
    }
}
