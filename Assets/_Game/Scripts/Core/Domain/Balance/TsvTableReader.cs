using System;
using System.Collections.Generic;
using System.Globalization;

namespace S.Core.Balance
{
    public readonly struct TsvBundle
    {
        public readonly string Player, Weapons, Ammo, SpecialAmmo;
        public readonly string Parts, PartEffects, PartsText, Statuses;
        public readonly string Enemies, SpawnRules, EconomyAndWorld, Trials, AdventureStages, ThreatPhases;

        // Keep the order stable. It also defines the canonical source fingerprint.
        public static TsvBundle Read(Func<string, string> load) => new TsvBundle(
            load("Player.tsv"),
            load("Weapons.tsv"),
            load("Ammo.tsv"),
            load("SpecialAmmo.tsv"),
            load("Parts.tsv"),
            load("PartEffects.tsv"),
            load("PartsText.tsv"),
            load("Statuses.tsv"),
            load("Enemies.tsv"),
            load("SpawnRules.tsv"),
            load("EconomyAndWorld.tsv"),
            load("Trials.tsv"), load("AdventureStages.tsv"), load("ThreatPhases.tsv"));

        public IEnumerable<(string File, string Text)> Tables()
        {
            yield return ("Player.tsv", Player);
            yield return ("Weapons.tsv", Weapons);
            yield return ("Ammo.tsv", Ammo);
            yield return ("SpecialAmmo.tsv", SpecialAmmo);
            yield return ("Parts.tsv", Parts);
            yield return ("PartEffects.tsv", PartEffects);
            yield return ("PartsText.tsv", PartsText);
            yield return ("Statuses.tsv", Statuses);
            yield return ("Enemies.tsv", Enemies);
            yield return ("SpawnRules.tsv", SpawnRules);
            yield return ("EconomyAndWorld.tsv", EconomyAndWorld);
            yield return ("Trials.tsv", Trials);
            yield return ("AdventureStages.tsv", AdventureStages);
            yield return ("ThreatPhases.tsv", ThreatPhases);
        }

        public TsvBundle(string player, string weapons, string ammo, string specialAmmo,
            string parts, string partEffects, string partsText, string statuses,
            string enemies, string spawnRules, string economyAndWorld, string trials, string adventureStages, string threatPhases)
        {
            Player = player; Weapons = weapons; Ammo = ammo; SpecialAmmo = specialAmmo;
            Parts = parts; PartEffects = partEffects; PartsText = partsText; Statuses = statuses;
            Enemies = enemies; SpawnRules = spawnRules; EconomyAndWorld = economyAndWorld; Trials = trials;
            AdventureStages = adventureStages; ThreatPhases = threatPhases;
        }
    }

    public sealed class TsvTable
    {
        public readonly string TableName;
        public readonly string[] Headers;
        readonly Dictionary<string, int> columnMap;
        readonly List<Row> rows;

        public readonly struct Row
        {
            readonly TsvTable owner;
            public readonly int LineNumber;
            readonly string[] cells;

            internal Row(TsvTable owner, int lineNumber, string[] cells)
            {
                this.owner = owner;
                LineNumber = lineNumber;
                this.cells = cells;
            }

            int ColumnIndex(string column)
            {
                if (!owner.columnMap.TryGetValue(column, out int idx))
                    throw new FormatException($"[{owner.TableName}] 缺少表头列 '{column}'。");
                return idx;
            }

            public string GetString(string column, bool allowEmpty = false)
            {
                string raw = cells[ColumnIndex(column)].Trim();
                if (!allowEmpty && raw.Length == 0)
                    throw new FormatException($"[{owner.TableName}:{LineNumber}] 列 '{column}' 不能为空。");
                return raw;
            }

            public void Require(bool valid, string column, string reason)
            {
                if (valid) return;
                string key = owner.columnMap.ContainsKey("id") ? "id" : "mapId";
                throw new FormatException($"[{owner.TableName}:{LineNumber}] {GetString(key)}.{column}='{GetString(column, true)}': {reason}");
            }

            public int GetInt(string column)
            {
                string raw = GetString(column);
                if (!int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value))
                    throw new FormatException($"[{owner.TableName}:{LineNumber}] 列 '{column}' 整数格式非法: '{raw}'。");
                return value;
            }

            public float GetFloat(string column)
            {
                string raw = GetString(column);
                if (raw.IndexOf(',') >= 0 ||
                    !float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out float value) ||
                    float.IsNaN(value) || float.IsInfinity(value))
                    throw new FormatException($"[{owner.TableName}:{LineNumber}] 列 '{column}' 浮点数格式非法: '{raw}'。");
                return value;
            }

