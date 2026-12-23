using System;
using System.Collections.Generic;
using System.Globalization;
using S.Core.Balance;
using UnityEngine;

namespace S
{
    // Serialized in Menu.Options.v1. Zero also covers settings saved before language selection.
    internal enum GameLanguage { System = 0, Simplified = 1, Traditional = 2, English = 3 }

    internal static class Loc
    {
        internal readonly struct Entry
        {
            public readonly string Simplified, Traditional, English;

            public Entry(TsvTable.Row row, bool external)
            {
                Simplified = external ? null : Read(row, "zh-CN");
                Traditional = Read(row, "zh-TW");
                English = Read(row, "en");
            }

            static string Read(TsvTable.Row row, string column) =>
                row.GetString(column, true).Replace("\\n", "\n");

            public string Text(GameLanguage language, string source)
            {
                string value = language switch
                {
                    GameLanguage.Traditional => Traditional,
                    GameLanguage.English => English,
                    _ => source
                };
                return string.IsNullOrEmpty(value) ? source : value;
            }
        }

        static readonly Dictionary<string, Entry> entries = new(StringComparer.Ordinal);
        static readonly HashSet<string> missing = new(StringComparer.Ordinal);
        static bool loaded;
        internal static GameLanguage Current { get; private set; } = GameLanguage.Simplified;
        internal static event Action Changed;

        internal static GameLanguage Resolve(GameLanguage preference)
        {
            if (preference != GameLanguage.System) return preference;
            return SystemDefault(Application.systemLanguage, CultureInfo.CurrentUICulture.Name);
        }

        internal static GameLanguage SystemDefault(SystemLanguage language, string culture)
        {
            if (language == SystemLanguage.ChineseTraditional) return GameLanguage.Traditional;
            if (language == SystemLanguage.ChineseSimplified) return GameLanguage.Simplified;
            if (language != SystemLanguage.Chinese) return GameLanguage.English;
            return culture.StartsWith("zh-Hant", StringComparison.OrdinalIgnoreCase) ||
                   culture.StartsWith("zh-TW", StringComparison.OrdinalIgnoreCase) ||
                   culture.StartsWith("zh-HK", StringComparison.OrdinalIgnoreCase) ||
                   culture.StartsWith("zh-MO", StringComparison.OrdinalIgnoreCase)
                ? GameLanguage.Traditional : GameLanguage.Simplified;
        }

        internal static void Restore(GameLanguage preference)
        {
            // Also reset static state when the editor skips domain reload.
            Changed = null;
            entries.Clear();
            missing.Clear();
            loaded = false;
            Current = Resolve(preference);
            GameText.Clear();
            EnsureLoaded();
        }

        internal static void Apply(GameLanguage preference)
        {
            var language = Resolve(preference);
            if (language == Current) return;
            Current = language;
            GameText.Clear();
            Changed?.Invoke();
        }

        internal static void ReadTable(string name, string text, Dictionary<string, Entry> output)
        {
            var table = TsvTable.Parse(name + ".tsv", text);
            // Content owned by the balance catalog / roster supplies its own Simplified source.
            bool external = Array.IndexOf(table.Headers, "zh-CN") < 0;
            foreach (var row in table.Rows)
            {
                string id = row.GetString("id");
                if (!output.TryAdd(id, new Entry(row, external)))
                    throw new FormatException($"{name}:{row.LineNumber} duplicate localization key '{id}'");
            }
        }

        static void EnsureLoaded()
        {
            if (loaded) return;
            foreach (var asset in Resources.LoadAll<TextAsset>("Localization"))
            {
                try { ReadTable(asset.name, asset.text, entries); }
                catch (FormatException error) { Debug.LogError(error.Message); }
            }
            loaded = true;
        }

        internal static string T(string key) => T(key, Current);
        internal static string T(string key, GameLanguage language) => Lookup(key, language, null);
        internal static string Content(string key, string source) => Lookup(key, Current, source);
        internal static string Source(string key) => T(key, GameLanguage.Simplified);

        static string Lookup(string key, GameLanguage language, string source)
        {
            EnsureLoaded();
            if (entries.TryGetValue(key, out var entry))
            {
                string result = entry.Text(language, source ?? entry.Simplified);
                if (!string.IsNullOrEmpty(result)) return result;
            }
            if (missing.Add(key)) Debug.LogWarning("Missing localization: " + key);
            return source ?? "—";
        }

        internal static string Format(string key, params object[] args) => FormatFor(Current, key, args);

        internal static string FormatFor(GameLanguage language, string key, params object[] args)
        {
            try { return string.Format(CultureInfo.InvariantCulture, T(key, language), args); }
            catch (FormatException) when (language != GameLanguage.Simplified)
            {
                if (missing.Add(key)) Debug.LogWarning("Invalid localization format: " + key);
                return string.Format(CultureInfo.InvariantCulture, Source(key), args);
            }
        }

        internal static string Date(DateTime localTime) =>
            localTime.ToString(Current == GameLanguage.English ? "MMM d, yyyy" : "yyyy年M月d日",
                CultureInfo.InvariantCulture);
    }
}
