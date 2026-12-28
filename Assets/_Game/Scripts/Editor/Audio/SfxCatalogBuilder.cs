using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using S.Core.Balance;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using Object = UnityEngine.Object;

namespace S.EditorTools.Audio
{
    public static class SfxCatalogBuilder
    {
        internal const string CatalogPath = "Assets/_Game/Resources/Audio/SfxCatalog.asset";
        internal const string Root = "Assets/_Game/Res/Audio/";
        const string Tables = "Assets/_Game/Resources/Balance/";
        internal const string Events = Tables + "SfxEvents.tsv", Buses = Tables + "SfxBuses.tsv";

        // Contract between typed call sites and the slots on the sound designer's sheet.
        // In particular, consecutive Beat / Card files are ordered, not variants.
        static (string key, string selector, SfxBus bus, SfxMode mode, string stem, int count) Contract(SfxId id) => id switch
        {
            SfxId.GrassLoop => ("amb.grass", "Map01", SfxBus.Ambience, SfxMode.Loop, "AmbMap01MeadowLoop", 1),
            SfxId.Flute1P => ("fire.main", "Battle_Prefab_ThreeHoleFlute@1P", SfxBus.Player, SfxMode.Variant, "ThreeHoleFluteFire1P", 4),
            SfxId.Flute3P => ("fire.main", "Battle_Prefab_ThreeHoleFlute@3P", SfxBus.Player, SfxMode.Variant, "ThreeHoleFluteFire3P", 4),
            SfxId.RollStart => ("move.roll", "Start", SfxBus.Player, SfxMode.Variant, "PlayerRollStart", 2),
            SfxId.RollUnfold => ("move.roll", "Unfold", SfxBus.Player, SfxMode.Variant, "PlayerRollUnfold", 2),
            SfxId.GrassStep => ("move.contact", "Grass", SfxBus.Player, SfxMode.Variant, "PlayerStepGrass", 4),
            SfxId.BomberWarn => ("enemy.warn", "-", SfxBus.Danger, SfxMode.Sequence, "EnemyBomberWarnBeat", 4),
            SfxId.BomberBlast => ("enemy.blast", "-", SfxBus.Danger, SfxMode.Single, "EnemyBomberBlast", 1),
            SfxId.InkSplash => ("hit.ink", "-", SfxBus.World, SfxMode.Variant, "EnemyInkSplash", 2),
            SfxId.Melee => ("enemy.melee", "-", SfxBus.World, SfxMode.Variant, "EnemyMeleeSwipe", 2),
            SfxId.Ranged => ("enemy.shot", "-", SfxBus.World, SfxMode.Variant, "EnemyRangedShot", 2),
            SfxId.DewXp => ("pickup.xp", "-", SfxBus.Player, SfxMode.Variant, "PickupDewXp", 2),
            SfxId.LevelUp => ("reward.level", "-", SfxBus.UI, SfxMode.Single, "RewardLevelUp", 1),
            SfxId.CardReveal => ("card.reveal", "-", SfxBus.UI, SfxMode.Sequence, "ItemChoiceRevealCard", 3),
            SfxId.CardSelect => ("card.select", "-", SfxBus.UI, SfxMode.Single, "ItemChoiceSelect", 1),
            SfxId.CardFly => ("card.fly", "-", SfxBus.UI, SfxMode.Single, "ItemChoiceBadgeFly", 1),
            SfxId.CardExit => ("card.exit", "-", SfxBus.UI, SfxMode.Single, "ItemChoiceExit", 1),
            _ => throw new ArgumentOutOfRangeException(nameof(id))
        };

        static float Gain(TsvTable.Row row, string column)
        {
            float value = row.GetFloat(column);
            row.Require(value >= 0f && value <= 1f, column, "增益须在 0 到 1 之间");
            return value;
        }

        static SfxGroup[] ReadGroups(string text)
        {
            var groups = new SfxGroup[Enum.GetValues(typeof(SfxBus)).Length];
            var settings = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/AudioManager.asset")[0]);
            int budget = settings.FindProperty("m_RealVoiceCount").intValue - 2 - 5; // Music A/B and headroom.
            foreach (var row in TsvTable.Parse("SfxBuses.tsv", text).Rows)
            {
                var id = row.GetEnum<SfxBus>("id");
                row.Require(row.GetString("id") == id.ToString(), "id", "请填写分组名");
                int count = row.GetInt("capacity");
                row.Require(count > 0 && count <= budget, "capacity", $"预留音乐及余量后剩余 {budget} 个声部");
                row.Require(id != SfxBus.Ambience || count == 1, "capacity", "环境循环应为单实例");
                budget -= count;
                groups[(int)id] = new SfxGroup {
                    id = id, capacity = count, playGain = Gain(row, "playGain"),
                    overlayGain = Gain(row, "overlayGain"), resultGain = Gain(row, "resultGain"),
                    fadeSec = row.GetFloat("fadeSec")
                };
                row.Require(groups[(int)id].fadeSec >= 0f, "fadeSec", "淡化时间不能为负");
            }
            for (int i = 0; i < groups.Length; i++)
                if (groups[i] == null) throw new InvalidDataException($"SfxBuses.tsv 缺少 {(SfxBus)i}");
            return groups;
        }

