using System;
using System.IO;
using S.Core.Balance;
using UnityEngine;

namespace S.Infrastructure.Balance
{
    public static class UnityBalanceBootstrap
    {
        public const string CatalogResourcePath = "Balance/BalanceCatalog";
        const string TableResourcePrefix = "Balance/";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        public static void Initialize()
        {
            GameDataCatalog.ConfigureProvider(LoadRuntimeCatalog, reloadNow: true);
        }

        public static IGameDataCatalog LoadRuntimeCatalog()
        {
#if UNITY_EDITOR
            // Preview the current source, even if a generated catalog has not been saved yet.
            if (Directory.Exists(GameDataCatalog.DefaultBalanceDirectory))
                return GameDataCatalog.LoadFromDirectory(GameDataCatalog.DefaultBalanceDirectory);
#endif
            var prebuilt = Resources.Load<BalanceCatalogAsset>(CatalogResourcePath);
            if (prebuilt != null && !string.IsNullOrEmpty(prebuilt.partsTsv))
                return prebuilt.BuildDatabase();

            var playerAsset = Resources.Load<TextAsset>(TableResourcePrefix + "Player");
            if (playerAsset != null)
            {
                string LoadTable(string name)
                {
                    var asset = Resources.Load<TextAsset>(TableResourcePrefix + name);
                    if (!asset) throw new InvalidOperationException($"Resources 缺少 TSV 配置表: {TableResourcePrefix}{name}");
                    return asset.text;
                }
                var bundle = TsvBundle.Read(file => LoadTable(Path.GetFileNameWithoutExtension(file)));
                return BalanceDatabase.FromBundle(in bundle, validate: true);
            }

            throw new InvalidOperationException("无法加载 TSV 配置表目录或预编译 BalanceCatalog 资产。");
        }
    }
}
