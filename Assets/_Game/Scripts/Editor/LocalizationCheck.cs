using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using S;
using S.AppServices;
using S.Core;
using S.Core.Balance;
using S.Core.Progression;
using S.Player;
using UnityEditor;
using UnityEngine;

// The existing TSV importer handles column counts. This checks cross-file contracts.
public static class LocalizationCheck
{
    static readonly Regex Tokens = new(@"\{(\d+)(:[^{}]+)?\}");
    static readonly Regex Han = new(@"[\u3400-\u9fff]");
    static void Check(bool valid, string reason)
    {
        if (!valid) throw new InvalidDataException("[Localization] " + reason);
    }

    [MenuItem("Tools/Localization/Validate translations")]
    public static void Run()
    {
        var table = new Dictionary<string, Loc.Entry>(StringComparer.Ordinal);
        foreach (var file in Resources.LoadAll<TextAsset>("Localization"))
            Loc.ReadTable(file.name, file.text, table);
        Validate(table);
    }

    internal static Dictionary<string, string> ContentSources()
    {
        var sources = new Dictionary<string, string>(StringComparer.Ordinal);
        var tables = GameDataCatalog.ReadDirectory(GameDataCatalog.DefaultBalanceDirectory);
        foreach (var row in TsvTable.Parse("PartsText.tsv", tables.PartsText).Rows)
        {
            string prefix = "part." + row.GetString("id");
            sources.Add(prefix + ".name", row.GetString("verifyName"));
            sources.Add(prefix + ".tag", row.GetString("tag"));
            sources.Add(prefix + ".simple", row.GetString("simpleTemplate"));
            sources.Add(prefix + ".detail", row.GetString("template"));
        }
        foreach (var row in TsvTable.Parse("Weapons.tsv", tables.Weapons).Rows)
        {
            if (!row.GetBool("enabled")) continue;
            var key = "weapon." + row.GetString("id");
            sources.Add(key, row.GetString("displayName"));
            sources.Add(key + ".simple", row.GetString("simpleTemplate"));
            sources.Add(key + ".detail", row.GetString("template"));
        }
        foreach (var row in TsvTable.Parse("Trials.tsv", tables.Trials).Rows)
        {
            string prefix = "trial." + row.GetString("id");
            sources.Add(prefix + ".name", row.GetString("name"));
            sources.Add(prefix + ".detail", row.GetString("description"));
        }
        foreach (var hero in Resources.Load<PlayerRoster>("PlayerRoster").Characters)
        {
            sources.Add($"character.{hero.id}.name", hero.displayName);
            sources.Add($"character.{hero.id}.greeting", hero.greeting);
        }
        foreach (var item in Preparation.Items)
        {
            sources.Add($"magic.{item}.name", Preparation.Name(item));
            sources.Add($"magic.{item}.effect", Preparation.Effect(item));
            sources.Add($"magic.{item}.condition", Preparation.Condition(item));
        }
        foreach (var contract in ExchangeContract.CreatePool())
        {
            sources.Add($"contract.{contract.Kind}.name", contract.Name);
            sources.Add($"contract.{contract.Kind}.goal", contract.Goal);
            sources.Add($"contract.{contract.Kind}.penalty", contract.Restriction);
        }
        return sources;
    }

    internal static string Template(string key, string source)
    {
        if (!key.StartsWith("part.", StringComparison.Ordinal) ||
            !(key.EndsWith(".detail", StringComparison.Ordinal) || key.EndsWith(".simple", StringComparison.Ordinal))) return source;
        int i = 0;
        return GameText.Values.Replace(source, _ => "{" + i++ + "}");
    }