        static float[] ReadMarkers(TsvTable.Row row, SfxId id, int count)
        {
            string raw = row.GetString("markers");
            if (id != SfxId.BomberWarn)
            {
                row.Require(raw == "-", "markers", "只有自爆预警使用归一化拍点");
                return Array.Empty<float>();
            }
            var tokens = raw.Split('|');
            row.Require(tokens.Length == count, "markers", "拍点数与预警素材数不一致");
            var markers = new float[count];
            for (int i = 0; i < count; i++)
                row.Require(float.TryParse(tokens[i], NumberStyles.Float, CultureInfo.InvariantCulture, out markers[i])
                    && markers[i] < 1f && (i == 0 ? markers[i] == 0f : markers[i] > markers[i-1]),
                    "markers", "拍点须从 0 开始、严格递增且小于 1");
            return markers;
        }

        static string Normalize(string s) => s.TrimStart('\uFEFF').Replace("\r\n", "\n").Replace('\r', '\n');

        static AudioClip LoadClip(TsvTable.Row row, string path, SHA256 sha, StringBuilder fingerprint)
        {
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            var importer = AssetImporter.GetAtPath(path) as AudioImporter;
            row.Require(clip && importer && AssetDatabase.GetAssetPath(clip) == path, "clips", "找不到或大小写不符 " + path);
            var settings = importer.defaultSampleSettings;
            row.Require(!importer.forceToMono && !importer.loadInBackground &&
                settings.loadType == AudioClipLoadType.DecompressOnLoad &&
                settings.compressionFormat == AudioCompressionFormat.PCM &&
                settings.sampleRateSetting == AudioSampleRateSetting.PreserveSampleRate && settings.preloadAudioData &&
                clip.frequency == 48000 && clip.channels == 2 && clip.samples > 0, "clips", "音效导入设置异常 " + path);
            // Include bytes and normalized importer data. Platform-dependent Library hashes are not portable.
            using var file = File.OpenRead(path);
            fingerprint.Append('\n').Append(path).Append('\n').Append(BitConverter.ToString(sha.ComputeHash(file)))
                .Append('\n').Append(Normalize(File.ReadAllText(path + ".meta")));
            return clip;
        }

