using S.Core;
using S.Core.Balance;
using UnityEngine;
using UnityEngine.UI;

namespace S.Battle.UI
{
    public struct PartDisplayInfo
    {
        public PartRarity Rarity;
        public PartScope Scope;
        public string Tag;
        public string Description;
        public PartDisplayInfo(PartRarity rarity, PartScope scope, string tag, string description)
        {
            Rarity = rarity;
            Scope = scope;
            Tag = tag;
            Description = description;
        }
    }

    internal interface IPartVisualProvider
    {
        Sprite IconFor(Part part);
        Sprite FrameFor(Part part);
        Material CardWash { get; }
        ColorBlock CardButtonColors { get; }
        float SelectionDuration { get; }
    }

    internal static class PartVisualLibrary
    {
        // The test selection follows scene changes, independent of the player's save slot.
        internal static bool CrayonIcons { get; private set; }
        static bool ShortcutAvailable => System.Array.IndexOf(GameSettings.Current.keys, KeyCode.F8) < 0;
        internal static bool IconShortcutPressed => Input.GetKeyDown(KeyCode.F8) && ShortcutAvailable;
        internal static string IconStyleKey => CrayonIcons ? "room.iconsCrayon" : "room.iconsSticker";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetIconStyle() => CrayonIcons = false;

        internal static void ToggleIconStyle() => CrayonIcons = !CrayonIcons;

        internal static void ShowIconStyle(Text label)
        {
            LanguageFonts.ApplyButton(label);
            label.text = (ShortcutAvailable ? "F8  " : "") + Loc.T(IconStyleKey);
        }

        // Reused slots must also clear the previous sprite when the requested art is missing.
        public static void BindIcon(Image target, IPartVisualProvider library, Part? part)
        {
            var sprite = part.HasValue ? library.IconFor(part.Value) : null;
            target.sprite = sprite;
            target.preserveAspect = true;
            target.enabled = sprite != null;
        }

        static readonly string[] TierNumerals = { "", "I", "II", "III" };
        public static string TierLabel(int level) => level < 1 ? string.Empty :
            level < TierNumerals.Length ? TierNumerals[level] : new string('I', level);

        public static readonly Color32 CardBaseColor = new Color32(251, 241, 225, 208);
        public static readonly Color32 PlumInk = new Color32(81, 35, 62, 255);
        public static readonly Color32 RoseInk = new Color32(118, 61, 89, 255);
        public static readonly Color32 IvoryInk = new Color32(255, 244, 219, 255);
        public static readonly Color32 DotActiveColor = new Color32(92, 186, 114, 255);

        static readonly int[] PatternSelf = { 2 };
        static readonly int[] PatternRightOne = { 2, 1 };
        static readonly int[] PatternLeftOne = { 1, 2 };
        static readonly int[] PatternRightTwo = { 2, 1, 1 };
        static readonly int[] PatternBothSides = { 1, 2, 1 };
        static readonly int[] PatternWholeGun = { 1, 1, 2, 1, 1 };

        public static int[] ScopePattern(PartScope scope) => scope switch
        {
            PartScope.RightOne => PatternRightOne,
            PartScope.LeftOne => PatternLeftOne,
            PartScope.RightTwo => PatternRightTwo,
            PartScope.BothSides => PatternBothSides,
            PartScope.WholeGun => PatternWholeGun,
            _ => PatternSelf
        };

        public static Color FrameTint(PartRarity rarity) =>
            Color.Lerp(Color.white, RarityColor(rarity), 0.78f);

        public static Color RarityColor(PartRarity rarity) => rarity switch
        {
            PartRarity.Common => new Color32(191, 168, 159, 255),
            PartRarity.Fine => new Color32(226, 146, 70, 255),
            PartRarity.Rare => new Color32(91, 150, 214, 255),
            PartRarity.Epic => new Color32(144, 94, 199, 255),
            PartRarity.Ammo => new Color32(75, 179, 123, 255),
            _ => new Color32(191, 168, 159, 255)
        };

        public static PartDisplayInfo GetInfo(Part part, int level = 1)
        {
            var catalog = GameDataCatalog.Current;
            if (catalog.HasPart(part))
            {
                ref readonly var partRow = ref catalog.GetPart(part);
                var scope = (PartScope)partRow.UiScope;
                var textRow = GameText.PartText(part);
                if (textRow != null)
                    return new PartDisplayInfo(partRow.Rarity, scope, textRow.Tag, textRow.Description(level));
                return new PartDisplayInfo(partRow.Rarity, scope, Loc.T("common.part"), Loc.T("part.fallback"));
            }
            return new PartDisplayInfo(PartRarity.Common, PartScope.WholeGun, Loc.T("common.part"), Loc.T("part.fallback"));
        }

        public static string GetHighlightedDescription(Part part, int level = 1, bool detailed = true)
        {
            var textRow = GameText.PartText(part);
            return textRow != null ? textRow.HighlightedDescription(level, detailed) : Loc.T("part.fallback");
        }
    }
}
