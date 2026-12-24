using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using S.Core;
using S.Core.Balance;
using S.Core.Progression;
using S.Player;

namespace S
{
    // Presentation only. The catalog, campaign IDs and save records never change language.
    internal static class GameText
    {
        static readonly Dictionary<PartTextRow, PartTextRow> parts = new();
        internal static readonly Regex Values = new(@"\{[^{}]+\}|\d+(?:\.\d+)?");

        internal static void Clear() => parts.Clear();

        internal static string Character(PlayerRoster.Character c) => Loc.Content("character." + c.id + ".name", c.displayName);
        internal static string Greeting(PlayerRoster.Character c) => Loc.Content("character." + c.id + ".greeting", c.greeting);
        internal static string Magic(MagicItem item) => Loc.Content($"magic.{item}.name", Preparation.Name(item));
        internal static string MagicEffect(MagicItem item) => Loc.Content($"magic.{item}.effect", Preparation.Effect(item));
        internal static string Unlock(MagicItem item) => Loc.Content($"magic.{item}.condition", Preparation.Condition(item));
        internal static string ContractName(ExchangeContract c) => Loc.Content($"contract.{c.Kind}.name", c.Name);
        internal static string Goal(ExchangeContract c) => Loc.Content($"contract.{c.Kind}.goal", c.Goal);
        internal static string Penalty(ExchangeContract c) => Loc.Content($"contract.{c.Kind}.penalty", c.Restriction);
        internal static string Prize(ExchangeContract c) => Loc.Format("contract.prize", c.Water);

        internal static string Weapon(Part frame)
        {
            ref readonly var row = ref GameDataCatalog.Current.GetWeapon(frame);
            return Loc.Content("weapon." + row.Id, row.DisplayName);
        }

        internal static string WeaponEffect(Part frame, bool detailed)
        {
            ref readonly var w = ref GameDataCatalog.Current.GetWeapon(frame);
            string key = "weapon." + w.Id + (detailed ? ".detail" : ".simple");
            return w.FormatEffect(Loc.Content(key, detailed ? w.Template : w.SimpleTemplate));
        }

        internal static string PartName(Part part) => PartText(part)?.VerifyName ?? Loc.T("part.removed");

        internal static PartTextRow PartText(Part part)
        {
            var source = GameDataCatalog.Current.GetPartText(part);
            if (source == null || Loc.Current == GameLanguage.Simplified) return source;
            if (parts.TryGetValue(source, out var translated)) return translated;
            string prefix = "part." + source.Id;
            string name = Loc.Content(prefix + ".name", source.VerifyName);
            string tag = Loc.Content(prefix + ".tag", source.Tag);
            string detail = TranslateTemplate(prefix + ".detail", source.Template);
            string simple = TranslateTemplate(prefix + ".simple", source.SimpleTemplate);
            // Reuse the same three tiers and number highlighting as the original balance rows.
            return parts[source] = new PartTextRow(source.Id, name, tag, detail, simple);
        }

        static string TranslateTemplate(string id, string source)
        {
            string translation = Loc.Content(id, source);
            if (translation == source) return source;
            try { return Expand(source, translation); }
            catch (FormatException)
            {
                UnityEngine.Debug.LogWarning("Invalid part translation: " + id);
                return source;
            }
        }

        // Each number or whole {I|II|III} group is one argument, in source order.
        // Format the translation first, then let PartTextRow expand the resulting tier groups.
        internal static string Expand(string source, string translation)
        {
            var matches = Values.Matches(source);
            var arguments = new object[matches.Count];
            for (int i = 0; i < matches.Count; i++) arguments[i] = matches[i].Value;
            return string.Format(CultureInfo.InvariantCulture, translation, arguments);
        }
    }
}