        internal static void Compile(SfxCatalog data, string groups, string events)
        {
            data.version = SfxCatalog.Version;
            data.groups = ReadGroups(groups);
            data.rules = new SfxRule[Enum.GetValues(typeof(SfxId)).Length];
            var used = new HashSet<string>(StringComparer.Ordinal);
            var keys = new HashSet<string>(StringComparer.Ordinal);
            using var sha = SHA256.Create();
            var fingerprint = new StringBuilder("S.Sfx/").Append(SfxCatalog.Version)
                .Append('\n').Append(Normalize(groups)).Append('\n').Append(Normalize(events));

            foreach (var row in TsvTable.Parse("SfxEvents.tsv", events).Rows)
            {
                var rule = new SfxRule {
                    id = row.GetEnum<SfxId>("id"), eventId = row.GetString("eventId"), selector = row.GetString("selector"),
                    mode = row.GetEnum<SfxMode>("mode"), bus = row.GetEnum<SfxBus>("bus"),
                    priority = row.GetInt("priority"), gain = Gain(row, "gain"),
                    pitchMin = row.GetFloat("pitchMin"), pitchMax = row.GetFloat("pitchMax"),
                    minDistance = row.GetFloat("minDistance"), maxDistance = row.GetFloat("maxDistance"),
                    cooldownSec = row.GetFloat("cooldownSec"), maxVoices = row.GetInt("maxVoices")
                };
                var expected = Contract(rule.id);
                row.Require(row.GetString("id") == rule.id.ToString(), "id", "请填写规则名");
                row.Require(keys.Add(rule.eventId + "/" + rule.selector), "selector", "事件与选择条件重复");
                row.Require(rule.eventId == expected.key && rule.selector == expected.selector,
                    "eventId", $"应为 {expected.key} / {expected.selector}");
                row.Require(rule.mode == expected.mode && rule.bus == expected.bus, "mode", $"应为 {expected.mode} / {expected.bus}");
                row.Require(rule.priority >= 0 && rule.priority <= 255, "priority", "优先级须在 0 到 255 之间");
                row.Require(rule.pitchMin > 0 && rule.pitchMax >= rule.pitchMin && rule.pitchMax <= 3,
                    "pitchMin", "无效的音高范围");
                if (rule.bus == SfxBus.Danger || rule.bus == SfxBus.UI || rule.mode == SfxMode.Loop)
                    row.Require(rule.pitchMin == 1 && rule.pitchMax == 1, "pitchMax", "该组保留原始音高");
                bool spatial = rule.bus == SfxBus.World || rule.bus == SfxBus.Danger;
                row.Require(spatial ? rule.minDistance > 0 && rule.maxDistance > rule.minDistance
                    : rule.minDistance == 0 && rule.maxDistance == 0, "maxDistance", "空间模式或衰减范围错误");
                row.Require(rule.cooldownSec >= 0 && (rule.mode != SfxMode.Sequence || rule.cooldownSec == 0),
                    "cooldownSec", "冷却不能为负，序列不能设置全局冷却");
                row.Require(rule.maxVoices > 0 && rule.maxVoices <= data.groups[(int)rule.bus].capacity,
                    "maxVoices", "并发必须为正数且不能超出组容量");
                var paths = row.GetString("clips").Split('|');
                row.Require(paths.Length == expected.count, "clips", $"应有 {expected.count} 个文件");
                rule.markers = ReadMarkers(row, rule.id, paths.Length);
                rule.clips = new AudioClip[paths.Length];
                for (int i = 0; i < paths.Length; i++)
                {
                    string suffix = rule.mode == SfxMode.Variant ? $"_{i + 1:00}" :
                        rule.mode == SfxMode.Sequence ? $"{i + 1:00}" : "";
                    string file = (rule.mode == SfxMode.Loop ? "Arena" : "Battle") + "_Audio_" + expected.stem + suffix + ".wav";
                    string path = Root + paths[i];
                    row.Require(!paths[i].Contains("..") && Path.GetFileName(paths[i]) == file && used.Add(path),
                        "clips", $"检查重复文件和顺序，第 {i + 1} 个应为 {file}");
                    rule.clips[i] = LoadClip(row, path, sha, fingerprint);
                }
                data.rules[(int)rule.id] = rule;
            }
            for (int i = 0; i < data.rules.Length; i++)
                if (data.rules[i] == null) throw new InvalidDataException($"SfxEvents.tsv 缺少 {(SfxId)i}");
            if (data.rules[(int)SfxId.Flute1P].maxVoices != data.rules[(int)SfxId.Flute3P].maxVoices)
                throw new InvalidDataException("SfxEvents.tsv 同一机架两个视角须使用相同的并发上限");
            foreach (string path in Directory.GetFiles(Root, "*.wav", SearchOption.AllDirectories))
                if (!used.Contains(path.Replace('\\', '/'))) throw new InvalidDataException("SfxEvents.tsv 未登记 " + path);
            data.fingerprint = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(fingerprint.ToString()))).Replace("-", "");
        }

        [MenuItem("Tools/Audio/Validate & Build SFX Catalog")]
        public static void Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("请退出播放模式后再生成音效目录");
            var source = ScriptableObject.CreateInstance<SfxCatalog>();
            try
            {
                Compile(source, File.ReadAllText(Buses), File.ReadAllText(Events));
                if (!AssetDatabase.IsValidFolder("Assets/_Game/Resources/Audio"))
                    AssetDatabase.CreateFolder("Assets/_Game/Resources", "Audio");
                var asset = AssetDatabase.LoadAssetAtPath<SfxCatalog>(CatalogPath);
                if (!asset) AssetDatabase.CreateAsset(source, CatalogPath);
                else
                {
                    source.name = asset.name;
                    EditorUtility.CopySerialized(source, asset);
                    EditorUtility.SetDirty(asset);
                    AssetDatabase.SaveAssetIfDirty(asset);
                }
            }
            finally { if (!EditorUtility.IsPersistent(source)) Object.DestroyImmediate(source); }
            Check();
        }

        [MenuItem("Tools/Audio/Check SFX Catalog")]
        public static void Check()
        {
            var source = ScriptableObject.CreateInstance<SfxCatalog>();
            try
            {
                Compile(source, File.ReadAllText(Buses), File.ReadAllText(Events));
                var asset = AssetDatabase.LoadAssetAtPath<SfxCatalog>(CatalogPath);
                if (!asset || JsonUtility.ToJson(source) != JsonUtility.ToJson(asset))
                    throw new BuildFailedException(CatalogPath + " 缺失、数据或音频引用过期，请运行 Tools/Audio/Validate & Build SFX Catalog");
                Debug.Log("SFX CATALOG PASS " + asset.fingerprint);
            }
            finally { Object.DestroyImmediate(source); }
        }
    }

    public sealed class SfxBuildGuard : IPreprocessBuildWithReport
    {
        public int callbackOrder => -90;
        public void OnPreprocessBuild(BuildReport report) => SfxCatalogBuilder.Check();
    }
}
