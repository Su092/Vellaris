using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using S.Core.Balance;
using S.Infrastructure.Balance;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace S.EditorTools.Balance
{
    public sealed class BalanceCatalogBuilder : AssetPostprocessor
    {
        public const string TsvFolder = GameDataCatalog.DefaultBalanceDirectory + "/";
        public const string CatalogAssetPath = TsvFolder + "BalanceCatalog.asset";

        static BalanceDatabase ReadSource() => GameDataCatalog.LoadFromDirectory(TsvFolder);

        [InitializeOnLoadMethod]
        static void RegisterEditorProvider()
        {
            GameDataCatalog.ConfigureProvider(ReadSource, reloadNow: false);
            EditorApplication.playModeStateChanged -= OnModeChanged;
            EditorApplication.playModeStateChanged += OnModeChanged;
        }

        static void OnModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredEditMode)
                GameDataCatalog.ConfigureProvider(ReadSource);
        }

        static bool IsTable(string path) =>
            path.StartsWith(TsvFolder, StringComparison.OrdinalIgnoreCase) &&
            path.EndsWith(".tsv", StringComparison.OrdinalIgnoreCase);

        static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (Array.Exists(imported, IsTable) || Array.Exists(deleted, IsTable) ||
                Array.Exists(moved, IsTable) || Array.Exists(movedFrom, IsTable))
                GameDataCatalog.ConfigureProvider(ReadSource);
        }

        // Compare the actual embedded texts, never trust a cached "current" flag.
        internal static string Fingerprint(in TsvBundle bundle)
        {
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream, Encoding.UTF8, true);
            writer.Write("S.Balance/v1");
            foreach (var (name, text) in bundle.Tables())
            {
                writer.Write(name);
                writer.Write((text ?? "").TrimStart('\uFEFF').Replace("\r\n", "\n").Replace('\r', '\n'));
            }
            writer.Flush();
            using var hash = SHA256.Create();
            return BitConverter.ToString(hash.ComputeHash(stream.ToArray())).Replace("-", "");
        }

        [MenuItem("Tools/Balance/Check Catalog (read only)")]
        public static void CheckCurrent()
        {
            var source = GameDataCatalog.ReadDirectory(TsvFolder);
            BalanceDatabase.FromBundle(source);
            var asset = AssetDatabase.LoadAssetAtPath<BalanceCatalogAsset>(CatalogAssetPath);
            var expected = Fingerprint(source);
            if (!asset || Fingerprint(asset.Bundle) != expected)
                throw new BuildFailedException("BalanceCatalog 过期或缺失，请执行 Tools/Balance/Validate & Build Balance Catalog。");
            Debug.Log("BALANCE SOURCE PASS " + expected);
        }

        [MenuItem("Tools/Balance/Validate & Build Balance Catalog")]
        public static void ValidateAndBuild()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("请退出播放模式后再发布配置。");
            var source = GameDataCatalog.ReadDirectory(TsvFolder);
            var db = BalanceDatabase.FromBundle(source);
            var asset = AssetDatabase.LoadAssetAtPath<BalanceCatalogAsset>(CatalogAssetPath);
            bool create = !asset;
            if (create) asset = ScriptableObject.CreateInstance<BalanceCatalogAsset>();
            asset.SetValidatedSource(source);
            if (create) AssetDatabase.CreateAsset(asset, CatalogAssetPath);
            else EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssetIfDirty(asset);
            CheckCurrent();
            GameDataCatalog.UseDatabase(db);
            Debug.Log($"BALANCE CATALOG BUILD PASS: {db.AvailableParts.Count} available parts, {db.Trials.Count} trials.");
        }
    }

    public sealed class BalanceBuildGuard : IPreprocessBuildWithReport
    {
        public int callbackOrder => -100;
        public void OnPreprocessBuild(BuildReport report)
        {
            BalanceCatalogBuilder.CheckCurrent();
            S.EditorTools.ArenaBuildGuard.ValidatePool();
        }
    }
}