            public bool GetBool(string column)
            {
                string raw = GetString(column);
                if (raw == "true") return true;
                if (raw == "false") return false;
                throw new FormatException($"[{owner.TableName}:{LineNumber}] 列 '{column}' 布尔值必须为 true 或 false: '{raw}'。");
            }

            public TEnum GetEnum<TEnum>(string column) where TEnum : struct, Enum
            {
                string raw = GetString(column);
                if (!Enum.TryParse<TEnum>(raw, ignoreCase: false, out var result) || !Enum.IsDefined(typeof(TEnum), result))
                    throw new FormatException($"[{owner.TableName}:{LineNumber}] 列 '{column}' 枚举值未注册 ({typeof(TEnum).Name}): '{raw}'。");
                return result;
            }

            public TEnum GetFlags<TEnum>(string column) where TEnum : struct, Enum
            {
                string raw = GetString(column);
                if (raw == "None") return default;
                int combined = 0;
                foreach (string token in raw.Split('|'))
                {
                    string trimmed = token.Trim();
                    if (!Enum.TryParse<TEnum>(trimmed, ignoreCase: false, out var flag) || !Enum.IsDefined(typeof(TEnum), flag))
                        throw new FormatException($"[{owner.TableName}:{LineNumber}] 列 '{column}' 标志位非法 ({typeof(TEnum).Name}): '{trimmed}'。");
                    combined |= Convert.ToInt32(flag, CultureInfo.InvariantCulture);
                }
                return (TEnum)Enum.ToObject(typeof(TEnum), combined);
            }
        }

        TsvTable(string tableName, string[] headers, List<Row> rows)
        {
            TableName = tableName;
            Headers = headers;
            this.rows = rows;
            columnMap = new Dictionary<string, int>(headers.Length, StringComparer.Ordinal);
            for (int i = 0; i < headers.Length; i++)
            {
                string h = headers[i].Trim();
                if (h.Length == 0 || columnMap.ContainsKey(h))
                    throw new FormatException($"[{tableName}:1] 表头存在空列名或重复列名 '{h}'。");
                columnMap.Add(h, i);
            }
        }

        public Row Single()
        {
            if (rows.Count != 1) throw new FormatException($"[{TableName}] 需要且仅允许一行数据，实际 {rows.Count} 行。");
            return rows[0];
        }

        public int RowCount => rows.Count;
        public Row this[int index] => rows[index];
        public IReadOnlyList<Row> Rows => rows;

        public static TsvTable Parse(string tableName, string content)
        {
            if (string.IsNullOrWhiteSpace(content))
                throw new FormatException($"[{tableName}] TSV 内容为空。");
            string clean = content[0] == '\uFEFF' ? content.Substring(1) : content;
            string[] lines = clean.Split(new[] { "\r\n", "\n", "\r" }, StringSplitOptions.None);
            string[] headers = null;
            var parsedRows = new List<Row>();
            TsvTable table = null;

            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (string.IsNullOrWhiteSpace(line)) continue;
                string trimmedStart = line.TrimStart();
                if (trimmedStart.StartsWith("#", StringComparison.Ordinal)) continue;

                string[] cells = line.Split('\t');
                if (headers == null)
                {
                    headers = cells;
                    table = new TsvTable(tableName, headers, parsedRows);
                    continue;
                }
                if (cells.Length != headers.Length)
                    throw new FormatException($"[{tableName}:{i + 1}] 列数不一致：期望 {headers.Length} 列，实际 {cells.Length} 列。");
                parsedRows.Add(new Row(table, i + 1, cells));
            }
            if (table == null || parsedRows.Count == 0)
                throw new FormatException($"[{tableName}] 缺少有效表头或数据行。");
            var keys = new HashSet<string>(StringComparer.Ordinal);
            string keyColumn = tableName == "SpawnRules.tsv" ? "mapId" : "id";
            if (table.columnMap.ContainsKey(keyColumn))
            {
                foreach (var row in parsedRows)
                {
                    string key = row.GetString(keyColumn);
                    if (tableName == "Ammo.tsv" || tableName == "PartEffects.tsv")
                        key += "/" + row.GetInt("level");
                    row.Require(keys.Add(key), keyColumn, $"重复主键 {key}");
                }
            }
            return table;
        }
    }
}