    internal static void Validate(Dictionary<string, Loc.Entry> table)
    {
        Check(table.Count != 0, "Missing localization tables");
        var sources = ContentSources();
        foreach (var key in sources.Keys)
            Check(table.ContainsKey(key), "Missing content key " + key);
        var han = LanguageFonts.For(GameLanguage.Simplified);
        var latin = LanguageFonts.For(GameLanguage.English);
        var glyphs = new HashSet<char>();
        var englishGlyphs = new HashSet<char>();
        foreach (var pair in table)
        {
            string key = pair.Key;
            var e = pair.Value;
            Check(!string.IsNullOrWhiteSpace(e.Traditional) && !string.IsNullOrWhiteSpace(e.English), key + " is untranslated");
            Check(!Han.IsMatch(e.English), key + " contains Chinese text in English");
            Collect(englishGlyphs, e.English);
            Collect(glyphs, e.Traditional);
            string source = e.Simplified;
            if (source == null) Check(sources.TryGetValue(key, out source), "Unknown content key " + key);
            else Check(!sources.ContainsKey(key), "Duplicate source for " + key);
            Check(!string.IsNullOrWhiteSpace(source), key + " is missing its source");
            Collect(glyphs, source);
            ValidateFormat(key, Template(key, source), e.Traditional, e.English);
        }

        Loc.Entry Required(string key)
        {
            Check(table.TryGetValue(key, out var entry), "Missing " + key);
            return entry;
        }

        var db = GameDataCatalog.LoadFromDirectory(GameDataCatalog.DefaultBalanceDirectory);
        var parts = TsvTable.Parse("Parts.tsv", File.ReadAllText(GameDataCatalog.DefaultBalanceDirectory + "/Parts.tsv"));
        foreach (var part in parts.Rows)
        {
            string id = part.GetString("id");
            var source = db.GetPartText((Part)part.GetInt("legacyEnumId"));
            Check(source != null, id + " missing part text");
            var prefix = "part." + source.Id;
            Required(prefix + ".name");
            Required(prefix + ".tag");
            Collect(glyphs, source.VerifyName + source.Tag + source.Template + source.SimpleTemplate);
            foreach (bool detailed in new[] { false, true })
            {
                string key = prefix + (detailed ? ".detail" : ".simple");
                var template = detailed ? source.Template : source.SimpleTemplate;
                var entry = Required(key);
                foreach (var translation in new[] { entry.Traditional, entry.English })
                {
                    var expanded = GameText.Expand(template, translation);
                    var text = new PartTextRow(id, "", "", expanded, expanded);
                    for (int level = 1; level <= 3; level++)
                    {
                        string line = text.Description(level);
                        Check(!line.Contains("{") && !line.Contains("}"), key + " unresolved argument");
                        Check(Numbers(line) == Numbers(source.Description(level, detailed)), key + " level " + level + " values differ");
                    }
                }
            }
        }

        foreach (GameAction action in Enum.GetValues(typeof(GameAction))) Required("action." + action);
        foreach (AttackMode mode in Enum.GetValues(typeof(AttackMode))) Required("mode." + mode);
        CheckReferences(table);
        Collect(glyphs, "简体中文繁體中文");
        var missing = glyphs.Where(c => !han.HasCharacter(c))
            .Concat(englishGlyphs.Where(c => !latin.HasCharacter(c) && !han.HasCharacter(c))).Distinct().ToArray();
        Check(missing.Length == 0, "Missing glyphs: " + new string(missing));
        Check(Loc.SystemDefault(SystemLanguage.Chinese, "zh-Hant-HK") == GameLanguage.Traditional &&
              Loc.SystemDefault(SystemLanguage.ChineseSimplified, "en-US") == GameLanguage.Simplified &&
              Loc.SystemDefault(SystemLanguage.French, "fr-FR") == GameLanguage.English, "System locale routing");
        var old = new GameSave { trial = "四重星落", result = "胜利" };
        old.ResolveLegacyFields();
        Check(old.trialId == "Trial_Starfall" && old.result == GameSave.Victory, "Legacy save migration");
        Debug.Log($"LOCALIZATION PASS: {table.Count} keys, {parts.Rows.Count} parts x 3 levels x 2 descriptions, " +
            $"{db.Trials.Count} trials, {db.EnabledFrames.Count} weapons, {glyphs.Count} CJK / {englishGlyphs.Count} Latin glyphs");
    }

    // Check literal UI keys as well as the IDs assembled from the data catalog above.
    static void CheckReferences(Dictionary<string, Loc.Entry> table)
    {
        var keys = new Regex(@"""([a-z]+(?:\.[A-Za-z0-9_]+)+)""");
        var prefixes = new HashSet<string>(table.Keys.Select(k => k.Split('.')[0]), StringComparer.Ordinal);
        foreach (var path in Directory.EnumerateFiles("Assets/_Game/Scripts", "*.cs", SearchOption.AllDirectories))
        {
            if (path.Replace('\\', '/').Contains("/Editor/")) continue;
            foreach (Match m in keys.Matches(File.ReadAllText(path)))
            {
                string key = m.Groups[1].Value;
                if (prefixes.Contains(key.Substring(0, key.IndexOf('.'))))
                    Check(table.ContainsKey(key), $"{path} references missing key {key}");
            }
        }
    }

    static void Collect(HashSet<char> set, string text)
    {
        foreach (char c in text) if (!char.IsWhiteSpace(c)) set.Add(c);
    }

    static string Numbers(string text) => string.Join(",", Regex.Matches(text, @"\d+(?:\.\d+)?%?")
        .Cast<Match>().Select(m => m.Value).OrderBy(v => v, StringComparer.Ordinal));

    static void ValidateFormat(string key, string source, params string[] translations)
    {
        string Signature(string text) => string.Join(",", Tokens.Matches(text).Cast<Match>()
            .Select(m => m.Value).OrderBy(v => v, StringComparer.Ordinal));
        string signature = Signature(source);
        // Weapon descriptions may reference only the count ({2}) or interval ({1}).
        int size = Tokens.Matches(source).Cast<Match>()
            .Select(m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) + 1).DefaultIfEmpty(0).Max();
        var args = Enumerable.Repeat<object>(1, size).ToArray();
        foreach (string translation in translations)
        {
            Check(Signature(translation) == signature, key + " format arguments differ");
            try { string.Format(CultureInfo.InvariantCulture, translation, args); }
            catch (FormatException) { throw new InvalidDataException("Invalid format: " + key); }
        }
    }
}
