using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using S.Core;
using S.Core.Balance;

namespace S.Battle.UI
{
    internal static class PartTextCatalog
    {
        static readonly Regex TierValues = new Regex(@"\{([^{}|]+)\|([^{}|]+)\|([^{}|]+)\}");

        internal sealed class Entry
        {
            internal readonly string Tag;
            readonly string[] descriptions = new string[3];

            internal Entry(string tag, string template)
            {
                Tag = tag;
                for (int level = 1; level <= descriptions.Length; level++)
                    descriptions[level - 1] = TierValues.Replace(template, match => match.Groups[level].Value);
            }

            internal string Description(int level) => descriptions[Math.Max(1, Math.Min(level, descriptions.Length)) - 1];
        }

        internal static PartTextRow For(Part part) => GameDataCatalog.Current.GetPartText(part);

        internal static Dictionary<Part, Entry> Read(string csv)
        {
            var catalog = new Dictionary<Part, Entry>();
            var fields = new List<string>(4);
            var field = new StringBuilder();
            bool quoted = false, header = true;
            using var reader = new StringReader(csv.TrimStart('\uFEFF'));
            int next;
            while ((next = reader.Read()) >= 0)
            {
                char c = (char)next;
                if (c == '"')
                {
                    if (quoted && reader.Peek() == '"')
                    {
                        reader.Read();
                        field.Append('"');
                    }
                    else quoted = !quoted;
                }
                else if (!quoted && c == ',') EndField();
                else if (!quoted && (c == '\n' || c == '\r'))
                {
                    if (c == '\r' && reader.Peek() == '\n') reader.Read();
                    EndRow();
                }
                else field.Append(c);
            }
            if (quoted) throw new FormatException("配件文案清单中有未闭合的引号。");
            EndRow();
            foreach (var part in Parts.Available)
                if (!catalog.ContainsKey(part)) throw new FormatException($"配件文案清单缺少 {part}。");
            return catalog;

            void EndField()
            {
                fields.Add(field.ToString());
                field.Clear();
            }

            void EndRow()
            {
                if (field.Length == 0 && fields.Count == 0) return;
                EndField();
                if (fields.Count != 4) throw new FormatException($"配件文案清单的 {fields[0]} 行应有四列。");
                if (header) header = false;
                else catalog.Add((Part)Enum.Parse(typeof(Part), fields[0].Trim()), new Entry(fields[2], fields[3]));
                fields.Clear();
            }
        }
    }
}
