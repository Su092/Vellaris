using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using S;
using S.Core.Balance;
using UnityEditor;
using UnityEngine;

// A workbook is a snapshot, never a runtime dependency. Only D and E are writable.
internal static class LocalizationWorkbook
{
    const string Root = "Assets/_Game/Resources/Localization";
    static readonly string[] Header = { "Module", "Key", "zh-CN", "zh-TW", "en", "Original values", "Revision" };

    [MenuItem("Tools/Localization/Export workbook...")]
    static void Save()
    {
        string path = EditorUtility.SaveFilePanel("导出翻译表", "", "Translations", "xlsx");
        if (string.IsNullOrEmpty(path)) return;
        try
        {
            Export(path);
            Debug.Log("翻译表已导出，请编辑 zh-TW 和 en 两列。 " + path);
        }
        catch (Exception e) { EditorUtility.DisplayDialog("导出失败", e.Message, "确定"); }
    }

    [MenuItem("Tools/Localization/Import workbook...")]
    static void Load()
    {
        string path = EditorUtility.OpenFilePanel("导入翻译表", "", "xlsx");
        if (string.IsNullOrEmpty(path)) return;
        try
        {
            int count = Import(path, n => EditorUtility.DisplayDialog("导入翻译表",
                $"已通过校验。将更新 {n} 条翻译，保留简中原文。", "导入", "取消"));
            if (count == 0) EditorUtility.DisplayDialog("翻译表", "没有需要更新的译文。", "确定");
            if (count > 0) Debug.Log($"已更新 {count} 条翻译。");
        }
        catch (Exception e) { EditorUtility.DisplayDialog("导入失败", e.Message, "确定"); }
    }

    sealed class Module
    {
        public readonly string FilePath, Name, Original, Eol;
        public readonly string[] Lines;
        public readonly TsvTable Table;
        readonly int tw, en;

        public Module(string path)
        {
            FilePath = path;
            Name = Path.GetFileNameWithoutExtension(path);
            Original = File.ReadAllText(path);
            Eol = Original.Contains("\r\n") ? "\r\n" : "\n";
            Lines = Original.Split(new[] { Eol }, StringSplitOptions.None);
            Table = TsvTable.Parse(Name, Original);
            tw = Array.IndexOf(Table.Headers, "zh-TW");
            en = Array.IndexOf(Table.Headers, "en");
        }

        public string[] Fields(TsvTable.Row row, Dictionary<string, string> sources)
        {
            string id = row.GetString("id");
            if (!sources.TryGetValue(id, out string source)) source = row.GetString("zh-CN");
            source = Flat(source);
            string template = LocalizationCheck.Template(id, source);
            var fields = new[] { Name, id, template, row.GetString("zh-TW", true), row.GetString("en", true),
                template == source ? "" : source, "" };
            fields[6] = Hash128.Compute(string.Join("\t", fields)).ToString();
            return fields;
        }

        public void Replace(TsvTable.Row row, string[] fields)
        {
            int index = row.LineNumber - 1;
            var cells = Lines[index].Split('\t');
            cells[tw] = fields[3];
            cells[en] = fields[4];
            Lines[index] = string.Join("\t", cells);
        }
    }

    static string Flat(string s) => s.Trim().Replace("\r\n", "\n").Replace('\r', '\n').Replace("\n", "\\n");

    static IEnumerable<Module> Modules() => Directory.GetFiles(Root, "*.tsv")
        .OrderBy(p => p, StringComparer.Ordinal).Select(p => new Module(p));

    internal static void Export(string path)
    {
        var sources = LocalizationCheck.ContentSources();
        var data = new List<string[]> { Header };
        foreach (var m in Modules())
            foreach (var row in m.Table.Rows)
                data.Add(m.Fields(row, sources));
        TranslationSheet.Write(path, data);
    }

    internal static int Import(string path, Func<int, bool> confirm)
    {
        var data = TranslationSheet.Read(path, Header.Length);
        if (data.Count == 0 || !Header.SequenceEqual(data[0]))
            throw new InvalidDataException("表头已改变，请使用当前项目导出的工作簿。");
        var edits = new Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (var fields in data.Skip(1))
            if (!edits.TryAdd(fields[1], fields)) throw new InvalidDataException("重复的 Key  " + fields[1]);

        var sources = LocalizationCheck.ContentSources();
        var table = new Dictionary<string, Loc.Entry>(StringComparer.Ordinal);
        var updates = new Dictionary<Module, string>();
        int count = 0;
        foreach (var m in Modules())
        {
            foreach (var row in m.Table.Rows)
            {
                var current = m.Fields(row, sources);
                string id = current[1];
                if (!edits.TryGetValue(id, out var fields)) throw new InvalidDataException("缺少条目  " + id);
                edits.Remove(id);
                for (int i = 0; i < fields.Length; i++)
                {
                    if (i == 3 || i == 4) fields[i] = Flat(fields[i]);
                    else if (fields[i] != current[i])
                        throw new InvalidDataException(id + " 的原文、只读列或版本已变化，请重新导出。");
                    if (fields[i].Contains('\t')) throw new InvalidDataException(id + " 含制表符。");
                }
                if (fields[3] == current[3] && fields[4] == current[4]) continue;
                m.Replace(row, fields);
                count++;
            }
            string updated = string.Join(m.Eol, m.Lines);
            Loc.ReadTable(m.Name, updated, table);
            if (updated != m.Original) updates.Add(m, updated);
        }
        if (edits.Count > 0) throw new InvalidDataException("未知的 Key  " + edits.Keys.First());
        LocalizationCheck.Validate(table);
        if (count == 0) return 0;
        if (!confirm(count)) return -1;

        // Do not let the Editor import a partially updated set of tables.
        var backups = new Dictionary<string, byte[]>();
        AssetDatabase.StartAssetEditing();
        try
        {
            foreach (var update in updates)
            {
                string file = update.Key.FilePath;
                if (File.ReadAllText(file) != update.Key.Original) throw new IOException(file + " 已被修改。");
                backups.Add(file, File.ReadAllBytes(file));
                File.WriteAllText(file, update.Value, new UTF8Encoding(false));
                AssetDatabase.ImportAsset(file.Replace('\\', '/'));
            }
        }
        catch
        {
            foreach (var backup in backups) File.WriteAllBytes(backup.Key, backup.Value);
            throw;
        }
        finally { AssetDatabase.StopAssetEditing(); }
        return count;
    }
}
